using StackExchange.Redis;
using System;

namespace IT.Resp.Scripting.Internal;

internal static class xRespVersion
{
    private static readonly Version v7 = new(7, 0, 0);

    //https://microsoft.github.io/garnet/docs/commands/api-compatibility
    public static bool HasEval_RO(this RespVersion respVersion) =>
        respVersion.Product != ProductVariant.Garnet &&
        respVersion.Version >= v7;
}