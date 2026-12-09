using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using RESPite;
using RESPite.Messages;
using StackExchange.Redis.Protocol;

namespace StackExchange.Redis;

public static partial class Diagnostics
{
    public static ValueTask<string?> LatencyDoctorAsync(this RespDiagnostics diagnostics, CommandFlags flags = CommandFlags.None, CancellationToken cancellationToken = default)
        => diagnostics.Context.SendAsync<string?>(
            $"{RedisCommand.LATENCY}{RespLiterals.Doctor}", flags.WithRetryCategory(RespServerRetry.NodeLocalRead), cancellationToken: cancellationToken);

    public static ValueTask<long> LatencyResetAsync(
        this RespDiagnostics diagnostics,
        ReadOnlySpan<RedisValue> eventNames = default,
        CommandFlags flags = CommandFlags.None,
        CancellationToken cancellationToken = default)
        => eventNames.IsEmpty
            ? diagnostics.Context.SendAsync<long>(
                $"{RedisCommand.LATENCY}{RespLiterals.Reset}", flags, cancellationToken: cancellationToken)
            : diagnostics.Context.SendAsync<long>(
                $"{RedisCommand.LATENCY}{RespLiterals.Reset}{eventNames}", flags, cancellationToken: cancellationToken);

    internal static ValueTask<long> LatencyResetAsync(
        this RespDiagnostics diagnostics,
        string[]? eventNames,
        CommandFlags flags = CommandFlags.None,
        CancellationToken cancellationToken = default)
        => eventNames is not { Length: > 0 }
            ? diagnostics.Context.SendAsync<long>(
                $"{RedisCommand.LATENCY}{RespLiterals.Reset}", flags, cancellationToken: cancellationToken)
            : diagnostics.Context.SendAsync<long>(
                $"{RedisCommand.LATENCY}{RespLiterals.Reset}{new EventNamesOperand(eventNames)}", flags, cancellationToken: cancellationToken);

    internal readonly struct EventNamesOperand(string[] eventNames) : IRespArgument
    {
        public void WriteTo(scoped ref RespRequestBuilder handler)
        {
            foreach (var name in eventNames) handler.AppendFormatted(name);
        }
    }

    public static ValueTask<RedisResult> MemoryStatsAsync(
        this RespDiagnostics diagnostics,
        CommandFlags flags = CommandFlags.None,
        CancellationToken cancellationToken = default)
        => diagnostics.Context.SendAsync(
            $"{RedisCommand.MEMORY}{RespLiterals.Stats}",
            flags.WithRetryCategory(RespServerRetry.NodeLocalRead),
            RedisResultHandler.Instance,
            cancellationToken);

    public static ValueTask<DateTime> LastSaveAsync(this RespDiagnostics diagnostics, CommandFlags flags = CommandFlags.None, CancellationToken cancellationToken = default)
    {
        var pending = diagnostics.Context.SendAsync<long>(
            $"{RedisCommand.LASTSAVE}", flags.WithRetryCategory(RespServerRetry.NodeLocalRead), cancellationToken: cancellationToken);

        return pending.IsCompletedSuccessfully
            ? new(RedisBase.UnixEpoch.AddSeconds(pending.GetAwaiter().GetResult()))
            : Awaited(pending);

        static async ValueTask<DateTime> Awaited(ValueTask<long> pending)
            => RedisBase.UnixEpoch.AddSeconds(await pending.ConfigureAwait(false));
    }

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

    /// <summary>Group an <c>INFO</c> payload by its <c>#</c> section headers.</summary>
    /// <param name="text">The reply, or null when the server said nothing.</param>
    /// <remarks>
    /// <b>One implementation, two callers.</b> <c>ResultProcessor.Info</c> reads the same format for the
    /// shipped pipeline; keeping the parse here and calling it from there means a deployment cannot be
    /// described two different ways depending on which core asked. Lines before any header - and any line
    /// with no header above it at all - are "miscellaneous", which is the shipped behaviour and what
    /// callers index by.
    /// </remarks>
    internal static IGrouping<string, KeyValuePair<string, string>>[] ParseInfo(string? text)
    {
        var category = NormalizeSection(null);
        var list = new List<Tuple<string, KeyValuePair<string, string>>>();
        if (text is not null)
        {
            using var lines = new System.IO.StringReader(text);
            while (lines.ReadLine() is string line)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (line.StartsWith("# ", StringComparison.Ordinal))
                {
                    category = NormalizeSection(line.Substring(2));
                    continue;
                }

                var idx = line.IndexOf(':');
                if (idx < 0) continue;
                list.Add(Tuple.Create(
                    category,
                    new KeyValuePair<string, string>(line.Substring(0, idx).Trim(), line.Substring(idx + 1).Trim())));
            }
        }

