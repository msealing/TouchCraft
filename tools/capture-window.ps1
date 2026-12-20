param([string]$ProcessName = 'TouchCraft', [string]$Out = '', [int]$ProcessId = 0)
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class TouchCraftCap {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool SetThreadDpiAwarenessContext(IntPtr ctx);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);
  [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  public static IntPtr FindLargestVisible(uint pid) {
    IntPtr best = IntPtr.Zero; long bestArea = 0;
    EnumWindows((h, l) => {
      uint wp; GetWindowThreadProcessId(h, out wp);
      if (wp == pid && IsWindowVisible(h)) {
        RECT r; if (GetWindowRect(h, out r)) { long a = (long)(r.Right - r.Left) * (r.Bottom - r.Top); if (a > bestArea) { bestArea = a; best = h; } }
      }
      return true;
    }, IntPtr.Zero);
    return best;
  }
}
'@
$p = if ($ProcessId -gt 0) { Get-Process -Id $ProcessId -ErrorAction Stop } else { Get-Process $ProcessName -ErrorAction Stop | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1 }
if (-not $p) { throw "No window for $ProcessName" }
$h = [TouchCraftCap]::FindLargestVisible([uint32]$p.Id)
if ($h -eq [IntPtr]::Zero) { throw "No visible window for process $($p.Id)" }
[TouchCraftCap]::SetThreadDpiAwarenessContext([IntPtr](-4)) | Out-Null
[TouchCraftCap+RECT]$r = New-Object 'TouchCraftCap+RECT'
[TouchCraftCap]::GetWindowRect($h, [ref]$r) | Out-Null
$w = $r.Right - $r.Left; $ht = $r.Bottom - $r.Top
$dpi = [TouchCraftCap]::GetDpiForWindow($h)
Write-Host "hwnd=$h rect=$($r.Left),$($r.Top),$($r.Right),$($r.Bottom) size=${w}x${ht} dpi=$dpi"
$bmp = New-Object System.Drawing.Bitmap $w, $ht
$g = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $g.GetHdc()
$ok = [TouchCraftCap]::PrintWindow($h, $hdc, 2)
$g.ReleaseHdc($hdc); $g.Dispose()
if (-not $Out) { $Out = Join-Path (Split-Path $PSScriptRoot -Parent) 'ui-settings.png' }
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Write-Host "PrintWindow=$ok saved=$Out"
