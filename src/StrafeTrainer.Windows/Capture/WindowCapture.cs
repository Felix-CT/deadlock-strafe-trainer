using System.Runtime.InteropServices;
using StrafeTrainer.Core.Telemetry;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace StrafeTrainer.Windows.Capture;

/// <summary>Captures one borderless window and reads back only the three numeric HUD rows.</summary>
internal sealed class WindowCapture : IDisposable
{
    private readonly object _gate = new();
    private readonly byte[] _gray = new byte[GlyphReader.Width * GlyphReader.Height];
    private readonly byte[] _row = new byte[GlyphReader.Width * 4];
    private ID3D11Device? _device;
    private ID3D11DeviceContext? _context;
    private ID3D11Texture2D? _staging;
    private IDirect3DDevice? _winDevice;
    private GraphicsCaptureItem? _item;
    private Direct3D11CaptureFramePool? _pool;
    private GraphicsCaptureSession? _session;
    private bool _stopped;

    internal delegate void FrameHandler(double seconds, ReadOnlySpan<byte> pixels);
    internal event FrameHandler? Frame;
    internal event Action<string>? Failed;

    internal void Start(nint window)
    {
        if (!GraphicsCaptureSession.IsSupported())
        {
            throw new NotSupportedException("Windows Graphics Capture is unavailable.");
        }

        var factory = GraphicsCaptureItem.As<IItemInterop>();
        var iid = new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
        var pointer = factory.CreateForWindow(window, ref iid);
        try
        {
            _item = GraphicsCaptureItem.FromAbi(pointer);
        }
        finally
        {
            Marshal.Release(pointer);
        }

        if (_item.Size.Width != 2560 || _item.Size.Height != 1440)
        {
            throw new NotSupportedException($"Expected borderless 2560x1440, got {_item.Size.Width}x{_item.Size.Height}.");
        }

        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport,
            [FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0],
            out _device, out _context).CheckError();
        _staging = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm,
            GlyphReader.Width, GlyphReader.Height, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        using var dxgi = _device.QueryInterface<IDXGIDevice>();
        Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out var device));
        try
        {
            _winDevice = MarshalInterface<IDirect3DDevice>.FromAbi(device);
        }
        finally
        {
            Marshal.Release(device);
        }

        _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_winDevice,
            DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, _item.Size);
        _session = _pool.CreateCaptureSession(_item);
        _session.IsCursorCaptureEnabled = false;
        _item.Closed += OnClosed;
        _pool.FrameArrived += OnFrame;
        _session.StartCapture();
    }

    private void OnClosed(GraphicsCaptureItem sender, object args) => Failed?.Invoke("Game window closed.");

    private void OnFrame(Direct3D11CaptureFramePool sender, object args)
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            try
            {
                using var frame = sender.TryGetNextFrame();
                if (frame is null)
                {
                    return;
                }

                if (frame.ContentSize.Width != 2560 || frame.ContentSize.Height != 1440)
                {
                    _stopped = true;
                    Failed?.Invoke("Window resized. Restore borderless 2560x1440 and start again.");
                    return;
                }

                using var surface = frame.Surface;
                var iid = typeof(ID3D11Texture2D).GUID;
                using var source = new ID3D11Texture2D(surface.As<ISurfaceAccess>().GetInterface(ref iid));
                _context!.CopySubresourceRegion(_staging!, 0, 0, 0, 0, source, 0,
                    new Box(0, GlyphReader.Top, 0, GlyphReader.Width, GlyphReader.Top + GlyphReader.Height, 1));
                _context.Map(_staging!, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None, out var map).CheckError();
                try
                {
                    for (var y = 0; y < GlyphReader.Height; y++)
                    {
                        Marshal.Copy(map.DataPointer + y * (int)map.RowPitch, _row, 0, _row.Length);
                        for (int x = 0, i = 0; x < GlyphReader.Width; x++, i += 4)
                        {
                            _gray[y * GlyphReader.Width + x] =
                                (byte)((29 * _row[i] + 150 * _row[i + 1] + 77 * _row[i + 2]) >> 8);
                        }
                    }
                }
                finally
                {
                    _context.Unmap(_staging!, 0);
                }

                Frame?.Invoke(frame.SystemRelativeTime.TotalSeconds, _gray);
            }
            catch (Exception ex) when (ex is COMException or SharpGen.Runtime.SharpGenException or ObjectDisposedException)
            {
                _stopped = true;
                Failed?.Invoke(ex.Message);
            }
        }
    }

    /// <summary>Stops the frame pump before releasing GPU resources.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _stopped = true;
        }

        if (_item is not null)
        {
            _item.Closed -= OnClosed;
        }

        if (_pool is not null)
        {
            _pool.FrameArrived -= OnFrame;
        }

        _session?.Dispose();
        _pool?.Dispose();
        _winDevice?.Dispose();
        _staging?.Dispose();
        _context?.Dispose();
        _device?.Dispose();
    }

    [DllImport("d3d11.dll")]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice, out nint device);

    [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IItemInterop
    {
        nint CreateForWindow(nint window, ref Guid iid);
    }

    [ComImport, Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISurfaceAccess
    {
        nint GetInterface(ref Guid iid);
    }
}
