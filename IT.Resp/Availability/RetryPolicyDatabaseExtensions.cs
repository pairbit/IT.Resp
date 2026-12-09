using System.Diagnostics.CodeAnalysis;
using RESPite;
using StackExchange.Redis.Interfaces;

namespace StackExchange.Redis.Availability;

[SuppressMessage("ApiDesign", "RS0026:Do not add multiple overloads with optional parameters", Justification = "Overloads differ in a leading parameter that has no default; see the comment above")]
public static class RetryPolicyDatabaseExtensions
{
    public static RespDatabaseContext WithRetry(this RespDatabaseContext context, RetryPolicy? retryPolicy = null)
    {
        var raw = context.Raw;
        var inner = raw.Executor ?? throw new System.InvalidOperationException(
            "This context has no executor, so there is nothing to retry through.");

        // cannot nest retry: two loops would multiply the attempt counts rather than sharing them
        if (inner is RespRetryExecutor)
        {
            throw new System.InvalidOperationException(
                "This context is already retrying; a second policy would multiply the attempts rather than replace them.");
        }

        // the failover source comes from the executor chain rather than from an IDatabaseAsync: a
        // multi-group chain offers one through GetFailoverSource, and anything else honestly has none.
        // Fetched per use, never captured - see GetFailoverSource.
        return new RespDatabaseContext(
            raw.WithExecutor(new RespRetryExecutor(inner, retryPolicy ?? ResolveRetryPolicy(raw.Multiplexer), inner.GetFailoverSource())));
    }

    // IDatabaseAsync always exposes its multiplexer (via IRedisAsync), so the configured policy is reachable
    // without the caller having to thread it through; note IConnectionMultiplexer is a public interface that
    // callers may implement or mock, so every step here degrades to the default rather than assuming a type
    private static RetryPolicy ResolveRetryPolicy(IConnectionMultiplexer? multiplexer) => multiplexer switch
    {
        IInternalConnectionMultiplexer muxer => muxer.RawConfig.RetryPolicy ?? RetryPolicy.Default,
        _ => RetryPolicy.Default,
    };
}
