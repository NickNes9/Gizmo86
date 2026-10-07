# Fills every keyboard binding field of the launcher's Player Controls page with a distinct
# key, saves, and reports which slot received which key. The Settings key is snapshotted first
# and restored afterwards, so the install ends exactly as it started.
#
# One run answers the whole label-to-slot question: each field gets its own key, so the value
# that lands in each registry slot names the field it came from.
param(
    [string] $Launcher = 'D:\Games\Pitfall - TLE\Start.exe',
    [switch] $IncludeGamepad
)
$ErrorActionPreference = 'Stop'
$key = 'HKCU:\Software\Aspyr Media\PITFALL The Lost Expedition\Settings'

Add-Type @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public class Input {
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit)] public struct INPUTUNION {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }
    [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public INPUTUNION u; }

    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] static extern int GetDlgCtrlID(IntPtr h);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr h, uint msg, IntPtr w, IntPtr l);

    public class Row { public IntPtr Handle; public int Id; public string Class; public int X, Y, W, H; }

    public const uint MOUSEEVENTF_LEFTDOWN = 0x0002, MOUSEEVENTF_LEFTUP = 0x0004;
    public const uint KEYEVENTF_KEYUP = 0x0002;

    public static string ClassOf(IntPtr h) { var sb = new StringBuilder(64); GetClassNameW(h, sb, sb.Capacity); return sb.ToString(); }
    public static string Text(IntPtr h) { var sb = new StringBuilder(256); GetWindowTextW(h, sb, sb.Capacity); return sb.ToString(); }

    public static List<Row> Children(IntPtr parent) {
        var rows = new List<Row>();
        EnumProc cb = (h, l) => { RECT r; GetWindowRect(h, out r);
            rows.Add(new Row { Handle = h, Id = GetDlgCtrlID(h), Class = ClassOf(h), X = r.Left, Y = r.Top, W = r.Right - r.Left, H = r.Bottom - r.Top });
            return true; };
        GC.KeepAlive(cb); EnumChildWindows(parent, cb, IntPtr.Zero); return rows;
    }

    public static void Click(int x, int y) {
        SetCursorPos(x, y);
        INPUT down = new INPUT { type = 0 };
        down.u.mi = new MOUSEINPUT { dwFlags = MOUSEEVENTF_LEFTDOWN };
        INPUT up = new INPUT { type = 0 };
        up.u.mi = new MOUSEINPUT { dwFlags = MOUSEEVENTF_LEFTUP };
        SendInput(2, new INPUT[] { down, up }, Marshal.SizeOf(typeof(INPUT)));
    }

    public static void Key(ushort vk) {
        INPUT down = new INPUT { type = 1 };
        down.u.ki = new KEYBDINPUT { wVk = vk };
        INPUT up = new INPUT { type = 1 };
        up.u.ki = new KEYBDINPUT { wVk = vk, dwFlags = KEYEVENTF_KEYUP };
        SendInput(2, new INPUT[] { down, up }, Marshal.SizeOf(typeof(INPUT)));
    }

    public static void ClickButton(IntPtr h) { SendMessageW(h, 0x00F5, IntPtr.Zero, IntPtr.Zero); }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowTextLengthW(IntPtr h);
    public static bool Focus(IntPtr h) { SetForegroundWindow(h); return GetForegroundWindow() == h; }
    public static string ForegroundTitle() {
        IntPtr h = GetForegroundWindow();
        if (h == IntPtr.Zero) return "";
        var sb = new StringBuilder(256); GetWindowTextW(h, sb, sb.Capacity); return sb.ToString();
    }
}
'@

function Read-Slots {
    $values = Get-ItemProperty $key
    $out = @{}
    foreach ($name in ($values.PSObject.Properties.Name | Where-Object { $_ -match '^(k|gp)0_\d+$' })) {
        $out[$name] = [int64]$values.$name
    }
    return $out
}

# Twenty distinct keys: F1..F12 then the numpad row, none of which the defaults use.
$keys = @(0x70..0x7B) + @(0x60..0x69)

$before = Read-Slots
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
    if (-not [Input]::Focus($root)) {
        $shell = New-Object -ComObject WScript.Shell
        $shell.AppActivate($proc.Id) | Out-Null
        Start-Sleep -Milliseconds 800
    }
    Write-Host "foreground: '$([Input]::ForegroundTitle())'"

    $rows = [Input]::Children($root)
    # The keyboard column sits at the smaller x; gamepad at the larger one.
    $keyboard = $rows | Where-Object { $_.Class -eq 'Edit' -and $_.X -lt 800 -and $_.X -gt 700 } | Sort-Object Y, X
    $gamepad = $rows | Where-Object { $_.Class -eq 'Edit' -and $_.X -gt 850 -and $_.X -lt 950 } | Sort-Object Y, X
    Write-Host "keyboard fields: $($keyboard.Count), gamepad fields: $($gamepad.Count)"

    $targets = @($keyboard)
    if ($IncludeGamepad) { $targets += $gamepad }
    $i = 0
    foreach ($field in $targets) {
        if ($i -ge $keys.Count) { break }
        $vk = $keys[$i]
        [Input]::Click($field.X + [int]($field.W / 2), $field.Y + [int]($field.H / 2))
        Start-Sleep -Milliseconds 120
        [Input]::Key([uint16]$vk)
        Start-Sleep -Milliseconds 120
        Write-Host ("  field {0,5} at ({1,4},{2,4}) <- VK 0x{3:x}" -f $field.Id, $field.X, $field.Y, $vk)
        $i++
    }

    Start-Sleep -Milliseconds 500
    $save = $null
    foreach ($row in $rows) { if (([Input]::ClassOf($row.Handle) -eq 'Button') -and ([Input]::Text($row.Handle) -like '*Save Settings*')) { $save = $row.Handle } }
    if ($null -eq $save) { throw 'No Save button' }
    [Input]::ClickButton($save)
    Start-Sleep -Seconds 3
}
finally {
    Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
}

$after = Read-Slots
Write-Host ''
Write-Host 'slot changes:'
foreach ($name in ($after.Keys | Sort-Object)) {
    if ($before[$name] -ne $after[$name]) { Write-Host ("  {0,-8} {1,12} -> {2}" -f $name, $before[$name], $after[$name]) }
}

foreach ($name in $before.Keys) { Set-ItemProperty -Path $key -Name $name -Value $before[$name] -Type DWord }
Write-Host 'settings restored from the pre-run snapshot'
