using System.Runtime.InteropServices;
using Gizmo86.Core.GameSettings;

namespace Gizmo86.Desktop;

internal static class KeyboardKeyCapture
{
    internal static int Capture(IntPtr window, CancellationToken cancellationToken)
    {
        bool released = false;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (GetForegroundWindow() != window)
            {
                released = false;
                cancellationToken.WaitHandle.WaitOne(20);
                continue;
            }
            int[] pressed = Enumerable.Range(8, 247)
                .Where(key => key is not (0x10 or 0x11 or 0x12) && (GetAsyncKeyState(key) & 0x8000) != 0)
                .ToArray();
            if (pressed.Length == 0) released = true;
            else if (released)
            {
                foreach (int key in pressed)
                {
                    uint mapped = MapVirtualKey((uint)key, 4);
                    if (mapped == 0) continue;
                    int scan = GameInputBindings.KeyboardScanCodeFromVirtualKey(key, mapped);
                    if (GameInputBindings.IsSupportedKeyboardValue(scan)) return scan;
                }
            }
            cancellationToken.WaitHandle.WaitOne(15);
        }
    }

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")] private static extern uint MapVirtualKey(uint code, uint type);
}
