using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace TouchCraft;

// Adapted from EdgePad's TouchpadSource.cs (https://github.com/lyfZhixing/edgepad, MIT License,
// Copyright (c) 2026 lyfZhixing). Changes for TouchCraft: touchpad-only registration, no mouse or
// keyboard collection, extra device diagnostics. The HID parsing and frame assembly logic is kept.

public sealed class Contact
{
    public int Id;
    public double X;
    public double Y;
    public bool Confidence = true;
}

internal struct FingerSlot
{
    public ushort LinkCollection;
    public byte ReportId;
}

/// <summary>
/// Windows Precision Touchpad frame assembler. Handles both parallel reports (all contacts in one
/// report) and hybrid/serial reports (first report carries ContactCount=N, following fragments carry 0).
/// </summary>
internal sealed class ContactFrameAssembler
{
    private const int HybridTimeoutMs = 30;
    private readonly Contact[] _pendingPool = new Contact[16];
    private readonly List<Contact> _pending = new List<Contact>(16);
    private readonly Contact[] _outPool = new Contact[16];
    private readonly List<Contact> _out = new List<Contact>(16);

    private int _pendingExpected;
    private int _pendingReceivedSlots;
    private bool _pendingHasScanTime;
    private uint _pendingScanTime;
    private long _pendingStartMs;

    public bool SawHybrid { get; private set; }

    public ContactFrameAssembler()
    {
        for (int i = 0; i < _pendingPool.Length; i++) _pendingPool[i] = new Contact();
        for (int i = 0; i < _outPool.Length; i++) _outPool[i] = new Contact();
    }

    public void Reset()
    {
        _pendingExpected = 0;
        _pendingReceivedSlots = 0;
        _pendingHasScanTime = false;
        _pendingScanTime = 0;
        _pendingStartMs = 0;
        _pending.Clear();
    }

    public bool Push(
        List<Contact> parsed,
        int reportContactCount,
        int slotsInReport,
        bool hasScanTime,
        uint scanTime,
        long nowMs,
        out List<Contact> outContacts,
        out int outContactCount)
    {
        outContacts = null;
        outContactCount = 0;
        if (slotsInReport < 1) slotsInReport = 1;

        // Device reports no ContactCount usage: every report is a complete frame.
        if (reportContactCount < 0)
        {
            Reset();
            CopyToOut(parsed);
            outContacts = _out;
            outContactCount = _out.Count;
            return true;
        }

        if (reportContactCount > 0)
        {
            Reset();
            if (reportContactCount <= slotsInReport)
            {
                CopyToOut(parsed);
                outContacts = _out;
                outContactCount = Math.Max(reportContactCount, _out.Count);
                return true;
            }

            // Hybrid / serial mode: wait for following cc==0 fragments.
            SawHybrid = true;
            _pendingExpected = reportContactCount;
            _pendingReceivedSlots = slotsInReport;
            _pendingHasScanTime = hasScanTime;
            _pendingScanTime = scanTime;
            _pendingStartMs = nowMs;
            MergeIntoPending(parsed);
            return false;
        }

        if (_pendingExpected > 0)
        {
            bool stale = (nowMs - _pendingStartMs > HybridTimeoutMs)
                         || (hasScanTime && _pendingHasScanTime && scanTime != _pendingScanTime);
            if (!stale)
            {
                MergeIntoPending(parsed);
                _pendingReceivedSlots += slotsInReport;
                if (_pendingReceivedSlots < _pendingExpected) return false;

                int expected = _pendingExpected;
                CopyToOut(_pending);
                Reset();
                outContacts = _out;
                outContactCount = Math.Max(expected, _out.Count);
                return true;
            }
            Reset();
        }

        // Ordinary cc==0: all fingers lifted (or a non-standard device without ContactCount).
        CopyToOut(parsed);
        outContacts = _out;
        outContactCount = _out.Count;
        return true;
    }

    private void MergeIntoPending(List<Contact> src)
    {
        if (src == null) return;
        for (int i = 0; i < src.Count; i++)
        {
            var s = src[i];
            bool updated = false;
            for (int j = 0; j < _pending.Count; j++)
            {
                if (_pending[j].Id == s.Id)
                {
                    _pending[j].X = s.X;
                    _pending[j].Y = s.Y;
                    _pending[j].Confidence = s.Confidence;
                    updated = true;
                    break;
                }
            }
            if (!updated && _pending.Count < _pendingPool.Length)
            {
                var dst = _pendingPool[_pending.Count];
                dst.Id = s.Id;
                dst.X = s.X;
                dst.Y = s.Y;
                dst.Confidence = s.Confidence;
                _pending.Add(dst);
            }
        }
    }

