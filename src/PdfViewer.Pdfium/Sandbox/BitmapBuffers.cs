using PdfViewer.Core.Sandbox;

namespace PdfViewer.Pdfium.Sandbox;

/// <summary>A piece of shared memory a worker renders into, with the handle it has for it.</summary>
internal sealed class BitmapBuffer(SharedMemory memory, long workerHandle) : IDisposable
{
    public SharedMemory Memory { get; } = memory;

    public long WorkerHandle { get; } = workerHandle;

    public void Dispose() => Memory.Dispose();
}

/// <summary>
/// The shared bitmap buffers of one worker (decision 165). A few of the usual tile size are kept: creating, sharing and mapping one
/// costs more than rendering a simple tile. Larger ones (print preview) are given back at once.
/// </summary>
internal sealed class BitmapBuffers(WorkerConnection connection) : IDisposable
{
    private const int MaxIdle = 4;
    private const long LargestKept = 8L << 20;
    private const long Smallest = 1L << 20;

    private readonly Stack<BitmapBuffer> _idle = new();
    private readonly object _gate = new();
    private bool _disposed;

    /// <summary>A buffer of at least <paramref name="bytes"/> bytes.</summary>
    public BitmapBuffer Rent(long bytes)
    {
        BitmapBuffer? tooSmall = null;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_idle.TryPop(out var idle))
            {
                if (idle.Memory.Length >= bytes)
                {
                    return idle;
                }

                tooSmall = idle;
            }
        }

        if (tooSmall is not null)
        {
            Discard(tooSmall);
        }

        var memory = SharedMemory.Create(Math.Max(Smallest, bytes));
        try
        {
            return new BitmapBuffer(memory, memory.GrantTo(connection.Process.Handle, writable: true));
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or ObjectDisposedException)
        {
            memory.Dispose();
            throw new WorkerLostException(WorkerFailure.Crashed); // the process is gone: no handle can be given to it
        }
    }

    /// <summary>The worker is done with the buffer and nobody reads it any more.</summary>
    public void Return(BitmapBuffer buffer)
    {
        lock (_gate)
        {
            if (!_disposed && _idle.Count < MaxIdle && buffer.Memory.Length <= LargestKept)
            {
                _idle.Push(buffer);
                return;
            }
        }

        Discard(buffer);
    }

    private void Discard(BitmapBuffer buffer)
    {
        connection.Post(new ReleaseBufferRequest(buffer.WorkerHandle));
        buffer.Dispose();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            while (_idle.TryPop(out var buffer))
            {
                buffer.Dispose();
            }
        }
    }
}
