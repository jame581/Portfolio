namespace Portfolio.Services;

/// <summary>Where a fencer stands (0 to 1), how far into a lunge, and how fast they move.</summary>
public readonly record struct Pose(double X, double Lunge, double Velocity);

/// <summary>
/// The netcode behind the toy. The owner moves at once. Ten times a second a
/// snapshot goes out, and the other player only sees it after the lag.
/// </summary>
public sealed class FencerSim
{
    private const double SnapshotMs = 100;
    private const double LungeMs = 420;
    private const double DragSpeed = 1.1;
    private const double WalkSpeed = 0.6;
    private const double AutoLungeMs = 4200;

    private readonly record struct Snapshot(double Time, Pose Pose);

    private readonly List<Snapshot> _snapshots = new();
    private double? _target;
    private double _lungeStart = double.NegativeInfinity;
    private double _lastSnapshot = double.NegativeInfinity;
    private int _walk;
    private bool _used;

    public double LagMs { get; set; } = 240;
    public bool Smoothing { get; set; } = true;

    /// <summary>Reduced motion: stay still until somebody plays.</summary>
    public bool Calm { get; set; }

    public Pose Owner { get; private set; } = new(0.35, 0, 0);
    public Pose Remote { get; private set; } = new(0.35, 0, 0);

    public void MoveTo(double x)
    {
        if (double.IsNaN(x)) return;
        _target = Math.Clamp(x, 0, 1);
        _used = true;
    }

    public void Walk(int direction)
    {
        _walk = Math.Sign(direction);
        _target = null;
        _used = true;
    }

    public void Lunge(double nowMs)
    {
        _lungeStart = nowMs;
        _used = true;
    }

    public void Step(double nowMs, double dtSeconds)
    {
        if (!_used && !Calm) PlayAlone(nowMs);

        MoveOwner(nowMs, dtSeconds);

        if (nowMs - _lastSnapshot >= SnapshotMs)
        {
            _snapshots.Add(new(nowMs, Owner));
            _lastSnapshot = nowMs;
            if (_snapshots.Count > 40) _snapshots.RemoveAt(0);
        }

        Remote = SeenAt(nowMs - LagMs);
    }

    private void MoveOwner(double nowMs, double dt)
    {
        var x = Owner.X;
        if (_walk != 0)
            x += _walk * WalkSpeed * dt;
        else if (_target is { } target)
            x += Math.Clamp(target - x, -DragSpeed * dt, DragSpeed * dt);
        x = Math.Clamp(x, 0, 1);

        var progress = (nowMs - _lungeStart) / LungeMs;
        var lunge = progress is >= 0 and < 1 ? Math.Sin(progress * Math.PI) : 0;
        Owner = new(x, lunge, dt > 0 ? (x - Owner.X) / dt : 0);
    }

    private Pose SeenAt(double time)
    {
        // Smoothing waits one snapshot longer, so there are always two to blend.
        if (Smoothing) time -= SnapshotMs;

        var from = _snapshots[0];
        var to = from;
        foreach (var next in _snapshots)
        {
            to = next;
            if (next.Time > time) break;
            from = next;
        }

        if (!Smoothing || to.Time <= from.Time) return from.Pose;

        var blend = Math.Clamp((time - from.Time) / (to.Time - from.Time), 0, 1);
        return new(
            double.Lerp(from.Pose.X, to.Pose.X, blend),
            double.Lerp(from.Pose.Lunge, to.Pose.Lunge, blend),
            from.Pose.Velocity);
    }

    // Until somebody takes over, the fencer paces around and lunges now and then.
    private void PlayAlone(double nowMs)
    {
        _target = 0.5 + 0.3 * Math.Sin(nowMs / 1100) + 0.08 * Math.Sin(nowMs / 390);
        if (nowMs - _lungeStart > AutoLungeMs) _lungeStart = nowMs;
    }
}
