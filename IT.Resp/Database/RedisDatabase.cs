using StackExchange.Redis.Interfaces;

namespace StackExchange.Redis
{
    internal partial class RedisDatabase(RespDatabaseContext inner, IConnectionMultiplexer multiplexer, object? asyncState)
        : IDatabase, IInternalDatabaseAsync
    {
        /// <inheritdoc/>
        public RespDatabaseContext Context => _inner;
        private readonly RespDatabaseContext _inner = inner;

        /// <inheritdoc/>
        RespContext IRespTarget.Context => _inner.Raw;

        /// <summary>The async state carried by tasks this database produces.</summary>
        public object? AsyncState => asyncState;

        /// <summary>Whether a cursor-based scan can make progress through this database.</summary>
        /// <remarks>
        /// False for a batch or a transaction, and that is a property of <c>SCAN</c> rather than of those
        /// types: the cursor that asks for page two is read out of page one's <i>reply</i>, and neither
        /// has been sent when the enumeration starts. The shipped surface inherits <c>RedisDatabase</c>'s
        /// implementation here and so offers a scan that cannot advance; refusing is the better answer.
        /// </remarks>
        private protected virtual bool CanScan => true;

        private protected static NotSupportedException NoScanning() => new(
            "A cursor-based scan cannot run inside a batch or transaction: the cursor for every page after "
            + "the first is read from the previous page's reply, which has not been sent yet.");

        /// <inheritdoc/>
        public IConnectionMultiplexer Multiplexer => multiplexer;

        // ---- IInternalDatabaseAsync --------------------------------------------------------------------
        // NOT optional, and the reason is the failure mode: the extensions that read this interface fall
        // back to Unknown, null and CancellationToken.None when a database does not implement it, so a
        // database that quietly omits it does not fail - it just stops participating. GetNextFailover in
        // particular is how the retry layer learns that a failover happened, and a None token means retry
        // waits for one that never comes.
        //
        // Found by trying the GetDatabase swap: nothing failed, which is exactly the problem.

        /// <inheritdoc/>
        DatabaseFeatureFlags IInternalDatabaseAsync.GetFeatures(out string name) => GetFeaturesCore(out name);

        /// <summary>The features and diagnostic name this database reports.</summary>
        /// <remarks>
        /// The cluster flag is read from the context, which is where this surface keeps that fact; the
        /// retry flag from the executor, because a retrying database IS this type over a retrying chain.
        /// Virtual so a database with more to say - <c>MultiGroupDatabase</c>, which folds in the active
        /// member's features and reports its name - can say it without re-implementing the interface.
        /// </remarks>
        private protected virtual DatabaseFeatureFlags GetFeaturesCore(out string name)
        {
            name = multiplexer?.ClientName ?? "";
            var features = _inner.Raw.ServerType == ServerType.Cluster
                ? DatabaseFeatureFlags.Cluster
                : DatabaseFeatureFlags.None;
            if (_inner.Raw.Executor is Availability.RespRetryExecutor) features |= DatabaseFeatureFlags.Retry;
            if (!_inner.Raw.KeyPrefixSpan.IsEmpty) features |= DatabaseFeatureFlags.KeyPrefix;
            return features | OwnFeatures;
        }

        /// <summary>What THIS wrapper is, as opposed to what the connection underneath can do.</summary>
        /// <remarks>
        /// <b>A batch has to say that it is one</b>, because callers ask: <c>WithRetry</c> refuses a batch
        /// or a transaction outright, since retrying a command that is queued inside one means retrying it
        /// outside the thing that gave it meaning. The shipped wrappers fold their own flag in exactly
        /// here, and these did not - which went unnoticed while <c>CreateBatch</c> still handed back the
        /// shipped type, and became visible the moment it stopped.
        /// </remarks>
        private protected virtual DatabaseFeatureFlags OwnFeatures => DatabaseFeatureFlags.None;

        /// <inheritdoc/>
        /// <remarks>
        /// Answered by the executor chain, which is where a failover notion lives when there is one
        /// (<c>RespGroupExecutor</c>, read through <c>GetFailoverSource</c>). Fetched per call, never
        /// captured: the token is replaced each time a failover happens, which is how it signals.
        /// </remarks>
        CancellationToken IInternalDatabaseAsync.GetNextFailover()
            => _inner.Raw.Executor?.GetFailoverSource()?.Invoke() ?? CancellationToken.None;

        private RespDatabaseContext Blocking => new(_blocking ??= _inner.Raw.Blocking());

        private RespContext? _blocking;

        private T Wait<T>(ValueTask<T> pending) => SyncWait.Wait(pending, multiplexer, _inner.Raw.Executor);

        /// <inheritdoc/>
        /// <remarks><inheritdoc cref="PingAsync" path="/remarks"/></remarks>
        public TimeSpan Ping(CommandFlags flags = CommandFlags.None)
            => Wait(Blocking.PingMeasureAsync(flags));

        public Task<TimeSpan> PingAsync(CommandFlags flags = CommandFlags.None)
            => _inner.PingMeasureAsync(flags).AsTask(AsyncState, flags);

        // the Wait family operates on caller-supplied Tasks, not server calls
        #pragma warning disable SER308 // Blocking on a task through the library's Wait helpers
        public bool TryWait(Task task) => task.Wait(multiplexer.TimeoutMilliseconds);

        public void Wait(Task task) => multiplexer.Wait(task);

        public T Wait<T>(Task<T> task) => multiplexer.Wait(task);

        public void WaitAll(params Task[] tasks) => multiplexer.WaitAll(tasks);
        #pragma warning restore SER308
    }
}
