using System.Net;

namespace StackExchange.Redis
{
    internal sealed partial class RedisServer : RedisBase, IRespServerTarget
    {
        /// <inheritdoc/>
        public RespServerContext Context => new(GetContext());

        /// <inheritdoc/>
        RespContext IRespTarget.Context => GetContext();

        private readonly ServerEndPoint server;

        internal RedisServer(ServerEndPoint server, object? asyncState) : base(server.Multiplexer, asyncState)
        {
            this.server = server; // definitely can't be null because .Multiplexer in base call
        }

        private RespContext? _context;

        protected override RespContext GetContext()
            => _context ??= new RespContext(
                multiplexer.CommandMap,
                database: -1,
                serverType: server.ServerType)
                .WithExecutor(ServerExecutor())
                .WithServices(new ServerFeatureProbe(this));

        private RespExecutorBase ServerExecutor()
            => multiplexer.Connections.ServerExecutor(server.EndPoint);

        public override TimeSpan Ping(CommandFlags flags = CommandFlags.None) => Wait(Context.PingMeasureAsync(flags));

        /// <inheritdoc/>
        /// <remarks><inheritdoc cref="Ping" path="/remarks"/></remarks>
        public override Task<TimeSpan> PingAsync(CommandFlags flags = CommandFlags.None)
            => Context.PingMeasureAsync(flags).AsTask(asyncState, flags);

        private static async ValueTask<string> OrEmpty(ValueTask<string?> pending)
            => await pending.ConfigureAwait(false) ?? string.Empty;

        private T Wait<T>(ValueTask<T> pending) => SyncWait.Wait(pending, multiplexer, Context.Raw.Executor);

        private void Wait(ValueTask pending) => SyncWait.Wait(pending, multiplexer);

        public Task<ClientInfo[]> ClientListAsync(CommandFlags flags = CommandFlags.None)
            => Context.Diagnostics.ClientListArray(flags).AsTask(asyncState, flags);

        public Task<ClusterConfiguration?> ClusterNodesAsync(CommandFlags flags = CommandFlags.None)
            => ClusterNodesCore(flags).AsTask(asyncState, flags);

        public Task<string?> ClusterNodesRawAsync(CommandFlags flags = CommandFlags.None)
            => ClusterNodesRawCore(flags).AsTask(asyncState, flags);

        private async ValueTask<ClusterConfiguration?> ClusterNodesCore(CommandFlags flags)
            => ParseClusterNodes(await Context.Diagnostics.ClusterNodesRaw(flags).ConfigureAwait(false), demand: true);

        private async ValueTask<string?> ClusterNodesRawCore(CommandFlags flags)
        {
            var nodes = await Context.Diagnostics.ClusterNodesRaw(flags).ConfigureAwait(false);
            ParseClusterNodes(nodes, demand: false);
            return nodes;
        }

        /// <summary>
        /// Turn a <c>CLUSTER NODES</c> reply into the configuration, and record it against this server - the
        /// side-effect the v3 processor had, which keeps the selector's view current whenever anyone asks.
        /// </summary>
        /// <param name="nodes">The reply text.</param>
        /// <param name="demand">
        /// Whether a reply that cannot be parsed is the caller's problem. The raw overloads return the text
        /// whatever it says, so for them recording is best-effort, as it always was.
        /// </param>
        private ClusterConfiguration? ParseClusterNodes(string? nodes, bool demand)
        {
            if (string.IsNullOrWhiteSpace(nodes)) return null;
            try
            {
                var config = new ClusterConfiguration(multiplexer.ServerSelectionStrategy, nodes!, server.EndPoint);
                server.SetClusterConfiguration(config);
                return config;
            }
            catch when (!demand)
            {
                return null;
            }
        }

        public Task<KeyValuePair<string, string>[]> ConfigGetAsync(RedisValue pattern = default, CommandFlags flags = CommandFlags.None)
            => Context.Config.GetArray(pattern, flags).AsTask(asyncState, flags);

        public Task<string?> InfoRawAsync(RedisValue section = default, CommandFlags flags = CommandFlags.None)
            => Context.Diagnostics.InfoRawAsync(section, flags).AsTask(asyncState, flags);

