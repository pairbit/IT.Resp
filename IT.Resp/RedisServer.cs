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

        public Task<Role> RoleAsync(CommandFlags flags = CommandFlags.None)
            => Context.Diagnostics.RoleAsync(flags).AsTask(asyncState, flags)!;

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

        public Task ReplicaOfAsync(EndPoint? master, CommandFlags flags = CommandFlags.None)
        {
            if (master == server.EndPoint)
            {
                throw new ArgumentException("Cannot replicate to self");
            }

            return ReplicaOfCore(master, flags).AsTask(asyncState, flags);
        }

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
                    await DeleteAsync(raw.WithDatabase(0), tieBreaker, Housekeeping).ConfigureAwait(false);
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

        private static ValueTask<bool> DeleteAsync(RespContext context, RedisKey key, CommandFlags flags = CommandFlags.None, CancellationToken cancellationToken = default)
            => context.SendAsync<bool>($"{RedisCommand.DEL}{key}", flags, cancellationToken: cancellationToken);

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
    }
}