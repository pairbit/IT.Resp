using StackExchange.Redis;

namespace IT.Resp.Scripting.Internal;

internal static class xRespVersion
{
    //https://microsoft.github.io/garnet/docs/commands/api-compatibility
    public static bool HasEval_RO(this RespVersion respVersion) =>
        respVersion.Product != ProductVariant.Garnet &&
        respVersion.Features.ReadOnlyScripts;
}