        /// <summary>ROLE, per .</summary>
        /// <param name="flags">Command flags.</param>
        /// <remarks>
        /// <b>The null-suppression preserves v3 behaviour rather than hiding a change.</b> The
        /// declared return is non-nullable and always could be null in practice: the v3 processor
        /// answered <c>null</c> for a reply it could not read - <c>SetResult(message, null!)</c> - and callers
        /// know it, <c>SentinelBase</c> reaching for <c>Role()?.Value</c>. Substituting
        /// <c>Role.Null</c> here would honour the signature and change the answer, which is a decision for
        /// whoever owns the signature, not for a port.
        /// </remarks>
        public Role Role(CommandFlags flags = CommandFlags.None)
            => Wait(Context.Diagnostics.RoleAsync(flags))!;

        /// <inheritdoc cref="Role" path="/remarks"/>
        /// <param name="flags">Command flags.</param>
        public Task<Role> RoleAsync(CommandFlags flags = CommandFlags.None)
            => Context.Diagnostics.RoleAsync(flags).AsTask(asyncState, flags)!;

        public void Save(SaveType type, CommandFlags flags = CommandFlags.None)
            => Wait(Context.Diagnostics.SaveAsync(type, flags));

        public Task SaveAsync(SaveType type, CommandFlags flags = CommandFlags.None)
            => Context.Diagnostics.SaveAsync(type, flags).AsTask(asyncState, flags);

        public void Shutdown(ShutdownMode shutdownMode = ShutdownMode.Default, CommandFlags flags = CommandFlags.None)
        {
            try
            {
                Wait(Context.Diagnostics.ShutdownAsync(shutdownMode, flags));
            }
            catch (RedisConnectionException ex) when (ex.FailureType == ConnectionFailureType.SocketClosed || ex.FailureType == ConnectionFailureType.SocketFailure)
            {
                // that's fine: a server that obeyed has no socket left to answer on
                return;
            }
        }

        public CommandTrace[] SlowlogGet(int count = 0, CommandFlags flags = CommandFlags.None)
        {
            return Wait(Context.Diagnostics.SlowLogAsync(count, flags));
        }

        public Task<CommandTrace[]> SlowlogGetAsync(int count = 0, CommandFlags flags = CommandFlags.None)
            => Context.Diagnostics.SlowLogAsync(count, flags).AsTask(asyncState, flags);

        public void SlowlogReset(CommandFlags flags = CommandFlags.None)
            => Wait(Context.Diagnostics.ResetSlowLogAsync(flags));

        public Task SlowlogResetAsync(CommandFlags flags = CommandFlags.None)
            => Context.Diagnostics.ResetSlowLogAsync(flags).AsTask(asyncState, flags);

        /// <summary>GET against a named database on this server.</summary>
        /// <param name="db">The database to read from.</param>
        /// <param name="key">The key to read.</param>
        /// <param name="flags">Command flags.</param>
        /// <remarks>
        /// <b>The database is explicit because a server context carries none</b> - that is the whole point
        /// of one - so this is the ordinary string read through a context moved to the database the caller
        /// named, which is also what makes the <c>SELECT</c> happen where it should.
        /// </remarks>
        public RedisValue StringGet(int db, RedisKey key, CommandFlags flags = CommandFlags.None)
            => Wait(new RespStrings(Context.Raw.WithDatabase(db)).GetAsync(key, flags));

        /// <inheritdoc cref="StringGet" />
        /// <param name="db">The database to read from.</param>
        /// <param name="key">The key to read.</param>
        /// <param name="flags">Command flags.</param>
        public Task<RedisValue> StringGetAsync(int db, RedisKey key, CommandFlags flags = CommandFlags.None)
            => new RespStrings(Context.Raw.WithDatabase(db)).GetAsync(key, flags).AsTask(asyncState, flags);

        public RedisChannel[] SubscriptionChannels(RedisChannel pattern = default, CommandFlags flags = CommandFlags.None)
            => Wait(Context.PubSub.ChannelsAsync(pattern, flags));

        public Task<RedisChannel[]> SubscriptionChannelsAsync(RedisChannel pattern = default, CommandFlags flags = CommandFlags.None)
            => Context.PubSub.ChannelsAsync(pattern, flags).AsTask(asyncState, flags);

