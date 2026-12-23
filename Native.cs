using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Tayf;

internal static class Native
{
    // ---- Büyüteç API'si: Windows'un kendi tam ekran renk katmanı
    [DllImport("Magnification.dll")] public static extern bool MagInitialize();
    [DllImport("Magnification.dll")] public static extern bool MagUninitialize();
    [DllImport("Magnification.dll")] public static extern bool MagSetFullscreenColorEffect([In] float[] m);
    [DllImport("Magnification.dll")] public static extern bool MagGetFullscreenColorEffect([Out] float[] m);

    // ---- GDI
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr CreateDC(string driver, string? device, string? output, IntPtr mode);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern bool SetDeviceGammaRamp(IntPtr dc, [In] ushort[] ramp);
    [DllImport("gdi32.dll")] public static extern bool GetDeviceGammaRamp(IntPtr dc, [Out] ushort[] ramp);

    // ---- Ekranlar
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MONITORINFOEX
    {
        public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }
    public delegate bool MonitorEnumProc(IntPtr mon, IntPtr dc, IntPtr rect, IntPtr data);
    [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnumProc cb, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFOEX mi);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public uint dmFields;
        public int dmPositionX, dmPositionY; public uint dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public ushort dmLogPixels; public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public uint dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int ChangeDisplaySettingsEx(string dev, ref DEVMODE dm, IntPtr hwnd, uint flags, IntPtr p);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "ChangeDisplaySettingsExW")] public static extern int ResetDisplaySettings(string dev, IntPtr dm, IntPtr hwnd, uint flags, IntPtr p);

    [DllImport("user32.dll")] public static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] public static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] byte[] p, ref uint modes, [Out] byte[] m, IntPtr topo);
    [DllImport("user32.dll")] public static extern int SetDisplayConfig(uint paths, [In] byte[] p, uint modes, [In] byte[] m, uint flags);
    [DllImport("user32.dll")] public static extern int DisplayConfigGetDeviceInfo([In, Out] byte[] packet);

    // ---- Monitörün kendi menüsü (DDC/CI)
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct PHYSICAL_MONITOR { public IntPtr h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string name; }
    [DllImport("dxva2.dll")] public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr mon, out uint n);
    [DllImport("dxva2.dll")] public static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr mon, uint n, [Out] PHYSICAL_MONITOR[] arr);
    [DllImport("dxva2.dll")] public static extern bool DestroyPhysicalMonitor(IntPtr h);
    [DllImport("dxva2.dll")] public static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte code, IntPtr type, out uint cur, out uint max);
    [DllImport("dxva2.dll")] public static extern bool SetVCPFeature(IntPtr h, byte code, uint val);

    // ---- Pencereler, kısayollar
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
    [DllImport("dwmapi.dll")] public static extern int DwmFlush();

    // ---- NVIDIA sürücüsü (Digital Vibrance)
    [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr NvQuery(uint id);
}

/// NVIDIA Digital Vibrance. Yüzde olarak okur ve yazar (50 = sürücünün normali).
internal sealed class NvVibrance
{
    [StructLayout(LayoutKind.Sequential)] struct Info { public uint Version; public int Cur, Min, Max, Def; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DInit();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DEnum(int i, out IntPtr h);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DInfo(IntPtr h, uint output, ref Info info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DName(IntPtr h, StringBuilder name);

    readonly DEnum? _enum; readonly DInfo? _get, _set; readonly DName? _name;
    public bool Available { get; }

    public NvVibrance()
    {
        try
        {
            if (Get<DInit>(0x0150E828) is not { } init || init() != 0) return;
            _enum = Get<DEnum>(0x9ABDD40D); _get = Get<DInfo>(0x0E45002D); _set = Get<DInfo>(0x4A82C2B1); _name = Get<DName>(0x22A78B05);
            Available = _enum != null && _get != null && _set != null && Read() != null;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
    }

    static T? Get<T>(uint id) where T : Delegate
    {
        var p = Native.NvQuery(id);
        return p == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer<T>(p);
    }

    static Info New() => new() { Version = (uint)Marshal.SizeOf<Info>() | 0x10000 };

    public int? Read()
    {
        if (_enum == null || _get == null || _enum(0, out var h) != 0) return null;
        var i = New();
        if (_get(h, 0, ref i) != 0 || i.Max <= i.Min) return null;
        return (int)Math.Round(100.0 * (i.Cur - i.Min) / (i.Max - i.Min));
    }

    public bool Write(int percent)
    {
        if (_enum == null || _get == null || _set == null) return false;
        bool any = false;
        for (int n = 0; n < 16 && _enum(n, out var h) == 0; n++)
        {
            var i = New();
            if (_get(h, 0, ref i) != 0) continue;
            i.Cur = i.Min + (int)Math.Round((i.Max - i.Min) * Math.Clamp(percent, 0, 100) / 100.0);
            any |= _set(h, 0, ref i) == 0;
        }
        return any;
    }
}
