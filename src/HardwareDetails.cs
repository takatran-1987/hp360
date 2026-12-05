using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class HardwareDetails
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong Total, Available, TotalPage, AvailablePage, TotalVirtual, AvailableVirtual, AvailableExtended;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    public static int?[] ReadUsage()
    {
        var values = new int?[3];
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
        if (GlobalMemoryStatusEx(ref memory) && memory.Total > 0)
            values[1] = (int)Math.Round(100 * (1 - (double)memory.Available / memory.Total));
        try
        {
            var disk = new System.IO.DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory));
            if (disk.IsReady && disk.TotalSize > 0)
                values[2] = (int)Math.Round(100 * (1 - (double)disk.TotalFreeSpace / disk.TotalSize));
        }
        catch (System.IO.IOException) { }
        catch (UnauthorizedAccessException) { }

        long idle, kernel, user;
        if (GetSystemTimes(out idle, out kernel, out user))
        {
            System.Threading.Thread.Sleep(300);
            long nextIdle, nextKernel, nextUser;
            if (GetSystemTimes(out nextIdle, out nextKernel, out nextUser))
            {
                long total = nextKernel - kernel + nextUser - user;
                if (total > 0) values[0] = (int)Math.Round(100 * (1 - (double)(nextIdle - idle) / total));
            }
        }
        return values;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct AdapterDescription
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Name;
        public uint Vendor, Device, Subsystem, Revision;
        public UIntPtr DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public uint LuidLow;
        public int LuidHigh;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumAdapters(IntPtr factory, uint index, out IntPtr adapter);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetDescription(IntPtr adapter, out AdapterDescription description);

    [DllImport("dxgi.dll", ExactSpelling = true)]
    private static extern int CreateDXGIFactory(ref Guid interfaceId, out IntPtr factory);

    public static Dictionary<string, ulong> ReadVideoMemory()
    {
        var result = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
        var interfaceId = new Guid("7b7166ec-21c7-44ae-b21a-c9ae321ae369");
        IntPtr factory;
        if (CreateDXGIFactory(ref interfaceId, out factory) < 0 || factory == IntPtr.Zero) return result;
        try
        {
            // DXGI factory slot 7 is EnumAdapters; DXGI adapter slot 8 is GetDesc.
            var enumerate = (EnumAdapters)Marshal.GetDelegateForFunctionPointer(Method(factory, 7), typeof(EnumAdapters));
            for (uint index = 0; ; index++)
            {
                IntPtr adapter;
                if (enumerate(factory, index, out adapter) < 0 || adapter == IntPtr.Zero) break;
                try
                {
                    var describe = (GetDescription)Marshal.GetDelegateForFunctionPointer(Method(adapter, 8), typeof(GetDescription));
                    AdapterDescription data;
                    if (describe(adapter, out data) >= 0 && !string.IsNullOrWhiteSpace(data.Name))
                    {
                        string gName = data.Name.Trim();
                        ulong mem = data.DedicatedVideoMemory.ToUInt64();
                        ulong existing;
                        if (!result.TryGetValue(gName, out existing) || mem > existing)
                            result[gName] = mem;
                    }
                }
                finally { Marshal.Release(adapter); }
            }
        }
        finally { Marshal.Release(factory); }
        return result;
    }

    public static Dictionary<string, ulong> ReadRegistryVideoMemory()
    {
        var result = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using (var baseKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
            {
                if (baseKey == null) return result;
                foreach (string subName in baseKey.GetSubKeyNames())
                {
                    if (subName.Length != 4) continue;
                    try
                    {
                        using (var sub = baseKey.OpenSubKey(subName))
                        {
                            if (sub == null) continue;
                            string desc = Convert.ToString(sub.GetValue("DriverDesc"));
                            if (string.IsNullOrWhiteSpace(desc)) continue;
                            desc = desc.Trim();
                            object qw = sub.GetValue("HardwareInformation.qwMemorySize");
                            ulong bytes = 0;
                            if (qw is long) bytes = (ulong)(long)qw;
                            else if (qw is ulong) bytes = (ulong)qw;
                            else if (qw is int && (int)qw > 0) bytes = (ulong)(int)qw;
                            else if (qw is byte[] && ((byte[])qw).Length >= 8) bytes = BitConverter.ToUInt64((byte[])qw, 0);
                            else if (qw is byte[] && ((byte[])qw).Length >= 4) bytes = BitConverter.ToUInt32((byte[])qw, 0);
                            if (bytes > 0)
                            {
                                ulong existing;
                                if (!result.TryGetValue(desc, out existing) || bytes > existing)
                                    result[desc] = bytes;
                            }
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }
        return result;
    }


    [StructLayout(LayoutKind.Explicit, Size = 220)]
    private struct DisplayMode
    {
        [FieldOffset(68)] public ushort Size;
        [FieldOffset(172)] public uint Width;
        [FieldOffset(176)] public uint Height;
        [FieldOffset(184)] public uint RefreshRate;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplaySettings(string deviceName, int modeNumber, ref DisplayMode mode);

    [DllImport("user32.dll", EntryPoint = "EnumDisplayDevicesW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevices(string deviceName, uint deviceIndex, ref DisplayDevice device, uint flags);

    public sealed class ScreenDetails
    {
        public string Name, Resolution, Refresh, Panel, Gamut;
        public string Description {
            get { return "Tấm nền: " + Panel + "  ·  Độ phân giải: " + Resolution + "  ·  Tần số quét: " + Refresh +
                "\r\nĐộ phủ màu: " + Gamut; }
        }
    }

    public static List<ScreenDetails> ReadScreens()
    {
        const int currentSettings = -1;
        const int active = 1;
        const uint monitorInterfaceName = 1;
        var result = new List<ScreenDetails>();
        foreach (Screen screen in Screen.AllScreens)
        {
            var name = "Màn hình " + (result.Count + 1);
            byte[] edid = null;
            for (uint index = 0; ; index++)
            {
                var device = new DisplayDevice { Size = Marshal.SizeOf(typeof(DisplayDevice)) };
                if (!EnumDisplayDevices(screen.DeviceName, index, ref device, monitorInterfaceName)) break;
                if ((device.StateFlags & active) == 0) continue;
                if (!string.IsNullOrWhiteSpace(device.DeviceString)) name = device.DeviceString.Trim();
                edid = ReadEdid(device.DeviceId);
                break;
            }

            var mode = new DisplayMode { Size = (ushort)Marshal.SizeOf(typeof(DisplayMode)) };
            bool hasMode = EnumDisplaySettings(screen.DeviceName, currentSettings, ref mode);
            string resolution = hasMode && mode.Width > 0 && mode.Height > 0
                ? mode.Width + " × " + mode.Height : screen.Bounds.Width + " × " + screen.Bounds.Height;
            string refresh = hasMode && mode.RefreshRate > 1 ? mode.RefreshRate + " Hz" : "chưa đọc được";
            var panel = System.Text.RegularExpressions.Regex.Match(name, @"\b(?:IPS|OLED|VA|TN|PLS)\b",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            double? coverage = SrgbCoverage(edid);
            result.Add(new ScreenDetails {
                Name = name + (screen.Primary ? " (chính)" : ""),
                Resolution = resolution,
                Refresh = refresh,
                Panel = panel.Success ? panel.Value.ToUpperInvariant() + " (tên màn hình)" : "chưa xác định",
                Gamut = coverage.HasValue ? coverage.Value.ToString("0.#") + "% sRGB (ước tính từ EDID)" : "chưa xác định"
            });
        }
        return result;
    }

    private static byte[] ReadEdid(string deviceInterface)
    {
        if (string.IsNullOrWhiteSpace(deviceInterface)) return null;
        var parts = deviceInterface.Split(new[] { '#' });
        if (parts.Length != 4 || !string.Equals(parts[0], @"\\?\DISPLAY", StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\DISPLAY\" +
                parts[1] + "\\" + parts[2] + @"\Device Parameters"))
                return key == null ? null : key.GetValue("EDID") as byte[];
        }
        catch (System.Security.SecurityException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        catch (System.IO.IOException) { return null; }
    }

    private static double? SrgbCoverage(byte[] edid)
    {
        var header = new byte[] { 0, 255, 255, 255, 255, 255, 255, 0 };
        if (edid == null || edid.Length < 128 || !edid.Take(8).SequenceEqual(header) ||
            edid.Take(128).Sum(value => (int)value) % 256 != 0) return null;

        var triangle = new List<PointF>();
        for (int i = 0; i < 3; i++)
        {
            int low = edid[25 + i / 2];
            int shift = i % 2 == 0 ? 6 : 2;
            float x = ((edid[27 + i * 2] << 2) | ((low >> shift) & 3)) / 1024f;
            float y = ((edid[28 + i * 2] << 2) | ((low >> (shift - 2)) & 3)) / 1024f;
            if (x <= 0 || y <= 0 || x + y > 1.01f) return null;
            triangle.Add(new PointF(x, y));
        }

        var srgb = new[] { new PointF(.64f, .33f), new PointF(.30f, .60f), new PointF(.15f, .06f) };
        if (Area(triangle) < .025) return null;
        for (int i = 0; i < srgb.Length && triangle.Count > 0; i++)
        {
            var a = srgb[i];
            var b = srgb[(i + 1) % srgb.Length];
            var clipped = new List<PointF>();
            var previous = triangle[triangle.Count - 1];
            float previousSide = Side(a, b, previous);
            foreach (var point in triangle)
            {
                float side = Side(a, b, point);
                if ((side >= 0) != (previousSide >= 0))
                {
                    float t = previousSide / (previousSide - side);
                    clipped.Add(new PointF(previous.X + (point.X - previous.X) * t, previous.Y + (point.Y - previous.Y) * t));
                }
                if (side >= 0) clipped.Add(point);
                previous = point;
                previousSide = side;
            }
            triangle = clipped;
        }
        return Math.Min(100, 100 * Area(triangle) / Area(srgb));
    }

    private static float Side(PointF a, PointF b, PointF p)
    {
        return (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
    }

    private static double Area(IList<PointF> points)
    {
        double sum = 0;
        for (int i = 0; i < points.Count; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Count];
            sum += a.X * b.Y - a.Y * b.X;
        }
        return Math.Abs(sum) / 2;
    }

    private static IntPtr Method(IntPtr instance, int slot)
    {
        return Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size);
    }
}
