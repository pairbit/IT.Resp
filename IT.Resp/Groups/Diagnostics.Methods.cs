using RESPite;
using RESPite.Messages;
using StackExchange.Redis.Protocol;

namespace StackExchange.Redis;

public static partial class Diagnostics
{
    internal static ValueTask<Role?> RoleAsync(
        this RespDiagnostics diagnostics,
        CommandFlags flags = CommandFlags.None,
        CancellationToken cancellationToken = default)
        => diagnostics.Context.SendAsync(
            $"{RedisCommand.ROLE}", flags, RoleHandler.Instance, cancellationToken);

    internal static ValueTask<string?> ClusterNodesRaw(
        this RespDiagnostics diagnostics,
        CommandFlags flags = CommandFlags.None,
        CancellationToken cancellationToken = default)
        => diagnostics.Context.SendAsync(
            $"{RedisCommand.CLUSTER}{RespLiterals.Nodes}",
            flags.WithRetryCategory(RespServerRetry.NodeLocalRead),
            RespHandlers.String,
            cancellationToken);

    internal static ValueTask<ClusterSlotsResult?> ClusterSlots(
        this RespDiagnostics diagnostics,
        CommandFlags flags = CommandFlags.None,
        CancellationToken cancellationToken = default)
        => diagnostics.Context.SendAsync(
            $"{RedisCommand.CLUSTER}{RespLiterals.Slots}",
            flags.WithRetryCategory(RespServerRetry.NodeLocalRead),
            RespHandshake.ClusterSlotsHandler.Instance,
            cancellationToken);

    private sealed class RoleHandler : IRespHandler<Role?>
    {
        internal static readonly RoleHandler Instance = new();

        public Role? Parse(ref RespReader reader) => RespParsers.ParseRole(ref reader);
    }
}
