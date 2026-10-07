# Probes what Start.exe's "Revert to Defaults" actually writes.
# Snapshot the Settings key before running, and the caller restores it after.
# Only the game's own Configuration Utility is launched; the game EXE is not.
param(
    [string] $Launcher = 'D:\Games\Pitfall - TLE\Start.exe',
    [int] $WaitSeconds = 5
)
$ErrorActionPreference = 'Stop'
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public class RevertProbe {
    public delegate bool EnumProc(IntPtr h, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr hWndParent, EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowTextW(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    [DllImport("user32.dll")] static extern int GetWindowTextLengthW(IntPtr hWnd);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    public const uint BM_CLICK = 0x00F5;
    public static string Text(IntPtr h) { int n=GetWindowTextLengthW(h); var sb=new StringBuilder(n+2); GetWindowTextW(h,sb,sb.Capacity); return sb.ToString(); }
    public static string Class(IntPtr h) { var sb=new StringBuilder(256); GetClassNameW(h,sb,sb.Capacity); return sb.ToString(); }
    public static System.Collections.Generic.List<Tuple<IntPtr,string,string>> Children(IntPtr root) {
        var list = new System.Collections.Generic.List<Tuple<IntPtr,string,string>>();
        EnumProc cb = (h, l) => { list.Add(Tuple.Create(h, Class(h), Text(h))); return true; };
        GC.KeepAlive(cb);
        EnumChildWindows(root, cb, IntPtr.Zero);
        return list;
    }
    public static void Click(IntPtr h) { SendMessageW(h, BM_CLICK, IntPtr.Zero, IntPtr.Zero); }
}
'@

$proc = Start-Process -FilePath $Launcher -PassThru
try {
    Start-Sleep -Seconds $WaitSeconds
    $proc.Refresh()
    $root = $proc.MainWindowHandle
    if ($root -eq [IntPtr]::Zero) { throw 'No main window handle' }
    $children = [RevertProbe]::Children($root)
    $children | ForEach-Object { '{0} | {1}' -f $_.Item2, $_.Item3 } | Sort-Object -Unique
    $target = $children | Where-Object { $_.Item2 -eq 'Button' -and $_.Item3 -like '*Revert*' } | Select-Object -First 1
    if (-not $target) { throw 'Revert button not found' }
    Write-Host "Clicking: $($target.Item3)"
    [RevertProbe]::Click($target.Item1)
    Start-Sleep -Seconds 1
    $save = $children | Where-Object { $_.Item2 -eq 'Button' -and $_.Item3 -like '*Save Settings*' } | Select-Object -First 1
    if ($save) { Write-Host "Clicking: $($save.Item3)"; [RevertProbe]::Click($save.Item1) }
    Start-Sleep -Seconds 2
}
finally {
    Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
}
