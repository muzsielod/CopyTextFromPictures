using System.ComponentModel;
using System.Runtime.InteropServices;

namespace CopyTextFromPictures;

internal sealed class GlobalHotkeyService : IDisposable
{
    private const int HotkeyId = 0x5142;
    private const string WindowClassName = "CopyTextFromPictures.HotkeyWindow";
    private static GlobalHotkeyService? _current;
    private static readonly NativeMethods.WindowProc StaticWindowProc = WindowProcedure;

    private readonly IntPtr _windowHandle;
    private bool _disposed;

    public bool IsRegistered { get; }
    public int RegistrationError { get; }
    public string RegistrationErrorMessage =>
        RegistrationError == 0 ? "No Windows error was reported." : new Win32Exception(RegistrationError).Message;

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

        // Use a hidden, ordinary top-level window as the RegisterHotKey target.
        // This receives WM_HOTKEY directly without relying on a message-only HWND.
        _windowHandle = NativeMethods.CreateWindowEx(
            NativeMethods.WsExToolWindow,
            WindowClassName,
            string.Empty,
            NativeMethods.WsPopup,
            0, 0, 0, 0,
            IntPtr.Zero,
            IntPtr.Zero,
            instance,
            IntPtr.Zero);

        if (_windowHandle == IntPtr.Zero)
        {
            _current = null;
            throw new InvalidOperationException("Could not create the hidden global-shortcut window.");
        }

        IsRegistered = NativeMethods.RegisterHotKey(
            _windowHandle,
            HotkeyId,
            NativeMethods.ModControl | NativeMethods.ModShift | NativeMethods.ModNoRepeat,
            NativeMethods.VkX);

        RegistrationError = IsRegistered ? 0 : Marshal.GetLastWin32Error();
    }

    private static IntPtr WindowProcedure(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message == NativeMethods.WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            _current?.HotkeyPressed?.Invoke();
            return IntPtr.Zero;
        }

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
