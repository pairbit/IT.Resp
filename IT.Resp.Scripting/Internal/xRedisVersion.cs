using StackExchange.Redis;
using System;

namespace IT.Resp.Scripting.Internal;

internal static class xRedisVersion
{
    private static readonly Version v7 = new(7, 0, 0);

    //https://microsoft.github.io/garnet/docs/commands/api-compatibility
    public static bool HasEval_RO(this RedisVersion redisVersion) =>
        redisVersion.Product != ProductVariant.Garnet &&
        redisVersion.Version >= v7;
}