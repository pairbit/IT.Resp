// ReSharper disable once CheckNamespace
namespace StackExchange.Redis
{
    /// <summary>
    /// Describes functionality that is common to both standalone redis servers and redis clusters.
    /// </summary>
    public partial interface IDatabase : IRedis, IDatabaseAsync, IRespKeyspaceTarget
    {
    }
}
