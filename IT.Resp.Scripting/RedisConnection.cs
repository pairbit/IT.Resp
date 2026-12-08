using StackExchange.Redis;
using System;
using System.Net;

namespace IT.Resp;

//TODO: RedisConnectionServer ?
public sealed class RedisConnection
{
    private readonly ConnectionMultiplexer _multiplexer;
    private readonly IServer _server;
    private readonly IDatabase _database;
    private readonly RespExecutorBase _executor;
    private Version? _productVersion;
    //private volatile int _isConnected;
    
    public ConnectionMultiplexer Multiplexer => _multiplexer;

    public IDatabase Database => _database;

    public IServer Server => _server;

    public Version Version => _server.Version;

    public ProductVariant Product => _server.GetProductVariant(out _);

    public Version? ProductVersion => _productVersion;

    public string ProductVersionString
    {
        get
        {
            _server.GetProductVariant(out var value);
            return value;
        }
    }

    public RedisVersion RedisVersion => new(this);

    public bool IsConnected => _server.IsConnected;

    public RespExecutorBase Executor => _executor;

    //public bool IsConnected => _isConnected == 1;

    public RedisConnection(ConnectionMultiplexer multiplexer, EndPoint endPoint, RespExecutorBase executor)
    {
        ArgumentNullException.ThrowIfNull(multiplexer);
        ArgumentNullException.ThrowIfNull(endPoint);

        _multiplexer = multiplexer;
        _database = multiplexer.GetDatabase();
        _server = multiplexer.GetServer(endPoint);
        _executor = executor;
        TryParseProductVersion();

        // _server.IsConnected ?
        //Interlocked.Exchange(ref _isConnected, multiplexer.IsConnected ? 1 : 0);

        //multiplexer.ConnectionFailed += ConnectionFailed;
        multiplexer.ConnectionRestored += ConnectionRestored;
    }

    private void ConnectionFailed(object? sender, ConnectionFailedEventArgs e)
    {
        //Interlocked.Exchange(ref _isConnected, 0);
    }

    private void ConnectionRestored(object? sender, ConnectionFailedEventArgs e)
    {
        //Interlocked.Exchange(ref _isConnected, 1);
        TryParseProductVersion();
    }

    private void TryParseProductVersion()
    {
        var product = _server.GetProductVariant(out var producVersionString);
        var producVersionChars = producVersionString.AsSpan();
        if (product == ProductVariant.Dragonfly)
        {
            //df-v1.40.1
            const string prefix = "df-v";
            if (producVersionChars.StartsWith(prefix))
            {
                producVersionChars = producVersionChars.Slice(prefix.Length);
            }
        }
        var status = Version.TryParse(producVersionChars, out _productVersion);
    }

    /*
    /// <exception cref="InvalidOperationException"></exception>
    private void CheckVersions(ReadOnlySpan<IServer> servers)
    {
        foreach (var server in servers)
        {
            var version = server.Version;
            if (!_version.Equals(version))
                throw new InvalidOperationException($"RESP versions are not the same {_version} != {version}");

            var product = server.GetProductVariant(out var productVersion);
            if (product != _product)
                throw new InvalidOperationException($"Products are not the same {_product} != {product}");

            if (productVersion != _productVersionString)
                throw new InvalidOperationException($"Product versions are not the same {_productVersionString} != {productVersion}");
        }
    }*/
}