using IT.Resp.Scripting.Internal;
using RESPite.Buffers;
using StackExchange.Redis;
using System;
using System.Diagnostics;

namespace IT.Resp.Scripting;

public readonly struct RespRequestScript : IDisposable
{
    internal RespScript Script { get; init; }

    internal byte[] Array { get; init; }

    internal RefCountedBuffer? Lease { get; init; }

    internal int Start { get; init; }

    internal int Length { get; init; }

    internal ulong KeyMarks { get; init; }

    internal int HeaderLength { get; init; }

    internal int ArgCount { get; init; }

    internal RedisCommand Command { get; init; }

    internal int Slot { get; init; }

    public void Dispose() => (Lease as IDisposable)?.Dispose();

    internal RespRequestProxy GetEvalSha(int db, CommandFlags flags)
    {
        if (Script.IsReadOnly && Command == RedisCommand.EVALSHA)
        {
            flags = flags.WithRetryCategory(CommandFlags.CommandRetryReadOnly);
        }
        return new RespRequestProxy()
        {
            Array = Array,
            Lease = Lease,
            Offset = Start,
            Length = Length,
            ArgCount = ArgCount,
            Command = Command,
            KeyMarks = KeyMarks,
            Slot = Slot,
            Database = db,
            Flags = flags,
        };
    }

    internal RespRequestProxy GetEval(int db, CommandFlags flags)
    {
        var script = Script;
        Debug.Assert(script != null);
        Debug.Assert(Command == RedisCommand.EVALSHA_RO || Command == RedisCommand.EVALSHA);

        var isReadOnly = Command == RedisCommand.EVALSHA_RO;

        var diffLength = script.DiffLength;
        if (isReadOnly)
            diffLength--;

        var array = Array;
        var start = Start - diffLength;
        var length = Length + diffLength;
        var span = new Span<byte>(array, start, length);

        var offset = HeaderLength;
        new ReadOnlySpan<byte>(array, Start, offset).CopyTo(span);

        RedisCommand command;
        // TODO: в момент когда произошла ошибка, сервер мог переключиться на другой
        // и команда EVAL_RO больше не поддерживается
        // либо наоборот: команда EVALSHA_RO могла не поддерживаться, но сейчас команда
        // EVAL_RO поддерживается
        if (isReadOnly)
        {
            command = RedisCommand.EVAL_RO;
            "$7\r\nEVAL_RO\r\n$"u8.CopyTo(span.Slice(offset));
            offset += 14;
        }
        else
        {
            Debug.Assert(Command == RedisCommand.EVALSHA);

            command = RedisCommand.EVAL;
            "$4\r\nEVAL\r\n$"u8.CopyTo(span.Slice(offset));
            offset += 11;
        }

        script.ValueWithHeader.Span.CopyTo(span.Slice(offset));

        return new RespRequestProxy()
        {
            Array = array,
            Lease = Lease,
            Offset = start,
            Length = length,
            ArgCount = ArgCount,
            Command = command,
            KeyMarks = KeyMarks,
            Slot = Slot,
            Database = db,
            Flags = flags,
        };
    }
}