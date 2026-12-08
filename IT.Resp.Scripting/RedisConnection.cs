using StackExchange.Redis;
using System;
using System.Net;

namespace IT.Resp;

public sealed class RedisConnection
{
    private readonly ConnectionMultiplexer _multiplexer;
    private readonly IServer _server;
    private readonly RespExecutorBase _executor;

    public ConnectionMultiplexer Multiplexer => _multiplexer;

    public IServer Server => _server;

    public Version Version => _server.Version;

    public ProductVariant Product => _server.ProductVariant;

    public Version? ProductVersion => _server.ProductVersion;

    public string ProductVersionString => _server.ProductVersionString;

    public RedisVersion RedisVersion => new(_server);

    public bool IsConnected => _server.IsConnected;

    public RespExecutorBase Executor => _executor;

    public RedisConnection(ConnectionMultiplexer multiplexer, EndPoint endPoint, RespExecutorBase executor)
    {
        ArgumentNullException.ThrowIfNull(multiplexer);
        ArgumentNullException.ThrowIfNull(endPoint);

        _multiplexer = multiplexer;
        _server = multiplexer.GetServer(endPoint);
        _executor = executor;
    }
}