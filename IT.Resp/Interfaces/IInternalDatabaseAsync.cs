using System;
using System.Threading;

namespace StackExchange.Redis.Interfaces;

[Flags]
internal enum DatabaseFeatureFlags
{
    None = 0,
    Cluster = 1 << 0,
    ConnectionGroup = 1 << 1,
    Batch = 1 << 2,
    Transaction = 1 << 3,
    KeyPrefix = 1 << 4,
    Retry = 1 << 5,
    Unknown = 1 << 6,
    Failover = 1 << 7,
}
