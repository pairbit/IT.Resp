using RESPite.Buffers;
using System;
using System.Buffers;
using System.Runtime.InteropServices;

namespace IT.Resp.Scripting.Internal;

internal static class xRefCountedBuffer
{
    public static RefCountedBuffer Rent(int length, MemoryPool<byte>? pool, out byte[] buffer)
    {
        if (pool == null)
        {
            buffer = ArrayPool<byte>.Shared.Rent(length);
            return new(buffer, length, noReturn: false, pool: null);
        }
        else
        {
            var memoryOwner = pool.Rent(length);
            if (!MemoryMarshal.TryGetArray((ReadOnlyMemory<byte>)memoryOwner.Memory, out var segment))
                throw new InvalidOperationException("Unable to get an array from IMemoryOwner.");

            buffer = segment.Array ?? throw new InvalidOperationException("Array is null.");
            return new(memoryOwner, length, noReturn: false, pool);
        }
    }}