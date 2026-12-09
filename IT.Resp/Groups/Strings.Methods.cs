namespace StackExchange.Redis;

public static partial class Strings
{
    public static ValueTask<RedisValue> GetAsync(this RespStrings strings, RedisKey key, CommandFlags flags = CommandFlags.None, CancellationToken cancellationToken = default)
        => strings.Context.SendAsync<RedisValue>(
            $"{RedisCommand.GET}{key}", flags, cancellationToken: cancellationToken);

    public static ValueTask<bool> SetAsync(
        this RespStrings strings,
        RedisKey key,
        RedisValue value,
        Expiration expiry = default,
        ValueCondition when = default,
        CommandFlags flags = CommandFlags.None,
        CancellationToken cancellationToken = default)
        => value.IsNull
            ? DeleteAsync(strings, key, when: default, flags)
            : strings.Context.SendAsync<bool>(
                $"{RedisCommand.SET}{key}{value}{when}{expiry}",
                flags.WithRetryCategory(when.RetryCategory),
                cancellationToken: cancellationToken);

    public static ValueTask<bool> SetAsync(
        this RespStrings strings,
        ReadOnlySpan<KeyValuePair<RedisKey, RedisValue>> values,
        Expiration expiry = default,
        ValueCondition when = default,
        CommandFlags flags = CommandFlags.None,
        CancellationToken cancellationToken = default)
    {
        if (values.IsEmpty) return new ValueTask<bool>(true);

        var command = when.Kind switch
        {
            ValueCondition.ConditionKind.Always when expiry.IsNone => RedisCommand.MSET,

            // "keep the TTL" and "the key must not exist" cannot disagree: there is no TTL to keep
            ValueCondition.ConditionKind.NotExists when expiry.IsNoneOrKeepTtl => RedisCommand.MSETNX,

            ValueCondition.ConditionKind.Always
                or ValueCondition.ConditionKind.Exists
                or ValueCondition.ConditionKind.NotExists => RedisCommand.MSETEX,

            _ => ThrowUnsupportedCondition<RedisCommand>(when, nameof(SetAsync)),
        };

        flags = flags.WithRetryCategory(when.RetryCategory);

        // MSET/MSETNX take the pairs and nothing else; MSETEX prefixes a count and accepts the tail
        return command == RedisCommand.MSETEX
            ? strings.Context.SendAsync<bool>($"{command}{values.Length}{values}{expiry}{when}", flags, cancellationToken: cancellationToken)
            : strings.Context.SendAsync<bool>($"{command}{values}", flags, cancellationToken: cancellationToken);
    }

    public static ValueTask<bool> DeleteAsync(
        this RespStrings strings,
        RedisKey key,
        ValueCondition when = default,
        CommandFlags flags = CommandFlags.None,
        CancellationToken cancellationToken = default)
        => DeleteAsync(strings, key, when, flags, cancellationToken, nameof(DeleteAsync));

    internal static ValueTask<bool> DeleteAsync(
        this RespStrings strings,
        RedisKey key,
        ValueCondition when,
        CommandFlags flags,
        CancellationToken cancellationToken,
        string caller)
    {
        switch (when.Kind)
        {
            case ValueCondition.ConditionKind.Always:
            case ValueCondition.ConditionKind.Exists:
                return strings.Context.SendAsync<bool>(
                    $"{RedisCommand.DEL}{key}", flags, cancellationToken: cancellationToken);

            case ValueCondition.ConditionKind.ValueEquals:
            case ValueCondition.ConditionKind.ValueNotEquals:
            case ValueCondition.ConditionKind.DigestEquals:
            case ValueCondition.ConditionKind.DigestNotEquals:
                return strings.Context.SendAsync<bool>(
                    $"{RedisCommand.DELEX}{key}{when}",
                    flags.WithRetryCategory(when.RetryCategory),
                    cancellationToken: cancellationToken);

            default:
                return ThrowUnsupportedCondition<ValueTask<bool>>(when, caller);
        }
    }

    private static T ThrowUnsupportedCondition<T>(in ValueCondition when, string operation)
    {
        when.ThrowInvalidOperation(operation);
        return default!; // not reached; ThrowInvalidOperation always throws
    }
}
