using IT.Buffers;
using IT.Resp.Scripting;
using StackExchange.Redis;
using StackExchange.Redis.Protocol;
using System.Runtime.CompilerServices;

namespace IT.Resp.Tests;

public class ScriptEvalTest
{
    private readonly static ConfigurationOptions _config;
    private readonly static RedisConnection _connection;

    static ScriptEvalTest()
    {
        var config = ConfigurationOptions.Parse("localhost:6379,defaultDatabase=0,syncTimeout=5000,allowAdmin=False,connectTimeout=5000,ssl=False,abortConnect=False");

        var arrayPool = new HybridArrayPool<byte>(HybridArrayPoolOptions.Create());
        var memoryPool = BufferPool.CreateMemoryPool(arrayPool);
        config.RequestBufferPool = memoryPool;
        config.ResponseBufferPool = memoryPool;

        var multiplexer = ConnectionMultiplexer.Connect(config);

        _config = config;
        _connection = multiplexer.GetConnection();
    }

    [Test]
    public void Info()
    {
        Console.WriteLine($"RedisVersion: {_connection.Version}");
        Console.WriteLine($"Product: {_connection.Product}");
        Console.WriteLine($"ProductVersion: {_connection.ProductVersion}");
        Console.WriteLine($"ProductVersionString: {_connection.ProductVersionString}");
    }

    [Test]
    public void SizeOfTest()
    {
        Assert.That(Unsafe.SizeOf<RespRequestScript>(), Is.EqualTo(56));
        Assert.That(Unsafe.SizeOf<RespRequest>(), Is.EqualTo(64));
    }

    [Test]
    public void Test()
    {
        _connection.ScriptLoadAll();
        _connection.Server.Context.Blocking().Scripts.FlushAsync();

        using var setReq = Scripts.SET.EvalShaFromKeyValue(_connection.RedisVersion, "mykey"u8, "myval"u8, _config.RequestBufferPool);
        using var setRes = _connection.EvalSha(setReq);
        var reader = setRes.GetReader();
        reader.MoveNext();
        Console.WriteLine(reader.ReadString());

        using var getReq = Scripts.GET.EvalShaFromKey(_connection.RedisVersion, "mykey"u8, _config.RequestBufferPool);
        using var getRes = _connection.EvalSha(getReq);
        reader = getRes.GetReader();
        reader.MoveNext();
        Assert.That(reader.Is("myval"u8), Is.True);
    }

    [Test]
    public async Task TestAsync()
    {
        await _connection.ScriptLoadAllAsync();
        await _connection.Server.Context.Scripts.FlushAsync();

        using var setReq = Scripts.SET.EvalShaFromKeyValue(_connection.RedisVersion, "mykey"u8, "myval"u8, _config.RequestBufferPool);
        using var setRes = await _connection.EvalShaAsync(setReq);
        var reader = setRes.GetReader();
        reader.MoveNext();
        Console.WriteLine(reader.ReadString());

        using var getReq = Scripts.GET.EvalShaFromKey(_connection.RedisVersion, "mykey"u8, _config.RequestBufferPool);
        using var getRes = await _connection.EvalShaAsync(getReq);
        reader = getRes.GetReader();
        reader.MoveNext();
        Assert.That(reader.Is("myval"u8), Is.True);
    }

    [Test]
    public async Task DefaultTest()
    {
        await _connection.Server.ScriptLoadAsync("redis.call('SET', KEYS[1], ARGV[1])");

        await _connection.Multiplexer.GetDatabase().Context.Scripts.EvaluateAsync("redis.call('SET', KEYS[1], ARGV[1])",
            [new RedisKey("key")], [new RedisValue("val")]);

        using var val = await _connection.Multiplexer.GetDatabase().Context.Scripts.EvaluateReadOnlyAsync("return redis.call('GET', KEYS[1])",
            [new RedisKey("key")]);

        Assert.That(val.Read().Is("val"), Is.True);
    }
}

static class Scripts
{
    public static readonly RespScript GET = new("return redis.call('GET', KEYS[1])                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                        "u8, true);

    public static readonly RespScript SET = new("redis.call('SET', KEYS[1], ARGV[1])"u8);

    public static void ScriptLoadAll(this RedisConnection connection)
    {
        connection.ScriptLoad(GET);
        connection.ScriptLoad(SET);
    }

    public static async Task ScriptLoadAllAsync(this RedisConnection connection)
    {
        await connection.ScriptLoadAsync(GET);
        await connection.ScriptLoadAsync(SET);
    }
}