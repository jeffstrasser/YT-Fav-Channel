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

    public static PixelBounds RestoreForDrag(PixelBounds full, PixelBounds restored,
        PixelBounds workArea, int cursorX, int cursorY)
    {
        if (!full.IsValid || !restored.IsValid || !workArea.IsValid)
            throw new ArgumentOutOfRangeException(nameof(full));

        var width = restored.Width;
        var height = restored.Height;
        if (width >= workArea.Width && height >= workArea.Height)
        {
            width = Math.Max((int)(workArea.Width * 0.75), Math.Min(480 * (int)workArea.Dpi / 96, workArea.Width));
            height = Math.Max((int)(workArea.Height * 0.75), Math.Min(270 * (int)workArea.Dpi / 96, workArea.Height));
        }

        var horizontal = Math.Clamp((cursorX - (double)full.Left) / full.Width, 0, 1);
        var vertical = Math.Clamp(cursorY - full.Top, 0, Math.Max(0, height - 1));
        return new(cursorX - (int)Math.Round(width * horizontal), cursorY - vertical,
            width, height, restored.Dpi);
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

    public static bool CoversWorkArea(Window window)
    {
        var bounds = Capture(window);
        var work = WorkArea(bounds);
        return bounds.Left <= work.Left && bounds.Top <= work.Top
            && bounds.Left + bounds.Width >= work.Left + work.Width
            && bounds.Top + bounds.Height >= work.Top + work.Height;
    }

    public static void RestoreForDrag(Window window)
    {
        var full = Capture(window);
        if (!GetCursorPos(out var cursor))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        var work = WorkArea(full);
        if (window.WindowState == WindowState.Maximized)
            window.WindowState = WindowState.Normal;
        var restored = Capture(window);
        var target = PixelBounds.RestoreForDrag(full, restored, work, cursor.X, cursor.Y);
        if (!SetWindowPos(new WindowInteropHelper(window).Handle, IntPtr.Zero,
            target.Left, target.Top, target.Width, target.Height, 0x14))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    private static PixelBounds WorkArea(PixelBounds bounds)
    {
        var rectangle = new NativeRect { Left = bounds.Left, Top = bounds.Top,
            Right = bounds.Left + bounds.Width, Bottom = bounds.Top + bounds.Height };
        var monitor = MonitorFromRect(ref rectangle, 2);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return new(info.Work.Left, info.Work.Top, info.Work.Right - info.Work.Left,
            info.Work.Bottom - info.Work.Top, bounds.Dpi);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public NativeRect Monitor, Work; public uint Flags; }
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect rectangle);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);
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