        public long SubscriptionPatternCount(CommandFlags flags = CommandFlags.None)
            => Wait(Context.PubSub.PatternCountAsync(flags));

        public Task<long> SubscriptionPatternCountAsync(CommandFlags flags = CommandFlags.None)
            => Context.PubSub.PatternCountAsync(flags).AsTask(asyncState, flags);

        public long SubscriptionSubscriberCount(RedisChannel channel, CommandFlags flags = CommandFlags.None)
            => Wait(Context.PubSub.SubscriberCountAsync(channel, flags));

        public Task<long> SubscriptionSubscriberCountAsync(RedisChannel channel, CommandFlags flags = CommandFlags.None)
            => Context.PubSub.SubscriberCountAsync(channel, flags).AsTask(asyncState, flags);

        public DateTime Time(CommandFlags flags = CommandFlags.None)
            => Wait(Context.Diagnostics.TimeAsync(flags));

        public Task<DateTime> TimeAsync(CommandFlags flags = CommandFlags.None)
            => Context.Diagnostics.TimeAsync(flags).AsTask(asyncState, flags);

        /// <summary>The two arguments of <c>REPLICAOF</c>: a primary's host and port, or <c>NO ONE</c>.</summary>
        private static void GetReplicaOfArgs(EndPoint? primaryEndpoint, out RedisValue host, out RedisValue port)
        {
            if (primaryEndpoint == null)
            {
                host = RedisLiterals.NO;
                port = RedisLiterals.ONE;
            }
            else
            {
                if (Format.TryGetHostPort(primaryEndpoint, out string? hostRaw, out int? portRaw))
                {
                    host = hostRaw.AsRedisValue();
                    port = portRaw;
                }
                else
                {
                    throw new NotSupportedException("Unknown endpoint type: " + primaryEndpoint.GetType().Name);
                }
            }
        }

        internal override RedisFeatures GetFeatures(in RedisKey key, CommandFlags flags, RedisCommand command, out ServerEndPoint server)
        {
            server = this.server;
            return server.GetFeatures();
        }

        public void ReplicaOf(EndPoint master, CommandFlags flags = CommandFlags.None)
        {
            if (master == server.EndPoint)
            {
                throw new ArgumentException("Cannot replicate to self");
            }

            Wait(ReplicaOfCore(master, flags));
        }

        public Task ReplicaOfAsync(EndPoint? master, CommandFlags flags = CommandFlags.None)
        {
            if (master == server.EndPoint)
            {
                throw new ArgumentException("Cannot replicate to self");
            }

            return ReplicaOfCore(master, flags).AsTask(asyncState, flags);
        }

        /// <summary>Change what this server replicates, with the bookkeeping either side of it.</summary>
        /// <remarks>
        /// <para>
        /// Before: a primary gives up its tie-breaker vote, so it stops claiming the role while replication
        /// settles - best-effort, and never on a replica, which could not accept the write anyway.
        /// </para>
        /// <para>
        /// After: a broadcast on the configuration channel, so every client listening re-reads the topology
        /// instead of discovering the change one failed write at a time. Also best-effort.
        /// </para>
        /// </remarks>
        private async ValueTask ReplicaOfCore(EndPoint? primary, CommandFlags flags)
        {
            var raw = Context.Raw;
            const CommandFlags Housekeeping = CommandFlags.FireAndForget | CommandFlags.NoRedirect;

            if (!server.IsReplica
                && multiplexer.RawConfig.TryGetTieBreaker(out var tieBreaker)
                && multiplexer.CommandMap.IsAvailable(RedisCommand.DEL))
            {
                try
                {
                    await new RespKeys(raw.WithDatabase(0)).DeleteAsync(tieBreaker, Housekeeping).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex.Message); // we aren't depending on it
                }
            }

            GetReplicaOfArgs(primary, out var host, out var port);
            var command = server.GetFeatures().ReplicaCommands ? RedisCommand.REPLICAOF : RedisCommand.SLAVEOF;
            await raw.SendAsync($"{command}{host}{port}", flags).ConfigureAwait(false);

