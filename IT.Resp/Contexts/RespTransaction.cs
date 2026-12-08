using System;
using System.Buffers;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using RESPite.Buffers;
using RESPite.Messages;
using RESPite.Operations;
using StackExchange.Redis.Protocol;

namespace StackExchange.Redis
{
    /// <summary>
    /// The <c>EXEC</c> command, whose reply is everybody else's results.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Parses the array and hands element <i>i</i> to queued operation <i>i</i>. A <b>null</b> reply means
    /// the transaction was aborted - a watched key changed - and every queued command is completed as
    /// having not run, which is a distinct outcome from failing.
    /// </para>
    /// <para>
    /// <b>The elements are copied out.</b> They are slices of one frame, and that frame's buffer is
    /// reference-counted as a whole, so retaining N payloads against it would keep the entire reply alive
    /// for as long as the longest-lived element. Copying each is the cheaper end of that trade when the
    /// alternative is pinning a potentially large array.
    /// </para>
    /// </remarks>
    internal sealed class RespExecOperation : RespMessageBase<bool>, IProfiledOperation
    {
        private List<QueuedOperation>? _queued;
        private Action? _onAborted;
        private CommandFlags _flags;

        /// <summary>The caller's flags for the transaction, which its profiling record reports.</summary>
        internal CommandFlags Flags => _flags;

        /// <summary>The transaction's profiling record, when anyone is profiling.</summary>
        /// <remarks>Held where <see cref="RespPayloadOperation.Profile"/> holds a single command's.</remarks>
        internal Profiling.ProfiledCommand? Profile
        {
            get => Diagnostics.HostState as Profiling.ProfiledCommand;
            set => Diagnostics.HostState = value;
        }

        /// <inheritdoc/>
        protected override void OnSent() => Profile?.SetRequestSent();

        /// <inheritdoc/>
        protected override void OnFinished(Exception? fault) => Profile?.SetCompleted();

        internal void Attach(
            ReadOnlySpan<byte> request,
            List<QueuedOperation> queued,
            Action? onAborted = null,
            CommandFlags flags = CommandFlags.None)
        {
            _queued = queued;
            _onAborted = onAborted;
            _flags = flags;
            var pool = ArrayPool<byte>.Shared;
            var buffer = pool.Rent(request.Length);
            request.CopyTo(buffer);
            SetRequest(new ReadOnlyMemory<byte>(buffer, 0, request.Length), pool, default);
        }

        /// <inheritdoc/>
        protected override void OnReset()
        {
            _queued = null;
            _onAborted = null;
            _flags = CommandFlags.None;
            Profile = null;
        }

        /// <inheritdoc/>
        protected override bool ParseFrame(scoped ReadOnlySpan<byte> frame, IPayloadReservationProvider? source)
        {
            var queued = _queued;
            if (queued is null) return false;

            var reader = new RespReader(frame);
            if (!reader.TryMoveNext(checkError: false)) return Abort(queued, "EXEC produced no reply.", _flags);

            if (reader.IsError)
            {
                var message = reader.ReadString() ?? "EXEC failed.";
                // the flags carry the retry category, which is what lets a caller's policy ride this out
                var fault = new RedisServerException(RedisErrorKindMetadata.Classify(reader), _flags, message);
                foreach (var (operation, token) in queued)
                {
                    operation.TrySetException(token, fault, definite: true);
                }

                // THROWN, not reported as false. False means "did not commit", which is what an elective
                // abort looks like - and a caller who asked for retries reads that as a clean outcome and
                // stops. A server that REFUSED the EXEC (-LOADING while a replica warms up, say) is a
                // fault, and riding that out is exactly what a retry policy is for; reporting it as an
                // abort disables the caller's retries without telling them. The shipped core throws here.
                throw fault;
            }

            // a null reply is an ABORT, not a failure: a watched key changed, so nothing ran
            if (reader.IsNull)
            {
                _onAborted?.Invoke();
                return Abort(queued, null, _flags);
            }

            // Walk the elements by SCANNING each one's extent, exactly as the connection does for
            // top-level frames. Slicing by hand would work for the scalars a transaction usually returns
            // and quietly break on a queued LRANGE, whose element is an aggregate of its own.
            var count = reader.AggregateLength();
            var body = frame.Slice(HeaderLength(frame));

            for (var i = 0; i < queued.Count; i++)
            {
                var (operation, token) = queued[i];
                var scan = default(RespScanState);
                if (i >= count || body.IsEmpty || !scan.TryRead(body, out var length))
                {
                    operation.TrySetException(
                        token,
                        new RedisServerException(RedisErrorKind.ConnectionFault, CommandFlags.None, "EXEC returned fewer results than commands queued."),
                        definite: true);
                    continue;
                }

                // each element is a complete frame in its own right, so the operation parses it exactly
                // as it would have parsed a reply of its own. No source: these bytes belong to the EXEC
                // reply, and retaining N slices of one frame would pin the whole array for as long as its
                // longest-lived element.
                operation.TrySetResult(token, body.Slice(0, length));
                body = body.Slice(length);
            }

            return true;
        }

