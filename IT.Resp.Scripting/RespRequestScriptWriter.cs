using IT.Resp.Scripting.Internal;
using StackExchange.Redis;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace IT.Resp.Scripting;

public class RespRequestScriptWriter : IBufferWriter<byte>
{
    private readonly static RespRequestScriptWriterPool _pool = new();

    public static RespRequestScriptWriterPool Pool => _pool;

    private readonly Stack<Segment> _stack;
    private MemoryPool<byte>? _memoryPool;
    private Segment? _first;
    private Segment? _current;
    private Segment? _last;
    private int _args;
    private int _nextBufferSize;

    public RespRequestScriptWriter()
    {
        _stack = new();
    }

    public MemoryPool<byte>? MemoryPool
    {
        get => _memoryPool;
        set => _memoryPool = value;
    }

    public int NextBufferSize
    {
        get { return _nextBufferSize; }
        set
        {
            if (value < 0 || value > Array.MaxLength) throw new ArgumentOutOfRangeException(nameof(value));
            _nextBufferSize = value;
        }
    }

    public ReadOnlySequence<byte> Sequence
    {
        get
        {
            var current = _current;
            if (current != null)
            {
                var first = _first;
                if (first != null)
                {
                    return new(first, first.Start, current, current.End);
                }
            }
            return ReadOnlySequence<byte>.Empty;
        }
    }

    public SequencePosition Start => _first != null ? new(_first, _first.Start) : default;

    public SequencePosition End => _current != null ? new(_current, _current.End) : default;

    public long Length => Sequence.Length;

    public static implicit operator ReadOnlySequence<byte>(RespRequestScriptWriter? sequence)
        => sequence == null ? ReadOnlySequence<byte>.Empty : sequence.Sequence;

    public void Advance(int count)
    {
        if (_last == null) throw new ArgumentOutOfRangeException(nameof(count));

        _last.Advance(count);
    }

    public Memory<byte> GetMemory(int sizeHint = 0) => GetSegment(sizeHint).FreeMemory;

    public Span<byte> GetSpan(int sizeHint = 0) => GetSegment(sizeHint).FreeSpan;

    public void Reset()
    {
        var current = _first;
        while (current != null)
        {
            current = RecycleAndGetNext(current);
        }

        _first = _last = null;
        _memoryPool = null;
        _nextBufferSize = 0;
    }

    public void Next()
    {
        var last = _last;
        if (last == null)
        {
            //this.Write("$0\r\n\r\n"u8);
        }
        else
        {
            var current = _current;
            if (current == last)
            {
                //this.Write("$0\r\n\r\n"u8);
            }
            else
            {
                var next = current!.Next!;
                var seq = new ReadOnlySequence<byte>(next, 0, last, last.End);
                var length = checked((int)seq.Length);
                var memory = current.Memory;
                var span = memory.Span;
                span[0] = (byte)'$';
                var status = length.TryFormat(span.Slice(1), out var written);
                Debug.Assert(status);
                written++;
                "\r\n"u8.CopyTo(span.Slice(written));
                written += 2;

                current.Advance(written);
                current.AssignMemory(memory.Slice(0, written));

                this.Write("\r\n"u8);

                while (current != last)
                {
                    next = current.Next!;
                    current.SetRunningIndex(next);
                    current = next;
                }

                _current = last;
            }
        }
    }

    public RespRequestScript GetRequest(RespScript script)
    {
        Debug.Assert(script != null);

        var argCount = _args + 3;
        Span<byte> header = stackalloc byte[11];
        header[0] = (byte)'*';
        var status = argCount.TryFormat(header.Slice(1), out var headerLength);
        Debug.Assert(status);
        headerLength++;

        var isReadOnly = script.IsReadOnly;

        //$5\r\nmyval\r\n
        var seq = Sequence;
        var length = (int)seq.Length;
        length += headerLength + (isReadOnly ? 73 : 69);
        
        var start = 0;
        var diffLength = script.DiffLength;
        if (isReadOnly) diffLength--;
        if (diffLength > 0)
        {
            length += diffLength;
            start = diffLength;
        }

        var lease = xRefCountedBuffer.Rent(length, _memoryPool, out var array);
        var span = array.AsSpan(start);

        header.Slice(0, headerLength).CopyTo(span);
        span = span.Slice(headerLength);

        RedisCommand command;
        if (isReadOnly)
        {
            command = RedisCommand.EVALSHA_RO;
            "\r\n$10\r\nEVALSHA_RO\r\n$40\r\n"u8.CopyTo(span);
            span = span.Slice(24);
        }
        else
        {
            command = RedisCommand.EVALSHA;
            "\r\n$7\r\nEVALSHA\r\n$40\r\n"u8.CopyTo(span);
            span = span.Slice(20);
        }

        script.Hash.Span.CopyTo(span);
        span = span.Slice(40);

        "\r\n$1\r\n0\r\n"u8.CopyTo(span);
        span = span.Slice(9);

        seq.CopyTo(span);

        //\r\n$7\r\nEVALSHA\r\n$40\r\nfcd2612e1ca113b83fdfbc2a88493d3b231a32ad\r\n$1\r\n0\r\n

        return new RespRequestScript()
        {
            Array = array,
            Lease = lease,
            Start = start,
            Length = length - start,
            ArgCount = ~argCount,//NoReturn
            Command = command,
            KeyMarks = 0,
            Slot = -1,
            Script = script,
            HeaderLength = headerLength,
        };
    }

