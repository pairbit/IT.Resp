using System.Diagnostics.CodeAnalysis;

namespace StackExchange.Redis;

/// <summary>
/// The publish/subscribe commands.
/// </summary>
/// <remarks>
/// <inheritdoc cref="HyperLogLog" path="/remarks/para[1]"/>
/// </remarks>
[SuppressMessage("ApiDesign", "RS0026:Do not add multiple overloads with optional parameters", Justification = "Extension members on one group type, differing in a non-defaulted parameter; see HyperLogLog")]
public static partial class PubSub
{
}

public readonly struct RespPubSub
{
    /// <summary>Group the pub/sub commands of a context.</summary>
    /// <param name="context">The context to send through.</param>
    public RespPubSub(RespContext context) => Context = context;

    /// <summary>The context these commands are sent through.</summary>
    /// <remarks><inheritdoc cref="RespHyperLogLog.Context" path="/remarks"/></remarks>
    internal readonly RespContext Context;
}

public static partial class RespDatabaseExtensions
{
    extension<TTarget>(TTarget target) where TTarget : IRespKeyspaceTarget
    {
        /// <summary>The pub/sub commands.</summary>
        public RespPubSub PubSub => new(target.Context.Raw);
    }
}

public static partial class RespServerExtensions
{
    extension<TTarget>(TTarget target) where TTarget : IRespServerTarget
    {
        /// <summary>
        /// The pub/sub commands of this server.
        /// </summary>
        /// <remarks>
        /// <b>The same group, reached from a server</b>, because the <c>PUBSUB</c> introspection commands
        /// answer about the node that was asked - how many subscribers <i>it</i> is serving - while
        /// <c>PUBLISH</c> is database-scoped and reaches everyone. One group with two doors keeps a
        /// caller from having to know which of those two shapes a given command has.
        /// </remarks>
        public RespPubSub PubSub => new(target.Context.Raw);
    }
}
