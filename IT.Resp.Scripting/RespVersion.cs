using StackExchange.Redis;
using System;

namespace IT.Resp;

public readonly struct RespVersion
{
    private readonly ServerEndPoint _server;

    public Version Version => _server.Version;

    public RedisFeatures Features => _server.GetFeatures();

    public ProductVariant Product => _server.ProductVariant;

    public Version? ProductVersion => _server.ProductVersion;

    public string ProductVersionString => _server.ProductVersionString;

    internal RespVersion(ServerEndPoint server)
    {
        _server = server ?? throw new ArgumentNullException(nameof(server));
    }
}