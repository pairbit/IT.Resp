using IT.Resp.Scripting.Internal;
using RESPite.Buffers;
using StackExchange.Redis;
using StackExchange.Redis.Protocol;
using System;
using System.Diagnostics;

namespace IT.Resp.Scripting;

public sealed class RespScript
{
    private const int HeaderLength = 27;

    private readonly byte[] _request;
    private readonly RefCountedBuffer? _lease;
    private readonly byte[] _hash;
    private readonly int _start;

    //TODO: можно вынести в ~_start
    private readonly bool _isReadOnly;

    // Разница в длинне запроса между EvalSha и Eval
    internal int DiffLength => _request.Length - HeaderLength - 4 - 45;

    internal ReadOnlyMemory<byte> ValueWithHeader => _request.AsMemory(HeaderLength, _request.Length - HeaderLength - 2);

    public ReadOnlyMemory<byte> Value => _request.AsMemory(_start, _request.Length - _start - 2);

    public ReadOnlyMemory<byte> Hash => _hash;

    public bool IsReadOnly => _isReadOnly;

    //public int ValueLengthUtf8 => _start - HeaderLength - 2;

    public RespScript(ReadOnlySpan<byte> bytes, bool isReadOnly = false)
    {
        if (bytes.Length == 0) throw new ArgumentOutOfRangeException(nameof(bytes));

        var request = AddHeader(bytes, out var start);
        _request = request;
        _lease = RefCountedBuffer.CreateFixed(request);
        _hash = Sha1Hex(bytes);
        _start = start;
        _isReadOnly = isReadOnly;
    }

    public RespScript(string str, bool isReadOnly = false) :
        this(System.Text.Encoding.UTF8.GetBytes(str), isReadOnly)
    {
    }

    internal RespRequest GetRequest(CommandFlags flags) => new RespRequestProxy()
    {
        Array = _request,
        Lease = _lease,
        ArgCount = 3,
        Command = RedisCommand.SCRIPT,
        Length = _request.Length,
        Slot = -1,
        Database = -1,
        Flags = flags.WithRetryCategory(CommandFlags.CommandRetryConnection)
    }.As();

    private static byte[] AddHeader(ReadOnlySpan<byte> bytes, out int start)
    {
        ReadOnlySpan<byte> header = "*3\r\n$6\r\nSCRIPT\r\n$4\r\nLOAD\r\n$"u8;
        Span<byte> utf8len = stackalloc byte[10];
        var status = bytes.Length.TryFormat(utf8len, out var written);
        Debug.Assert(status);
        var request = new byte[header.Length + written + 2 + bytes.Length + 2];
        header.CopyTo(request);
        start = header.Length;

        utf8len.CopyTo(request.AsSpan(start));
        start += written;

        "\r\n"u8.CopyTo(request.AsSpan(start));
        start += 2;

        bytes.CopyTo(request.AsSpan(start));

        "\r\n"u8.CopyTo(request.AsSpan(start + bytes.Length));

        return request;
    }

    private static byte[] Sha1Hex(ReadOnlySpan<byte> bytes)
    {
        Span<byte> digest = stackalloc byte[20];
        System.Security.Cryptography.SHA1.HashData(bytes, digest);
        const string Hex = "0123456789abcdef";
        var chars = new byte[40];
        for (var i = 0; i < 20; i++)
        {
            chars[i * 2] = (byte)Hex[digest[i] >> 4];
            chars[(i * 2) + 1] = (byte)Hex[digest[i] & 0xF];
        }
        return chars;
    }
}