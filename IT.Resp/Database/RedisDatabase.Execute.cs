using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using StackExchange.Redis.Protocol;

namespace StackExchange.Redis
{
    internal partial class RedisDatabase
    {
        /// <inheritdoc/>
        public RespResult ExecuteResp(string command, ReadOnlyMemory<RedisKeyOrValue> args, CommandFlags flags = CommandFlags.None)
            => Wait(Blocking.Raw.ExecuteAsync(command, args, flags));

        /// <inheritdoc/>
        public Task<RespResult> ExecuteRespAsync(string command, ReadOnlyMemory<RedisKeyOrValue> args, CommandFlags flags = CommandFlags.None)
            => _inner.Raw.ExecuteAsync(command, args, flags).AsTask(AsyncState, flags);
    }
}
