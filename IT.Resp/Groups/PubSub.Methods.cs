using RESPite;
using RESPite.Messages;
using StackExchange.Redis.Protocol;

namespace StackExchange.Redis;

public static partial class PubSub
{
    public static ValueTask<long> PublishAsync(this RespPubSub pubsub, RedisChannel channel, RedisValue message, CommandFlags flags = CommandFlags.None, CancellationToken cancellationToken = default)
    {
        // asked BEFORE the frame is rendered, because the builder binds to the context it renders through;
        // and asked with the UNPREFIXED channel, because that is the key the subscription registry holds -
        // the prefix belongs to the wire, and the writer adds it
        var context = pubsub.Context;
        if (context.Executor?.ResolveForChannel(channel, flags) is { } routed)
        {
            context = context.WithExecutor(routed);
        }

        return context.SendAsync<long>(
            $"{channel.GetPublishCommand()}{channel}{message}", flags, cancellationToken: cancellationToken);
    }

    public static ValueTask<long> SubscriberCountAsync(this RespPubSub pubsub, RedisChannel channel, CommandFlags flags = CommandFlags.None, CancellationToken cancellationToken = default)
        => pubsub.Context.SendAsync($"{RedisCommand.PUBSUB}{RespLiterals.NumSub}{channel}", flags, NumSubHandler.Instance, cancellationToken);

    internal static ValueTask<long> SubscribeAsync(
        this RespPubSub pubsub,
        RedisChannel channel,
        CommandFlags flags = CommandFlags.None,
        CancellationToken cancellationToken = default)
        => pubsub.Context.SendAsync(
            $"{SubscribeCommand(channel, subscribe: true)}{channel}",
            flags,
            SubscriptionConfirmationHandler.Instance,
            cancellationToken);

    internal static ValueTask<long> UnsubscribeAsync(
        this RespPubSub pubsub,
        RedisChannel channel,
        CommandFlags flags = CommandFlags.None,
        CancellationToken cancellationToken = default)
        => pubsub.Context.SendAsync(
            $"{SubscribeCommand(channel, subscribe: false)}{channel}",
            flags,
            SubscriptionConfirmationHandler.Instance,
            cancellationToken);

    internal static RedisCommand SubscribeCommand(in RedisChannel channel, bool subscribe)
    {
        const RedisChannel.RedisChannelOptions OptionsMask = ~(
            RedisChannel.RedisChannelOptions.KeyRouted | RedisChannel.RedisChannelOptions.IgnoreChannelPrefix);

        return (channel.Options & OptionsMask) switch
        {
            RedisChannel.RedisChannelOptions.None or RedisChannel.RedisChannelOptions.MultiNode =>
                subscribe ? RedisCommand.SUBSCRIBE : RedisCommand.UNSUBSCRIBE,
            RedisChannel.RedisChannelOptions.Pattern or
                RedisChannel.RedisChannelOptions.Pattern | RedisChannel.RedisChannelOptions.MultiNode =>
                subscribe ? RedisCommand.PSUBSCRIBE : RedisCommand.PUNSUBSCRIBE,
            RedisChannel.RedisChannelOptions.Sharded =>
                subscribe ? RedisCommand.SSUBSCRIBE : RedisCommand.SUNSUBSCRIBE,
            _ => throw new ArgumentException(
                $"Unable to determine pub/sub operation for '{(subscribe ? "Subscribe" : "Unsubscribe")}' against '{channel.Options}'"),
        };
    }

    private sealed class SubscriptionConfirmationHandler : IRespHandler<long>
    {
        internal static readonly SubscriptionConfirmationHandler Instance = new();

        public long Parse(ref RespReader reader)
        {
            if (reader.IsAggregate && reader.AggregateLength() >= 3
                && reader.TryMoveNext() && reader.IsScalar // the kind
                && reader.TryMoveNext() // the channel, which may be nil on an empty unsubscribe
                && reader.TryMoveNext() && reader.IsScalar
                && reader.TryReadInt64(out var count))
            {
                return count;
            }

            throw new RespException("Unexpected subscription confirmation.");
        }
    }

    internal sealed class ChannelArrayHandler : IRespHandler<RedisChannel[]>
    {
        private static readonly ChannelArrayHandler Unprefixed = new(default);

        private readonly RedisChannel _prefix;

        private ChannelArrayHandler(RedisChannel prefix) => _prefix = prefix;

        /// <summary>The handler for a given prefix; the common case of none is a singleton.</summary>
        /// <param name="prefix">The configured channel prefix, if any.</param>
        internal static ChannelArrayHandler For(in RedisChannel prefix)
            => prefix.IsNullOrEmpty ? Unprefixed : new(prefix);

        public RedisChannel[] Parse(ref RespReader reader)
        {
            if (reader.IsNull || !reader.IsAggregate) return [];

            var prefix = _prefix;
            return reader.ReadPastArray(
                ref prefix,
                static (ref RedisChannel prefix, ref RespReader reader)
                    => RespChannels.AsRedisChannel(prefix.Span, in reader, RedisChannel.RedisChannelOptions.None),
                scalar: true) ?? [];
        }
    }

    /// <summary>Reads <c>PUBSUB NUMSUB</c>: name/count pairs, of which we asked for exactly one.</summary>
    internal sealed class NumSubHandler : IRespHandler<long>
    {
        internal static readonly NumSubHandler Instance = new();

        public long Parse(ref RespReader reader)
        {
            if (reader.IsAggregate
                && reader.TryMoveNext() && reader.IsScalar // the name, which we already know
                && reader.TryMoveNext() && reader.IsScalar
                && reader.TryReadInt64(out var count)
                && !reader.TryMoveNext()) // one channel in, one pair out
            {
                return count;
            }

            throw new RespException("Unexpected PUBSUB NUMSUB reply.");
        }
    }
}
