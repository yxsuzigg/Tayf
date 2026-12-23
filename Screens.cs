using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Tayf;

public sealed record ScreenInfo(string Device, string Name, IntPtr Handle, int X, int Y, int W, int H, bool Primary);

public static class Screens
{
    static ScreenInfo[]? _cache;
    public static void Refresh() => _cache = null;

    public static ScreenInfo[] All()
    {
        if (_cache != null) return _cache;
        var names = Paths().ToDictionary(p => p.Device, p => p.Name);
        var list = new List<ScreenInfo>();
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, _, _, _) =>
        {
            var mi = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
            if (Native.GetMonitorInfo(h, ref mi))
            {
                var r = mi.rcMonitor; var n = names.GetValueOrDefault(mi.szDevice, "");
                list.Add(new ScreenInfo(mi.szDevice, n.Length > 0 ? n : $"Ekran {list.Count + 1}", h, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, (mi.dwFlags & 1) != 0));
            }
            return true;
        }, IntPtr.Zero);
        return _cache = list.OrderByDescending(s => s.Primary).ToArray();
    }

    // ---- Çözünürlük
    static Native.DEVMODE NewMode() => new() { dmDeviceName = "", dmFormName = "", dmSize = (ushort)Marshal.SizeOf<Native.DEVMODE>() };

    public static ScreenMode? Current(string dev)
    {
        var m = NewMode();
        return Native.EnumDisplaySettings(dev, -1, ref m) ? new ScreenMode((int)m.dmPelsWidth, (int)m.dmPelsHeight, (int)m.dmDisplayFrequency) : null;
    }

    public static List<ScreenMode> Modes(string dev)
    {
        var set = new HashSet<ScreenMode>();
        for (int i = 0; ; i++)
        {
            var m = NewMode();
            if (!Native.EnumDisplaySettings(dev, i, ref m)) break;
            if (m.dmBitsPerPel == 32 && m.dmPelsWidth >= 800) set.Add(new ScreenMode((int)m.dmPelsWidth, (int)m.dmPelsHeight, (int)m.dmDisplayFrequency));
        }
        return set.OrderByDescending(m => m.W).ThenByDescending(m => m.H).ThenByDescending(m => m.Hz).ToList();
    }

    public enum Change { Test = 2, Temporary = 0, Keep = 1 }

    /// null: oldu. Aksi hâlde kullanıcıya gösterilecek sebep.
    public static string? Set(string dev, ScreenMode mode, Change how)
    {
        var m = NewMode();
        if (!Native.EnumDisplaySettings(dev, -1, ref m)) return "Ekran okunamadı.";
        m.dmPelsWidth = (uint)mode.W; m.dmPelsHeight = (uint)mode.H; m.dmDisplayFrequency = (uint)mode.Hz;
        m.dmFields = 0x80000 | 0x100000 | 0x400000;
        int r = Native.ChangeDisplaySettingsEx(dev, ref m, IntPtr.Zero, 2, IntPtr.Zero);
        if (r == 0 && how != Change.Test) r = Native.ChangeDisplaySettingsEx(dev, ref m, IntPtr.Zero, (uint)how, IntPtr.Zero);
        return r switch { 0 => null, -2 => "Bu ekran o değeri desteklemiyor.", 1 => "Bu değer için bilgisayarın yeniden başlaması gerekiyor.", _ => "Windows bu değeri kabul etmedi." };
    }

    /// Geçici değişikliği bırakıp Windows'ta kayıtlı çözünürlüğe döner.
    public static void Reset(string dev) => Native.ResetDisplaySettings(dev, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);

    // ---- Ölçekleme ve HDR (DisplayConfig, ham bayt düzeniyle)
    const int PathSize = 72, ModeSize = 64, ScalingAt = 44;
    public static readonly (string Name, uint Value)[] Scalings = { ("Oranı koru", 4), ("Ortala", 2), ("Tam ekran", 3) };
    sealed record PathInfo(int Index, string Device, string Name, uint Scaling, bool Hdr);

    static (byte[] p, uint np, byte[] m, uint nm)? Query()
    {
        if (Native.GetDisplayConfigBufferSizes(2, out var np, out var nm) != 0) return null;
        var p = new byte[np * PathSize]; var m = new byte[nm * ModeSize];
        return Native.QueryDisplayConfig(2, ref np, p, ref nm, m, IntPtr.Zero) == 0 ? (p, np, m, nm) : null;
    }

    static byte[] Packet(int type, int size, byte[] path, int adapterAt)
    {
        var b = new byte[size];
        BitConverter.GetBytes(type).CopyTo(b, 0); BitConverter.GetBytes(size).CopyTo(b, 4);
        Array.Copy(path, adapterAt, b, 8, 12);
        return b;
    }

    static string Text(byte[] b, int at, int chars) => Encoding.Unicode.GetString(b, at, chars * 2).Split('\0')[0];

    static List<PathInfo> Paths()
    {
        var list = new List<PathInfo>();
        if (Query() is not { } q) return list;
        for (int i = 0; i < q.np; i++)
        {
            int o = i * PathSize;
            var src = Packet(1, 84, q.p, o); var dst = Packet(2, 420, q.p, o + 20); var hdr = Packet(9, 32, q.p, o + 20);
            if (Native.DisplayConfigGetDeviceInfo(src) != 0) continue;
            string name = Native.DisplayConfigGetDeviceInfo(dst) == 0 ? Text(dst, 36, 64) : "";
            bool on = Native.DisplayConfigGetDeviceInfo(hdr) == 0 && (hdr[20] & 2) != 0;
            var dev = Text(src, 20, 32);
            if (list.All(x => x.Device != dev)) list.Add(new PathInfo(i, dev, name, BitConverter.ToUInt32(q.p, o + ScalingAt), on));
        }
        return list;
    }

    public static bool Hdr(string dev) => Paths().FirstOrDefault(p => p.Device == dev)?.Hdr ?? false;
    public static uint Scaling(string dev) => Paths().FirstOrDefault(p => p.Device == dev)?.Scaling ?? 0;

    public static bool SetScaling(string dev, uint value, bool testOnly = false)
    {
        if (Query() is not { } q || Paths().FirstOrDefault(p => p.Device == dev) is not { } path) return false;
        BitConverter.GetBytes(value).CopyTo(q.p, path.Index * PathSize + ScalingAt);
        return Native.SetDisplayConfig(q.np, q.p, q.nm, q.m, (testOnly ? 0x40u : 0x80u | 0x200u) | 0x20 | 0x400) == 0;
    }
}

