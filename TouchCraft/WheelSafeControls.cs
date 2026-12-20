namespace TouchCraft;

/// <summary>
/// ComboBox that never changes its selected option from the mouse wheel while it is closed.
/// Wheel input is forwarded to the scrolling rows panel instead, so scrolling the settings list
/// does not silently edit bindings. While the drop-down list is open, the wheel still scrolls it.
/// </summary>
internal sealed class WheelSafeComboBox : ComboBox
{
    private const int WmMouseWheel = 0x020A;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmMouseWheel && !DroppedDown)
        {
            WheelUtil.ForwardToScrollParent(this, ref m);
            return;
        }
        base.WndProc(ref m);
    }
}

/// <summary>
/// NumericUpDown that ignores the mouse wheel completely (use the spinner arrows or type a value),
/// forwarding the wheel to the rows panel so the page still scrolls when the pointer is over it.
/// </summary>
internal sealed class WheelSafeNumericUpDown : NumericUpDown
{
    private const int WmMouseWheel = 0x020A;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmMouseWheel)
        {
            WheelUtil.ForwardToScrollParent(this, ref m);
            return;
        }
        base.WndProc(ref m);
    }
}

internal static class WheelUtil
{
    public static void ForwardToScrollParent(Control c, ref Message m)
    {
        Control p = c.Parent;
        while (p != null && !(p is ScrollableControl)) p = p.Parent;
        if (p == null) return;
        try { p.Focus(); } catch { }
        var sc = p as ScrollableControl;
        if (sc == null) return;
        int delta = (short)((long)m.WParam >> 16);
        if (delta == 0) return;
        int lines = SystemInformation.MouseWheelScrollLines;
        if (lines <= 0) lines = 3;
        int step = -(delta / 120) * lines * 20;
        int current = -sc.AutoScrollPosition.Y;
        int target = Math.Max(0, current + step);
        try { sc.AutoScrollPosition = new Point(0, target); } catch { }
    }
}
