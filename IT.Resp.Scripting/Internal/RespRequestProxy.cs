using RESPite.Buffers;
using StackExchange.Redis;
using StackExchange.Redis.Protocol;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace IT.Resp.Scripting.Internal;

internal readonly struct RespRequestProxy
{
    public byte[]? Array { get; init; }
    public RefCountedBuffer? Lease { get; init; }
    public int Offset { get; init; }
    public int Length { get; init; }
    public ulong KeyMarks { get; init; }
    public int Hash { get; init; }
    public int Database { get; init; }
    public int Slot { get; init; }
    public int ArgCount { get; init; }
    public RedisCommand Command { get; init; }
    public CommandFlags Flags { get; init; }
    public byte[]? Prefix { get; init; }

    public RespRequest As()
    {
        Debug.Assert(Unsafe.SizeOf<RespRequestProxy>() == Unsafe.SizeOf<RespRequest>());

        var proxy = this;
        return Unsafe.As<RespRequestProxy, RespRequest>(ref proxy);
    }
}