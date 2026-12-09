namespace StackExchange.Redis
{
    internal partial class RedisDatabase
    {
        /// <inheritdoc/>
        public bool KeyPersist(RedisKey key, CommandFlags flags = CommandFlags.None)
            => Wait(Blocking.Keys.PersistAsync(key, flags));

        /// <inheritdoc/>
        public Task<bool> KeyPersistAsync(RedisKey key, CommandFlags flags = CommandFlags.None)
            => _inner.Keys.PersistAsync(key, flags).AsTask(AsyncState, flags);

        /// <inheritdoc/>
        public bool KeyExpire(RedisKey key, TimeSpan? expiry, CommandFlags flags)
            => KeyExpire(key, expiry, ExpireWhen.Always, flags);

        /// <inheritdoc/>
        public bool KeyExpire(RedisKey key, TimeSpan? expiry, ExpireWhen when = ExpireWhen.Always, CommandFlags flags = CommandFlags.None)
            => Wait(ExpireCore(Blocking, key, expiry, when, flags));

        /// <inheritdoc/>
        public bool KeyExpire(RedisKey key, DateTime? expiry, CommandFlags flags)
            => KeyExpire(key, expiry, ExpireWhen.Always, flags);

        /// <inheritdoc/>
        public bool KeyExpire(RedisKey key, DateTime? expiry, ExpireWhen when = ExpireWhen.Always, CommandFlags flags = CommandFlags.None)
            => Wait(ExpireCore(Blocking, key, expiry, when, flags));

        /// <inheritdoc/>
        public Task<bool> KeyExpireAsync(RedisKey key, TimeSpan? expiry, CommandFlags flags)
            => ExpireCore(_inner, key, expiry, ExpireWhen.Always, flags).AsTask(AsyncState, flags);

        /// <inheritdoc/>
        public Task<bool> KeyExpireAsync(RedisKey key, TimeSpan? expiry, ExpireWhen when = ExpireWhen.Always, CommandFlags flags = CommandFlags.None)
            => ExpireCore(_inner, key, expiry, when, flags).AsTask(AsyncState, flags);

        /// <inheritdoc/>
        public Task<bool> KeyExpireAsync(RedisKey key, DateTime? expiry, CommandFlags flags)
            => ExpireCore(_inner, key, expiry, ExpireWhen.Always, flags).AsTask(AsyncState, flags);

        /// <inheritdoc/>
        public Task<bool> KeyExpireAsync(RedisKey key, DateTime? expiry, ExpireWhen when = ExpireWhen.Always, CommandFlags flags = CommandFlags.None)
            => ExpireCore(_inner, key, expiry, when, flags).AsTask(AsyncState, flags);

        private ValueTask<bool> ExpireCore(RespDatabaseContext context, RedisKey key, TimeSpan? expiry, ExpireWhen when, CommandFlags flags)
            => expiry is null ? context.Keys.PersistAsync(key, flags) : ExpireDeadline(context, key, expiry.Value, when, flags);

        /// <inheritdoc cref="ExpireCore(RespDatabaseContext, RedisKey, TimeSpan?, ExpireWhen, CommandFlags)"/>
        private ValueTask<bool> ExpireCore(RespDatabaseContext context, RedisKey key, DateTime? expiry, ExpireWhen when, CommandFlags flags)
            => expiry is null ? context.Keys.PersistAsync(key, flags) : ExpireDeadline(context, key, expiry.Value, when, flags);

        /// <inheritdoc cref="ExpireCore(RespDatabaseContext, RedisKey, TimeSpan?, ExpireWhen, CommandFlags)"/>
        private ValueTask<bool> ExpireDeadline(RespDatabaseContext context, RedisKey key, Expiration expiry, ExpireWhen when, CommandFlags flags)
            => expiry.IsAbsolute || expiry.IsRelative
                ? context.Keys.ExpireAsync(key, expiry, when, flags)
                : context.Keys.PersistAsync(key, flags);
    }
}