        return list.GroupBy(x => x.Item1, x => x.Item2).ToArray();
    }

    private static string NormalizeSection(string? category)
        => string.IsNullOrWhiteSpace(category) ? "miscellaneous" : category!.Trim();

    /// <summary>Reads <c>INFO</c> and groups it; see <see cref="ParseInfo"/>.</summary>
    private sealed class InfoHandler : IRespHandler<IGrouping<string, KeyValuePair<string, string>>[]>
    {
        internal static readonly InfoHandler Instance = new();

        public IGrouping<string, KeyValuePair<string, string>>[] Parse(ref RespReader reader)
        {
            if (!reader.IsScalar) throw new RespException("Unexpected INFO reply.");
            return ParseInfo(reader.IsNull ? null : reader.ReadString());
        }
    }

    /// <summary>Reads <c>SLOWLOG GET</c>; see <see cref="CommandTrace.ParseArray"/>.</summary>
    private sealed class SlowLogHandler : IRespHandler<CommandTrace[]>
    {
        internal static readonly SlowLogHandler Instance = new();

        public CommandTrace[] Parse(ref RespReader reader)
            => CommandTrace.ParseArray(ref reader) ?? throw new RespException("Unexpected SLOWLOG GET reply.");
    }

    /// <summary>Checks that a background save said it had started.</summary>
    /// <remarks>
    /// <b>A prefix match, not an equality one</b>, because the server appends its own detail after
    /// "Background saving started" and has changed what it appends. The check itself is
    /// <c>RespParsers.ScalarSays</c>, once shared with the v3 processors so the two cores could not
    /// disagree about whether a server agreed.
    /// </remarks>
    internal sealed class SaveStartedHandler : IRespHandler<bool>
    {
        /// <summary>A <c>BGSAVE</c> reply.</summary>
        internal static readonly SaveStartedHandler Rdb = new(aof: false);

        /// <summary>A <c>BGREWRITEAOF</c> reply.</summary>
        internal static readonly SaveStartedHandler Aof = new(aof: true);

        private readonly bool _aof;

        private SaveStartedHandler(bool aof) => _aof = aof;

        public bool Parse(ref RespReader reader)
        {
            var expected = _aof
                ? RespParsers.Literals.background_aof_rewriting_started.Hash
                : RespParsers.Literals.background_saving_started.Hash;

            return RespParsers.ScalarSays(ref reader, in expected, startsWith: true)
                ? true
                : throw new RespException("The server did not report that a background save had started.");
        }
    }

    /// <summary>Reads <c>ROLE</c>; see <c>ResultProcessor.ParseRole</c>.</summary>
    private sealed class RoleHandler : IRespHandler<Role?>
    {
        internal static readonly RoleHandler Instance = new();

        public Role? Parse(ref RespReader reader) => RespParsers.ParseRole(ref reader);
    }

    /// <summary>Reads <c>CLIENT LIST</c>: one text block, one line per client.</summary>
    /// <remarks>
    /// <b>The shipped line parser</b>, <c>ClientInfo.TryParse</c>, reused rather than rewritten - the
    /// format is a space-separated key=value list whose fields vary by server version, and two readers of
    /// it would be two chances to disagree. Same argument as <c>ParseInfo</c>.
    /// </remarks>
    private sealed class ClientListHandler : IRespHandler<ClientInfo[]>
    {
        internal static readonly ClientListHandler Instance = new();

        public ClientInfo[] Parse(ref RespReader reader)
            => reader.Prefix is RespPrefix.BulkString or RespPrefix.VerbatimString
                && ClientInfo.TryParse(reader.ReadString(), out var clients)
                    ? clients
                    : throw new RespException("Unexpected CLIENT LIST reply.");
    }

    /// <summary>Reads <c>TIME</c>: unix seconds, then microseconds within that second.</summary>
    internal sealed class ServerTimeHandler : IRespHandler<DateTime>
    {
        internal static readonly ServerTimeHandler Instance = new();

        public DateTime Parse(ref RespReader reader)
        {
            if (reader.IsAggregate
                && reader.TryMoveNext() && reader.IsScalar && reader.TryReadInt64(out var seconds)
                && reader.TryMoveNext() && reader.IsScalar && reader.TryReadInt64(out var micros)
                && !reader.TryMoveNext())
            {
                // DateTime ticks are 100ns, so a microsecond is ten of them
                return RedisBase.UnixEpoch.AddSeconds(seconds).AddTicks(micros * 10);
            }

            throw new RespException("Unexpected TIME reply.");
        }
    }
}
