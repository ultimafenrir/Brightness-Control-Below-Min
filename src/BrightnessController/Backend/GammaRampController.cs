using System.Runtime.InteropServices;

namespace BrightnessController.Backend;

public sealed class GammaRampController : IDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<nint, GammaRamp> _originalRamps = [];
    private bool _disposed;
    private int _lastWin32Error;

    public event Action<string>? OperationFailed;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumDisplayMonitors(nint hdc, nint clipRect, EnumMonitorsProc callback, nint data);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfoEx monitorInfo);

    [DllImport("gdi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern nint CreateDC(string? driver, string device, string? output, nint initData);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool DeleteDC(nint dc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool GetDeviceGammaRamp(nint hdc, ref GammaRamp ramp);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool SetDeviceGammaRamp(nint hdc, ref GammaRamp ramp);

    private delegate bool EnumMonitorsProc(nint monitor, nint monitorDc, nint monitorRect, nint data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public int Size;
        public RECT Monitor;
        public RECT WorkArea;
        public uint Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct GammaRamp
    {
        public fixed ushort Red[256];
        public fixed ushort Green[256];
        public fixed ushort Blue[256];
    }

    public void Apply(double factor)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            factor = Math.Clamp(factor, 0.05, 1);
            var failures = 0;
            var monitors = 0;
            _lastWin32Error = 0;

            EnumDisplayMonitors(nint.Zero, nint.Zero, (monitor, dc, rect, data) =>
            {
                monitors++;
                var monitorDc = dc != nint.Zero ? dc : CreateMonitorDc(monitor);
                var createdDc = dc == nint.Zero && monitorDc != nint.Zero;
                if (monitorDc == nint.Zero)
                {
                    failures++;
                    _lastWin32Error = Marshal.GetLastWin32Error();
                    System.Diagnostics.Debug.WriteLine($"Monitor DC failed. Win32={_lastWin32Error}");
                    return true;
                }

                try
                {
                    if (!_originalRamps.TryGetValue(monitor, out var original))
                    {
                        original = default;

                        if (!GetDeviceGammaRamp(monitorDc, ref original))
                        {
                            failures++;
                            _lastWin32Error = Marshal.GetLastWin32Error();
                            System.Diagnostics.Debug.WriteLine($"Get gamma failed. Win32={_lastWin32Error}");
                            return true;
                        }

                        _originalRamps[monitor] = original;
                    }

                    var ramp = CreateScaledRamp(factor);
                    if (!SetDeviceGammaRamp(monitorDc, ref ramp))
                    {
                        failures++;
                        _lastWin32Error = Marshal.GetLastWin32Error();
                        System.Diagnostics.Debug.WriteLine($"Set gamma failed. Level={factor:P0}, Win32={_lastWin32Error}");
                    }
                }
                finally
                {
                    if (createdDc)
                        DeleteDC(monitorDc);
                }

                return true;
            }, nint.Zero);

            if (monitors == 0)
                OperationFailed?.Invoke("No monitors were found.");
            else if (failures > 0)
                OperationFailed?.Invoke($"{failures} monitor ramp update(s) failed (Win32 error {_lastWin32Error}). Gamma control may be blocked.");
        }
    }

    public void Restore()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            var failures = 0;
            var monitors = 0;

            EnumDisplayMonitors(nint.Zero, nint.Zero, (monitor, dc, rect, data) =>
            {
                monitors++;
                var monitorDc = dc != nint.Zero ? dc : CreateMonitorDc(monitor);
                var createdDc = dc == nint.Zero && monitorDc != nint.Zero;
                if (monitorDc == nint.Zero)
                {
                    failures++;
                    return true;
                }

                try
                {
                    if (!_originalRamps.TryGetValue(monitor, out var ramp))
                        ramp = CreateIdentityRamp();

                    if (!SetDeviceGammaRamp(monitorDc, ref ramp))
                    {
                        failures++;
                    }
                }
                finally
                {
                    if (createdDc)
                        DeleteDC(monitorDc);
                }

                return true;
            }, nint.Zero);

            if (failures == 0)
                _originalRamps.Clear();
            if (monitors > 0 && failures > 0)
                OperationFailed?.Invoke($"{failures} monitor ramp restore(s) failed.");
        }
    }

    private static unsafe GammaRamp CreateIdentityRamp()
    {
        var ramp = default(GammaRamp);
        for (var i = 0; i < 256; i++)
        {
            var value = (ushort)(i * 257);
            ramp.Red[i] = value;
            ramp.Green[i] = value;
            ramp.Blue[i] = value;
        }

        return ramp;
    }

    private static nint CreateMonitorDc(nint monitor)
    {
        var info = new MonitorInfoEx
        {
            Size = Marshal.SizeOf<MonitorInfoEx>()
        };

        if (!GetMonitorInfo(monitor, ref info))
            return nint.Zero;

        return CreateDC("DISPLAY", info.DeviceName, null, nint.Zero);
    }

    private static unsafe GammaRamp CreateScaledRamp(double factor)
    {
        var ramp = default(GammaRamp);
        for (var i = 0; i < 256; i++)
        {
            var value = (ushort)Math.Clamp((int)Math.Round(i * 257d * factor), 0, ushort.MaxValue);
            ramp.Red[i] = value;
            ramp.Green[i] = value;
            ramp.Blue[i] = value;
        }

        return ramp;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            Restore();
            _disposed = true;
        }
    }
}
