using StackExchange.Redis;
using StackExchange.Redis.Protocol;
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace IT.Resp.Scripting;

public static class xRedisConnection
{
    public static void ScriptLoad(
        this RedisConnection connection,
        RespScript script,
        CommandFlags flags = CommandFlags.None)
    {
        Debug.Assert(script != null);

        var request = script.GetRequest(flags);

        var sha1 = connection.Executor.Send(request);
        try
        {
            var reader = sha1.GetReader();
            reader.MoveNext();

            if (!reader.Is(script.Hash.Span))
                throw new ArgumentException("Sha1 not same.", nameof(script));
        }
        finally
        {
            sha1.Release();
        }
    }

    public static RespPayload EvalSha(
        this RedisConnection connection,
        RespRequestScript scriptRequest,
        CommandFlags flags = CommandFlags.None)
    {
        var executor = connection.Executor;
        var db = connection.Database.Database;
        var evalSha = scriptRequest.GetEvalSha(db, flags);
        try
        {
            return executor.Send(evalSha.As());
        }
        catch (RedisServerException ex) when (ex.Kind == RedisErrorKind.NoScript)
        {
            var eval = scriptRequest.GetEval(evalSha.Database, evalSha.Flags);
            return executor.Send(eval.As());
        }
    }

    public static async ValueTask ScriptLoadAsync(
        this RedisConnection connection,
        RespScript script,
        CommandFlags flags = CommandFlags.None,
        CancellationToken cancellationToken = default)
    {
        Debug.Assert(script != null);

        var request = script.GetRequest(flags);

        var sha1 = await connection.Executor.SendAsync(request, cancellationToken).ConfigureAwait(false);
        try
        {
            var reader = sha1.GetReader();
            reader.MoveNext();

            if (!reader.Is(script.Hash.Span))
                throw new ArgumentException("Sha1 not same.", nameof(script));
        }
        finally
        {
            sha1.Release();
        }
    }

    public static async ValueTask<RespPayload> EvalShaAsync(
        this RedisConnection connection,
        RespRequestScript scriptRequest,
        CommandFlags flags = CommandFlags.None,
        CancellationToken cancellationToken = default)
    {
        var executor = connection.Executor;
        var db = connection.Database.Database;
        var evalSha = scriptRequest.GetEvalSha(db, flags);
        try
        {
            return await executor.SendAsync(evalSha.As(), cancellationToken).ConfigureAwait(false);
        }
        catch (RedisServerException ex) when (ex.Kind == RedisErrorKind.NoScript)
        {
            //await Task.Delay(5000);
            var eval = scriptRequest.GetEval(evalSha.Database, evalSha.Flags);
            return await executor.SendAsync(eval.As(), cancellationToken).ConfigureAwait(false);
        }
    }
}