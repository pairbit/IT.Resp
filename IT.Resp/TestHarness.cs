using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using RESPite;
using RESPite.Messages;
using StackExchange.Redis.Protocol;

namespace StackExchange.Redis;

/// <summary>
/// Allows unit testing RESP formatting and parsing.
/// </summary>
[Experimental(Experiments.UnitTesting, UrlFormat = Experiments.UrlFormat)]
public class TestHarness(CommandMap? commandMap = null, RedisChannel channelPrefix = default, RedisKey keyPrefix = default)
{
    /// <summary>
    /// Channel prefix to use when writing <see cref="RedisChannel"/> values.
    /// </summary>
    public RedisChannel ChannelPrefix { get; } = channelPrefix;

    /// <summary>
    /// Channel prefix to use when writing <see cref="RedisChannel"/> values.
    /// </summary>
    public RedisKey KeyPrefix => _keyPrefix;
    private readonly byte[]? _keyPrefix = keyPrefix;

    /// <summary>
    /// The command map to use when writing root commands.
    /// </summary>
    public CommandMap CommandMap { get; } = commandMap ?? CommandMap.Default;

    /// <summary>
    /// Report a validation failure.
    /// </summary>
    protected virtual void OnValidateFail(in RedisKey expected, in RedisKey actual)
        => throw new InvalidOperationException($"Routing key is not equal: '{expected}' vs '{actual}' (hint: override {nameof(OnValidateFail)})");

    /// <summary>
    /// Report a validation failure.
    /// </summary>
    protected virtual void OnValidateFail(string expected, string actual)
        => throw new InvalidOperationException($"RESP is not equal: '{expected}' vs '{actual}' (hint: override {nameof(OnValidateFail)})");

    /// <summary>
    /// Report a validation failure.
    /// </summary>
    protected virtual void OnValidateFail(ReadOnlyMemory<byte> expected, ReadOnlyMemory<byte> actual)
        => OnValidateFail(Encoding.UTF8.GetString(expected.Span), Encoding.UTF8.GetString(actual.Span));

    /// <summary>
    /// A callback with a payload buffer.
    /// </summary>
    public delegate void BufferValidator(scoped ReadOnlySpan<byte> buffer);

    /// <summary>
    /// Deserialize a RESP frame as a <see cref="RedisResult"/>.
    /// </summary>
    public RedisResult Read(ReadOnlySpan<byte> value)
    {
        var reader = new RespReader(value);
        if (!RedisResult.TryCreate(ref reader, out var result))
        {
            throw new ArgumentException(nameof(value));
        }
        return result;
    }

    /// <summary>
    /// Convenience handler for comparing span fragments, typically used with "Assert.Equal" or similar
    /// as the handler.
    /// </summary>
    public static void AssertEqual(
        ReadOnlySpan<byte> expected,
        ReadOnlySpan<byte> actual,
        Action<ReadOnlyMemory<byte>, ReadOnlyMemory<byte>> handler)
    {
        if (!expected.SequenceEqual(actual)) Fault(expected, actual, handler);
        static void Fault(
            ReadOnlySpan<byte> expected,
            ReadOnlySpan<byte> actual,
            Action<ReadOnlyMemory<byte>, ReadOnlyMemory<byte>> handler)
        {
            var lease = ArrayPool<byte>.Shared.Rent(expected.Length + actual.Length);
            try
            {
                var leaseMemory = lease.AsMemory();
                var x = leaseMemory.Slice(0, expected.Length);
                var y = leaseMemory.Slice(expected.Length, actual.Length);
                expected.CopyTo(x.Span);
                actual.CopyTo(y.Span);
                handler(x, y);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(lease);
            }
        }
    }

    /// <summary>
    /// Convenience handler for comparing span fragments, typically used with "Assert.Equal" or similar
    /// as the handler.
    /// </summary>
    public static void AssertEqual(
        string expected,
        ReadOnlySpan<byte> actual,
        Action<string, string> handler)
    {
        var lease = ArrayPool<byte>.Shared.Rent(Encoding.UTF8.GetMaxByteCount(expected.Length));
        try
        {
            var bytes = Encoding.UTF8.GetBytes(expected.AsSpan(), lease.AsSpan());
            var span = lease.AsSpan(0, bytes);
            if (!span.SequenceEqual(actual)) handler(expected, Encoding.UTF8.GetString(span));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(lease);
        }
    }

}
