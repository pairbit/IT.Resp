using IT.Resp.Scripting.Internal;
using StackExchange.Redis;
using System;
using System.Buffers;
using System.Diagnostics;

namespace IT.Resp.Scripting;

public static class xRespScript
{
    public const int NoSlot = -1;

    public static RespRequestScript EvalShaFromKey(this RespScript script, RedisVersion version, ReadOnlySpan<byte> key, MemoryPool<byte>? memoryPool = null)
    {
        ArgumentNullException.ThrowIfNull(script);

        var isReadOnly = script.IsReadOnly && version.HasEval_RO();
        var keyLength = key.Length;

        Span<byte> keyLengthUtf8 = stackalloc byte[10];
        keyLength.TryFormat(keyLengthUtf8, out var keyWritten);

        var start = 0;
        var length = isReadOnly ? 75 : 71;
        var diffLength = script.DiffLength;
        if (isReadOnly) diffLength--;
        if (diffLength > 0)
        {
            length += diffLength;
            start = diffLength;
        }
        ulong keyMarks = (ulong)length;
        length += keyWritten + keyLength + 5;
        var lease = xRefCountedBuffer.Rent(length, memoryPool, out var array);
        var span = array.AsSpan(start);
        RedisCommand command;
        if (isReadOnly)
        {
            command = RedisCommand.EVALSHA_RO;
            "*4\r\n$10\r\nEVALSHA_RO\r\n$40\r\n"u8.CopyTo(span);
            span = span.Slice(26);
        }
        else
        {
            command = RedisCommand.EVALSHA;
            "*4\r\n$7\r\nEVALSHA\r\n$40\r\n"u8.CopyTo(span);
            span = span.Slice(22);
        }
        script.Hash.Span.CopyTo(span);
        span = span.Slice(40);

        "\r\n$1\r\n1\r\n$"u8.CopyTo(span);
        span = span.Slice(10);

        keyLengthUtf8.Slice(0, keyWritten).CopyTo(span);
        span = span.Slice(keyWritten);

        "\r\n"u8.CopyTo(span);
        span = span.Slice(2);

        key.CopyTo(span);
        "\r\n"u8.CopyTo(span.Slice(keyLength));

        return new RespRequestScript()
        {
            Script = script,
            Array = array,
            Lease = lease,
            Start = start,
            Length = length - start,
            ArgCount = 4,
            Command = command,
            KeyMarks = keyMarks,
            Slot = NoSlot,
            HeaderLength = 4,//*4\r\n
        };
    }

    public static RespRequestScript EvalShaFromValue(this RespScript script, RedisVersion version, ReadOnlySpan<byte> value, MemoryPool<byte>? memoryPool = null)
    {
        ArgumentNullException.ThrowIfNull(script);

        Debug.Assert(script != null);

        Span<byte> valueLengthUtf8 = stackalloc byte[10];
        value.Length.TryFormat(valueLengthUtf8, out var valueLength);

        var start = "*5\r\n$4\r\nEVAL\r\n$35\r\nredis.call('SET', KEYS[1], ARGV[1])\r\n$1\r\n1\r\n$4\r\nkey1\r\n$"u8;
        var length = start.Length + valueLength + value.Length + 4;
        var memoryOwner = MemoryPool<byte>.Shared.Rent(length);

        var span = memoryOwner.Memory.Span;
        start.CopyTo(span);
        span = span.Slice(start.Length);
        valueLengthUtf8.Slice(0, valueLength).CopyTo(span);
        span = span.Slice(valueLength);
        "\r\n"u8.CopyTo(span);
        span = span.Slice(2);
        value.CopyTo(span);
        "\r\n"u8.CopyTo(span.Slice(value.Length));

        throw new NotImplementedException();
    }

    public static RespRequestScript EvalShaFromKeyValue(this RespScript script, RedisVersion version, ReadOnlySpan<byte> key, ReadOnlySpan<byte> value, MemoryPool<byte>? memoryPool = null)
    {
        ArgumentNullException.ThrowIfNull(script);

        var isReadOnly = script.IsReadOnly && version.HasEval_RO();
        var keyLength = key.Length;
        var valueLength = value.Length;

        Span<byte> buffer = stackalloc byte[20];
        keyLength.TryFormat(buffer, out var keyWritten);
        valueLength.TryFormat(buffer.Slice(10), out var valueWritten);

        var start = 0;
        var length = isReadOnly ? 75 : 71;
        var diffLength = script.DiffLength;
        if (isReadOnly) diffLength--;
        if (diffLength > 0)
        {
            length += diffLength;
            start = diffLength;
        }
        ulong keyMarks = (ulong)length;
        length += keyWritten + keyLength + 5 + valueWritten + valueLength + 5;
        var lease = xRefCountedBuffer.Rent(length, memoryPool, out var array);
        var span = array.AsSpan(start);
        RedisCommand command;
        if (isReadOnly)
        {
            command = RedisCommand.EVALSHA_RO;
            "*5\r\n$10\r\nEVALSHA_RO\r\n$40\r\n"u8.CopyTo(span);
            span = span.Slice(26);
        }
        else
        {
            command = RedisCommand.EVALSHA;
            "*5\r\n$7\r\nEVALSHA\r\n$40\r\n"u8.CopyTo(span);
            span = span.Slice(22);
        }
        script.Hash.Span.CopyTo(span);
        span = span.Slice(40);

        "\r\n$1\r\n1\r\n$"u8.CopyTo(span);
        span = span.Slice(10);

        buffer.Slice(0, keyWritten).CopyTo(span);
        span = span.Slice(keyWritten);

        "\r\n"u8.CopyTo(span);
        span = span.Slice(2);

        key.CopyTo(span);
        span = span.Slice(keyLength);

        "\r\n$"u8.CopyTo(span);
        span = span.Slice(3);

        buffer.Slice(10, valueWritten).CopyTo(span);
        span = span.Slice(valueWritten);

        "\r\n"u8.CopyTo(span);
        span = span.Slice(2);

        value.CopyTo(span);
        "\r\n"u8.CopyTo(span.Slice(valueLength));

        return new RespRequestScript()
        {
            Array = array,
            Lease = lease,
            Start = start,
            Length = length - start,
            ArgCount = 5,
            Command = command,
            KeyMarks = keyMarks,
            Slot = NoSlot,
            Script = script,
            HeaderLength = 4,//*4\r\n
        };
    }
}