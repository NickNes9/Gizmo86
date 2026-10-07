# Clicks a Player Controls field, then reports what the launcher writes into it. If a click
# makes the field display its current key, the whole label-to-slot table can be read without
# changing any setting. Read-only: the launcher is closed without saving.
param(
    [string] $Launcher = 'D:\Games\Pitfall - TLE\Start.exe',
    [int]    $ClickFieldId = 1015,
    [int]    $Key = 0x78
)
$ErrorActionPreference = 'Stop'
Add-Type @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public class Clicker {
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit)] public struct UNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public UNION u; }

    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern int GetDlgCtrlID(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder sb, int max);

    public static IntPtr Field(IntPtr parent, int id) {
        IntPtr found = IntPtr.Zero;
        EnumProc cb = (h, l) => { if (GetDlgCtrlID(h) == id) { found = h; return false; } return true; };
        GC.KeepAlive(cb); EnumChildWindows(parent, cb, IntPtr.Zero); return found;
    }
    public static string Text(IntPtr h) { var sb = new StringBuilder(256); GetWindowTextW(h, sb, sb.Capacity); return sb.ToString(); }
    public static void Centre(IntPtr h, out int x, out int y) {
        RECT r; GetWindowRect(h, out r);
        x = r.Left + (r.Right - r.Left) / 2; y = r.Top + (r.Bottom - r.Top) / 2;
    }
    public static void Click(int x, int y) {
        SetCursorPos(x, y);
        INPUT down = new INPUT { type = 0 }; down.u.mi = new MOUSEINPUT { dwFlags = 0x0002 };
        INPUT up = new INPUT { type = 0 }; up.u.mi = new MOUSEINPUT { dwFlags = 0x0004 };
        SendInput(2, new[] { down, up }, Marshal.SizeOf(typeof(INPUT)));
    }
    public static void Key(ushort vk) {
        INPUT down = new INPUT { type = 1 }; down.u.ki = new KEYBDINPUT { wVk = vk };
        INPUT up = new INPUT { type = 1 }; up.u.ki = new KEYBDINPUT { wVk = vk, dwFlags = 0x0002 };
        SendInput(2, new[] { down, up }, Marshal.SizeOf(typeof(INPUT)));
    }
    public static bool Focus(IntPtr h) { return SetForegroundWindow(h); }
}
'@

$proc = Start-Process -FilePath $Launcher -PassThru
try {
    Start-Sleep -Seconds 3
    $root = [IntPtr]::Zero
    for ($i = 0; $i -lt 30; $i++) {
        $proc.Refresh(); $handle = $proc.MainWindowHandle
        if ($handle) { $root = [IntPtr]$handle; break }
        Start-Sleep -Milliseconds 500
    }
    if ($root -eq [IntPtr]::Zero) { throw 'No main window' }
    Start-Sleep -Seconds 2
    [Clicker]::Focus($root) | Out-Null
    Start-Sleep -Milliseconds 700

    $field = [Clicker]::Field($root, $ClickFieldId)
    if ($field -eq [IntPtr]::Zero) { throw "No field $ClickFieldId" }
    Write-Host "before click: '$([Clicker]::Text($field))'"

    $x = 0; $y = 0
    [Clicker]::Centre($field, [ref]$x, [ref]$y)
    [Clicker]::Click($x, $y)
    Start-Sleep -Milliseconds 600
    Write-Host "after click:  '$([Clicker]::Text($field))'"

    [Clicker]::Key($Key)
    Start-Sleep -Milliseconds 600
    Write-Host "after key:    '$([Clicker]::Text($field))'"
}
finally {
    Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
}
