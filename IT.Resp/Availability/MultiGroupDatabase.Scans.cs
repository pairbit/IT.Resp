using System.Collections.Generic;

namespace StackExchange.Redis.Availability;

// The cursor scans PIN to the member that is active when the scan starts, by forwarding to its own
// database: a cursor is only meaningful to the server that issued it, so letting the base implementation
// page through the group executor would hand member A's cursor to member B after a failover - a silently
// wrong enumeration rather than a failed one. Pinned, a failover mid-scan faults the scan, which is the
// honest outcome.
internal sealed partial class MultiGroupDatabase
{
    public override IEnumerable<RedisValue> SetScan(RedisKey key, RedisValue pattern, int pageSize, CommandFlags flags)
        => GetActiveDatabase().SetScan(key, pattern, pageSize, flags);

    public override IEnumerable<RedisValue> SetScan(RedisKey key, RedisValue pattern = default, int pageSize = RedisBase.CursorUtils.DefaultLibraryPageSize, long cursor = RedisBase.CursorUtils.Origin, int pageOffset = 0, CommandFlags flags = CommandFlags.None)
        => GetActiveDatabase().SetScan(key, pattern, pageSize, cursor, pageOffset, flags);

    public override IEnumerable<SortedSetEntry> SortedSetScan(RedisKey key, RedisValue pattern, int pageSize, CommandFlags flags)
        => GetActiveDatabase().SortedSetScan(key, pattern, pageSize, flags);

    public override IEnumerable<SortedSetEntry> SortedSetScan(RedisKey key, RedisValue pattern = default, int pageSize = RedisBase.CursorUtils.DefaultLibraryPageSize, long cursor = RedisBase.CursorUtils.Origin, int pageOffset = 0, CommandFlags flags = CommandFlags.None)
        => GetActiveDatabase().SortedSetScan(key, pattern, pageSize, cursor, pageOffset, flags);

    public override IAsyncEnumerable<RedisValue> SetScanAsync(RedisKey key, RedisValue pattern = default, int pageSize = RedisBase.CursorUtils.DefaultLibraryPageSize, long cursor = RedisBase.CursorUtils.Origin, int pageOffset = 0, CommandFlags flags = CommandFlags.None)
        => GetActiveDatabase().SetScanAsync(key, pattern, pageSize, cursor, pageOffset, flags);

    public override IAsyncEnumerable<SortedSetEntry> SortedSetScanAsync(RedisKey key, RedisValue pattern = default, int pageSize = RedisBase.CursorUtils.DefaultLibraryPageSize, long cursor = RedisBase.CursorUtils.Origin, int pageOffset = 0, CommandFlags flags = CommandFlags.None)
        => GetActiveDatabase().SortedSetScanAsync(key, pattern, pageSize, cursor, pageOffset, flags);
}
