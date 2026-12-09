using System.ComponentModel;
using System.Net;

// ReSharper disable once CheckNamespace
namespace StackExchange.Redis
{
    /// <summary>
    /// Describes functionality that is common to both standalone redis servers and redis clusters.
    /// </summary>
    public partial interface IDatabase : IRedis, IDatabaseAsync, IRespKeyspaceTarget
    {
        EndPoint? IdentifyEndpoint(RedisKey key = default, CommandFlags flags = CommandFlags.None);

        [Browsable(false), EditorBrowsable(EditorBrowsableState.Never)]
        bool KeyExpire(RedisKey key, TimeSpan? expiry, CommandFlags flags);

        bool KeyExpire(RedisKey key, TimeSpan? expiry, ExpireWhen when = ExpireWhen.Always, CommandFlags flags = CommandFlags.None);

        bool KeyExpire(RedisKey key, DateTime? expiry, CommandFlags flags);

        bool KeyExpire(RedisKey key, DateTime? expiry, ExpireWhen when = ExpireWhen.Always, CommandFlags flags = CommandFlags.None);

        DateTime? KeyExpireTime(RedisKey key, CommandFlags flags = CommandFlags.None);

        bool KeyPersist(RedisKey key, CommandFlags flags = CommandFlags.None);

        RedisValue LockQuery(RedisKey key, CommandFlags flags = CommandFlags.None);

        bool LockTake(RedisKey key, RedisValue value, TimeSpan expiry, CommandFlags flags = CommandFlags.None);

        long Publish(RedisChannel channel, RedisValue message, CommandFlags flags = CommandFlags.None);

        long StringAppend(RedisKey key, RedisValue value, CommandFlags flags = CommandFlags.None);

        long StringDecrement(RedisKey key, long value = 1, CommandFlags flags = CommandFlags.None);

        bool StringDelete(RedisKey key, ValueCondition when, CommandFlags flags = CommandFlags.None);

        double StringDecrement(RedisKey key, double value, CommandFlags flags = CommandFlags.None);

        ValueCondition? StringDigest(RedisKey key, CommandFlags flags = CommandFlags.None);

        RedisValue StringGet(RedisKey key, CommandFlags flags = CommandFlags.None);

        RedisValue[] StringGet(RedisKey[] keys, CommandFlags flags = CommandFlags.None);

        Lease<byte>? StringGetLease(RedisKey key, CommandFlags flags = CommandFlags.None);

        RedisValue StringGetRange(RedisKey key, long start, long end, CommandFlags flags = CommandFlags.None);

        RedisValue StringGetSet(RedisKey key, RedisValue value, CommandFlags flags = CommandFlags.None);

        RedisValue StringGetSetExpiry(RedisKey key, TimeSpan? expiry, CommandFlags flags = CommandFlags.None);

        RedisValue StringGetSetExpiry(RedisKey key, DateTime expiry, CommandFlags flags = CommandFlags.None);

        RedisValue StringGetDelete(RedisKey key, CommandFlags flags = CommandFlags.None);

        long StringIncrement(RedisKey key, long value = 1, CommandFlags flags = CommandFlags.None);

        double StringIncrement(RedisKey key, double value, CommandFlags flags = CommandFlags.None);

        long StringLength(RedisKey key, CommandFlags flags = CommandFlags.None);

        string? StringLongestCommonSubsequence(RedisKey first, RedisKey second, CommandFlags flags = CommandFlags.None);

        long StringLongestCommonSubsequenceLength(RedisKey first, RedisKey second, CommandFlags flags = CommandFlags.None);

        /// <inheritdoc cref="StringSet(RedisKey, RedisValue, TimeSpan?, bool, When, CommandFlags)" />
        [Browsable(false), EditorBrowsable(EditorBrowsableState.Never)]
        bool StringSet(RedisKey key, RedisValue value, TimeSpan? expiry, When when);

        /// <inheritdoc cref="StringSet(RedisKey, RedisValue, TimeSpan?, bool, When, CommandFlags)" />
        [Browsable(false), EditorBrowsable(EditorBrowsableState.Never)]
        bool StringSet(RedisKey key, RedisValue value, TimeSpan? expiry, When when, CommandFlags flags);

        bool StringSet(RedisKey key, RedisValue value, TimeSpan? expiry, bool keepTtl, When when = When.Always, CommandFlags flags = CommandFlags.None);

#pragma warning disable RS0027 // Public API with optional parameter(s) should have the most parameters amongst its public overloads
        bool StringSet(RedisKey key, RedisValue value, Expiration expiry = default, ValueCondition when = default, CommandFlags flags = CommandFlags.None);
#pragma warning restore RS0027

        bool StringSet(KeyValuePair<RedisKey, RedisValue>[] values, When when, CommandFlags flags);

        bool StringSet(KeyValuePair<RedisKey, RedisValue>[] values, When when = When.Always, Expiration expiry = default, CommandFlags flags = CommandFlags.None);

        RedisValue StringSetAndGet(RedisKey key, RedisValue value, TimeSpan? expiry, When when, CommandFlags flags);

        RedisValue StringSetAndGet(RedisKey key, RedisValue value, TimeSpan? expiry = null, bool keepTtl = false, When when = When.Always, CommandFlags flags = CommandFlags.None);

        RedisValue StringSetRange(RedisKey key, long offset, RedisValue value, CommandFlags flags = CommandFlags.None);
    }
}
