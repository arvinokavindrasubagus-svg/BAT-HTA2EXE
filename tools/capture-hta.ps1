param(
    [Parameter(Mandatory = $true)][string]$ExePath,
    [string]$Out = "$env:TEMP\opencode\hta-shot.png",
    [int]$Wait = 3
)

Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class HtaWindow {
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hWnd, ref POINT p);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int idx);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    public static IntPtr Best;
    public static RECT BestRect;
    public static IntPtr Find(uint processId) {
        Best = IntPtr.Zero;
        int bestArea = 0;
        EnumWindows(delegate(IntPtr h, IntPtr l) {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == processId && IsWindowVisible(h)) {
                RECT r;
                GetWindowRect(h, out r);
                int area = (r.Right - r.Left) * (r.Bottom - r.Top);
                if (area > bestArea) { bestArea = area; Best = h; BestRect = r; }
            }
            return true;
        }, IntPtr.Zero);
        return Best;
    }
    public static int Style(IntPtr h) { return GetWindowLong(h, -16); }
    public static int ExStyle(IntPtr h) { return GetWindowLong(h, -20); }
}
"@

Start-Process -FilePath $ExePath | Out-Null
Start-Sleep -Seconds $Wait

$mshta = Get-Process mshta -ErrorAction SilentlyContinue | Select-Object -First 1
if ($null -eq $mshta) { throw "mshta is not running." }

$hwnd = [HtaWindow]::Find([uint32]$mshta.Id)
if ($hwnd -eq [IntPtr]::Zero) { throw "No visible HTA window found." }

[HtaWindow]::ShowWindow($hwnd, 9) | Out-Null
[HtaWindow]::SetForegroundWindow($hwnd) | Out-Null
Start-Sleep -Milliseconds 700

$rect = New-Object HtaWindow+RECT
[HtaWindow]::GetWindowRect($hwnd, [ref]$rect) | Out-Null
$client = New-Object HtaWindow+RECT
[HtaWindow]::GetClientRect($hwnd, [ref]$client) | Out-Null
$origin = New-Object HtaWindow+POINT
$origin.X = 0
$origin.Y = 0
[HtaWindow]::ClientToScreen($hwnd, [ref]$origin) | Out-Null

$width = $rect.Right - $rect.Left
$height = $rect.Bottom - $rect.Top
$bmp = New-Object System.Drawing.Bitmap($width, $height)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($rect.Left, $rect.Top, 0, 0, (New-Object System.Drawing.Size($width, $height)))
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose()
$bmp.Dispose()

"style=0x{0:X8} ex=0x{1:X8} window={2}x{3} client={4}x{5} clientOrigin={6},{7}" -f `
    ([HtaWindow]::Style($hwnd)), ([HtaWindow]::ExStyle($hwnd)), `
    $width, $height, ($client.Right - $client.Left), ($client.Bottom - $client.Top), `
    $origin.X, $origin.Y
"shot=$Out"
