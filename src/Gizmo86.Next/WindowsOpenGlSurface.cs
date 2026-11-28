using System.Runtime.InteropServices;
using OpenTK;
using OpenTK.Graphics.OpenGL4;

// Owns a double-buffered device context for a single WinForms HWND.
sealed class WindowsOpenGlSurface : IDisposable
{
    readonly nint window;
    nint dc, context;

    public WindowsOpenGlSurface(nint window)
    {
        this.window = window;
        try
        {
            dc = GetDC(window);
            if (dc == 0) throw new InvalidOperationException("Could not open the viewport device context.");
            var format = new PixelFormatDescriptor
            {
                Size = 40, Version = 1, Flags = 0x25, ColorBits = 24, DepthBits = 24
            };
            if (GetPixelFormat(dc) == 0)
            {
                int index = ChoosePixelFormat(dc, in format);
                if (index == 0 || !SetPixelFormat(dc, index, in format))
                    throw new InvalidOperationException("No double-buffered OpenGL pixel format is available.");
            }
            context = wglCreateContext(dc);
            MakeCurrent();
            var resolver = new Bindings();
            GL.LoadBindings(resolver);
            if (resolver.GetProcAddress("wglSwapIntervalEXT") is { } address && address != 0)
                Marshal.GetDelegateForFunctionPointer<SwapInterval>(address)(0);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void MakeCurrent()
    {
        if (context == 0 || !wglMakeCurrent(dc, context))
            throw new InvalidOperationException("The OpenGL context could not be made current.");
    }

    public void Present()
    {
        if (!SwapBuffers(dc)) throw new InvalidOperationException("Could not present the OpenGL preview.");
    }

    public void Dispose()
    {
        if (context != 0)
        {
            if (wglGetCurrentContext() == context) wglMakeCurrent(0, 0);
            wglDeleteContext(context);
            context = 0;
        }
        if (dc != 0)
        {
            ReleaseDC(window, dc);
            dc = 0;
        }
    }

    sealed class Bindings : IBindingsContext
    {
        static readonly nint module = NativeLibrary.Load("opengl32.dll", typeof(Bindings).Assembly, DllImportSearchPath.System32);

        public nint GetProcAddress(string name)
        {
            nint address = wglGetProcAddress(name);
            return address.ToInt64() is 0 or 1 or 2 or 3 or -1
                ? NativeLibrary.TryGetExport(module, name, out nint export) ? export : 0
                : address;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PixelFormatDescriptor
    {
        public ushort Size, Version;
        public uint Flags;
        public byte PixelType, ColorBits, RedBits, RedShift, GreenBits, GreenShift, BlueBits, BlueShift;
        public byte AlphaBits, AlphaShift, AccumBits, AccumRed, AccumGreen, AccumBlue, AccumAlpha;
        public byte DepthBits, StencilBits, AuxBuffers, LayerType, Reserved;
        public uint LayerMask, VisibleMask, DamageMask;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate int SwapInterval(int value);
    [DllImport("user32.dll")] static extern nint GetDC(nint window);
    [DllImport("user32.dll")] static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] static extern int GetPixelFormat(nint dc);
    [DllImport("gdi32.dll")] static extern int ChoosePixelFormat(nint dc, in PixelFormatDescriptor format);
    [DllImport("gdi32.dll")] static extern bool SetPixelFormat(nint dc, int index, in PixelFormatDescriptor format);
    [DllImport("gdi32.dll")] static extern bool SwapBuffers(nint dc);
    [DllImport("opengl32.dll")] static extern nint wglCreateContext(nint dc);
    [DllImport("opengl32.dll")] static extern nint wglGetCurrentContext();
    [DllImport("opengl32.dll")] static extern bool wglMakeCurrent(nint dc, nint context);
    [DllImport("opengl32.dll")] static extern bool wglDeleteContext(nint context);
    [DllImport("opengl32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)] static extern nint wglGetProcAddress(string name);
}
