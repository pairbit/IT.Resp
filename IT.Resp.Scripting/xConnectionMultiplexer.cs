using StackExchange.Redis;
using System;

namespace IT.Resp.Scripting;

public static class xConnectionMultiplexer
{
    public static RedisConnection GetConnection(this ConnectionMultiplexer multiplexer)
    {
        ArgumentNullException.ThrowIfNull(multiplexer);

        var endPoints = multiplexer.GetEndPoints(true);
        if (endPoints.Length == 0) throw new ArgumentException("endpoints is empty.");
        if (endPoints.Length > 1) throw new NotSupportedException("Multiple endpoints are not supported.");

        var endPoint = endPoints[0];
        var connectionManager = multiplexer.Connections;

        var endpointExecutor = connectionManager.Endpoint(endPoint);

        //RespEndpointExecutor.DeleteRequestBufferPool(executor);

        //RespEndpointExecutor.DeleteSelector(executor);

        return new(multiplexer, endPoint, endpointExecutor);
    }
}