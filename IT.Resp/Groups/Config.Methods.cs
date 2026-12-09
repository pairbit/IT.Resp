using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using RESPite.Messages;
using StackExchange.Redis.Protocol;

namespace StackExchange.Redis;

public static partial class Config
{
    internal static ValueTask<KeyValuePair<string, string>[]> GetArray(
        this RespConfig config,
        RedisValue pattern = default,
        CommandFlags flags = CommandFlags.None,
        CancellationToken cancellationToken = default)
        => config.Context.SendAsync(
            $"{RedisCommand.CONFIG}{RespLiterals.Get}{(pattern.IsNullOrEmpty ? RedisLiterals.Wildcard : pattern)}",
            flags.WithRetryCategory(CommandFlags.CommandRetryConnection | CommandFlagsInternal.CommandServerSpecific),
            ConfigPairsHandler.Instance,
            cancellationToken);

    private sealed class ConfigPairsHandler : IRespHandler<KeyValuePair<string, string>[]>
    {
        internal static readonly ConfigPairsHandler Instance = new();

        public KeyValuePair<string, string>[] Parse(ref RespReader reader)
            => RespParsers.StringPairs.ParseArray(
                ref reader, allowJagged: true, allowOversized: false, out _, state: null) ?? [];
    }
}
