using System.Threading.Channels;

namespace CoreWeb.Realtime;

// One live notification. Id is a monotonically increasing number so a reconnecting browser
// can say "I last saw #41" (the Last-Event-ID header) and get #42.. replayed.
public sealed record Notification(long Id, string Type, string Title, string Body, DateTimeOffset At);

// The seam between "something happened" and "push it to connected browsers".
//
// THIS POC: InMemoryNotificationBus — works for ONE CoreWeb process only.
// PRODUCTION (4 servers behind the load balancer): a user's SSE connection is pinned to one
// server, but the event may happen on another. Implement this interface on top of a backplane
// (Redis pub/sub or Streams, Postgres LISTEN/NOTIFY, SQL Server, a message queue): Publish()
// sends to the backplane; every server subscribes to the backplane and fans the message out to
// ITS OWN local subscribers exactly as FanOut() does below. Ids must then come from the
// backplane (e.g. Redis INCR / Stream id) so they are globally ordered across servers.
public interface INotificationBus
{
    Notification Publish(string type, string title, string body);

    // A per-connection queue. Dispose it when the connection ends.
    NotificationSubscription Subscribe();

    // Recent notifications newer than lastId (for Last-Event-ID replay after a reconnect).
    IReadOnlyList<Notification> Since(long lastId);

    long LatestId { get; }
    int ConnectionCount { get; }
}

public sealed class NotificationSubscription : IDisposable
{
    private readonly Action _onDispose;
    internal NotificationSubscription(ChannelReader<Notification> reader, Action onDispose)
    {
        Reader = reader;
        _onDispose = onDispose;
    }

    public ChannelReader<Notification> Reader { get; }
    public void Dispose() => _onDispose();
}

public sealed class InMemoryNotificationBus : INotificationBus
{
    private const int ReplaySize = 200;      // how far back a reconnecting client can catch up
    private const int PerClientQueue = 100;  // a slow client drops its OLDEST items, never blocks others

    private readonly object _gate = new();
    private readonly Queue<Notification> _recent = new();
    private readonly HashSet<Channel<Notification>> _subscribers = new();
    private long _lastId;

    public long LatestId { get { lock (_gate) return _lastId; } }
    public int ConnectionCount { get { lock (_gate) return _subscribers.Count; } }

    public Notification Publish(string type, string title, string body)
    {
        lock (_gate)
        {
            var n = new Notification(++_lastId, type, title, body, DateTimeOffset.UtcNow);
            _recent.Enqueue(n);
            if (_recent.Count > ReplaySize) _recent.Dequeue();
            FanOut(n);
            return n;
        }
    }

    // Local fan-out. Bounded + DropOldest => TryWrite never blocks, so one stuck browser can
    // never slow down publishing for everyone else, and its memory use is capped.
    private void FanOut(Notification n)
    {
        foreach (var ch in _subscribers) ch.Writer.TryWrite(n);
    }

    public NotificationSubscription Subscribe()
    {
        var ch = Channel.CreateBounded<Notification>(new BoundedChannelOptions(PerClientQueue)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });
        lock (_gate) _subscribers.Add(ch);

        return new NotificationSubscription(ch.Reader, () =>
        {
            lock (_gate) _subscribers.Remove(ch);
            ch.Writer.TryComplete();
        });
    }

    public IReadOnlyList<Notification> Since(long lastId)
    {
        lock (_gate) return _recent.Where(n => n.Id > lastId).ToList();
    }
}
