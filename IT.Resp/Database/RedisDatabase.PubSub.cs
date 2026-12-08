using System.Threading.Tasks;

namespace StackExchange.Redis
{
    internal partial class RedisDatabase
    {
        /// <inheritdoc/>
        public long Publish(RedisChannel channel, RedisValue message, CommandFlags flags = CommandFlags.None)
            => Wait(Blocking.PubSub.PublishAsync(channel, message, flags));

        /// <inheritdoc/>
        public Task<long> PublishAsync(RedisChannel channel, RedisValue message, CommandFlags flags = CommandFlags.None)
            => _inner.PubSub.PublishAsync(channel, message, flags).AsTask(AsyncState, flags);
    }
}
