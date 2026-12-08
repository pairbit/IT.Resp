using System;
using System.Threading.Tasks;
using StackExchange.Redis.Interfaces;

namespace StackExchange.Redis
{
    internal class RedisBatch : RedisDatabase, IBatch
    {
        /// <summary>Null for a transaction, which overrides <see cref="ExecuteCoreAsync"/> and sends its own way.</summary>
        private readonly RespOperationBatchExecutor? _executor;

        private protected RedisBatch(
            RespDatabaseContext batching,
            RespOperationBatchExecutor? executor,
            IConnectionMultiplexer multiplexer,
            object? asyncState)
            : base(batching, multiplexer, asyncState)
            => _executor = executor;

        /// <inheritdoc cref="RedisDatabase.CanScan"/>
        private protected sealed override bool CanScan => false;

        /// <inheritdoc/>
        private protected override DatabaseFeatureFlags OwnFeatures => DatabaseFeatureFlags.Batch;

        /// <inheritdoc/>
        /// <remarks>
        /// <b>Deliberately does not wait.</b> The shipped contract is "send what is queued", and each
        /// command's own task is what a caller awaits for its result - so blocking here would turn every
        /// batch into a synchronous round trip, which is the opposite of the point.
        /// </remarks>
        public void Execute() => _ = ExecuteCoreAsync();

        /// <summary>Send everything queued; the task completes when every queued command has its reply.</summary>
        private protected virtual Task ExecuteCoreAsync() => _executor!.ExecuteAsync();
    }
}
