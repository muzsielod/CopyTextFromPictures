using System.Drawing;
using System.Runtime.InteropServices;

namespace CopyTextFromPictures;

internal sealed class RegionSelectionOverlay
{
    private const string WindowClassName = "CopyTextFromPictures.SelectionOverlay";
    private const byte OverlayOpacity = 150;
    private static RegionSelectionOverlay? _active;
    private static readonly NativeMethods.WindowProc StaticWindowProc = WindowProcedure;

    private readonly TaskCompletionSource<Rectangle?> _completion;
    private IntPtr _windowHandle;
    private int _virtualLeft;
    private int _virtualTop;
    private int _virtualWidth;
    private int _virtualHeight;
    private NativeMethods.Point _dragStart;
    private Rectangle _selection;
    private bool _dragging;
    private bool _finished;

    private RegionSelectionOverlay(TaskCompletionSource<Rectangle?> completion)
    {
        _completion = completion;
    }

    public static Task<Rectangle?> SelectAsync()
    {
        var completion = new TaskCompletionSource<Rectangle?>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var overlay = new RegionSelectionOverlay(completion);
        var thread = new Thread(overlay.RunMessageLoop)
        {
            IsBackground = true,
            Name = "Copy Text from Pictures selection overlay"
        };

        try
        {
            // Keep the native overlay's message pump independent of the WinUI
            // dispatcher. Hiding the main window must not suspend mouse input.
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
        catch (Exception ex)
        {
            completion.TrySetException(ex);
        }

        return completion.Task;
    }

    private void RunMessageLoop()
    {
        try
        {
            Show();

            while (true)
            {
                var messageResult = NativeMethods.GetMessage(
                    out var message,
                    IntPtr.Zero,
                    0,
                    0);

                if (messageResult == 0)
                    break;

                if (messageResult == -1)
                    throw new System.ComponentModel.Win32Exception(
                        Marshal.GetLastWin32Error(),
                        "The screen-selection message loop could not read Windows messages.");

                NativeMethods.TranslateMessage(ref message);
                NativeMethods.DispatchMessage(ref message);
            }
        }
        catch (Exception ex)
        {
            var handle = _windowHandle;
            _windowHandle = IntPtr.Zero;

            if (_active == this)
                _active = null;

            if (handle != IntPtr.Zero)
                NativeMethods.DestroyWindow(handle);

            _completion.TrySetException(ex);
        }
    }

    private void Show()
    {
        _virtualLeft = NativeMethods.GetSystemMetrics(NativeMethods.SmXVirtualScreen);
        _virtualTop = NativeMethods.GetSystemMetrics(NativeMethods.SmYVirtualScreen);
        _virtualWidth = NativeMethods.GetSystemMetrics(NativeMethods.SmCxVirtualScreen);
        _virtualHeight = NativeMethods.GetSystemMetrics(NativeMethods.SmCyVirtualScreen);

        if (_virtualWidth <= 0 || _virtualHeight <= 0)
            throw new InvalidOperationException("Windows did not report a valid desktop area.");

        var instance = NativeMethods.GetModuleHandle(null);
        var windowClass = new NativeMethods.WndClassEx
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.WndClassEx>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(StaticWindowProc),
            hInstance = instance,
            hbrBackground = NativeMethods.GetStockObject(NativeMethods.BlackBrush),
            lpszClassName = WindowClassName
        };

        var atom = NativeMethods.RegisterClassEx(ref windowClass);
        if (atom == 0 && Marshal.GetLastWin32Error() != 1410)
            throw new InvalidOperationException("Could not register the screen-selection overlay.");

        _active = this;
        _windowHandle = NativeMethods.CreateWindowEx(
            NativeMethods.WsExToolWindow | NativeMethods.WsExTopmost | NativeMethods.WsExLayered,
            WindowClassName,
            "Copy Text from Pictures - Select an area",
            NativeMethods.WsPopup,
            _virtualLeft,
            _virtualTop,
            _virtualWidth,
            _virtualHeight,
            IntPtr.Zero,
            IntPtr.Zero,
            instance,
            IntPtr.Zero);

        if (_windowHandle == IntPtr.Zero)
        {
            _active = null;
            throw new InvalidOperationException("Could not open the screen-selection overlay.");
        }

        NativeMethods.SetLayeredWindowAttributes(_windowHandle, 0, OverlayOpacity, NativeMethods.LwaAlpha);
        NativeMethods.ShowWindow(_windowHandle, NativeMethods.SwShow);
        NativeMethods.SetForegroundWindow(_windowHandle);
        NativeMethods.SetFocus(_windowHandle);
        NativeMethods.InvalidateRect(_windowHandle, IntPtr.Zero, true);
    }

    private static IntPtr WindowProcedure(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        var overlay = _active;
        return overlay is null
            ? NativeMethods.DefWindowProc(hWnd, message, wParam, lParam)
            : overlay.HandleMessage(hWnd, message, wParam, lParam);
    }

