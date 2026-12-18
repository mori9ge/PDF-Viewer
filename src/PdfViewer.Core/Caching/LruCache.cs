namespace PdfViewer.Core.Caching;

/// <summary>
/// Thread-safe least-recently-used cache limited by a byte budget. Get, Add and eviction are O(1)
/// (dictionary + intrusive linked list). A single lock is enough: every operation is a few pointer
/// updates, so contention is negligible compared to rendering.
/// </summary>
public class LruCache<TKey, TValue>
    where TKey : notnull
{
    private readonly object _gate = new();
    private readonly Dictionary<TKey, LinkedListNode<Entry>> _map = new();
    private readonly LinkedList<Entry> _list = new(); // First = most recently used
    private readonly Action<TKey, TValue>? _onEvicted;
    private long _currentBytes;
    private long _hits;
    private long _misses;
    private long _evictions;

    public LruCache(long maxBytes, Action<TKey, TValue>? onEvicted = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        MaxBytes = maxBytes;
        _onEvicted = onEvicted;
    }

    public long MaxBytes { get; }

    public long CurrentBytes
    {
        get
        {
            lock (_gate)
            {
                return _currentBytes;
            }
        }
    }

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _map.Count;
            }
        }
    }

    public long Hits => Interlocked.Read(ref _hits);
    public long Misses => Interlocked.Read(ref _misses);
    public long Evictions => Interlocked.Read(ref _evictions);

    public double HitRate
    {
        get
        {
            var hits = Hits;
            var total = hits + Misses;
            return total == 0 ? 0 : (double)hits / total;
        }
    }

    /// <summary>Looks up a value and marks it as most recently used. Counts towards the hit rate.</summary>
    public bool TryGet(TKey key, out TValue value)
    {
        lock (_gate)
        {
            if (_map.TryGetValue(key, out var node))
            {
                _list.Remove(node);
                _list.AddFirst(node);
                _hits++;
                value = node.Value.Value;
                return true;
            }

            _misses++;
        }

        value = default!;
        return false;
    }

    /// <summary>Looks up a value without changing recency or statistics (used for fallback lookups).</summary>
    public bool TryPeek(TKey key, out TValue value)
    {
        lock (_gate)
        {
            if (_map.TryGetValue(key, out var node))
            {
                value = node.Value.Value;
                return true;
            }
        }

        value = default!;
        return false;
    }

    public bool Contains(TKey key)
    {
        lock (_gate)
        {
            return _map.ContainsKey(key);
        }
    }

    /// <summary>
    /// Adds or replaces a value. Evicts least recently used entries until the budget fits.
    /// Values larger than the whole budget are not stored. Returns whether the value was stored.
    /// </summary>
    public bool Add(TKey key, TValue value, long sizeInBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sizeInBytes);
        List<Entry>? evicted = null;
        bool stored;
        lock (_gate)
        {
            if (_map.TryGetValue(key, out var existing))
            {
                RemoveNode(existing);
            }

            stored = sizeInBytes <= MaxBytes;
            if (stored)
            {
                var node = _list.AddFirst(new Entry(key, value, sizeInBytes));
                _map[key] = node;
                _currentBytes += sizeInBytes;

                while (_currentBytes > MaxBytes && _list.Last is { } last)
                {
                    RemoveNode(last);
                    _evictions++;
                    (evicted ??= new List<Entry>()).Add(last.Value);
                }
            }
        }

        NotifyEvicted(evicted);
        return stored;
    }

    public bool Remove(TKey key)
    {
        lock (_gate)
        {
            if (_map.TryGetValue(key, out var node))
            {
                RemoveNode(node);
                return true;
            }
        }

        return false;
    }

    /// <summary>Removes all entries matching the predicate (e.g. all tiles of an old zoom level).</summary>
    public int RemoveWhere(Func<TKey, bool> predicate)
    {
        var removed = 0;
        lock (_gate)
        {
            var node = _list.First;
            while (node is not null)
            {
                var next = node.Next;
                if (predicate(node.Value.Key))
                {
                    RemoveNode(node);
                    removed++;
                }

                node = next;
            }
        }

        return removed;
    }

    public void Clear()
    {
        lock (_gate)
        {
            _map.Clear();
            _list.Clear();
            _currentBytes = 0;
        }
    }

    public void ResetStatistics()
    {
        Interlocked.Exchange(ref _hits, 0);
        Interlocked.Exchange(ref _misses, 0);
        Interlocked.Exchange(ref _evictions, 0);
    }

    /// <summary>Snapshot of keys from most to least recently used (diagnostics and tests).</summary>
    public IReadOnlyList<TKey> GetKeysByRecency()
    {
        lock (_gate)
        {
            return _list.Select(e => e.Key).ToList();
        }
    }

    private void RemoveNode(LinkedListNode<Entry> node)
    {
        _list.Remove(node);
        _map.Remove(node.Value.Key);
        _currentBytes -= node.Value.Size;
    }

    private void NotifyEvicted(List<Entry>? evicted)
    {
        if (evicted is null || _onEvicted is null)
        {
            return;
        }

        foreach (var e in evicted)
        {
            _onEvicted(e.Key, e.Value);
        }
    }

    private readonly record struct Entry(TKey Key, TValue Value, long Size);
}
