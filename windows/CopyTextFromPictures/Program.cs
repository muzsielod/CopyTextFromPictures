using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CopyTextFromPictures;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApplicationContext());
    }
}

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly NotifyIcon _trayIcon;
    private readonly HotkeyWindow? _hotkeyWindow;
    private readonly ContextMenuStrip _menu;
    private SelectionOverlay? _overlay;
    private bool _exiting;

    public TrayApplicationContext()
    {
        _menu = new ContextMenuStrip();
        _menu.Items.Add("Capture text (Ctrl+Shift+X)", null, (_, _) => BeginCapture());
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("Exit", null, (_, _) => ExitThread());

        _trayIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "Copy Text From Pictures",
            ContextMenuStrip = _menu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => BeginCapture();

        try
        {
            _hotkeyWindow = new HotkeyWindow(BeginCapture);
            _trayIcon.ShowBalloonTip(
                1800,
                "Copy Text From Pictures is ready",
                "Press Ctrl+Shift+X, then drag around text on your screen.",
                ToolTipIcon.Info);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            // Keep the tray-menu capture action available if another app owns this hotkey.
            _hotkeyWindow = null;
            _trayIcon.ShowBalloonTip(
                4000,
                "Global shortcut unavailable",
                ex.Message + " You can still start a capture from the tray menu.",
                ToolTipIcon.Warning);
        }
    }

    private void BeginCapture()
    {
        if (_exiting || _overlay is not null)
            return;

        _overlay = new SelectionOverlay(
            bitmap =>
            {
                _overlay = null;
                ProcessCaptureAsync(bitmap);
            },
            () => _overlay = null);

        _overlay.Show();
        _overlay.Activate();
        _overlay.Focus();
    }

    private async void ProcessCaptureAsync(Bitmap bitmap)
    {
        using (bitmap)
        {
            try
            {
                var text = await OcrService.RecognizeAsync(bitmap);
                if (string.IsNullOrWhiteSpace(text))
                {
                    Notify("No text found", "Try selecting a larger or sharper area.", ToolTipIcon.Warning);
                    return;
                }

                await SetClipboardTextAsync(text);
                var count = text.Length.ToString("N0");
                Notify("Text copied", $"{count} characters copied to the clipboard.", ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                Notify("Text extraction failed", ex.Message, ToolTipIcon.Error);
            }
        }
    }

    private static async Task SetClipboardTextAsync(string text)
    {
        // Clipboard can be briefly locked by another process. Retry on the UI thread.
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                Clipboard.SetText(text);
                return;
            }
            catch (ExternalException) when (attempt < 3)
            {
                await Task.Delay(100);
            }
        }

        Clipboard.SetText(text);
    }

    private void Notify(string title, string message, ToolTipIcon icon)
    {
        _trayIcon.BalloonTipTitle = title;
        _trayIcon.BalloonTipText = message.Length > 240 ? message[..237] + "..." : message;
        _trayIcon.BalloonTipIcon = icon;
        _trayIcon.ShowBalloonTip(2500);
    }

    protected override void ExitThreadCore()
    {
        if (_exiting)
            return;

        _exiting = true;
        _overlay?.Close();
        _hotkeyWindow?.Dispose();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _menu.Dispose();
        base.ExitThreadCore();
    }
}

internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    private const int WmHotkey = 0x0312;
    private const int HotkeyId = 0x4C21;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModNoRepeat = 0x4000;
    private readonly Action _onHotkey;
    private bool _registered;

    public HotkeyWindow(Action onHotkey)
    {
        _onHotkey = onHotkey;
        CreateHandle(new CreateParams { Caption = "CopyTextFromPictures.Hotkey" });

        _registered = RegisterHotKey(
            Handle,
            HotkeyId,
            ModControl | ModShift | ModNoRepeat,
            (uint)Keys.X);

        if (!_registered)
        {
            var error = Marshal.GetLastWin32Error();
            DestroyHandle();
            throw new System.ComponentModel.Win32Exception(
                error,
                "Could not register Ctrl+Shift+X. Another application may already use this shortcut.");
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam.ToInt32() == HotkeyId)
        {
            _onHotkey();
            return;
        }

        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (_registered)
        {
            UnregisterHotKey(Handle, HotkeyId);
            _registered = false;
        }

        DestroyHandle();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}