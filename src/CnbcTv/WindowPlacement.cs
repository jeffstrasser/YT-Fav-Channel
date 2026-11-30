using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace CnbcTv;

public sealed record PixelBounds(int Left, int Top, int Width, int Height, uint Dpi)
{
    public bool IsValid => Left is >= -100000 and <= 100000
        && Top is >= -100000 and <= 100000
        && Width is > 0 and <= 20000 && Height is > 0 and <= 20000
        && Dpi is >= 48 and <= 768;

    public PixelBounds Fit(PixelBounds workArea, uint dpi)
    {
        if (!IsValid || !workArea.IsValid || dpi is < 48 or > 768)
        {
            throw new ArgumentOutOfRangeException(nameof(workArea));
        }

        var width = (int)Math.Clamp(Math.Round(Width * (double)dpi / Dpi),
            Math.Min(480 * dpi / 96, workArea.Width), workArea.Width);
        var height = (int)Math.Clamp(Math.Round(Height * (double)dpi / Dpi),
            Math.Min(270 * dpi / 96, workArea.Height), workArea.Height);
        return new(Math.Clamp(Left, workArea.Left, workArea.Left + workArea.Width - width),
            Math.Clamp(Top, workArea.Top, workArea.Top + workArea.Height - height),
            width, height, dpi);
    }
}

internal static class WindowPlacement
{
    public static PixelBounds Capture(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (!GetWindowRect(handle, out var rectangle))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        var dpi = GetDpiForWindow(handle);
        var bounds = new PixelBounds(rectangle.Left, rectangle.Top,
            rectangle.Right - rectangle.Left, rectangle.Bottom - rectangle.Top, dpi);
        return bounds.IsValid ? bounds : throw new InvalidOperationException("Window bounds or DPI are invalid.");
    }

    public static void Restore(Window window, PixelBounds saved)
    {
        var rectangle = new NativeRect { Left = saved.Left, Top = saved.Top,
            Right = saved.Left + saved.Width, Bottom = saved.Top + saved.Height };
        var monitor = MonitorFromRect(ref rectangle, 2);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        Marshal.ThrowExceptionForHR(GetDpiForMonitor(monitor, 0, out var dpi, out _));
        var work = new PixelBounds(info.Work.Left, info.Work.Top,
            info.Work.Right - info.Work.Left, info.Work.Bottom - info.Work.Top, dpi);
        var fitted = saved.Fit(work, dpi);
        if (!SetWindowPos(new WindowInteropHelper(window).Handle, IntPtr.Zero,
            fitted.Left, fitted.Top, fitted.Width, fitted.Height, 0x14))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public NativeRect Monitor, Work; public uint Flags; }
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect rectangle);
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(ref NativeRect rectangle, uint flags);
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
