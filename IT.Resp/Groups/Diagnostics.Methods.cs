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

    internal static ValueTask<ClientInfo[]> ClientListArray(
        this RespDiagnostics diagnostics,
        CommandFlags flags = CommandFlags.None,
        CancellationToken cancellationToken = default)
        => diagnostics.Context.SendAsync(
            $"{RedisCommand.CLIENT}{RespLiterals.List}", flags, ClientListHandler.Instance, cancellationToken);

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

    public static ValueTask<string?> InfoRawAsync(
        this RespDiagnostics diagnostics,
        RedisValue section = default,
        CommandFlags flags = CommandFlags.None,
        CancellationToken cancellationToken = default)
        => section.IsNullOrEmpty
            ? diagnostics.Context.SendAsync<string?>(
                $"{RedisCommand.INFO}", flags.WithRetryCategory(RespServerRetry.NodeLocalRead), cancellationToken: cancellationToken)
            : diagnostics.Context.SendAsync<string?>(
                $"{RedisCommand.INFO}{section}", flags.WithRetryCategory(RespServerRetry.NodeLocalRead), cancellationToken: cancellationToken);

    private sealed class RoleHandler : IRespHandler<Role?>
    {
        internal static readonly RoleHandler Instance = new();

        public Role? Parse(ref RespReader reader) => RespParsers.ParseRole(ref reader);
    }

    private sealed class ClientListHandler : IRespHandler<ClientInfo[]>
    {
        internal static readonly ClientListHandler Instance = new();

        public ClientInfo[] Parse(ref RespReader reader)
            => reader.Prefix is RespPrefix.BulkString or RespPrefix.VerbatimString
                && ClientInfo.TryParse(reader.ReadString(), out var clients)
                    ? clients
                    : throw new RespException("Unexpected CLIENT LIST reply.");
    }
}
