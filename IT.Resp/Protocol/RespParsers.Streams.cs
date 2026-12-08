using System;
using System.Collections.Generic;
using System.Net;
using RESPite;
using RESPite.Messages;

namespace StackExchange.Redis;

// The stream, role and scalar parsers, moved here from ResultProcessor unchanged; see RespParsers.cs.
internal static partial class RespParsers
{
    internal static int ParseStreamDeliveryCount(long deliveryCount)
        => deliveryCount == long.MaxValue ? int.MinValue : checked((int)deliveryCount);

    /// <summary>Whether this scalar reply says what was expected, exactly or as a prefix.</summary>
    /// <param name="reader">Positioned on the reply.</param>
    /// <param name="expected">The text the server should have said.</param>
    /// <param name="startsWith">Whether a longer reply beginning with it counts.</param>
    /// <remarks>
    /// <b>Internal and static so every caller checks it the same way.</b> "Did the server agree?" is a
    /// yes/no about bytes, and two implementations of it would be two chances to accept something the
    /// other rejects - which for <c>BGSAVE</c> is the difference between "started" and silence. The v3
    /// processor and the context surface's handlers shared this one check.
    /// </remarks>
    internal static bool ScalarSays(ref RespReader reader, in AsciiHash expected, bool startsWith)
    {
        if (!reader.IsScalar) return false;

        var expectedLength = expected.Length;
        // For exact match, length must be exact
        if (startsWith)
        {
            if (reader.ScalarLength() < expectedLength) return false;
        }
        else
        {
            if (!reader.ScalarLengthIs(expectedLength)) return false;
        }

        var bytes = reader.TryGetSpan(out var tmp) ? tmp : reader.Buffer(stackalloc byte[expected.BufferLength]);
        if (startsWith) bytes = bytes.Slice(0, expectedLength);
        return expected.IsCS(bytes);
    }

    /// <summary>Read a <c>ROLE</c> reply; null when the server described one this cannot model.</summary>
    /// <param name="reader">Positioned on the reply.</param>
    /// <remarks>
    /// <b>Internal and static so every caller reads it the same way</b>, as the latency and slow-log
    /// walks are: the v3 processor and the context surface's handler shared this one function. A null
    /// reply, a non-aggregate, an empty one or a non-scalar first element all answer null, which is the
    /// v3 behaviour - <c>ROLE</c> is how a client asks what a
    /// server IS, and inventing an answer for an unreadable reply would be worse than none.
    /// </remarks>
    internal static Role? ParseRole(ref RespReader reader)
    {
        // Null, non-aggregate, empty, or non-scalar first element returns null Role
        if (!(reader.IsAggregate && !reader.IsNull && reader.TryMoveNext() && reader.IsScalar))
        {
            return null;
        }

        RoleType roleType;
        unsafe
        {
            if (!reader.TryParseScalar(&RoleTypeMetadata.TryParse, out roleType))
            {
                roleType = RoleType.Unknown;
            }
        }

        return roleType switch
        {
            RoleType.Master => ParsePrimary(ref reader),
            RoleType.Slave => ParseReplica(ref reader, "slave"),
            RoleType.Replica => ParseReplica(ref reader, "replica"),
            RoleType.Sentinel => ParseSentinel(ref reader),
            _ => new Role.Unknown(reader.ReadString()!),
        };
    }

    /// <summary>
    /// This processor is for <see cref="RedisCommand.XAUTOCLAIM"/> *without* the <see cref="StreamConstants.JustId"/> option.
    /// </summary>
    /// <summary>Read a flat run of ids from an <c>XAUTOCLAIM</c> reply element.</summary>
    /// <remarks>
    /// Tolerates a non-aggregate or null, because the trailing "deleted ids" element is absent on 6.2
    /// - which is why the callers check the aggregate length before asking for it at all.
    /// </remarks>
    private static RedisValue[] ReadIdList(ref RespReader reader)
        => reader.IsAggregate && !reader.IsNull
            ? reader.ReadPastArray(static (ref RespReader r) => r.ReadRedisValue(), scalar: true)!
            : [];

    /// <inheritdoc cref="ParseStreamEntryValues(ref RespReader, bool)"/>
    internal static NameValueEntry[] ParseStreamEntryValues(ref RespReader reader, RedisProtocol protocol)
        => ParseStreamEntryValues(ref reader, AllowJaggedStreamFields(protocol));

