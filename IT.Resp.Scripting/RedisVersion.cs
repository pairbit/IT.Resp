using StackExchange.Redis;
using System;

namespace IT.Resp;

public readonly struct RedisVersion
{
    private readonly ServerEndPoint _server;

    public Version Version => _server.Version;

    public ProductVariant Product => _server.ProductVariant;

    public Version? ProductVersion => _server.ProductVersion;

    public string ProductVersionString => _server.ProductVersionString;

    internal RedisVersion(ServerEndPoint server)
    {
        _server = server ?? throw new ArgumentNullException(nameof(server));
    }
}