using StackExchange.Redis.Interfaces;

namespace StackExchange.Redis
{
    internal partial class RedisDatabase(RespDatabaseContext inner, IConnectionMultiplexer multiplexer, object? asyncState)
        : IDatabase
    {
        /// <inheritdoc/>
        public RespDatabaseContext Context => _inner;
        private readonly RespDatabaseContext _inner = inner;

        /// <inheritdoc/>
        RespContext IRespTarget.Context => _inner.Raw;

        /// <summary>The async state carried by tasks this database produces.</summary>
        public object? AsyncState => asyncState;

        /// <inheritdoc/>
        public IConnectionMultiplexer Multiplexer => multiplexer;

        /// <summary>What THIS wrapper is, as opposed to what the connection underneath can do.</summary>
        /// <remarks>
        /// <b>A batch has to say that it is one</b>, because callers ask: <c>WithRetry</c> refuses a batch
        /// or a transaction outright, since retrying a command that is queued inside one means retrying it
        /// outside the thing that gave it meaning. The shipped wrappers fold their own flag in exactly
        /// here, and these did not - which went unnoticed while <c>CreateBatch</c> still handed back the
        /// shipped type, and became visible the moment it stopped.
        /// </remarks>
        private protected virtual DatabaseFeatureFlags OwnFeatures => DatabaseFeatureFlags.None;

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
