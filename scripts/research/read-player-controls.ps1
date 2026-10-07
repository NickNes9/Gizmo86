# Selects the player in the launcher's Player Controls page and reads back what key each
# labelled field shows. Read-only: nothing is saved and the launcher is closed without writing.
param(
    [string] $Launcher = 'D:\Games\Pitfall - TLE\Start.exe',
    [int]    $PlayerCombo = 1053,
    [int]    $GamepadCombo = 1033,
    [int]    $PlayerIndex = 0
)
$ErrorActionPreference = 'Stop'
Add-Type @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public class Reader {
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] static extern IntPtr GetDlgItem(IntPtr parent, int id);
    [DllImport("user32.dll")] static extern int GetDlgCtrlID(IntPtr h);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr h, uint msg, IntPtr w, IntPtr l);

    public class Row { public IntPtr Handle; public int Id; public string Class; public string Text; public int X, Y; public bool Visible; }

    public const uint CB_GETCOUNT = 0x0146, CB_SETCURSEL = 0x014E, CB_GETCURSEL = 0x0147, WM_COMMAND = 0x0111;

    public static string Text(IntPtr h) { var sb = new StringBuilder(512); GetWindowTextW(h, sb, sb.Capacity); return sb.ToString(); }
    public static string ClassOf(IntPtr h) { var sb = new StringBuilder(64); GetClassNameW(h, sb, sb.Capacity); return sb.ToString(); }
    public static IntPtr Control(IntPtr parent, int id) { return GetDlgItem(parent, id); }
    public static int ComboCount(IntPtr combo) { return (int)SendMessageW(combo, CB_GETCOUNT, IntPtr.Zero, IntPtr.Zero); }
    public static void Choose(IntPtr parent, IntPtr combo, int index) {
        SendMessageW(combo, CB_SETCURSEL, (IntPtr)index, IntPtr.Zero);
        int id = GetDlgCtrlID(combo);
        SendMessageW(parent, WM_COMMAND, (IntPtr)((1 << 16) | (id & 0xFFFF)), combo);
    }
    public static List<Row> Children(IntPtr parent) {
        var rows = new List<Row>();
        EnumProc cb = (h, l) => {
            RECT r; GetWindowRect(h, out r);
            rows.Add(new Row { Handle = h, Id = GetDlgCtrlID(h), Class = ClassOf(h), Text = Text(h), X = r.Left, Y = r.Top });
            return true;
        };
        GC.KeepAlive(cb);
        EnumChildWindows(parent, cb, IntPtr.Zero);
        return rows;
    }
}
'@

$proc = Start-Process -FilePath $Launcher -PassThru
try {
    Start-Sleep -Seconds 3
    $root = [IntPtr]::Zero
    for ($i = 0; $i -lt 40; $i++) {
        $proc.Refresh(); $handle = $proc.MainWindowHandle
        if ($handle) { $root = [IntPtr]$handle; break }
        Start-Sleep -Milliseconds 500
    }
    if ($root -eq [IntPtr]::Zero) { throw 'No main window' }
    Start-Sleep -Seconds 2

    $player = [Reader]::Control($root, $PlayerCombo)
    if ($player -ne [IntPtr]::Zero) {
        Write-Host "player combo $PlayerCombo has $([Reader]::ComboCount($player)) entries"
        [Reader]::Choose($root, $player, $PlayerIndex)
        Start-Sleep -Milliseconds 800
    }
    $pad = [Reader]::Control($root, $GamepadCombo)
    if ($pad -ne [IntPtr]::Zero) {
        Write-Host "gamepad combo $GamepadCombo has $([Reader]::ComboCount($pad)) entries"
        [Reader]::Choose($root, $pad, 0)
        Start-Sleep -Milliseconds 800
    }

    $rows = [Reader]::Children($root)
    $labels = $rows | Where-Object { $_.Class -eq 'Static' -and $_.Text -match ':\s*$' }
    foreach ($e in ($rows | Where-Object { $_.Class -eq 'Edit' } | Sort-Object Y, X)) {
        $owner = $labels | Where-Object { [Math]::Abs($_.Y - $e.Y) -lt 14 -and $_.X -lt $e.X } | Sort-Object X | Select-Object -Last 1
        if ($e.Text -or $owner) {
            Write-Host ("  id {0,5} x {1,5} y {2,5}  '{3}'  <- {4}" -f $e.Id, $e.X, $e.Y, $e.Text, ($(if ($owner) { $owner.Text } else { '?' })))
        }
    }
}
finally {
    Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
}
