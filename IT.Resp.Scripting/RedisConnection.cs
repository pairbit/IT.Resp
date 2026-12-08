using StackExchange.Redis;
using System;
using System.Net;

namespace IT.Resp;

public sealed class RedisConnection
{
    private readonly ConnectionMultiplexer _multiplexer;
    private readonly ServerEndPoint _server;
    private readonly RespExecutorBase _executor;

    public ConnectionMultiplexer Multiplexer => _multiplexer;

    public IServer Server => _server.Server;

    public Version Version => _server.Version;

    public ProductVariant Product => _server.ProductVariant;

    public Version? ProductVersion => _server.ProductVersion;

    public string ProductVersionString => _server.ProductVersionString;

    public RespVersion FullVersion => new(_server);

    public bool IsConnected => _server.IsConnected;

    public RespExecutorBase Executor => _executor;

    public RedisConnection(ConnectionMultiplexer multiplexer, EndPoint endPoint)
    {
        ArgumentNullException.ThrowIfNull(multiplexer);
        ArgumentNullException.ThrowIfNull(endPoint);
        
        var executor = multiplexer.Connections.Endpoint(endPoint);

        //RespEndpointExecutor.DeleteSelector(executor);

        _multiplexer = multiplexer;
        _server = multiplexer.GetServerEndPoint(endPoint);
        _executor = executor;
    }
}