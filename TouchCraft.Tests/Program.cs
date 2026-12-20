using System.Text;
using System.Text.Json;
using TouchCraft;

internal static class Program
{
    private static int _pass;
    private static int _fail;
    private static readonly List<string> Failures = new List<string>();

    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok) { _pass++; }
        else
        {
            _fail++;
            Failures.Add(name + (string.IsNullOrEmpty(detail) ? "" : " :: " + detail));
            Console.WriteLine("  [FAIL] " + name + (string.IsNullOrEmpty(detail) ? "" : " :: " + detail));
        }
    }

    private static EngineFrame F(long t, params (int id, double x, double y)[] pts)
    {
        var f = new EngineFrame { WidthMm = 120, HeightMm = 75, TimeMs = t };
        foreach (var p in pts) f.Contacts.Add(new GestureContact { Id = p.id, X = p.x, Y = p.y });
        return f;
    }

    private static (int, double, double)[] Triple(double cx, double cy, double radius)
    {
        var list = new (int, double, double)[3];
        for (int i = 0; i < 3; i++)
        {
            double a = Math.PI * 2 * i / 3;
            list[i] = (i + 1, cx + radius * Math.Cos(a), cy + radius * Math.Sin(a));
        }
        return list;
    }

    private static string Dump(IEnumerable<GestureEvent> evs) => string.Join(", ", evs.Select(e => e.ToString()));
    private static bool HasAdj(IEnumerable<GestureEvent> evs, string trigger, int steps)
        => evs.Any(e => e.Kind == GestureEventKind.Adjusted && e.Trigger == trigger && e.Steps == steps);
    private static bool HasFire(IEnumerable<GestureEvent> evs, string trigger)
        => evs.Any(e => e.Kind == GestureEventKind.Fired && e.Trigger == trigger);
    private static bool HasFreeze(IEnumerable<GestureEvent> evs, bool on)
        => evs.Any(e => e.Kind == GestureEventKind.Freeze && e.Frozen == on);

    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        TestDefaultsAndJson();
        TestLeftEdgeVolume();
        TestRightEdgeBrightnessAndReverse();
        TestTopEdgeSeekAndBottom();
        TestCornerHold();
        TestCornerSlideDoesNotHold();
        TestThreeFingerPinch();
        TestPinchGuards();
        TestInwardCardinalAndDiagonal();
        TestTwoFingerGestures();
        TestClickCancelsAndReleasesFreeze();
        TestDisabledConfig();
        TestHotkeyParsing();
        TestConfigStoreRoundTrip();

        Console.WriteLine();
        Console.WriteLine(_fail == 0 ? $"ALL PASS ({_pass} checks)" : $"{_pass} passed, {_fail} failed");
        foreach (var f in Failures) Console.WriteLine("  failed: " + f);
        return _fail == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------

    private static void TestDefaultsAndJson()
    {
        Console.WriteLine("== defaults & JSON ==");
        var c = AppConfig.CreateDefault();
        c.Normalize();
        Check("10 trigger bindings", c.Bindings.Count >= 10, c.Bindings.Count.ToString());
        Check("left edge volume", c.Bindings["edge_left"].Type == "adjust" && c.Bindings["edge_left"].Target == "volume" && c.Bindings["edge_left"].Amount == 2);
        Check("right edge brightness", c.Bindings["edge_right"].Type == "adjust" && c.Bindings["edge_right"].Target == "brightness");
        Check("top edge seek", c.Bindings["edge_top"].Type == "adjust" && c.Bindings["edge_top"].Target == "seek");
        Check("bottom edge snaps windows", c.Bindings["edge_bottom"].Type == "adjust" && c.Bindings["edge_bottom"].Target == "custom"
                                         && c.Bindings["edge_bottom"].Up == "win+right" && c.Bindings["edge_bottom"].Down == "win+left");
        Check("top-left corner play/pause", c.Bindings["corner_top_left"].Type == "preset" && c.Bindings["corner_top_left"].Name == "play_pause");
        Check("top-right corner mute", c.Bindings["corner_top_right"].Name == "mute");
        Check("bottom-right corner none", c.Bindings["corner_bottom_right"].IsNone);
        Check("pinch in screenshot", c.Bindings["pinch3_in"].Type == "preset" && c.Bindings["pinch3_in"].Name == "screenshot");
        Check("pinch out opens File Explorer", c.Bindings["pinch3_out"].Name == "file_explorer");
        Check("edge width 6mm", c.EdgeWidthMm == 6.0 && c.CornerHoldMs == 450 && c.PadWidthMm == 120 && c.PadHeightMm == 75);
        Check("26 trigger bindings", c.Bindings.Count >= 26, c.Bindings.Count.ToString());
        Check("inward defaults", c.Bindings["inward_left"].Name == "prev_desktop" && c.Bindings["inward_right"].Name == "notifications"
                                 && c.Bindings["inward_top"].Name == "task_view" && c.Bindings["inward_bottom"].Name == "show_desktop"
                                 && c.Bindings["inward_top_left"].Name == "window_left" && c.Bindings["inward_top_right"].Name == "window_right"
                                 && c.Bindings["inward_bottom_left"].Name == "snap_layouts" && c.Bindings["inward_bottom_right"].Name == "task_manager");
        Check("two-finger defaults", c.Bindings["tap2"].Name == "right_click" && c.Bindings["hold2"].Name == "clipboard"
                                    && c.Bindings["swipe2_up"].IsNone && c.Bindings["swipe2_down"].IsNone
                                    && c.Bindings["swipe2_left"].IsNone && c.Bindings["swipe2_right"].IsNone
                                    && c.Bindings["pinch2_in"].Name == "zoom_out" && c.Bindings["pinch2_out"].Name == "zoom_in");
        Check("new thresholds + takeover default", c.InwardThresholdMm == 8.0 && c.DiagonalThresholdMm == 10.0 && c.TwoSwipeDistanceMm == 12.0
                                                  && c.TwoTapMs == 300 && c.TwoHoldMs == 500 && c.TakeoverSystemGestures && c.StartMinimized);

        string json = JsonSerializer.Serialize(c, ConfigStore.JsonOptions);
        Check("json uses snake_case", json.Contains("\"edge_width_mm\"") && json.Contains("\"pad_width_mm\"") && json.Contains("\"edge_left\""), json.Substring(0, Math.Min(160, json.Length)));
        Check("json contains new fields", json.Contains("\"takeover_system_gestures\"") && json.Contains("\"start_minimized\"") && json.Contains("\"inward_threshold_mm\"") && json.Contains("\"inward_left\"") && json.Contains("\"tap2\""));
        Check("json keeps Chinese readable", json.Contains("\"type\": \"preset\""));
        var back = JsonSerializer.Deserialize<AppConfig>(json, ConfigStore.JsonOptions);
        back.Normalize();
        Check("roundtrip edge_left", back.Bindings["edge_left"].Target == "volume" && back.Bindings["edge_left"].StepMm == 2.5 && back.Bindings["edge_left"].Amount == 2);
        Check("roundtrip pinch", back.Bindings["pinch3_in"].Name == "screenshot");
        Check("roundtrip new bindings", back.Bindings["tap2"].Name == "right_click" && back.Bindings["inward_top"].Name == "task_view" && back.TakeoverSystemGestures);

        // Partial / sloppy input must be repaired, not crash.
        var partial = JsonSerializer.Deserialize<AppConfig>("{ \"edge_width_mm\": 999, \"bindings\": { \"edge_left\": { \"type\": \"adjust\", \"target\": \"brightness\", \"step_mm\": 0, \"amount\": -3 } } }", ConfigStore.JsonOptions);
        partial.Normalize();
        Check("normalize clamps edge width", partial.EdgeWidthMm == 25, partial.EdgeWidthMm.ToString());
        Check("normalize repairs adjust step/amount", partial.Bindings["edge_left"].StepMm == 2.5 && partial.Bindings["edge_left"].Amount == 1, partial.Bindings["edge_left"].StepMm + "/" + partial.Bindings["edge_left"].Amount);
        Check("normalize fills missing triggers with defaults", partial.Bindings.ContainsKey("pinch3_out") && partial.Bindings["pinch3_out"].Name == "file_explorer"
                                                                && partial.Bindings["hold2"].Name == "clipboard");
        var weird = JsonSerializer.Deserialize<AppConfig>("{ \"bindings\": { \"edge_left\": { \"type\": \"explode\" }, \"edge_right\": null } }", ConfigStore.JsonOptions);
        weird.Normalize();
        Check("normalize unknown action type -> none", weird.Bindings["edge_left"].IsNone);
        Check("normalize null binding -> none", weird.Bindings["edge_right"] != null && weird.Bindings["edge_right"].IsNone);
    }

    private static void TestLeftEdgeVolume()
    {
        Console.WriteLine("== left edge volume slide ==");
        var eng = new GestureEngine(AppConfig.CreateDefault());
        var e0 = eng.OnFrame(F(0, (1, 2, 40)));
        Check("start: no event", e0.Count == 0, Dump(e0));
        var e1 = eng.OnFrame(F(8, (1, 2, 38)));
        Check("2mm movement does not engage yet", e1.Count == 0, Dump(e1));
        var e2 = eng.OnFrame(F(16, (1, 2, 37)));
        Check("3mm upward engages edge_left + freezes cursor", HasFreeze(e2, true) && HasAdj(e2, "edge_left", 1), Dump(e2));
        var e3 = eng.OnFrame(F(24, (1, 2, 32)));
        Check("continuing up accumulates 3 volume steps total", HasAdj(e3, "edge_left", 2), Dump(e3));
        var e4 = eng.OnFrame(F(32, (1, 2, 29)));
        // pos went from -32 to -29: delta -3mm (finger moved UP 3mm), carry .4 + 1.2 = 1.6 -> 1 step, carry .6
        Check("another 3mm up -> +1", HasAdj(e4, "edge_left", 1), Dump(e4));

        // Moving down reverses the sign.
        var e5 = eng.OnFrame(F(40, (1, 2, 38)));
        // amount = -(38-40) = 2mm; carry .6 + .8 = 1.4 -> 1 step; wait: pos = -38, last = -29 -> delta -9mm -> carry 0.6 - 3.6 = -3.0 -> -3 steps
        Check("sliding down produces negative steps", e5.Any(e => e.Kind == GestureEventKind.Adjusted && e.Trigger == "edge_left" && e.Steps < 0), Dump(e5));

        var e6 = eng.OnFrame(F(48, (1, 30, 38)));
        Check("leaving the edge band ends gesture and unfreezes", HasFreeze(e6, false) && !e6.Any(e => e.Kind == GestureEventKind.Adjusted), Dump(e6));
        var e7 = eng.OnFrame(F(56, (1, 30, 20)));
        Check("rest of the same touch is ignored", e7.Count == 0, Dump(e7));
        var e8 = eng.OnFrame(F(64));
        Check("lift resets cleanly", e8.Count == 0, Dump(e8));
        // A fresh touch in the middle must not do anything.
        eng.OnFrame(F(80, (1, 60, 40)));
        var e9 = eng.OnFrame(F(88, (1, 60, 20)));
        Check("middle slide is not an edge gesture", e9.Count == 0, Dump(e9));
    }

    private static void TestRightEdgeBrightnessAndReverse()
    {
        Console.WriteLine("== right edge brightness (and Reverse) ==");
        var eng = new GestureEngine(AppConfig.CreateDefault());
        eng.OnFrame(F(0, (1, 118, 40)));
        var e = eng.OnFrame(F(8, (1, 118, 35)));
        Check("right edge, 5mm up -> 2 brightness notches", HasAdj(e, "edge_right", 2) && HasFreeze(e, true), Dump(e));

        var cfg = AppConfig.CreateDefault();
        cfg.Bindings["edge_right"] = Binding.Adjust("brightness", 2.5, 4);
        cfg.Bindings["edge_right"].Reverse = true;
        var rev = new GestureEngine(cfg);
        rev.OnFrame(F(0, (1, 118, 40)));
        var er = rev.OnFrame(F(8, (1, 118, 35)));
        Check("Reverse flips the sign", HasAdj(er, "edge_right", -2), Dump(er));

        // A horizontal slide that starts in the right band must not engage the vertical edge.
        var eng2 = new GestureEngine(AppConfig.CreateDefault());
        eng2.OnFrame(F(0, (1, 118, 40)));
        var eh = eng2.OnFrame(F(8, (1, 112, 40))); // dx -6, dy 0
        Check("horizontal move inside right edge does not fire", !eh.Any(x => x.Kind == GestureEventKind.Adjusted), Dump(eh));
    }

    private static void TestTopEdgeSeekAndBottom()
    {
        Console.WriteLine("== top edge seek & bottom edge ==");
        var eng = new GestureEngine(AppConfig.CreateDefault());
        eng.OnFrame(F(0, (1, 60, 2)));
        var e1 = eng.OnFrame(F(8, (1, 64, 2)));
        Check("top edge: 4mm right -> +1 seek notch", HasAdj(e1, "edge_top", 1), Dump(e1));
        var e2 = eng.OnFrame(F(16, (1, 58, 2)));
        Check("top edge: sliding left -> negative step", e2.Any(x => x.Kind == GestureEventKind.Adjusted && x.Trigger == "edge_top" && x.Steps == -1), Dump(e2));

        // Default bottom edge is unbound.
        var eng2 = new GestureEngine(AppConfig.CreateDefault());
        eng2.OnFrame(F(0, (1, 60, 74)));
        var eb = eng2.OnFrame(F(8, (1, 68, 74)));
        Check("bottom edge snaps window right by default", HasAdj(eb, "edge_bottom", 3), Dump(eb));

        var cfg = AppConfig.CreateDefault();
        cfg.Bindings["edge_bottom"] = Binding.Adjust("volume", 2.5, 1);
        var eng3 = new GestureEngine(cfg);
        eng3.OnFrame(F(0, (1, 60, 74)));
        var eb2 = eng3.OnFrame(F(8, (1, 63, 74)));
        Check("bottom edge can be bound", HasAdj(eb2, "edge_bottom", 1), Dump(eb2));

        // Growing from 1 finger to 2 cancels an active edge gesture.
        var eng4 = new GestureEngine(AppConfig.CreateDefault());
        eng4.OnFrame(F(0, (1, 2, 40)));
        var f1 = eng4.OnFrame(F(8, (1, 2, 35)));
        var f2 = eng4.OnFrame(F(16, (1, 2, 34), (2, 60, 40)));
        Check("second finger cancels edge and unfreezes", HasFreeze(f1, true) && HasFreeze(f2, false), Dump(f1) + " | " + Dump(f2));
        var f3 = eng4.OnFrame(F(24, (1, 2, 30)));
        Check("no edge after finger count changed", f3.Count == 0, Dump(f3));
    }

    private static void TestCornerHold()
    {
        Console.WriteLine("== corner hold ==");
        var eng = new GestureEngine(AppConfig.CreateDefault());
        var a = eng.OnFrame(F(1000, (1, 2, 2)));
        var b = eng.OnFrame(F(1300, (1, 2.5, 2.5)));
        Check("before hold time: nothing", a.Count == 0 && b.Count == 0, Dump(b));
        var c = eng.OnFrame(F(1450, (1, 2.2, 2.2)));
        Check("450ms still hold in top-left corner -> Fired corner_top_left", HasFire(c, "corner_top_left"), Dump(c));
        var d = eng.OnFrame(F(1600, (1, 2.1, 2.1)));
        Check("holding longer does not fire twice", d.Count == 0, Dump(d));
        eng.OnFrame(F(1700));

        // Moving beyond tolerance before the timer expires cancels the hold.
        var eng2 = new GestureEngine(AppConfig.CreateDefault());
        eng2.OnFrame(F(2000, (1, 2, 2)));
        eng2.OnFrame(F(2100, (1, 4.5, 2)));  // moved 2.5mm; dx 2.5 < engage threshold 3 so no edge either
        var g = eng2.OnFrame(F(2600, (1, 4.5, 2)));
        Check("moved corner -> no hold fire", !HasFire(g, "corner_top_left") && g.Count == 0, Dump(g));

        // Two fingers do not fire a one-finger corner hold.
        var cornerCfg = AppConfig.CreateDefault();
        cornerCfg.Bindings["hold2"] = Binding.None();
        var eng3 = new GestureEngine(cornerCfg);
        eng3.OnFrame(F(0, (1, 2, 2), (2, 20, 20)));
        var h = eng3.OnFrame(F(700, (1, 2, 2), (2, 20, 20)));
        Check("two fingers in corner do not fire hold", h.Count == 0, Dump(h));

        // Top-right default -> mute; bottom-left -> prev track.
        var eng4 = new GestureEngine(AppConfig.CreateDefault());
        eng4.OnFrame(F(0, (1, 118, 2)));
        var tr = eng4.OnFrame(F(500, (1, 118, 2)));
        Check("top-right corner fires", HasFire(tr, "corner_top_right"), Dump(tr));
        var eng5 = new GestureEngine(AppConfig.CreateDefault());
        eng5.OnFrame(F(0, (1, 2, 73)));
        var bl = eng5.OnFrame(F(500, (1, 2, 73)));
        Check("bottom-left corner fires", HasFire(bl, "corner_bottom_left"), Dump(bl));
    }

    private static void TestCornerSlideDoesNotHold()
    {
        Console.WriteLine("== corner start sliding along edge ==");
        var eng = new GestureEngine(AppConfig.CreateDefault());
        eng.OnFrame(F(0, (1, 1, 1)));
        var e = eng.OnFrame(F(8, (1, 1, 4.5)));
        Check("slide down from top-left corner engages left edge (volume down)", HasAdj(e, "edge_left", -1) && HasFreeze(e, true), Dump(e));
        Check("corner hold does not fire while sliding", !HasFire(e, "corner_top_left"), Dump(e));
        var f = eng.OnFrame(F(1000, (1, 1, 4.6)));
        Check("still on edge after 1s -> no corner fire", !HasFire(f, "corner_top_left"), Dump(f));

        // Slide right along the top edge from the same corner -> top edge seek.
        var eng2 = new GestureEngine(AppConfig.CreateDefault());
        eng2.OnFrame(F(0, (1, 1, 1)));
        var r = eng2.OnFrame(F(8, (1, 5, 1)));
        Check("slide right from top-left engages top edge seek", HasAdj(r, "edge_top", 1), Dump(r));

        // Diagonal move must not pick either edge.
        var eng3 = new GestureEngine(AppConfig.CreateDefault());
        eng3.OnFrame(F(0, (1, 2, 2)));
        var d = eng3.OnFrame(F(8, (1, 5, 5)));
        Check("diagonal 3mm/3mm does not engage an edge", !d.Any(x => x.Kind == GestureEventKind.Adjusted), Dump(d));
    }

    private static void TestThreeFingerPinch()
    {
        Console.WriteLine("== three-finger pinch ==");
        var eng = new GestureEngine(AppConfig.CreateDefault());
        var e0 = eng.OnFrame(F(0, Triple(60, 40, 10)));
        Check("first 3-finger frame only arms pinch", e0.Count == 0, Dump(e0));
        var e1 = eng.OnFrame(F(8, Triple(60, 40, 7.5)));
        Check("spread 10 -> 7.5mm fires pinch3_in", HasFire(e1, "pinch3_in"), Dump(e1));
        var e2 = eng.OnFrame(F(16, Triple(60, 40, 6)));
        Check("second pinch in the same touch is ignored", e2.Count == 0, Dump(e2));
        eng.OnFrame(F(24));

        // Default pinch3_out opens File Explorer.
        var eng2 = new GestureEngine(AppConfig.CreateDefault());
        eng2.OnFrame(F(0, Triple(60, 40, 10)));
        var o1 = eng2.OnFrame(F(8, Triple(60, 40, 13)));
        Check("pinch out fires pinch3_out by default", HasFire(o1, "pinch3_out"), Dump(o1));

        var cfg = AppConfig.CreateDefault();
        cfg.Bindings["pinch3_out"] = Binding.Preset("task_view");
        var eng3 = new GestureEngine(cfg);
        eng3.OnFrame(F(0, Triple(60, 40, 10)));
        var o2 = eng3.OnFrame(F(8, Triple(60, 40, 15)));
        Check("bound pinch out fires", HasFire(o2, "pinch3_out"), Dump(o2));

        // Re-arming requires lifting all fingers.
        eng3.OnFrame(F(16)); // all up
        var o3 = eng3.OnFrame(F(24, Triple(60, 40, 10)));
        Check("re-armed after full lift: first frame quiet", o3.Count == 0, Dump(o3));
        var o4 = eng3.OnFrame(F(32, Triple(60, 40, 12.5)));
        Check("pinch out fires again on a new touch", HasFire(o4, "pinch3_out"), Dump(o4));
    }

    private static void TestPinchGuards()
    {
        Console.WriteLine("== pinch guards ==");
        // Pure translation must never be a pinch.
        var eng = new GestureEngine(AppConfig.CreateDefault());
        eng.OnFrame(F(0, Triple(60, 40, 10)));
        var t1 = eng.OnFrame(F(8, Triple(62, 40, 10)));
        var t2 = eng.OnFrame(F(16, Triple(66, 40, 10)));
        Check("three-finger translation produces no pinch", t1.Count == 0 && t2.Count == 0, Dump(t1) + Dump(t2));

        // If the touch drifts far enough to look like a three-finger slide, pinch is locked for this touch.
        var eng2 = new GestureEngine(AppConfig.CreateDefault());
        eng2.OnFrame(F(0, Triple(60, 40, 10)));
        var a = eng2.OnFrame(F(8, Triple(65, 40, 10)));
        var b = eng2.OnFrame(F(16, Triple(65, 40, 7)));
        Check("drifting touch locks pinch even when it later shrinks", a.Count == 0 && b.Count == 0, Dump(a) + Dump(b));

        // Finger count change blocks pinch for the rest of the touch.
        var eng3 = new GestureEngine(AppConfig.CreateDefault());
        eng3.OnFrame(F(0, Triple(60, 40, 10)));
        eng3.OnFrame(F(8, Triple(60, 40, 10))); // still 3 (sanity)
        var four = eng3.OnFrame(F(16, (1, 50, 40), (2, 70, 40), (3, 60, 49), (4, 60, 31)));
        Check("4 fingers produce no pinch", four.Count == 0, Dump(four));
        var back3 = eng3.OnFrame(F(24, Triple(60, 40, 6)));
        Check("pinch after 3->4->3 is disabled", back3.Count == 0, Dump(back3));

        // Two fingers pinching is an OS zoom, not our gesture.
        var eng4 = new GestureEngine(AppConfig.CreateDefault());
        eng4.OnFrame(F(0, (1, 50, 40), (2, 70, 40)));
        var two = eng4.OnFrame(F(8, (1, 53, 40), (2, 67, 40)));
        Check("two fingers do not fire pinch3", !two.Any(e => e.Trigger != null && e.Trigger.StartsWith("pinch3")), Dump(two));

        // A pinch with modest centroid drift still fires when the spread change dominates.
        var eng5 = new GestureEngine(AppConfig.CreateDefault());
        eng5.OnFrame(F(0, Triple(60, 40, 10)));
        var ok = eng5.OnFrame(F(8, Triple(61, 40, 6.5)));
        Check("1mm drift with 3.5mm shrink fires pinch3_in", HasFire(ok, "pinch3_in"), Dump(ok));
    }

    private static void TestInwardCardinalAndDiagonal()
    {
        Console.WriteLine("== one-finger inward swipes ==");
        var eng = new GestureEngine(AppConfig.CreateDefault());
        eng.OnFrame(F(0, (1, 2, 40)));
        var a = eng.OnFrame(F(8, (1, 4, 40)));
        Check("inward left: 2mm does nothing", a.Count == 0, Dump(a));
        var b = eng.OnFrame(F(16, (1, 10, 40)));
        Check("inward left: 8mm right fires inward_left", HasFire(b, "inward_left") && HasFreeze(b, true), Dump(b));
        Check("inward left is not the along-edge volume gesture", !b.Any(e => e.Kind == GestureEventKind.Adjusted), Dump(b));
        var c = eng.OnFrame(F(24, (1, 20, 40)));
        Check("inward left fires only once per touch", c.Count == 0, Dump(c));
        var d = eng.OnFrame(F(32));
        Check("lift after inward releases freeze", HasFreeze(d, false), Dump(d));

        var right = new GestureEngine(AppConfig.CreateDefault());
        right.OnFrame(F(0, (1, 118, 40)));
        var er = right.OnFrame(F(8, (1, 110, 40)));
        Check("inward right fires", HasFire(er, "inward_right"), Dump(er));

        var top = new GestureEngine(AppConfig.CreateDefault());
        top.OnFrame(F(0, (1, 60, 2)));
        var et = top.OnFrame(F(8, (1, 60, 10)));
        Check("inward top fires", HasFire(et, "inward_top"), Dump(et));

        var bottom = new GestureEngine(AppConfig.CreateDefault());
        bottom.OnFrame(F(0, (1, 60, 73)));
        var eb = bottom.OnFrame(F(8, (1, 60, 65)));
        Check("inward bottom fires", HasFire(eb, "inward_bottom"), Dump(eb));

        var diag = new GestureEngine(AppConfig.CreateDefault());
        diag.OnFrame(F(0, (1, 2, 2)));
        var d1 = diag.OnFrame(F(8, (1, 5, 5)));
        Check("diagonal: below threshold does nothing", d1.Count == 0, Dump(d1));
        var d2 = diag.OnFrame(F(16, (1, 10, 10)));
        Check("diagonal top-left fires inward_top_left", HasFire(d2, "inward_top_left") && HasFreeze(d2, true), Dump(d2));
        Check("diagonal top-left emits no edge adjustment", !d2.Any(e => e.Kind == GestureEventKind.Adjusted), Dump(d2));
        var d3 = diag.OnFrame(F(24));
        Check("lift after diagonal releases freeze", HasFreeze(d3, false), Dump(d3));

        var tr = new GestureEngine(AppConfig.CreateDefault());
        tr.OnFrame(F(0, (1, 118, 2)));
        var etr = tr.OnFrame(F(8, (1, 110, 10)));
        Check("diagonal top-right fires", HasFire(etr, "inward_top_right"), Dump(etr));

        var bl = new GestureEngine(AppConfig.CreateDefault());
        bl.OnFrame(F(0, (1, 2, 73)));
        var ebl = bl.OnFrame(F(8, (1, 10, 65)));
        Check("diagonal bottom-left fires", HasFire(ebl, "inward_bottom_left"), Dump(ebl));

        var br = new GestureEngine(AppConfig.CreateDefault());
        br.OnFrame(F(0, (1, 118, 73)));
        var ebr = br.OnFrame(F(8, (1, 110, 65)));
        Check("diagonal bottom-right fires task_manager by default", HasFire(ebr, "inward_bottom_right"), Dump(ebr));
        var cfgBr = AppConfig.CreateDefault();
        cfgBr.Bindings["inward_bottom_right"] = Binding.Preset("next_track");
        var br2 = new GestureEngine(cfgBr);
        br2.OnFrame(F(0, (1, 118, 73)));
        var ebr2 = br2.OnFrame(F(8, (1, 110, 65)));
        Check("diagonal bottom-right can be bound", HasFire(ebr2, "inward_bottom_right"), Dump(ebr2));

        var cornerAlong = new GestureEngine(AppConfig.CreateDefault());
        cornerAlong.OnFrame(F(0, (1, 2, 2)));
        var eca = cornerAlong.OnFrame(F(8, (1, 12, 4)));
        Check("axis-dominant slide from corner stays an edge slide", HasAdj(eca, "edge_top", 2) && !HasFire(eca, "inward_top_left"), Dump(eca));

        var midDiag = new GestureEngine(AppConfig.CreateDefault());
        midDiag.OnFrame(F(0, (1, 2, 40)));
        var emd = midDiag.OnFrame(F(8, (1, 10, 48)));
        Check("diagonal from edge middle does not fire inward_left", emd.Count == 0, Dump(emd));
    }

    private static AppConfig TwoFingerConfig()
    {
        var cfg = AppConfig.CreateDefault();
        cfg.Bindings["tap2"] = Binding.Preset("right_click");
        cfg.Bindings["hold2"] = Binding.Preset("task_view");
        cfg.Bindings["swipe2_up"] = Binding.Preset("volume_up");
        cfg.Bindings["swipe2_down"] = Binding.Preset("volume_down");
        cfg.Bindings["swipe2_left"] = Binding.Preset("browser_back");
        cfg.Bindings["swipe2_right"] = Binding.Preset("browser_forward");
        cfg.Bindings["pinch2_in"] = Binding.Preset("screenshot");
        cfg.Bindings["pinch2_out"] = Binding.Preset("task_view");
        return cfg;
    }

    private static void TestTwoFingerGestures()
    {
        Console.WriteLine("== two-finger gestures ==");
        var tap = new GestureEngine(AppConfig.CreateDefault());
        tap.OnFrame(F(0, (1, 50, 40), (2, 70, 40)));
        tap.OnFrame(F(60, (1, 50.5, 40.5), (2, 70.5, 40.5)));
        var eTap = tap.OnFrame(F(120));
        Check("two-finger tap fires tap2 on lift (default binding right_click)", HasFire(eTap, "tap2"), Dump(eTap));

        var tapOne = new GestureEngine(AppConfig.CreateDefault());
        tapOne.OnFrame(F(0, (1, 50, 40), (2, 70, 40)));
        var eOne = tapOne.OnFrame(F(100, (1, 50, 40)));
        Check("two-finger tap fires on the first lift", HasFire(eOne, "tap2"), Dump(eOne));
        var eOne2 = tapOne.OnFrame(F(110));
        Check("two-finger tap does not fire twice", !HasFire(eOne2, "tap2"), Dump(eOne2));

        var slowCfg = AppConfig.CreateDefault();
        slowCfg.Bindings["hold2"] = Binding.None();
        var slow = new GestureEngine(slowCfg);
        slow.OnFrame(F(0, (1, 50, 40), (2, 70, 40)));
        slow.OnFrame(F(400, (1, 50, 40), (2, 70, 40)));
        var eSlow = slow.OnFrame(F(420));
        Check("slow two-finger press is not a tap", !HasFire(eSlow, "tap2"), Dump(eSlow));

        var hold = new GestureEngine(TwoFingerConfig());
        hold.OnFrame(F(0, (1, 50, 40), (2, 70, 40)));
        var h1 = hold.OnFrame(F(300, (1, 50, 40), (2, 70, 40)));
        Check("two-finger hold does not fire early", !HasFire(h1, "hold2"), Dump(h1));
        var h2 = hold.OnFrame(F(520, (1, 50, 40), (2, 70, 40)));
        Check("two-finger hold fires at hold time", HasFire(h2, "hold2"), Dump(h2));
        var h3 = hold.OnFrame(F(540));
        Check("lift after hold does not also fire tap2", !HasFire(h3, "tap2"), Dump(h3));

        foreach (var sw in new[]
                 {
                     new { Name = "right", Dx = 12.0, Dy = 0.0, Id = "swipe2_right" },
                     new { Name = "left", Dx = -12.0, Dy = 0.0, Id = "swipe2_left" },
                     new { Name = "down", Dx = 0.0, Dy = 12.0, Id = "swipe2_down" },
                     new { Name = "up", Dx = 0.0, Dy = -12.0, Id = "swipe2_up" },
                 })
        {
            var swEng = new GestureEngine(TwoFingerConfig());
            swEng.OnFrame(F(0, (1, 50, 40), (2, 70, 40)));
            var pre = swEng.OnFrame(F(8, (1, 50 + sw.Dx * 0.5, 40 + sw.Dy * 0.5), (2, 70 + sw.Dx * 0.5, 40 + sw.Dy * 0.5)));
            var e = swEng.OnFrame(F(16, (1, 50 + sw.Dx, 40 + sw.Dy), (2, 70 + sw.Dx, 40 + sw.Dy)));
            Check("two-finger swipe " + sw.Name + " fires only after threshold", pre.Count == 0 && HasFire(e, sw.Id), Dump(pre) + " | " + Dump(e));
            Check("two-finger swipe " + sw.Name + " is not a pinch", !e.Any(x => x.Trigger.StartsWith("pinch2")), Dump(e));
        }

        var pin = new GestureEngine(TwoFingerConfig());
        pin.OnFrame(F(0, (1, 50, 40), (2, 70, 40)));
        var p1 = pin.OnFrame(F(8, (1, 54, 40), (2, 66, 40)));
        Check("two-finger pinch in fires pinch2_in", HasFire(p1, "pinch2_in"), Dump(p1));
        var p2 = pin.OnFrame(F(16, (1, 56, 40), (2, 64, 40)));
        Check("two-finger pinch fires once per touch", p2.Count == 0, Dump(p2));

        var pout = new GestureEngine(TwoFingerConfig());
        pout.OnFrame(F(0, (1, 55, 40), (2, 65, 40)));
        var po0 = pout.OnFrame(F(8, (1, 53, 40), (2, 67, 40)));
        Check("pinch out below minimum delta does not fire", po0.Count == 0, Dump(po0));
        var po1 = pout.OnFrame(F(16, (1, 52, 40), (2, 68, 40)));
        Check("two-finger pinch out fires pinch2_out", HasFire(po1, "pinch2_out"), Dump(po1));

        var trans = new GestureEngine(TwoFingerConfig());
        trans.OnFrame(F(0, (1, 50, 40), (2, 70, 40)));
        var t1 = trans.OnFrame(F(8, (1, 53, 40), (2, 73, 40)));
        Check("translation is not a pinch", !t1.Any(x => x.Trigger.StartsWith("pinch2")), Dump(t1));
        var t2 = trans.OnFrame(F(16, (1, 62, 40), (2, 82, 40)));
        Check("translation becomes swipe2_right at threshold", HasFire(t2, "swipe2_right"), Dump(t2));

        var three = new GestureEngine(TwoFingerConfig());
        three.OnFrame(F(0, (1, 50, 40), (2, 70, 40)));
        three.OnFrame(F(8, (1, 50, 40), (2, 70, 40), (3, 60, 20)));
        var e3 = three.OnFrame(F(16, (1, 62, 40), (2, 82, 40)));
        Check("two-finger gesture does not start after 3 fingers", !e3.Any(x => x.Kind == GestureEventKind.Fired), Dump(e3));
    }

    private static void TestClickCancelsAndReleasesFreeze()
    {
        Console.WriteLine("== physical click cancels ==");
        var eng = new GestureEngine(AppConfig.CreateDefault());
        eng.OnFrame(F(0, (1, 2, 40)));
        var e1 = eng.OnFrame(F(8, (1, 2, 36)));
        Check("engaged before click", HasFreeze(e1, true) && HasAdj(e1, "edge_left", 1), Dump(e1));
        var click = F(16, (1, 2, 30));
        click.Button = true;
        var e2 = eng.OnFrame(click);
        Check("button press releases freeze and cancels", HasFreeze(e2, false) && !e2.Any(x => x.Kind == GestureEventKind.Adjusted), Dump(e2));
        var e3 = eng.OnFrame(F(24, (1, 2, 20)));
        Check("no adjustment after cancel", e3.Count == 0, Dump(e3));
        eng.OnFrame(F(32));
        var e3b = eng.OnFrame(F(40, (1, 2, 36)));
        var e4 = eng.OnFrame(F(48, (1, 2, 33)));
        Check("a fresh touch works again", e3b.Count == 0 && HasAdj(e4, "edge_left", 1) && HasFreeze(e4, true), Dump(e3b) + " | " + Dump(e4));

        // Reset() must also release a held freeze.
        var reset = eng.Reset();
        Check("Reset releases freeze", HasFreeze(reset, false), Dump(reset));
        Check("engine no longer frozen", !eng.IsFrozen);
    }

    private static void TestDisabledConfig()
    {
        Console.WriteLine("== disabled config ==");
        var cfg = AppConfig.CreateDefault();
        cfg.Enabled = false;
        var eng = new GestureEngine(cfg);
        eng.OnFrame(F(0, (1, 2, 40)));
        var e = eng.OnFrame(F(8, (1, 2, 30)));
        Check("disabled config emits nothing", e.Count == 0 && !eng.IsFrozen, Dump(e));

        var eng2 = new GestureEngine(AppConfig.CreateDefault());
        var cfg2 = AppConfig.CreateDefault();
        cfg2.Bindings["edge_left"].StepMm = 10; // huge step: 3mm move gives 0 steps, no event other than freeze
        var eng3 = new GestureEngine(cfg2);
        eng3.OnFrame(F(0, (1, 2, 40)));
        var e3 = eng3.OnFrame(F(8, (1, 2, 37)));
        Check("large step keeps sub-notch travel silent (carry only)", HasFreeze(e3, true) && !e3.Any(x => x.Kind == GestureEventKind.Adjusted), Dump(e3));
        var e4 = eng3.OnFrame(F(16, (1, 2, 30))); // total 10mm -> exactly 1 step
        Check("carry accumulates until a full step", HasAdj(e4, "edge_left", 1), Dump(e4));
    }

    private static void TestHotkeyParsing()
    {
        Console.WriteLine("== hotkey parsing ==");
        string err;
        List<ushort> k;

        Check("ctrl+shift+t parses", Hotkeys.TryParse("ctrl+shift+t", out k, out err) && k.SequenceEqual(new ushort[] { 0x11, 0x10, 0x54 }), err ?? "");
        Check("win+shift+s parses", Hotkeys.TryParse("win+shift+s", out k, out err) && k.SequenceEqual(new ushort[] { 0x5B, 0x10, 0x53 }), err ?? "");
        Check("alt+left parses", Hotkeys.TryParse("alt+left", out k, out err) && k.SequenceEqual(new ushort[] { 0x12, 0x25 }), err ?? "");
        Check("f12 parses", Hotkeys.TryParse("f12", out k, out err) && k.Count == 1 && k[0] == 0x7B, err ?? "");
        Check("f24 parses", Hotkeys.TryParse("F24", out k, out err) && k[0] == 0x87, err ?? "");
        Check("volume_up alias parses", Hotkeys.TryParse("volume_up", out k, out err) && k[0] == Hotkeys.VK_VOLUME_UP, err ?? "");
        Check("ctrl++ parses as ctrl+plus", Hotkeys.TryParse("ctrl++", out k, out err) && k.SequenceEqual(new ushort[] { 0x11, 0xBB }), err ?? "");
        Check("plus alone parses", Hotkeys.TryParse("plus", out k, out err) && k[0] == 0xBB, err ?? "");
        Check("unknown token rejected", !Hotkeys.TryParse("ctrl+banana", out k, out err) && err != null && err.Contains("banana"), err ?? "");
        Check("empty chord rejected", !Hotkeys.TryParse("", out k, out err) && err != null, err ?? "");
        Check("extended keys flagged", Hotkeys.IsExtended(0x27) && Hotkeys.IsExtended(0x2E) && !Hotkeys.IsExtended(0x41));
        Check("modifiers flagged", Hotkeys.IsModifier(0x11) && Hotkeys.IsModifier(0x5B) && !Hotkeys.IsModifier(0x53));
        Check("new system preset chords parse", Hotkeys.TryParse("win+e", out k, out err) && Hotkeys.TryParse("win+period", out k, out err)
                                                  && Hotkeys.TryParse("ctrl+shift+esc", out k, out err) && Hotkeys.TryParse("win+up", out k, out err)
                                                  && Hotkeys.TryParse("f11", out k, out err), err ?? "");
        Check("preset catalogue expanded and unique", Catalog.Presets.Length >= 60 && Catalog.Presets.Select(p => p.Id).Distinct().Count() == Catalog.Presets.Length
                                                       && Catalog.Presets.Any(p => p.Id == "task_manager") && Catalog.Presets.Any(p => p.Id == "file_explorer")
                                                       && Catalog.Presets.Any(p => p.Id == "clipboard") && Catalog.Presets.Any(p => p.Id == "window_left")
                                                       && Catalog.Presets.Any(p => p.Id == "notifications") && Catalog.Presets.Any(p => p.Id == "snap_layouts")
                                                       && Catalog.Presets.Any(p => p.Id == "screen_record") && Catalog.Presets.Any(p => p.Id == "magnifier"));
        Check("advanced preset chords parse", Hotkeys.TryParse("win+z", out k, out err) && Hotkeys.TryParse("win+alt+r", out k, out err)
                                                && Hotkeys.TryParse("win+ctrl+o", out k, out err) && Hotkeys.TryParse("win+plus", out k, out err)
                                                && Hotkeys.TryParse("win+k", out k, out err), err ?? "");
    }

    private static void TestConfigStoreRoundTrip()
    {
        Console.WriteLine("== config store ==");
        string dir = Path.Combine(Path.GetTempPath(), "TouchCraftTests-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "config.json");
        // In restricted terminals %TEMP% can be read-only for child processes; fall back to the
        // test binary's own folder so the suite still runs.
        try { Directory.CreateDirectory(dir); }
        catch
        {
            dir = Path.Combine(AppContext.BaseDirectory, "test-tmp-" + Guid.NewGuid().ToString("N"));
            path = Path.Combine(dir, "config.json");
            Directory.CreateDirectory(dir);
        }
        try
        {
            var created = ConfigStore.LoadOrCreate(path);
            Check("LoadOrCreate creates a default file", File.Exists(path) && created.Bindings["edge_left"].Target == "volume");

            created.Bindings["edge_left"] = Binding.Adjust("brightness", 3.0, 6);
            created.Bindings["corner_bottom_right"] = Binding.Chord("ctrl+alt+t");
            created.Bindings["pinch3_out"] = Binding.Run("notepad.exe|C:\\Temp\\a.txt");
            created.EdgeWidthMm = 7.5;
            ConfigStore.Save(path, created);
            var loaded = ConfigStore.Load(path);
            Check("saved file reloads values", loaded != null && loaded.EdgeWidthMm == 7.5 && loaded.Bindings["edge_left"].Target == "brightness" && loaded.Bindings["edge_left"].StepMm == 3.0 && loaded.Bindings["corner_bottom_right"].Keys == "ctrl+alt+t");
            Check("run binding survives", loaded.Bindings["pinch3_out"].Type == "run" && loaded.Bindings["pinch3_out"].Command == "notepad.exe|C:\\Temp\\a.txt");

            // Comments and trailing commas are accepted.
            File.WriteAllText(path, "{\n  // my settings\n  \"edge_width_mm\": 8, \"enabled\": true,\n}");
            var commented = ConfigStore.Load(path);
            Check("JSON with comments/trailing comma loads", commented != null && commented.EdgeWidthMm == 8, commented == null ? "null" : commented.EdgeWidthMm.ToString());

            File.WriteAllText(path, "{ this is not json");
            Check("broken JSON returns null", ConfigStore.Load(path) == null);
            var recovered = ConfigStore.LoadOrCreate(path);
            Check("LoadOrCreate recovers from broken JSON and backs it up", recovered != null && recovered.Bindings["edge_left"].Target == "volume" && Directory.GetFiles(dir, "config.json.broken-*").Length == 1);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
