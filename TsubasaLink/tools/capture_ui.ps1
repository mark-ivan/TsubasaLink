# capture_ui.ps1 — capture a window by title even when occluded (PrintWindow),
# with DPI awareness so sizes are physical pixels.
# Usage: powershell -NoProfile -File capture_ui.ps1 -Title "Window Title" -Out "path.png"
param(
    [Parameter(Mandatory = $true)][string]$Title,
    [Parameter(Mandatory = $true)][string]$Out
)

$sig = @'
using System;
using System.Runtime.InteropServices;
public class W {
  [DllImport("user32.dll")]
  public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll", CharSet = CharSet.Unicode)]
  public static extern IntPtr FindWindow(string cls, string title);
  [DllImport("user32.dll")]
  public static extern bool GetClientRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")]
  public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")]
  public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")]
  public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")]
  public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
  public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
}
'@
Add-Type -TypeDefinition $sig
Add-Type -AssemblyName System.Drawing

[W]::SetProcessDPIAware() | Out-Null

$h = [W]::FindWindow([NullString]::Value, $Title)
if ($h -eq [IntPtr]::Zero) { Write-Error "window not found: $Title"; exit 1 }
[W]::ShowWindow($h, 9) | Out-Null      # SW_RESTORE
[W]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 800

$r = New-Object W+RECT
[W]::GetClientRect($h, [ref]$r) | Out-Null
$w = $r.Right - $r.Left
$ht = $r.Bottom - $r.Top

$bmp = New-Object System.Drawing.Bitmap($w, $ht)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $g.GetHdc()
# 3 = PW_CLIENTONLY | PW_RENDERFULLCONTENT — renders even when occluded
$ok = [W]::PrintWindow($h, $hdc, 3)
$g.ReleaseHdc($hdc)

if (-not $ok) {
    # fallback: screen copy of the window rect
    $g.CopyFromScreen($r.Left, $r.Top, 0, 0, $bmp.Size)
}
$g.Dispose()
$bmp.Save($Out)
$bmp.Dispose()
Write-Output ("captured {0}x{1} (printwindow={2}) -> {3}" -f $w, $ht, $ok, $Out)