/// Monitörün kendi parlaklık/kontrast ayarı. Yavaş bir hat olduğu için arka planda çalışır.
public sealed class MonitorPanel
{
    public sealed record Reading(uint Value, uint Max);
    public const byte Brightness = 0x10, Contrast = 0x12;
    static readonly SemaphoreSlim Line = new(1, 1);
    readonly Dictionary<(string, byte), uint> _wanted = new();
    readonly Dictionary<(string, byte), uint> _first = new();

    static T? With<T>(ScreenInfo s, Func<IntPtr, T?> f) where T : class
    {
        if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(s.Handle, out var n) || n == 0) return null;
        var arr = new Native.PHYSICAL_MONITOR[n];
        if (!Native.GetPhysicalMonitorsFromHMONITOR(s.Handle, n, arr)) return null;
        try { return f(arr[0].h); } finally { foreach (var a in arr) Native.DestroyPhysicalMonitor(a.h); }
    }

    public async Task<Reading?> Read(ScreenInfo s, byte code)
    {
        await Line.WaitAsync();
        try
        {
            var r = await Task.Run(() => With(s, h =>
            {
                for (int i = 0; i < 3; i++) { if (Native.GetVCPFeatureAndVCPFeatureReply(h, code, IntPtr.Zero, out var c, out var m) && m > 0) return new Reading(c, m); Thread.Sleep(60); }
                return null;
            }));
            if (r != null) _first.TryAdd((s.Device, code), r.Value);
            return r;
        }
        finally { Line.Release(); }
    }

    public async void Write(ScreenInfo s, byte code, uint value)
    {
        lock (_wanted) _wanted[(s.Device, code)] = value;
        await Task.Delay(140); await Line.WaitAsync();
        try
        {
            uint v;
            lock (_wanted) if (!_wanted.Remove((s.Device, code), out v)) return; // daha yeni değer zaten yazıldı
            await Task.Run(() => With(s, h => { Native.SetVCPFeature(h, code, v); return ""; }));
        }
        finally { Line.Release(); }
    }

    public uint? First(ScreenInfo s, byte code) => _first.TryGetValue((s.Device, code), out var v) ? v : null;
}