        /// <summary>How long the aggregate's own header is, so the elements can be walked.</summary>
        private static int HeaderLength(scoped ReadOnlySpan<byte> frame)
        {
            var terminator = frame.IndexOf((byte)'\n');
            return terminator < 0 ? frame.Length : terminator + 1;
        }

        /// <summary>Complete everything queued for a transaction that did not deliver results.</summary>
        /// <param name="queued">The commands that were inside the transaction.</param>
        /// <param name="fault">What went wrong, or null for an elective abort.</param>
        /// <param name="flags">The flags the <c>EXEC</c> ran under; they carry the retry category.</param>
        /// <returns>Always false - the transaction did not commit - for the abort case; the fault case throws.</returns>
        /// <remarks>
        /// <b>The two are not the same outcome and must not report the same way.</b> An abort is a real
        /// answer from a working server: a watched key changed, nothing ran, and a caller re-reads and
        /// decides for itself. A reply we could not read at all is a fault, and answering false for it
        /// tells a retrying caller the transaction cleanly did not commit - so it stops, having ridden out
        /// nothing.
        /// </remarks>
        private static bool Abort(List<QueuedOperation> queued, string? fault, CommandFlags flags)
        {
            if (fault is null)
            {
                foreach (var (operation, token) in queued)
                {
                    // CANCELLED, not faulted. An abort is the transaction working: a watched key changed,
                    // so nothing ran. The shipped surface reports that by transitioning every queued
                    // command to Canceled - RespMessageBase.TrySetCanceledInline exists for precisely this
                    // case and says so - while Execute returns false. Faulting them with a server
                    // exception instead told callers a command had FAILED, when what happened is that it
                    // did not run, and every test that asserts OperationCanceledException saw the wrong
                    // type.
                    //
                    // Inline, for the reason that method documents: these never reached a socket, so there
                    // is no read loop to head-of-line block, and callers read .Status immediately rather
                    // than awaiting - "cancelled, and the continuation will run shortly" is not enough.
                    operation.TrySetCanceledInline(token);
                }

                return false;
            }

            var error = new RedisServerException(RedisErrorKind.ConnectionFault, flags, fault);
            foreach (var (operation, token) in queued)
            {
                operation.TrySetException(token, error, definite: true);
            }

            throw error;
        }
    }

    /// <summary>
    /// One precondition's check: the command a <see cref="Condition"/> names, parsed into its verdict.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The conditions themselves are reused whole.</b> <see cref="Condition.TryValidate"/> already
    /// takes a <c>ref RespReader</c> and answers a bool - it was written for
    /// <c>Condition.ConditionProcessor</c>, and it happens to be exactly the shape this core's
    /// <c>ParseFrame</c> wants. Seven condition types carried over without a line changed, which is
    /// the same story as <c>CommandFlagsInternal.GetPrimaryReplicaFlags</c> and <c>ServerSelectionStrategy</c>:
    /// the parts of the old core that were about <i>Redis</i> rather than about <c>Message</c> survive
    /// the replacement.
    /// </para>
    /// <para>
    /// Rendering goes through <c>Condition.CreateMessages</c> for the same reason - it is the
    /// one place that knows a condition's command and arguments, and a second renderer here would be a
    /// second thing to keep in step across seven types.
    /// </para>
    /// </remarks>
    internal sealed class RespConditionOperation : RespMessageBase<bool>
    {
        private Condition? _condition;

        internal void Attach(RespContext context, Condition condition)
        {
            _condition = condition;
            using var frame = condition.RenderCheck(context);
            Copy(frame.Span);
        }

        /// <summary>Render the <c>WATCH</c> that must precede a condition's check.</summary>
        internal static byte[] RenderWatch(RespContext context, Condition condition)
        {
            using var frame = context.Render($"{RedisCommand.WATCH}{condition.WatchKey}");
            return frame.Span.ToArray();
        }

        private void Copy(scoped ReadOnlySpan<byte> frame)
        {
            var pool = ArrayPool<byte>.Shared;
            var buffer = pool.Rent(frame.Length);
            frame.CopyTo(buffer);
            SetRequest(new ReadOnlyMemory<byte>(buffer, 0, frame.Length), pool, default);
        }

        /// <inheritdoc/>
        protected override void OnReset() => _condition = null;

        /// <inheritdoc/>
        /// <remarks>
        /// A condition whose command <i>errors</i> - <c>WRONGTYPE</c>, say - has not held, and lets the
        /// error stand rather than swallowing it: the caller gets the server's own words, and the
        /// transaction does not run.
        /// </remarks>
        protected override bool ParseFrame(scoped ReadOnlySpan<byte> frame, IPayloadReservationProvider? source)
        {
            var condition = _condition ?? throw new InvalidOperationException("No condition is attached.");
            var reader = new RespReader(frame);
            if (!reader.TryMoveNext(checkError: true)) return false;
            return condition.TryValidate(ref reader, out var held) && held;
        }
    }
}
