using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using RESPite.Operations;
using StackExchange.Redis.Protocol;

namespace StackExchange.Redis
{
    /// <summary>
    /// An executor that accumulates commands and sends them as one run.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>This is what design notes section 3c predicted, and it is worth noting how much is missing.</b>
    /// The earlier attempt needed a <c>TaskCompletionSource</c> per element, a
    /// <c>Span&lt;ValueTask&lt;RespPayload&gt;&gt;</c> out-parameter, and a scatter-back into caller
    /// positions - all to answer "how does element 3 of 5 get its result out?". It does not arise here:
    /// element 3 <i>is</i> an operation, whose completion is itself. There is nothing to hand back, so
    /// there is no return channel to design.
    /// </para>
    /// <para>
    /// <b>Grouped by slot, not by server.</b> Grouping by server races a reshard - the map can change
    /// between grouping and writing, and a group would then be split across nodes with no way to tell.
    /// A slot is a property of the keys themselves and cannot move underneath the grouping; where that
    /// slot currently lives is resolved once, at dispatch.
    /// </para>
    /// </remarks>
    /// <summary>A queued operation, and the token of the life that was queued.</summary>
    /// <remarks>
    /// A batch or transaction acts on its queue long after composing it - writing it, failing it, cancelling it,
    /// handing <c>EXEC</c>'s results out - and an element can complete in between (cancelled through its token),
    /// be consumed, and have its pooled instance rented for somebody else's command. Acting through the instance's
    /// CURRENT token would act on that stranger; acting through the token captured here makes a stale element a
    /// no-op. The connection's pending queue keeps its tokens for the same reason (see <c>RespRunEntry</c>).
    /// </remarks>
    internal readonly struct QueuedOperation(RespPayloadOperation operation, short token)
    {
        public readonly RespPayloadOperation Operation = operation;
        public readonly short Token = token;

        /// <summary>Queue an operation as it stands now: its current life.</summary>
        public static QueuedOperation Of(RespPayloadOperation operation) => new(operation, operation.Token);

        /// <summary>The element as a connection writes it.</summary>
        public RespRunEntry Entry => new(Operation, Token);

        public void Deconstruct(out RespPayloadOperation operation, out short token)
        {
            operation = Operation;
            token = Token;
        }

        /// <summary>A run of these, as a connection writes them.</summary>
        internal static RespRunEntry[] ToRun(List<QueuedOperation> operations)
        {
            var run = new RespRunEntry[operations.Count];
            for (var i = 0; i < run.Length; i++) run[i] = operations[i].Entry;
            return run;
        }
    }
}
