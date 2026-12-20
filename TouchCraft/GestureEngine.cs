namespace TouchCraft;

public struct GestureContact
{
    public int Id;
    public double X; // millimetres from the left edge of the touchpad
    public double Y; // millimetres from the top edge of the touchpad
}

public sealed class EngineFrame
{
    public List<GestureContact> Contacts { get; set; } = new List<GestureContact>();
    public double WidthMm { get; set; }
    public double HeightMm { get; set; }
    public long TimeMs { get; set; }
    public bool Button { get; set; }
}

public enum GestureEventKind
{
    Fired,
    Adjusted,
    Freeze,
}

public sealed class GestureEvent
{
    public GestureEventKind Kind { get; set; }
    public string Trigger { get; set; } = "";
    public int Steps { get; set; }
    public bool Frozen { get; set; }

    public override string ToString()
    {
        if (Kind == GestureEventKind.Adjusted) return "Adjusted " + Trigger + " x" + Steps;
        if (Kind == GestureEventKind.Freeze) return Frozen ? "Freeze(true)" : "Freeze(false)";
        return "Fired " + Trigger;
    }
}

/// <summary>
/// Pure, deterministic gesture recogniser. No Win32, WinForms or timer code lives here: each frame
/// carries finger positions in millimetres plus a monotonic timestamp, so the whole state machine can
/// be exercised with synthetic frames (see TouchCraft.Tests). One touch cycle only ever fires one
/// discrete trigger or owns one continuous control, which prevents overlapping bindings from cascading.
///
/// Portions are a C# port of the edge/corner logic in SumirSeth/touch's gestures.rs (MIT License,
/// Copyright (c) 2026 SumirSeth) and the three-finger pinch heuristics in EdgePad's Engine.cs
/// (MIT License, Copyright (c) 2026 lyfZhixing).
/// </summary>
public sealed class GestureEngine
{
    private readonly AppConfig _config;

    private bool _active;
    private bool _cancelled;
    private bool _frozen;
    private bool _edgeOff;
    private bool _cornerOff;
    private string _owner;
    private string _corner;
    private long _firstMs;
    private double _startX;
    private double _startY;
    private double _edgeLastPos;
    private double _carry;
    private readonly List<string> _edgeCandidates = new List<string>(4);

    private bool _pinchStarted;
    private bool _pinchOff;
    private bool _pinchFired;
    private bool _pinchLocked;
    private double _pinch0;
    private double _pinchCx;
    private double _pinchCy;
    private double _pinchMaxDrift;

    // Two-finger gesture state.
    private bool _twoStarted;
    private bool _twoOff;
    private bool _twoFired;
    private bool _twoTapOk;
    private bool _twoPinchLocked;
    private long _twoStartMs;
    private double _twoStartCx;
    private double _twoStartCy;
    private double _twoSpread0;
    private double _twoMaxDrift;

    public GestureEngine(AppConfig config)
    {
        if (config == null) throw new ArgumentNullException(nameof(config));
        _config = config.Clone();
    }

    public AppConfig Config => _config;

    public bool IsActive => _active;
    public bool IsFrozen => _frozen;

    /// <summary>Abort the current touch and release cursor freeze if held.</summary>
    public List<GestureEvent> Reset()
    {
        var ev = new List<GestureEvent>();
        ReleaseFreeze(ev);
        ResetState();
        return ev;
    }

