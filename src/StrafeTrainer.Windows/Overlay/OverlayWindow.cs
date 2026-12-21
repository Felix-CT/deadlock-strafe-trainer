using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using StrafeTrainer.Core.Overlay;

namespace StrafeTrainer.Windows.Overlay;

/// <summary>
/// Experimental live overlay: a click-through topmost window that never takes focus and draws an
/// <see cref="OverlayPanel"/> below the crosshair of the game window. It polls once per WPF frame
/// and is sized in device pixels from the game's client area, so the panel scales with the game
/// rather than with Windows display scaling.
/// </summary>
public sealed class OverlayWindow : Window
{
    /// <summary>Gap between the client center and the panel top, as a fraction of client height.</summary>
    public const double TopFraction = 0.09;

    /// <summary>Panel height as a fraction of the game's client height.</summary>
    public const double HeightFraction = 0.28;

    private const int ExtendedStyle = -20;
    private const long Layered = 0x80000, Transparent = 0x20, NoActivate = 0x8000000, ToolWindow = 0x80;
    private const uint NoActivateFlag = 0x10, NoOwnerZOrder = 0x200;
    private static readonly nint TopMost = -1;
    private readonly nint _game;
    private readonly Func<OverlayFrame?> _frames;
    private readonly OverlayPanel _panel = new() { SourceLabel = "LIVE   /   EXPERIMENTAL" };
    private readonly Viewbox _root;
    private readonly double _aspect;
    private Rect32 _placed;

    /// <summary>Creates the overlay for a game window.</summary>
    /// <param name="game">The window whose client area positions the panel.</param>
    /// <param name="frames">Called on the UI thread each frame; null hides the panel.</param>
    public OverlayWindow(nint game, Func<OverlayFrame?> frames)
    {
        ArgumentNullException.ThrowIfNull(frames);
        _game = game;
        _frames = frames;
        Title = "Strafe Trainer overlay";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        Focusable = false;
        IsHitTestVisible = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = Top = -32000;
        Width = Height = 1;

        _panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _aspect = _panel.DesiredSize.Width / _panel.DesiredSize.Height;
        Content = _root = new Viewbox { Stretch = Stretch.Uniform, Child = _panel, Opacity = 0 };
        SourceInitialized += (_, _) => AddExtendedStyles();
        CompositionTarget.Rendering += Poll;
        Closed += (_, _) => CompositionTarget.Rendering -= Poll;
    }

    /// <summary>The frame currently drawn, or null before the first reading.</summary>
    public OverlayFrame? Frame => _panel.Frame;

    /// <summary>Whether the panel is currently drawn.</summary>
    public bool IsShowingPanel => _root.Opacity > 0;

    /// <summary>
    /// Where the panel goes for a client rectangle in screen pixels: centered horizontally, its top
    /// <see cref="TopFraction"/> of the height below the center, keeping the panel's aspect ratio.
    /// </summary>
    public static Int32Rect Placement(Int32Rect client, double aspect)
    {
        var height = (int)Math.Round(client.Height * HeightFraction);
        var width = (int)Math.Round(height * aspect);
        return new Int32Rect(client.X + ((client.Width - width) / 2),
            client.Y + (client.Height / 2) + (int)Math.Round(client.Height * TopFraction), width, height);
    }

    // Styles are added before the window is first shown, so it is never activatable or hit-testable.
    private void AddExtendedStyles()
    {
        var handle = new WindowInteropHelper(this).Handle;
        var styles = (long)GetStyle(handle, ExtendedStyle) | Layered | Transparent | NoActivate | ToolWindow;
        Marshal.SetLastPInvokeError(0);
        if (SetStyle(handle, ExtendedStyle, (nint)styles) == 0 && Marshal.GetLastPInvokeError() != 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    private void Poll(object? sender, EventArgs args)
    {
        var frame = _frames();
        if (frame is null || !TryGetClient(out var client))
        {
            _root.Opacity = 0;
            return;
        }

        Place(Placement(client, _aspect));

        // An expiring frame is recreated on every poll; redraw it only once per reading.
        if (!(frame.Expired && _panel.Frame is { Expired: true } shown && shown.Sequence == frame.Sequence))
        {
            _panel.Show(frame);
        }

        _root.Opacity = 1;
    }

    private void Place(Int32Rect target)
    {
        var rect = new Rect32(target.X, target.Y, target.X + target.Width, target.Y + target.Height);
        if (rect == _placed)
        {
            return;
        }

        var handle = new WindowInteropHelper(this).Handle;
        if (handle != 0 && SetWindowPos(handle, TopMost, target.X, target.Y, target.Width, target.Height,
            NoActivateFlag | NoOwnerZOrder))
        {
            _placed = rect;
        }
    }

    private bool TryGetClient(out Int32Rect client)
    {
        client = default;
        var origin = default(Point32);
        if (IsIconic(_game) || !GetClientRect(_game, out var rect) || !ClientToScreen(_game, ref origin)
            || rect.Right <= 0 || rect.Bottom <= 0)
        {
            return false;
        }

        client = new Int32Rect(origin.X, origin.Y, rect.Right, rect.Bottom);
        return true;
    }

    private static nint GetStyle(nint window, int index) =>
        nint.Size == 8 ? GetWindowLongPtr(window, index) : GetWindowLong(window, index);

    private static nint SetStyle(nint window, int index, nint value) =>
        nint.Size == 8 ? SetWindowLongPtr(window, index, value) : SetWindowLong(window, index, (int)value);

    private record struct Rect32(int Left, int Top, int Right, int Bottom);

    private record struct Point32(int X, int Y);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint window, int index);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern nint GetWindowLong(nint window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern nint SetWindowLongPtr(nint window, int index, nint value);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern nint SetWindowLong(nint window, int index, int value);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height,
        uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(nint window, out Rect32 rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClientToScreen(nint window, ref Point32 point);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(nint window);
}
