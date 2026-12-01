using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

internal sealed class AppFonts : IDisposable
{
    private readonly PrivateFontCollection fonts = new PrivateFontCollection();
    private readonly List<IntPtr> memory = new List<IntPtr>();
    private readonly List<IntPtr> registrations = new List<IntPtr>();

    [DllImport("gdi32.dll")]
    private static extern IntPtr AddFontMemResourceEx(IntPtr buffer, uint length, IntPtr reserved, ref uint count);

    [DllImport("gdi32.dll")]
    private static extern bool RemoveFontMemResourceEx(IntPtr registration);

    public Font Create()
    {
        try
        {
            Load("BeVietnamPro-Regular.ttf");
            Load("BeVietnamPro-Bold.ttf");
            var family = fonts.Families.FirstOrDefault(item => item.Name == "Be Vietnam Pro");
            if (family != null && family.IsStyleAvailable(FontStyle.Regular) && family.IsStyleAvailable(FontStyle.Bold))
                return new Font(family, 10);
        }
        catch (IOException) { }
        catch (ArgumentException) { }
        catch (ExternalException) { }
        return new Font("Arial", 10);
    }

    private void Load(string filename)
    {
        using (var source = typeof(AppFonts).Assembly.GetManifestResourceStream(filename))
        using (var stream = new MemoryStream())
        {
            if (source == null) throw new FileNotFoundException(filename);
            source.CopyTo(stream);
            byte[] bytes = stream.ToArray();
            IntPtr buffer = Marshal.AllocCoTaskMem(bytes.Length);
            memory.Add(buffer);
            Marshal.Copy(bytes, 0, buffer, bytes.Length);
            fonts.AddMemoryFont(buffer, bytes.Length);
            uint count = 0;
            var registration = AddFontMemResourceEx(buffer, (uint)bytes.Length, IntPtr.Zero, ref count);
            if (registration != IntPtr.Zero) registrations.Add(registration);
        }
    }

    public void Dispose()
    {
        fonts.Dispose();
        foreach (var registration in registrations) RemoveFontMemResourceEx(registration);
        foreach (var buffer in memory) Marshal.FreeCoTaskMem(buffer);
    }
}