    public List<GestureEvent> OnFrame(EngineFrame frame)
    {
        var ev = new List<GestureEvent>();
        if (frame == null) return ev;
        var contacts = frame.Contacts ?? new List<GestureContact>();
        int n = contacts.Count;

        // A two-finger tap is recognised on the first lift (two fingers rarely lift in the same report).
        if (_twoStarted && !_twoFired && _owner == null && n < 2) TryFireTwoTap(frame, ev);

        if (n == 0)
        {
            ReleaseFreeze(ev);
            ResetState();
            return ev;
        }

        if (!_config.Enabled)
        {
            ReleaseFreeze(ev);
            ResetState();
            return ev;
        }

        if (!_active)
        {
            _active = true;
            _firstMs = frame.TimeMs;
            if (n == 1)
            {
                var p = contacts[0];
                _startX = p.X;
                _startY = p.Y;
                _edgeCandidates.Clear();
                double w = _config.EdgeWidthMm;
                if (Bound("edge_right") && p.X >= frame.WidthMm - w) _edgeCandidates.Add("edge_right");
                if (Bound("edge_left") && p.X <= w) _edgeCandidates.Add("edge_left");
                if (Bound("edge_top") && p.Y <= w) _edgeCandidates.Add("edge_top");
                if (Bound("edge_bottom") && p.Y >= frame.HeightMm - w) _edgeCandidates.Add("edge_bottom");

                double cs = _config.CornerSizeMm;
                bool left = p.X <= cs;
                bool right = p.X >= frame.WidthMm - cs;
                bool top = p.Y <= cs;
                bool bottom = p.Y >= frame.HeightMm - cs;
                _corner = null;
                if (top && left) _corner = "corner_top_left";
                else if (top && right) _corner = "corner_top_right";
                else if (bottom && left) _corner = "corner_bottom_left";
                else if (bottom && right) _corner = "corner_bottom_right";
            }
        }

        if (frame.Button)
        {
            ReleaseFreeze(ev);
            _cancelled = true;
        }
        if (_cancelled) return ev;

        // One owner per touch cycle. A continuous edge keeps ownership only while exactly one finger
        // stays inside its band; anything else ends it and blocks new triggers until all fingers lift.
        if (_owner != null)
        {
            if (_owner.StartsWith("edge_", StringComparison.Ordinal))
            {
                if (n != 1 || !OnEdge(_owner, contacts[0], frame))
                {
                    ReleaseFreeze(ev);
                    _cancelled = true;
                    return ev;
                }
                double pos = EdgePos(_owner, contacts[0]);
                Adjust(_owner, pos - _edgeLastPos, ev);
                _edgeLastPos = pos;
            }
            return ev;
        }

        // Two-finger gestures. They start when exactly two fingers are down (possibly after one finger
        // landed first) and never restart mid-touch after a finger-count change.
        if (n == 2)
        {
            if (!_twoStarted && !_twoOff)
            {
                _twoStarted = true;
                _twoFired = false;
                _twoTapOk = true;
                _twoPinchLocked = false;
                _twoStartMs = frame.TimeMs;
                _twoStartCx = (contacts[0].X + contacts[1].X) / 2.0;
                _twoStartCy = (contacts[0].Y + contacts[1].Y) / 2.0;
                _twoSpread0 = Math.Sqrt(Sq(contacts[0].X - contacts[1].X) + Sq(contacts[0].Y - contacts[1].Y)) / 2.0;
                _twoMaxDrift = 0;
            }
            else if (_twoStarted && !_twoFired)
            {
                UpdateTwoFinger(contacts, frame, ev);
            }
            return ev;
        }
        if (_twoStarted)
        {
            _twoStarted = false;
            _twoOff = true;
        }
        if (n > 2) _twoOff = true;

        if (n != 1)
        {
            _edgeOff = true;
            _cornerOff = true;
            if (n != 3 && _pinchStarted) _pinchOff = true;
        }

        if (n == 1)
        {
            var p = contacts[0];
            double dx = p.X - _startX;
            double dy = p.Y - _startY;

            if (!_edgeOff)
            {
                _edgeCandidates.RemoveAll(id => !OnEdge(id, p, frame));
                foreach (var id in _edgeCandidates.ToArray())
                {
                    if (!OnEdge(id, p, frame)) continue;
                    bool vertical = id == "edge_left" || id == "edge_right";
                    double a = vertical ? dy : dx;
                    double b = vertical ? dx : dy;
                    // Engage after a small deliberate move; the 2:1 bias keeps diagonal movement from
                    // firing a vertical edge when the user is actually sliding horizontally.
                    if (Math.Abs(a) >= _config.DragThresholdMm && Math.Abs(a) > 2.0 * Math.Abs(b))
                    {
                        _owner = id;
                        _edgeLastPos = EdgePos(id, p);
                        if (_config.FreezeCursor)
                        {
                            _frozen = true;
                            ev.Add(new GestureEvent { Kind = GestureEventKind.Freeze, Trigger = id, Frozen = true });
                        }
                        Adjust(id, vertical ? -dy : dx, ev);
                        return ev;
                    }
                }
                if (_owner == null && Math.Sqrt(dx * dx + dy * dy) >= 6.0) _edgeOff = true;
            }

            if (_owner == null)
            {
                if (TryCardinalInward(p, dx, dy, frame, ev)) return ev;
                if (TryDiagonalInward(p, dx, dy, frame, ev)) return ev;
            }

            if (!_cornerOff && _corner != null)
            {
                double dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist > 1.5)
                {
                    _cornerOff = true;
                }
                else if (frame.TimeMs - _firstMs >= _config.CornerHoldMs)
                {
                    Fire(_corner, ev);
                }
            }
            return ev;
        }