    private Segment GetSegment(int sizeHint)
    {
        if (sizeHint < 0) throw new ArgumentOutOfRangeException(nameof(sizeHint));
        if (sizeHint == 0) sizeHint = 1;

        if (_last == null || _last.FreeLength < sizeHint)
        {
            var bufferSize = _nextBufferSize;
            if (bufferSize == 0)
                _nextBufferSize = bufferSize = 4096;

            if (bufferSize >= sizeHint)
            {
                _nextBufferSize = GetDoubleCapacity(bufferSize);
                sizeHint = bufferSize;
            }

            if (_memoryPool != null)
            {
                var memoryOwner = _memoryPool.Rent(sizeHint);
                var segment = GetOrNewSegment();
                segment.AssignMemoryOwner(memoryOwner);
                Append(segment);
            }
            else
            {
                var array = ArrayPool<byte>.Shared.Rent(sizeHint);
                var segment = GetOrNewSegment();
                segment.AssignArray(array);
                Append(segment);
            }
        }

        return _last!;
    }

    private static int GetDoubleCapacity(int size)
    {
        var newSize = unchecked(size << 1);
        if ((uint)newSize > Array.MaxLength)
        {
            newSize = Array.MaxLength;
        }
        return newSize;
    }

    private Segment GetOrNewSegment()
    {
        if (!_stack.TryPop(out var segment))
        {
            segment = new Segment();
        }
        return segment;
    }

    private void Append(Segment segment)
    {
        if (_last == null)
        {
            var memory = segment.Memory;
            var currentLength = GetOrNewSegment();
            currentLength.AssignMemory(memory.Slice(0, 13));
            currentLength.Next = segment;

            segment.AssignMemory(memory.Slice(13));

            _first = _current = currentLength;
            _last = segment;
        }
        else
        {
            if (_last.Length > 0)
            {
                // Add a new block.
                _last.SetNext(segment);
            }
            else
            {
                // The last block is completely unused. Replace it instead of appending to it.
                var current = _first;
                if (_first != _last)
                {
                    while (current!.Next != _last)
                    {
                        current = current.Next;
                    }
                }
                else
                {
                    _first = segment;
                }

                current!.SetNext(segment);
                RecycleAndGetNext(_last);
            }

            _last = segment;
        }
    }

    private Segment? RecycleAndGetNext(Segment segment)
    {
        var nextSegment = segment.Next;
        segment.ResetBuffer();
        _stack.Push(segment);
        return nextSegment;
    }

    private class Segment : ReadOnlySequenceSegment<byte>
    {
        internal static readonly Segment Empty = new();

        //Array or IMemoryOwner
        private object? _buffer;
        private int _start;
        private int _end;

        internal int Start => _start;

        internal int End
        {
            get => _end;
            set
            {
                Debug.Assert(value >= 0);
                Debug.Assert(value <= Memory.Length);

                _end = value;
            }
        }

        public new Memory<byte> Memory
        {
            get => MemoryMarshal.AsMemory(base.Memory);
            protected set => base.Memory = value;
        }

        internal int Length => _end - _start;

        internal int FreeLength => Memory.Length - _end;

        internal Memory<byte> FreeMemory => Memory.Slice(_end);

        internal Span<byte> FreeSpan => Memory.Span.Slice(_end);

        internal new Segment? Next
        {
            get => (Segment?)base.Next;
            set => base.Next = value;
        }

        internal void AssignArray(byte[] array)
        {
            Debug.Assert(array != null);

            _buffer = array;
            Memory = array;
        }

        internal void AssignMemoryOwner(IMemoryOwner<byte> memoryOwner)
        {
            Debug.Assert(memoryOwner != null);

            _buffer = memoryOwner;
            Memory = memoryOwner.Memory;
        }

        internal void AssignMemory(Memory<byte> memory)
        {
            Debug.Assert(memory.Length > 0);

            Memory = memory;
        }

        internal void ResetBuffer()
        {
            base.Next = null;
            base.Memory = default;
            RunningIndex = 0;
            _start = 0;
            _end = 0;
            var buffer = Interlocked.Exchange(ref _buffer, null);
            if (buffer != null)
            {
                if (buffer is byte[] array)
                {
                    ArrayPool<byte>.Shared.Return(array);
                }
                else
                {
                    ((IMemoryOwner<byte>)buffer).Dispose();
                }
            }
        }

        internal void SetRunningIndex(Segment segment)
        {
            segment.RunningIndex = RunningIndex + _end;
        }

        internal void SetNext(Segment segment)
        {
            Next = segment;

            Debug.Assert(_start + Length == _end);

            segment.RunningIndex = RunningIndex + _end;

            // Trim any slack on this segment.
            if (_buffer != null)
            {
                // When setting Memory, we start with index 0 instead of Start because
                // the first segment has an explicit index set anyway,
                // and we don't want to double-count it here.
                Memory = Memory.Slice(0, _end);
            }
            else
            {
                Debug.Assert(Memory.Length == _end);
            }
        }

        internal void Advance(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));

            var end = _end + count;
            if ((uint)end > Memory.Length)
                throw new ArgumentOutOfRangeException(nameof(count));

            _end = end;
        }
    }
}