    /// <summary>Read a stream entry's name/value fields.</summary>
    /// <param name="reader">The reader, positioned on the field list.</param>
    /// <param name="allowJaggedFields">Whether the fields may arrive as nested pairs.</param>
    internal static NameValueEntry[] ParseStreamEntryValues(ref RespReader reader, bool allowJaggedFields)
    {
        if (!reader.IsAggregate || reader.IsNull)
        {
            return [];
        }
        return NameValueEntryPairs.Instance.ParseArray(ref reader, allowJaggedFields, false, out _, null)!;
    }

    /// <summary>
    /// Turn a connection's protocol into the one policy these parses actually read it for.
    /// </summary>
    /// <remarks>
    /// <b>The protocol is threaded through the stream parses for exactly this, and nothing else looks
    /// at it.</b> Converting once, here, is what lets a caller that has no connection to ask - the
    /// deferred reply shapes hold a buffer, not a connection - state the policy directly instead of
    /// naming a protocol version it is not really claiming.
    /// </remarks>
    internal static bool AllowJaggedStreamFields(RedisProtocol protocol)
        => NameValueEntryPairs.Instance.AllowsJaggedPairs(protocol);

    internal static Role? ParsePrimary(ref RespReader reader)
    {
        // Expect: offset (int64), replicas (array)
        if (!(reader.TryMoveNext() && reader.IsScalar && reader.TryReadInt64(out var offset)))
        {
            return null;
        }

        if (!(reader.TryMoveNext() && reader.IsAggregate))
        {
            return null;
        }

        var failed = false;
        var replicas = reader.ReadPastArray(
            ref failed,
            static (ref isFailed, ref r) =>
            {
                if (isFailed) return default; // bail early if already failed
                if (!TryParsePrimaryReplica(ref r, out var replica))
                {
                    isFailed = true;
                    return default;
                }
                return replica;
            },
            scalar: false) ?? [];

        if (failed) return null;

        return new Role.Master(offset, replicas);
    }

    internal static Role? ParseReplica(ref RespReader reader, string role)
    {
        // Expect: masterIp, masterPort, state, offset

        // Master IP
        if (!(reader.TryMoveNext() && reader.IsScalar))
        {
            return null;
        }
        var primaryIp = reader.ReadString()!;

        // Master Port
        if (!(reader.TryMoveNext() && reader.IsScalar && reader.TryReadInt64(out var primaryPort) && primaryPort <= int.MaxValue))
        {
            return null;
        }

        // Replication State
        if (!(reader.TryMoveNext() && reader.IsScalar))
        {
            return null;
        }

        // this is just a long-winded way of avoiding some string allocs!
        ReplicationState state;
        unsafe
        {
            if (!reader.TryParseScalar(&ReplicationStateMetadata.TryParse, out state))
            {
                state = ReplicationState.Unknown;
            }
        }

        var replicationState = state switch
        {
            ReplicationState.Connect => "connect",
            ReplicationState.Connecting => "connecting",
            ReplicationState.Sync => "sync",
            ReplicationState.Connected => "connected",
            ReplicationState.None => "none",
            ReplicationState.Handshake => "handshake",
            _ => reader.ReadString()!,
        };

        // Replication Offset
        if (!(reader.TryMoveNext() && reader.IsScalar && reader.TryReadInt64(out var replicationOffset)))
        {
            return null;
        }

        return new Role.Replica(role, primaryIp, (int)primaryPort, replicationState, replicationOffset);
    }

    internal static Role? ParseSentinel(ref RespReader reader)
    {
        // Expect: array of master names
        if (!(reader.TryMoveNext() && reader.IsAggregate))
        {
            return null;
        }

        var primaries = reader.ReadPastArray(static (ref r) => r.ReadString(), scalar: true);
        return new Role.Sentinel(primaries ?? []);
    }

    private static bool TryParsePrimaryReplica(ref RespReader reader, out Role.Master.Replica replica)
    {
        // Expect: [ip, port, offset]
        if (!reader.IsAggregate || reader.IsNull)
        {
            replica = default;
            return false;
        }

        // IP
        if (!(reader.TryMoveNext() && reader.IsScalar))
        {
            replica = default;
            return false;
        }
        var primaryIp = reader.ReadString()!;

        // Port
        if (!(reader.TryMoveNext() && reader.IsScalar && reader.TryReadInt64(out var primaryPort) && primaryPort <= int.MaxValue))
        {
            replica = default;
            return false;
        }

        // Offset
        if (!(reader.TryMoveNext() && reader.IsScalar && reader.TryReadInt64(out var replicationOffset)))
        {
            replica = default;
            return false;
        }

        replica = new Role.Master.Replica(primaryIp, (int)primaryPort, replicationOffset);
        return true;
    }
}