    private void CopyToOut(List<Contact> src)
    {
        _out.Clear();
        if (src == null) return;
        int count = Math.Min(src.Count, _outPool.Length);
        for (int i = 0; i < count; i++)
        {
            var dst = _outPool[i];
            dst.Id = src[i].Id;
            dst.X = src[i].X;
            dst.Y = src[i].Y;
            dst.Confidence = src[i].Confidence;
            _out.Add(dst);
        }
    }
}

/// <summary>
/// Reads Precision Touchpad HID input reports through Raw Input (Usage Page 0x0D, Usage 0x05).
/// Enumeration and HID descriptor parsing are done with SetupAPI / HidP so that no driver or
/// vendor SDK is needed. Coordinates are reported in raw HID logical units.
/// </summary>
public sealed class TouchpadSource
{
    private sealed class Dev
    {
        public string Path;
        public IntPtr Pp;
        public int MaxX = 1800;
        public int MaxY = 1275;
        public int Fingers = 5;
        public FingerSlot[] Slots = new FingerSlot[0];
        public bool HasReportIds;
        public bool HasContactCount;
        public ushort ContactCountLc;
        public bool HasScanTime;
        public ushort ScanTimeLc;
        public bool SawConfidence;
        public bool HybridLogged;
        public readonly ContactFrameAssembler Assembler = new ContactFrameAssembler();
    }

    private readonly Dictionary<string, Dev> _devs = new Dictionary<string, Dev>(StringComparer.OrdinalIgnoreCase);
    private int _badFrames;

    private readonly List<Contact> _buf = new List<Contact>(16);
    private readonly Contact[] _pool = new Contact[16];
    private readonly ushort[] _usages = new ushort[16];
    private readonly Dictionary<IntPtr, string> _pathCache = new Dictionary<IntPtr, string>();
    private IntPtr _rawBuf;
    private int _rawCap;
    private byte[] _report;

    public TouchpadSource()
    {
        for (int i = 0; i < _pool.Length; i++) _pool[i] = new Contact();
    }

    public int MaxX { get; private set; } = 1800;
    public int MaxY { get; private set; } = 1275;
    public int DeviceCount => _devs.Count;
    public string DeviceLabel { get; private set; } = "未找到精准触摸板";

    public event Action<string> DeviceLog;

    private long _lastScanMs;

    public bool Initialize(out string message)
    {
        Rescan();
        if (_devs.Count == 0)
        {
            message = "没有找到精准触摸板（设备管理器里应出现 “HID-compliant touch pad”）";
            return false;
        }
        message = DeviceLabel + "，坐标范围 " + MaxX + " × " + MaxY;
        return true;
    }

    /// <summary>Enumerate HID devices and add any Precision Touchpad collections not seen before.</summary>
    public void Rescan()
    {
        _pathCache.Clear();
        int maxX = 0, maxY = 0;

        foreach (var path in Native.EnumHidPaths())
        {
            if (_devs.ContainsKey(path)) continue;
            var h = Native.CreateFileW(path, 0, 0x1 | 0x2, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h.IsInvalid) continue;

            IntPtr pp = IntPtr.Zero;
            if (!Native.HidD_GetPreparsedData(h, out pp)) { h.Dispose(); continue; }

            Native.HIDP_CAPS caps;
            if (Native.HidP_GetCaps(pp, out caps) != Native.HIDP_STATUS_SUCCESS)
            {
                Native.HidD_FreePreparsedData(pp);
                h.Dispose();
                continue;
            }
            h.Dispose();

            bool full = caps.UsagePage == 0x0D && caps.Usage == 0x05
                        && caps.InputReportByteLength >= 8
                        && caps.NumberInputValueCaps >= 3;
            if (!full)
            {
                Native.HidD_FreePreparsedData(pp);
                continue;
            }

            var dev = new Dev { Path = path, Pp = pp };
            ReadRanges(pp, caps, dev);
            _devs[path] = dev;

            if (DeviceLog != null)
                DeviceLog("新增触摸板 " + ShortPath(path) + " 量程 " + dev.MaxX + "×" + dev.MaxY
                          + " 槽位=" + FormatSlots(dev.Slots)
                          + " 报长=" + caps.InputReportByteLength);
        }

        foreach (var kv in _devs)
        {
            if (kv.Value.MaxX > maxX) maxX = kv.Value.MaxX;
            if (kv.Value.MaxY > maxY) maxY = kv.Value.MaxY;
        }

        if (_devs.Count > 0)
        {
            MaxX = maxX > 0 ? maxX : 1800;
            MaxY = maxY > 0 ? maxY : 1275;
        }
        DeviceLabel = _devs.Count + " 个精准触摸板集合";
    }

