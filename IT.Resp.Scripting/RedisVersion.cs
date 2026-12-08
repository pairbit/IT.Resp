using StackExchange.Redis;
using System;

namespace IT.Resp;

public readonly struct RedisVersion
{
    private readonly RedisConnection _connection;

    public Version Version => _connection.Version;

    public ProductVariant Product => _connection.Product;

    public Version? ProductVersion => _connection.ProductVersion;

    public string ProductVersionString => _connection.ProductVersionString;

    internal RedisVersion(RedisConnection connection)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
    }
}