    private IntPtr HandleMessage(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        switch (message)
        {
            case NativeMethods.WmSetCursor:
                NativeMethods.SetCursor(NativeMethods.LoadCursor(IntPtr.Zero, NativeMethods.IdcCross));
                return new IntPtr(1);

            case NativeMethods.WmLButtonDown:
                if (NativeMethods.GetCursorPos(out _dragStart))
                {
                    _dragging = true;
                    _selection = new Rectangle(_dragStart.X - _virtualLeft, _dragStart.Y - _virtualTop, 0, 0);
                    NativeMethods.SetCapture(hWnd);
                    NativeMethods.InvalidateRect(hWnd, IntPtr.Zero, false);
                }
                return IntPtr.Zero;

            case NativeMethods.WmMouseMove:
                if (_dragging)
                {
                    UpdateSelection();
                    NativeMethods.InvalidateRect(hWnd, IntPtr.Zero, false);
                }
                return IntPtr.Zero;

            case NativeMethods.WmLButtonUp:
                if (_dragging)
                {
                    UpdateSelection();
                    _dragging = false;
                    NativeMethods.ReleaseCapture();

                    Rectangle? chosen = _selection.Width >= 8 && _selection.Height >= 8
                        ? new Rectangle(_selection.Left + _virtualLeft, _selection.Top + _virtualTop, _selection.Width, _selection.Height)
                        : null;

                    Complete(chosen);
                }
                return IntPtr.Zero;

            case NativeMethods.WmKeyDown:
                if (wParam.ToInt32() == NativeMethods.VkEscape)
                    Complete(null);
                return IntPtr.Zero;

            case NativeMethods.WmEraseBkgnd:
                return new IntPtr(1);

            case NativeMethods.WmPaint:
                Paint(hWnd);
                return IntPtr.Zero;

            case NativeMethods.WmClose:
                Complete(null);
                return IntPtr.Zero;

            default:
                return NativeMethods.DefWindowProc(hWnd, message, wParam, lParam);
        }
    }

    private void UpdateSelection()
    {
        if (!NativeMethods.GetCursorPos(out var current))
            return;

        var left = Math.Min(_dragStart.X, current.X) - _virtualLeft;
        var top = Math.Min(_dragStart.Y, current.Y) - _virtualTop;
        var right = Math.Max(_dragStart.X, current.X) - _virtualLeft;
        var bottom = Math.Max(_dragStart.Y, current.Y) - _virtualTop;
        _selection = Rectangle.FromLTRB(left, top, right, bottom);
    }

    private void Paint(IntPtr hWnd)
    {
        var hdc = NativeMethods.BeginPaint(hWnd, out var paint);
        try
        {
            var client = new NativeMethods.Rect
            {
                Left = 0,
                Top = 0,
                Right = _virtualWidth,
                Bottom = _virtualHeight
            };
            NativeMethods.FillRect(hdc, ref client, NativeMethods.GetStockObject(NativeMethods.BlackBrush));
            NativeMethods.SetBkMode(hdc, NativeMethods.Transparent);
            NativeMethods.SetTextColor(hdc, NativeMethods.Rgb(245, 248, 255));

            var instructions = new NativeMethods.Rect
            {
                Left = 20,
                Top = 22,
                Right = Math.Max(240, _virtualWidth - 20),
                Bottom = 62
            };
            NativeMethods.DrawText(
                hdc,
                "Drag to select text   |   Esc to cancel",
                -1,
                ref instructions,
                NativeMethods.DtCenter | NativeMethods.DtVCenter | NativeMethods.DtSingleLine);

            if (_dragging || _selection.Width > 0 || _selection.Height > 0)
            {
                var pen = NativeMethods.CreatePen(
                    NativeMethods.PsSolid,
                    3,
                    NativeMethods.Rgb(68, 220, 180));
                var oldPen = NativeMethods.SelectObject(hdc, pen);
                var oldBrush = NativeMethods.SelectObject(hdc, NativeMethods.GetStockObject(NativeMethods.HollowBrush));

                NativeMethods.Rectangle(
                    hdc,
                    _selection.Left,
                    _selection.Top,
                    _selection.Right,
                    _selection.Bottom);

                NativeMethods.SelectObject(hdc, oldBrush);
                NativeMethods.SelectObject(hdc, oldPen);
                NativeMethods.DeleteObject(pen);
            }
        }
        finally
        {
            NativeMethods.EndPaint(hWnd, ref paint);
        }
    }

    private void Complete(Rectangle? selection)
    {
        if (_finished)
            return;

        _finished = true;
        var handle = _windowHandle;
        _windowHandle = IntPtr.Zero;
        if (_active == this)
            _active = null;

        if (handle != IntPtr.Zero)
        {
            NativeMethods.ReleaseCapture();
            NativeMethods.DestroyWindow(handle);
        }

        // End the dedicated native message pump after the selection window
        // has been destroyed. The async caller resumes on its own UI dispatcher.
        NativeMethods.PostQuitMessage(0);
        _completion.TrySetResult(selection);
    }
}
