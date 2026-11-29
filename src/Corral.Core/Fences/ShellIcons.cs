using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Corral.Fences;

internal static class ShellIcons
{
    private static readonly Dictionary<string, Bitmap> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Failed = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Guid FactoryId = new("BCC18B79-BA16-442F-80C4-8A59C30C463B");

    public static void Clear()
    {
        foreach (var item in Cache.Values) item.Dispose();
        Cache.Clear();
        Failed.Clear();
    }

    public static Bitmap? Get(string? path, int size)
    {
        if (string.IsNullOrWhiteSpace(path) || size <= 0) return null;
        string key = size + "|" + path;
        if (Cache.TryGetValue(key, out var cached)) return cached;
        if (Failed.Contains(key)) return null;
        try
        {
            var image = Load(path, size);
            if (image == null)
            {
                Failed.Add(key);
                return null;
            }

            if (Cache.Count > 400)
            {
                foreach (var item in Cache.Values) item.Dispose();
                Cache.Clear();
            }

            Cache[key] = image;
            return image;
        }
        catch
        {
            Failed.Add(key);
            return null;
        }
    }

    private static Bitmap? Load(string path, int size)
    {
        var image = FromFactory(path, size);
        if (image != null) return image;

        var info = new ShellFileInfo();
        nint found = SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<ShellFileInfo>(), IconFlag | LargeIcon);
        if (found == 0 || info.Icon == 0) return null;
        try
        {
            return CopyHandle(info.Icon, size);
        }
        finally
        {
            DestroyIcon(info.Icon);
        }
    }

    private static Bitmap? FromFactory(string path, int size)
    {
        IShellImage? factory = null;
        nint bitmap = 0;
        try
        {
            var id = FactoryId;
            int created = SHCreateItemFromParsingName(path, 0, ref id, out var createdFactory);
            factory = createdFactory;
            if (created != 0 || factory == null) return null;
            if (factory.GetImage(new NativeSize(size, size), IconOnly | BiggerSize, out bitmap) != 0 || bitmap == 0)
                return null;
            return CopyBitmap(bitmap);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (bitmap != 0) DeleteObject(bitmap);
            if (factory != null) Marshal.ReleaseComObject(factory);
        }
    }

    private static Bitmap? CopyBitmap(nint source)
    {
        if (GetObject(source, Marshal.SizeOf<NativeBitmap>(), out var info) == 0 || info.Width <= 0 || info.Height <= 0)
            return null;
        int width = info.Width;
        int height = Math.Abs(info.Height);
        if (info.Bits == 0 || info.BitsPixel != 32 || info.WidthBytes < info.Width * 4)
            return null;

        var image = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        var bits = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            int targetStride = bits.Stride;
            int sourceStride = info.WidthBytes > 0 ? info.WidthBytes : width * 4;
            var row = new byte[width * 4];
            for (int y = 0; y < height; y++)
            {
                int sourceY = info.Height > 0 ? height - 1 - y : y;
                Marshal.Copy(info.Bits + sourceY * sourceStride, row, 0, row.Length);
                Straighten(row);
                Marshal.Copy(row, 0, bits.Scan0 + y * targetStride, row.Length);
            }
        }
        finally
        {
            image.UnlockBits(bits);
        }

        return image;
    }

    private static void Straighten(byte[] row)
    {
        for (int i = 0; i < row.Length; i += 4)
        {
            byte alpha = row[i + 3];
            if (alpha == 0)
            {
                row[i] = 0;
                row[i + 1] = 0;
                row[i + 2] = 0;
                continue;
            }

            if (alpha < 255)
            {
                row[i] = (byte)Math.Min(255, row[i] * 255 / alpha);
                row[i + 1] = (byte)Math.Min(255, row[i + 1] * 255 / alpha);
                row[i + 2] = (byte)Math.Min(255, row[i + 2] * 255 / alpha);
            }

            if (row[i + 2] == 255 && row[i + 1] == 0 && row[i] == 255)
                row[i + 1] = 1;
        }
    }

    private static Bitmap CopyHandle(nint icon, int size)
    {
        var image = new Bitmap(Math.Max(1, size), Math.Max(1, size), PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(image);
        graphics.Clear(Color.Transparent);
        var dc = graphics.GetHdc();
        try
        {
            DrawIconEx(dc, 0, 0, icon, image.Width, image.Height, 0, 0, Normal);
        }
        finally
        {
            graphics.ReleaseHdc(dc);
        }

        var bits = image.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            int count = Math.Abs(bits.Stride) * image.Height;
            var raw = new byte[count];
            Marshal.Copy(bits.Scan0, raw, 0, count);
            bool hasAlpha = false;
            for (int i = 3; i < count; i += 4)
            {
                if (raw[i] == 0) continue;
                hasAlpha = true;
                break;
            }

            if (!hasAlpha)
            {
                for (int i = 0; i < count; i += 4)
                {
                    if (raw[i] != 0 || raw[i + 1] != 0 || raw[i + 2] != 0)
                        raw[i + 3] = 255;
                }
            }

            for (int i = 0; i < count; i += 4)
            {
                if (raw[i + 3] != 0 && raw[i + 2] == 255 && raw[i + 1] == 0 && raw[i] == 255)
                    raw[i + 1] = 1;
            }

            Marshal.Copy(raw, 0, bits.Scan0, count);
        }
        finally
        {
            image.UnlockBits(bits);
        }

        return image;
    }

    private const uint IconFlag = 0x100;
    private const uint LargeIcon = 0x0;
    private const int IconOnly = 0x4;
    private const int BiggerSize = 0x1;
    private const int Normal = 3;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, nint bind, ref Guid id, [MarshalAs(UnmanagedType.Interface)] out IShellImage factory);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SHGetFileInfo(string path, uint attributes, ref ShellFileInfo info, uint size, uint flags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint icon);

    [DllImport("user32.dll")]
    private static extern bool DrawIconEx(nint dc, int x, int y, nint icon, int width, int height, int step, nint brush, int flags);

    [DllImport("gdi32.dll")]
    private static extern int GetObject(nint handle, int size, out NativeBitmap bitmap);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint handle);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellFileInfo
    {
        public nint Icon;
        public int IconIndex;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string TypeName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize
    {
        public int Width;
        public int Height;

        public NativeSize(int width, int height)
        {
            Width = width;
            Height = height;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeBitmap
    {
        public int Type;
        public int Width;
        public int Height;
        public int WidthBytes;
        public ushort Planes;
        public ushort BitsPixel;
        public nint Bits;
    }

    [ComImport]
    [Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellImage
    {
        [PreserveSig]
        int GetImage(NativeSize size, int flags, out nint bitmap);
    }
}