    private static string FormatSlots(FingerSlot[] slots)
    {
        if (slots == null || slots.Length == 0) return "[]";
        var sb = new StringBuilder("[");
        for (int i = 0; i < slots.Length; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(slots[i].LinkCollection);
            if (slots[i].ReportId != 0) sb.Append("(r").Append(slots[i].ReportId).Append(')');
        }
        sb.Append(']');
        return sb.ToString();
    }

    private static string ShortPath(string path)
    {
        int i = path.IndexOf("hid#", StringComparison.OrdinalIgnoreCase);
        if (i < 0) return path;
        string s = path.Substring(i + 4);
        int j = s.IndexOf("#{", StringComparison.Ordinal);
        if (j > 0) s = s.Substring(0, j);
        return s;
    }

    private static void ReadRanges(IntPtr pp, Native.HIDP_CAPS caps, Dev dev)
    {
        ushort nv = caps.NumberInputValueCaps;
        if (nv == 0)
        {
            dev.Slots = DefaultSlots(5);
            dev.Fingers = dev.Slots.Length;
            return;
        }
        byte[] buf = new byte[72 * nv];
        ushort got = nv;
        if (Native.HidP_GetValueCaps(0, buf, ref got, pp) != Native.HIDP_STATUS_SUCCESS)
        {
            dev.Slots = DefaultSlots(5);
            dev.Fingers = dev.Slots.Length;
            return;
        }

        int maxX, maxY;
        bool hasReportIds, hasCc, hasScanTime;
        ushort ccLc, scanTimeLc;
        var slots = ParseValueCaps(buf, got, out maxX, out maxY, out hasReportIds, out hasCc, out ccLc, out hasScanTime, out scanTimeLc);
        if (maxX > 0) dev.MaxX = maxX;
        if (maxY > 0) dev.MaxY = maxY;
        dev.Slots = slots.Length > 0 ? slots : DefaultSlots(5);
        dev.Fingers = dev.Slots.Length;
        dev.HasReportIds = hasReportIds;
        dev.HasContactCount = hasCc;
        dev.ContactCountLc = ccLc;
        dev.HasScanTime = hasScanTime;
        dev.ScanTimeLc = scanTimeLc;
    }

    private static FingerSlot[] DefaultSlots(int n)
    {
        var arr = new FingerSlot[n];
        for (int i = 0; i < n; i++) arr[i] = new FingerSlot { LinkCollection = (ushort)(i + 1), ReportId = 0 };
        return arr;
    }

    private static FingerSlot[] ParseValueCaps(
        byte[] buf, int count,
        out int maxX, out int maxY,
        out bool hasReportIds,
        out bool hasContactCount, out ushort contactCountLc,
        out bool hasScanTime, out ushort scanTimeLc)
    {
        maxX = 0;
        maxY = 0;
        hasReportIds = false;
        hasContactCount = false;
        contactCountLc = 0;
        hasScanTime = false;
        scanTimeLc = 0;

        var byCid = new List<FingerSlot>();
        var byX = new List<FingerSlot>();

        for (int k = 0; k < count; k++)
        {
            int o = k * 72;
            if (o + 72 > buf.Length) break;
            if (buf[o + 12] != 0) continue;              // isRange
            ushort up = BitConverter.ToUInt16(buf, o);
            byte rid = buf[o + 2];
            ushort lc = BitConverter.ToUInt16(buf, o + 6);
            ushort usage = BitConverter.ToUInt16(buf, o + 56);
            int lmax = BitConverter.ToInt32(buf, o + 44);

            if (up == 0x0001 && usage == 0x0030)
            {
                if (lmax > maxX) maxX = lmax;
                AddSlotUnique(byX, lc, rid);
            }
            if (up == 0x0001 && usage == 0x0031 && lmax > maxY) maxY = lmax;
            if (up == 0x000D && usage == 0x0051) AddSlotUnique(byCid, lc, rid);   // Contact Identifier
            if (up == 0x000D && usage == 0x0054) { hasContactCount = true; contactCountLc = lc; }
            if (up == 0x000D && usage == 0x0056) { hasScanTime = true; scanTimeLc = lc; }
        }

        var chosen = byCid.Count > 0 ? byCid : byX;
        chosen.Sort((a, b) =>
        {
            int c = a.ReportId.CompareTo(b.ReportId);
            return c != 0 ? c : a.LinkCollection.CompareTo(b.LinkCollection);
        });
        if (chosen.Count > 10) chosen.RemoveRange(10, chosen.Count - 10);

        for (int i = 0; i < chosen.Count; i++)
            if (chosen[i].ReportId != 0) { hasReportIds = true; break; }

        return chosen.ToArray();
    }

