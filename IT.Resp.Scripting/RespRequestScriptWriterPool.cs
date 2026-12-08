using System;
using System.Collections.Concurrent;

namespace IT.Resp.Scripting;

public class RespRequestScriptWriterPool
{
    private readonly ConcurrentQueue<RespRequestScriptWriter> _queue;

    public RespRequestScriptWriterPool()
    {
        _queue = new();
    }

    public RespRequestScriptWriter Rent()
    {
        if (!_queue.TryDequeue(out var buffer))
        {
            buffer = new RespRequestScriptWriter();
        }

        return buffer;
    }

    public void Return(RespRequestScriptWriter writer)
    {
        if (writer == null) throw new ArgumentNullException(nameof(writer));

        writer.Reset();

        _queue.Enqueue(writer);
    }
}