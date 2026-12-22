using DshUiClone.Core.Hmi.Contracts;

namespace DshUiClone.Core.Hmi.Bus;

/// <summary>
/// <see cref="IEventBus"/> 的默认进程内实现。
/// </summary>
public sealed class InMemoryEventBus : IEventBus
{
    private readonly object _gate = new();

    // 每个订阅条目：模式 + 回调。
    private readonly List<SubscriptionEntry> _subscriptions = new();

    // 已发布过的 topic（归一化后，去重），用于连接校验。
    private readonly HashSet<string> _publishedTopics = new(StringComparer.OrdinalIgnoreCase);

    public void Publish(string topic, IHmiData data)
    {
        var normalized = HmiContractHelper.NormalizeKey(topic);

        SubscriptionEntry[] snapshot;
        lock (_gate)
        {
            _publishedTopics.Add(normalized);
            snapshot = _subscriptions.ToArray();
        }

        foreach (var entry in snapshot)
        {
            if (TopicMatcher.Matches(entry.Pattern, normalized))
            {
                entry.Handler(normalized, data);
            }
        }
    }

    public IDisposable Subscribe(string pattern, Action<string, IHmiData> handler)
    {
        var normalized = HmiContractHelper.NormalizeKey(pattern);
        var entry = new SubscriptionEntry(normalized, handler);

        lock (_gate)
        {
            _subscriptions.Add(entry);
        }

        return new Unsubscriber(this, entry);
    }

    public IReadOnlyList<string> Subscriptions
    {
        get
        {
            lock (_gate)
            {
                return _subscriptions.Select(s => s.Pattern).ToList();
            }
        }
    }

    public IReadOnlyList<string> PublishedTopics
    {
        get
        {
            lock (_gate)
            {
                return _publishedTopics.ToList();
            }
        }
    }

    public IReadOnlyList<string> FindDanglingSubscriptions()
    {
        lock (_gate)
        {
            var dangling = new List<string>();
            foreach (var sub in _subscriptions)
            {
                // 存在「订阅模式」却没有任何已发布 topic 能匹配它 → 悬空。
                bool hasPublisher = _publishedTopics.Any(t => TopicMatcher.Matches(sub.Pattern, t));
                if (!hasPublisher)
                {
                    dangling.Add(sub.Pattern);
                }
            }
            return dangling;
        }
    }

    private void Remove(SubscriptionEntry entry)
    {
        lock (_gate)
        {
            _subscriptions.Remove(entry);
        }
    }

    private sealed record SubscriptionEntry(string Pattern, Action<string, IHmiData> Handler);

    private sealed class Unsubscriber : IDisposable
    {
        private readonly InMemoryEventBus _owner;
        private readonly SubscriptionEntry _entry;

        public Unsubscriber(InMemoryEventBus owner, SubscriptionEntry entry)
        {
            _owner = owner;
            _entry = entry;
        }

        public void Dispose() => _owner.Remove(_entry);
    }
}
