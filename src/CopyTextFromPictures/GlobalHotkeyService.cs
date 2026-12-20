using System.Runtime.InteropServices;

namespace CopyTextFromPictures;

internal sealed class GlobalHotkeyService : IDisposable
{
    private const int HotkeyId = 0x5142;
    private const string WindowClassName = "CopyTextFromPictures.HotkeyMessageWindow";
    private static GlobalHotkeyService? _current;
    private static readonly NativeMethods.WindowProc StaticWindowProc = WindowProcedure;

    private readonly IntPtr _windowHandle;
    private bool _disposed;

    public bool IsRegistered { get; }
    public event Action? HotkeyPressed;

    public GlobalHotkeyService()
    {
        if (_current is not null)
            throw new InvalidOperationException("Only one hotkey service can be active.");

        _current = this;
        var instance = NativeMethods.GetModuleHandle(null);
        var windowClass = new NativeMethods.WndClassEx
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.WndClassEx>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(StaticWindowProc),
            hInstance = instance,
            lpszClassName = WindowClassName
        };

        var atom = NativeMethods.RegisterClassEx(ref windowClass);
        if (atom == 0 && Marshal.GetLastWin32Error() != 1410)
        {
            _current = null;
            throw new InvalidOperationException("Could not register the global-shortcut message window.");
        }

        _windowHandle = NativeMethods.CreateWindowEx(
            0, WindowClassName, string.Empty, 0,
            0, 0, 0, 0,
            NativeMethods.HwndMessage, IntPtr.Zero, instance, IntPtr.Zero);

        if (_windowHandle == IntPtr.Zero)
        {
            _current = null;
            throw new InvalidOperationException("Could not create the global-shortcut message window.");
        }

        IsRegistered = NativeMethods.RegisterHotKey(
            _windowHandle,
            HotkeyId,
            NativeMethods.ModControl | NativeMethods.ModShift | NativeMethods.ModNoRepeat,
            NativeMethods.VkX);
    }

    private static IntPtr WindowProcedure(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message == NativeMethods.WmHotkey && wParam.ToInt32() == HotkeyId)
            _current?.HotkeyPressed?.Invoke();

        return NativeMethods.DefWindowProc(hWnd, message, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_windowHandle != IntPtr.Zero)
        {
            if (IsRegistered)
                NativeMethods.UnregisterHotKey(_windowHandle, HotkeyId);
            NativeMethods.DestroyWindow(_windowHandle);
        }

        if (_current == this)
            _current = null;
    }
}
