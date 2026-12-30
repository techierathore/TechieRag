namespace TechieRag.Terminals.Pty;

/// <summary>
/// Input waiting for a terminal whose writes block (a Windows pipe): a bounded queue drained by one thread that holds
/// no lock while it delivers. Agent input carries its approval check and is asked again right before delivery; the
/// owner taking over discards it (REQ-NFR-008, REQ-FN-078).
/// </summary>
internal sealed class InputOutbox : IDisposable
{
    private readonly int limit;
    private readonly Action<byte[]> deliver;
    private readonly Queue<Chunk> queue = new();
    private readonly SemaphoreSlim ready = new(0);
    private int queued;
    private bool closed;

    /// <summary>Initializes a new instance of the <see cref="InputOutbox"/> class and starts its delivery thread.</summary>
    /// <param name="limit">Most bytes waiting at once.</param>
    /// <param name="deliver">Writes one chunk, blocking; runs on the delivery thread only.</param>
    /// <param name="name">The thread's name.</param>
    public InputOutbox(int limit, Action<byte[]> deliver, string name)
    {
        this.limit = limit;
        this.deliver = deliver;
        new Thread(Run) { IsBackground = true, Name = name }.Start();
    }

    /// <summary>Takes as much of the bytes as there is room for.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="agent">Agent input's approval check, asked right before delivery and told what was delivered; null
    /// for owner input.</param>
    /// <returns>How many bytes were taken.</returns>
    public int TryEnqueue(ReadOnlySpan<byte> data, IAgentDelivery? agent)
    {
        lock (queue)
        {
            if (closed)
            {
                throw new ObjectDisposedException(nameof(InputOutbox), "The terminal is closed.");
            }

            var taken = Math.Min(data.Length, limit - queued);
            if (taken <= 0)
            {
                return 0;
            }

            queue.Enqueue(new Chunk(data[..taken].ToArray(), agent));
            queued += taken;
            ready.Release();
            return taken;
        }
    }

    /// <summary>Drops the agent input still waiting; owner input stays in order.</summary>
    public void DiscardAgentInput()
    {
        lock (queue)
        {
            var kept = queue.Where(chunk => chunk.Agent is null).ToList();
            queue.Clear();
            queued = 0;
            foreach (var chunk in kept)
            {
                queue.Enqueue(chunk);
                queued += chunk.Data.Length;
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (queue)
        {
            closed = true;
            queue.Clear();
            queued = 0;
        }

        ready.Release();
    }

    private void Run()
    {
        try
        {
            while (true)
            {
                ready.Wait();
                Chunk chunk;
                lock (queue)
                {
                    if (closed)
                    {
                        return;
                    }

                    if (queue.Count == 0)
                    {
                        continue;
                    }

                    chunk = queue.Dequeue();
                    queued -= chunk.Data.Length;
                }

                // Agent input is asked again right before it goes: stale input is dropped, never delivered.
                if (chunk.Agent is { } agent && !agent.StillApproved())
                {
                    continue;
                }

                deliver(chunk.Data);
                chunk.Agent?.Delivered(chunk.Data.Length);
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // The terminal closed.
        }
    }

    private sealed record Chunk(byte[] Data, IAgentDelivery? Agent);
}