    private static void AddSlotUnique(List<FingerSlot> list, ushort lc, byte rid)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i].LinkCollection == lc && list[i].ReportId == rid) return;
        list.Add(new FingerSlot { LinkCollection = lc, ReportId = rid });
    }

    /// <summary>Register for Precision Touchpad raw input delivered to hwnd even when in background.</summary>
    public bool Register(IntPtr hwnd)
    {
        var rid = new Native.RAWINPUTDEVICE[1];
        rid[0].usUsagePage = 0x0D;
        rid[0].usUsage = 0x05;
        rid[0].dwFlags = 0x00000100;   // RIDEV_INPUTSINK
        rid[0].hwndTarget = hwnd;
        return Native.RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf(typeof(Native.RAWINPUTDEVICE)));
    }

    public static bool IsPhantom(uint x, uint y, int maxX, int maxY)
    {
        return (x == 0 || x >= maxX) && (y == 0 || y >= maxY);
    }

    /// <summary>Human readable summary of every discovered PTP collection (for logs and the UI).</summary>
    public string DescribeDevices()
    {
        if (_devs.Count == 0) return "(none)";
        var sb = new StringBuilder();
        int i = 0;
        foreach (var kv in _devs)
        {
            var d = kv.Value;
            if (i++ > 0) sb.AppendLine();
            sb.Append(ShortPath(kv.Key))
              .Append(" max=").Append(d.MaxX).Append('x').Append(d.MaxY)
              .Append(" slots=").Append(FormatSlots(d.Slots))
              .Append(" contactCount=").Append(d.HasContactCount ? d.ContactCountLc.ToString() : "no")
              .Append(" scanTime=").Append(d.HasScanTime ? "yes" : "no")
              .Append(" reportIds=").Append(d.HasReportIds ? "yes" : "no");
        }
        return sb.ToString();
    }

    /// <summary>
    /// Read all HID reports carried by one WM_INPUT message and invoke onFrame for each complete
    /// logical frame. Returns the number of frames produced.
    /// </summary>
    public int ReadReports(IntPtr lParam, Action<List<Contact>, int, int, int> onFrame)
    {
        uint hdrSz = (uint)Marshal.SizeOf(typeof(Native.RAWINPUTHEADER));
        uint size = 0;
        Native.GetRawInputData(lParam, 0x10000003, IntPtr.Zero, ref size, hdrSz);
        if (size == 0) return 0;

        if (_rawCap < (int)size)
        {
            if (_rawBuf != IntPtr.Zero) Marshal.FreeHGlobal(_rawBuf);
            _rawCap = (int)size + 64;
            _rawBuf = Marshal.AllocHGlobal(_rawCap);
        }
        IntPtr buf = _rawBuf;

        if (Native.GetRawInputData(lParam, 0x10000003, buf, ref size, hdrSz) != size) return 0;
        var hdr = (Native.RAWINPUTHEADER)Marshal.PtrToStructure(buf, typeof(Native.RAWINPUTHEADER));
        if (hdr.dwType != 2) return 0;                           // only RIM_TYPEHID

        var hid = (Native.RAWHID)Marshal.PtrToStructure(new IntPtr(buf.ToInt64() + hdrSz), typeof(Native.RAWHID));
        int off = (int)hdrSz + Marshal.SizeOf(typeof(Native.RAWHID));
        int len = (int)hid.dwSizeHid;
        int count = (int)hid.dwCount;
        if (len <= 0 || count <= 0) return 0;

        string path = PathOfDevice(hdr.hDevice);
        if (path == null) return 0;

        Dev dev;
        if (!_devs.TryGetValue(path, out dev))
        {
            long scanNow = Environment.TickCount64;
            if (scanNow - _lastScanMs < 300) return 0;
            _lastScanMs = scanNow;
            Rescan();
            if (!_devs.TryGetValue(path, out dev)) return 0;
        }

        if (_report == null || _report.Length < len) _report = new byte[len];
        byte[] data = _report;
        long nowMs = Environment.TickCount64;
        int emitted = 0;

        for (int r = 0; r < count; r++)
        {
            int reportOff = off + r * len;
            if (reportOff + len > (int)size) break;
            Marshal.Copy(new IntPtr(buf.ToInt64() + reportOff), data, 0, len);

            byte rid = data[0];
            int slotsInReport = 0;
            var list = _buf;
            list.Clear();
            int poolIdx = 0;

            for (int s = 0; s < dev.Slots.Length; s++)
            {
                var slot = dev.Slots[s];
                if (dev.HasReportIds && slot.ReportId != 0 && slot.ReportId != rid) continue;
                slotsInReport++;

                ushort lc = slot.LinkCollection;
                uint ulen = 16;
                bool tip = false;
                bool conf = false;
                if (Native.HidP_GetUsages(0, 0x0D, lc, _usages, ref ulen, dev.Pp, data, (uint)len) == Native.HIDP_STATUS_SUCCESS)
                {
                    for (uint i = 0; i < ulen; i++)
                    {
                        if (_usages[i] == 0x42) tip = true;
                        else if (_usages[i] == 0x47) { conf = true; dev.SawConfidence = true; }
                    }
                }
                if (!tip) continue;

                uint cid = lc, x = 0, y = 0;
                Native.HidP_GetUsageValue(0, 0x0D, lc, 0x51, out cid, dev.Pp, data, (uint)len);
                Native.HidP_GetUsageValue(0, 0x01, lc, 0x30, out x, dev.Pp, data, (uint)len);
                Native.HidP_GetUsageValue(0, 0x01, lc, 0x31, out y, dev.Pp, data, (uint)len);

                if (IsPhantom(x, y, dev.MaxX, dev.MaxY))
                {
                    if (_badFrames < 20)
                    {
                        _badFrames++;
                        if (DeviceLog != null)
                            DeviceLog("丢弃伪触点 (" + x + "," + y + ") 槽位 " + lc + " 共 " + _badFrames + " 次");
                    }
                    continue;
                }

                if (poolIdx < _pool.Length)
                {
                    var c = _pool[poolIdx++];
                    c.Id = (int)cid;
                    c.X = x;
                    c.Y = y;
                    c.Confidence = !dev.SawConfidence || conf;
                    list.Add(c);
                }
            }

            if (slotsInReport == 0) continue;

            int reportCc = -1;
            if (dev.HasContactCount)
            {
                uint ccVal = 0;
                if (Native.HidP_GetUsageValue(0, 0x0D, dev.ContactCountLc, 0x54, out ccVal, dev.Pp, data, (uint)len) == Native.HIDP_STATUS_SUCCESS)
                    reportCc = (int)ccVal;
            }

            bool hasScan = false;
            uint scanTime = 0;
            if (dev.HasScanTime)
                hasScan = Native.HidP_GetUsageValue(0, 0x0D, dev.ScanTimeLc, 0x56, out scanTime, dev.Pp, data, (uint)len) == Native.HIDP_STATUS_SUCCESS;

            List<Contact> frame;
            int frameCc;
            if (dev.Assembler.Push(list, reportCc, slotsInReport, hasScan, scanTime, nowMs, out frame, out frameCc))
            {
                if (dev.Assembler.SawHybrid && !dev.HybridLogged)
                {
                    dev.HybridLogged = true;
                    if (DeviceLog != null)
                        DeviceLog("检测到混合分帧模式（Hybrid Mode）：单包槽位=" + slotsInReport + "，已启用多指拼包");
                }
                emitted++;
                if (onFrame != null) onFrame(frame, frameCc, dev.MaxX, dev.MaxY);
            }
        }

        return emitted;
    }

    private string PathOfDevice(IntPtr h)
    {
        string p;
        if (_pathCache.TryGetValue(h, out p)) return p;
        p = PathOf(h);
        if (p == null) return null;
        if (_pathCache.Count > 16) _pathCache.Clear();
        _pathCache[h] = p;
        return p;
    }

    private static string PathOf(IntPtr h)
    {
        uint sz = 0;
        Native.GetRawInputDeviceInfoW(h, 0x20000007, null, ref sz);
        if (sz == 0) return null;
        var sb = new StringBuilder((int)sz + 2);
        uint s2 = sz;
        if (Native.GetRawInputDeviceInfoW(h, 0x20000007, sb, ref s2) <= 0) return null;
        return sb.ToString();
    }
}
