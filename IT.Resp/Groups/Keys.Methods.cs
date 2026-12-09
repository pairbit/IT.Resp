namespace StackExchange.Redis;

public static partial class Keys
{
    public static ValueTask<bool> DeleteAsync(this RespKeys keys, RedisKey key, CommandFlags flags = CommandFlags.None, CancellationToken cancellationToken = default)
        => keys.Context.SendAsync<bool>(
            $"{RedisCommand.DEL}{key}", flags, cancellationToken: cancellationToken);
}