        if (n == 3) UpdatePinch(contacts, ev);
        return ev;
    }

    private void TryFireTwoTap(EngineFrame f, List<GestureEvent> ev)
    {
        if (!_twoTapOk) return;
        if (f.TimeMs - _twoStartMs > _config.TwoTapMs) return;
        Fire("tap2", ev);
        if (_owner != null) _twoFired = true;
    }

    private void UpdateTwoFinger(List<GestureContact> c, EngineFrame f, List<GestureEvent> ev)
    {
        double cx = (c[0].X + c[1].X) / 2.0;
        double cy = (c[0].Y + c[1].Y) / 2.0;
        double spread = Math.Sqrt(Sq(c[0].X - c[1].X) + Sq(c[0].Y - c[1].Y)) / 2.0;
        double dx = cx - _twoStartCx;
        double dy = cy - _twoStartCy;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        double spreadDelta = Math.Abs(spread - _twoSpread0);
        long elapsed = f.TimeMs - _twoStartMs;

        if (_twoTapOk && (dist > _config.TwoTapSlopMm || spreadDelta > _config.TwoTapSlopMm * 0.75))
            _twoTapOk = false;

        // Hold: both fingers essentially still for the hold time.
        if (dist <= _config.TwoTapSlopMm && spreadDelta <= _config.TwoTapSlopMm * 0.75 && elapsed >= _config.TwoHoldMs)
        {
            Fire("hold2", ev);
            if (_owner != null) { _twoFired = true; return; }
        }

        // Pinch: same guard shape as the three-finger pinch (spread change dominates centroid travel).
        if (dist > _twoMaxDrift) _twoMaxDrift = dist;
        if (_twoMaxDrift >= _config.PinchMaxDriftMm) _twoPinchLocked = true;
        if (!_twoPinchLocked && _twoSpread0 > 2.0 && spreadDelta >= _config.PinchMinDeltaMm && dist <= spreadDelta * 0.9)
        {
            double ratio = spread / _twoSpread0;
            if (ratio <= _config.PinchInRatio && Bound("pinch2_in"))
            {
                Fire("pinch2_in", ev);
                if (_owner != null) { _twoFired = true; return; }
            }
            if (ratio >= _config.PinchOutRatio && Bound("pinch2_out"))
            {
                Fire("pinch2_out", ev);
                if (_owner != null) { _twoFired = true; return; }
            }
        }

        // Swipe: dominant centroid travel.
        double th = _config.TwoSwipeDistanceMm;
        string dir = null;
        if (Math.Abs(dx) >= th && Math.Abs(dx) > 1.4 * Math.Abs(dy)) dir = dx > 0 ? "swipe2_right" : "swipe2_left";
        else if (Math.Abs(dy) >= th && Math.Abs(dy) > 1.4 * Math.Abs(dx)) dir = dy > 0 ? "swipe2_down" : "swipe2_up";
        if (dir != null)
        {
            Fire(dir, ev);
            if (_owner != null) { _twoFired = true; }
        }
    }

    /// <summary>
    /// One-finger inward swipe from an edge. The start must lie inside that edge's strip and outside
    /// the two perpendicular edge strips, so an along-edge slide from a corner keeps its old meaning.
    /// </summary>
    private bool TryCardinalInward(GestureContact p, double dx, double dy, EngineFrame f, List<GestureEvent> ev)
    {
        double w = _config.EdgeWidthMm;
        double x = _startX, y = _startY;
        string id = null;
        double inward = 0, lateral = 0;
        if (x <= w && dx > 0 && y > w && y < f.HeightMm - w) { id = "inward_left"; inward = dx; lateral = dy; }
        else if (x >= f.WidthMm - w && dx < 0 && y > w && y < f.HeightMm - w) { id = "inward_right"; inward = -dx; lateral = dy; }
        else if (y <= w && dy > 0 && x > w && x < f.WidthMm - w) { id = "inward_top"; inward = dy; lateral = dx; }
        else if (y >= f.HeightMm - w && dy < 0 && x > w && x < f.WidthMm - w) { id = "inward_bottom"; inward = -dy; lateral = dx; }
        if (id == null) return false;
        if (inward < _config.InwardThresholdMm) return false;
        if (inward <= 1.5 * Math.Abs(lateral)) return false;
        return FireInward(id, ev);
    }

    /// <summary>One-finger diagonal inward swipe starting inside a corner zone, moving toward the centre.</summary>
    private bool TryDiagonalInward(GestureContact p, double dx, double dy, EngineFrame f, List<GestureEvent> ev)
    {
        if (_corner == null) return false;
        double ax, ay;
        switch (_corner)
        {
            case "corner_top_left": ax = dx; ay = dy; break;
            case "corner_top_right": ax = -dx; ay = dy; break;
            case "corner_bottom_left": ax = dx; ay = -dy; break;
            case "corner_bottom_right": ax = -dx; ay = -dy; break;
            default: return false;
        }
        if (ax <= 0 || ay <= 0) return false;
        double mn = Math.Min(ax, ay), mx = Math.Max(ax, ay);
        if (mn < _config.DragThresholdMm) return false;
        if (mx > 2.0 * mn) return false; // axis-dominant movement belongs to the along-edge gesture
        if (Math.Sqrt(ax * ax + ay * ay) < _config.DiagonalThresholdMm) return false;
        string id = "inward_" + _corner.Substring("corner_".Length);
        return FireInward(id, ev);
    }

    private bool FireInward(string id, List<GestureEvent> ev)
    {
        if (_owner != null || !Bound(id)) return false;
        _owner = id;
        ev.Add(new GestureEvent { Kind = GestureEventKind.Fired, Trigger = id });
        if (_config.FreezeCursor)
        {
            _frozen = true;
            ev.Add(new GestureEvent { Kind = GestureEventKind.Freeze, Trigger = id, Frozen = true });
        }
        return true;
    }

    private void UpdatePinch(List<GestureContact> c, List<GestureEvent> ev)
    {
        if (_pinchOff || _pinchFired || _owner != null) return;
        double cx = (c[0].X + c[1].X + c[2].X) / 3.0;
        double cy = (c[0].Y + c[1].Y + c[2].Y) / 3.0;
        double spread = (Math.Sqrt(Sq(c[0].X - cx) + Sq(c[0].Y - cy))
                       + Math.Sqrt(Sq(c[1].X - cx) + Sq(c[1].Y - cy))
                       + Math.Sqrt(Sq(c[2].X - cx) + Sq(c[2].Y - cy))) / 3.0;

        if (!_pinchStarted)
        {
            _pinchStarted = true;
            _pinch0 = spread;
            _pinchCx = cx;
            _pinchCy = cy;
            _pinchMaxDrift = 0;
            return;
        }

        if (_pinch0 <= 2.0) return;
        double ratio = spread / _pinch0;
        double delta = Math.Abs(spread - _pinch0);
        double drift = Math.Max(Math.Abs(cx - _pinchCx), Math.Abs(cy - _pinchCy));
        if (drift > _pinchMaxDrift) _pinchMaxDrift = drift;
        if (_pinchMaxDrift >= _config.PinchMaxDriftMm) _pinchLocked = true;
        if (_pinchLocked) return;

        // Pinch must dominate: enough absolute spread change, centroid nearly stationary, and the
        // centroid drift must be small relative to the spread change. Otherwise it is a three-finger
        // slide (left to the OS / future gestures) and must not fire a pinch.
        if (delta < _config.PinchMinDeltaMm) return;
        if (drift > delta * 0.9) return;

        if (ratio <= _config.PinchInRatio && Bound("pinch3_in"))
        {
            _pinchFired = true;
            Fire("pinch3_in", ev);
        }
        else if (ratio >= _config.PinchOutRatio && Bound("pinch3_out"))
        {
            _pinchFired = true;
            Fire("pinch3_out", ev);
        }
    }

    private static double Sq(double v) => v * v;

    private bool Bound(string id)
    {
        Binding b;
        return _config.Bindings.TryGetValue(id, out b) && b != null && !b.IsNone;
    }

    private void Fire(string id, List<GestureEvent> ev)
    {
        if (_owner != null) return;
        if (!Bound(id)) return;
        _owner = id;
        ev.Add(new GestureEvent { Kind = GestureEventKind.Fired, Trigger = id });
    }

    private void Adjust(string id, double amountMm, List<GestureEvent> ev)
    {
        Binding b;
        if (!_config.Bindings.TryGetValue(id, out b) || b == null || b.Type != "adjust") return;
        double step = b.StepMm;
        if (double.IsNaN(step) || step <= 0) return;
        _carry += amountMm / step;
        int steps = (int)_carry; // truncates toward zero
        _carry -= steps;
        if (steps != 0)
        {
            ev.Add(new GestureEvent
            {
                Kind = GestureEventKind.Adjusted,
                Trigger = id,
                Steps = b.Reverse ? -steps : steps,
            });
        }
    }

    private void ReleaseFreeze(List<GestureEvent> ev)
    {
        if (!_frozen) return;
        _frozen = false;
        ev.Add(new GestureEvent { Kind = GestureEventKind.Freeze, Frozen = false });
    }

    private void ResetState()
    {
        _active = false;
        _cancelled = false;
        _edgeOff = false;
        _cornerOff = false;
        _owner = null;
        _corner = null;
        _edgeCandidates.Clear();
        _carry = 0;
        _pinchStarted = false;
        _pinchOff = false;
        _pinchFired = false;
        _pinchLocked = false;
        _pinch0 = 0;
        _pinchMaxDrift = 0;
        _twoStarted = false;
        _twoOff = false;
        _twoFired = false;
        _twoTapOk = false;
        _twoPinchLocked = false;
        _twoStartMs = 0;
        _twoStartCx = 0;
        _twoStartCy = 0;
        _twoSpread0 = 0;
        _twoMaxDrift = 0;
    }

    private static double EdgePos(string id, GestureContact p)
        => (id == "edge_left" || id == "edge_right") ? -p.Y : p.X;

    private bool OnEdge(string id, GestureContact p, EngineFrame f)
    {
        double w = _config.EdgeWidthMm;
        switch (id)
        {
            case "edge_left": return p.X <= w;
            case "edge_right": return p.X >= f.WidthMm - w;
            case "edge_top": return p.Y <= w;
            default: return p.Y >= f.HeightMm - w;
        }
    }
}