            if (multiplexer.ConfigurationChangedChannel is { } channel
                && multiplexer.CommandMap.IsAvailable(RedisCommand.PUBLISH))
            {
                // with the prefix the channel is SUBSCRIBED with, which the server context deliberately does not carry
                var broadcast = new RespPubSub(raw.AppendChannelPrefix(multiplexer.RawConfig.ChannelPrefix));
                await broadcast.PublishAsync(RedisChannel.Literal(channel), RedisLiterals.Wildcard, Housekeeping).ConfigureAwait(false);
            }
        }

        public Task<EndPoint?> SentinelGetMasterAddressByNameAsync(string serviceName, CommandFlags flags = CommandFlags.None)
            => Context.Raw.SentinelPrimaryAddress(serviceName, flags).AsTask(asyncState, flags);

        public Task<EndPoint[]> SentinelGetSentinelAddressesAsync(string serviceName, CommandFlags flags = CommandFlags.None)
            => Context.Raw.SentinelSentinelAddresses(serviceName, flags).AsTask(asyncState, flags);

        public Task<EndPoint[]> SentinelGetReplicaAddressesAsync(string serviceName, CommandFlags flags = CommandFlags.None)
            => Context.Raw.SentinelReplicaAddresses(serviceName, server.GetFeatures().ReplicaCommands, flags).AsTask(asyncState, flags);

        public Task<KeyValuePair<string, string>[]> SentinelMasterAsync(string serviceName, CommandFlags flags = CommandFlags.None)
            => Context.Raw.SentinelPrimary(serviceName, flags).AsTask(asyncState, flags);

        public Task<KeyValuePair<string, string>[][]> SentinelReplicasAsync(string serviceName, CommandFlags flags = CommandFlags.None)
            => Context.Raw.SentinelReplicas(serviceName, server.GetFeatures().ReplicaCommands, flags).AsTask(asyncState, flags);

        /// <summary>
        /// For testing only.
        /// </summary>
        internal void SimulateConnectionFailure(SimulatedFailureType failureType) => server.SimulateConnectionFailure(failureType);

        public Task<string> LatencyDoctorAsync(CommandFlags flags = CommandFlags.None)
            => OrEmpty(Context.Diagnostics.LatencyDoctorAsync(flags)).AsTask(asyncState, flags);

        public string LatencyDoctor(CommandFlags flags = CommandFlags.None)
            => Wait(OrEmpty(Context.Diagnostics.LatencyDoctorAsync(flags)));

        public Task<long> LatencyResetAsync(string[]? eventNames = null, CommandFlags flags = CommandFlags.None)
            => Context.Diagnostics.LatencyResetAsync(eventNames, flags).AsTask(asyncState, flags);

        public long LatencyReset(string[]? eventNames = null, CommandFlags flags = CommandFlags.None)
            => Wait(Context.Diagnostics.LatencyResetAsync(eventNames, flags));

        public Task<string> MemoryDoctorAsync(CommandFlags flags = CommandFlags.None)
            => OrEmpty(Context.Diagnostics.MemoryDoctorAsync(flags)).AsTask(asyncState, flags);

        public string MemoryDoctor(CommandFlags flags = CommandFlags.None)
            => Wait(OrEmpty(Context.Diagnostics.MemoryDoctorAsync(flags)));

        public Task MemoryPurgeAsync(CommandFlags flags = CommandFlags.None)
            => Context.Diagnostics.MemoryPurgeAsync(flags).AsTask(asyncState, flags);

        public void MemoryPurge(CommandFlags flags = CommandFlags.None)
            => Wait(Context.Diagnostics.MemoryPurgeAsync(flags));

        public Task<string?> MemoryAllocatorStatsAsync(CommandFlags flags = CommandFlags.None)
            => Context.Diagnostics.MemoryAllocatorStatsAsync(flags).AsTask(asyncState, flags);

        public string? MemoryAllocatorStats(CommandFlags flags = CommandFlags.None)
            => Wait(Context.Diagnostics.MemoryAllocatorStatsAsync(flags));

        public Task<RedisResult> MemoryStatsAsync(CommandFlags flags = CommandFlags.None)
            => Context.Diagnostics.MemoryStatsAsync(flags).AsTask(asyncState, flags);

        public RedisResult MemoryStats(CommandFlags flags = CommandFlags.None)
            => Wait(Context.Diagnostics.MemoryStatsAsync(flags));
    }
}
