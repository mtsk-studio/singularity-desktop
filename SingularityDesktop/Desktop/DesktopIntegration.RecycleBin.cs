using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace SingularityDesktop;

internal static partial class DesktopIntegration
{
    static string ArtworkPath(int size, int offset, int rotation) =>
        Path.Combine(
            Root,
            "black-hole-v4-" + Math.Clamp(size, 0, 50) + "-" + offset + "-" + rotation + ".ico"
        );

    static bool OwnedIcon(object? value)
    {
        if (value is not string text || !text.EndsWith(",0"))
            return false;
        var p = text[..^2];
        return string.Equals(Path.GetDirectoryName(p), Root, StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(p).StartsWith("black-hole", StringComparison.OrdinalIgnoreCase)
            && Path.GetExtension(p).Equals(".ico", StringComparison.OrdinalIgnoreCase);
    }

    // A nonzero minimum keeps the Recycle Bin recognizable; Windows itself owns the icon slot.
    internal static double ArtworkFraction(int size)
    {
        size = Math.Clamp(size, 0, 150);
        return .8175 + .1675 * Math.Clamp(size, 0, 50) / 50.0;
    }

    // Fit the rotated alpha crop inside the original artwork box. Offset never
    // changes the Shell slot or label. Large shifts trade a little scale for clearance.
    internal static void DrawArtwork(
        Graphics g,
        Bitmap src,
        RectangleF box,
        double fraction,
        int offset,
        int rotation
    )
    {
        double a = rotation * Math.PI / 180,
            co = Math.Abs(Math.Cos(a)),
            si = Math.Abs(Math.Sin(a)),
            rw = src.Width * co + src.Height * si,
            rh = src.Width * si + src.Height * co;
        float dx = (float)(box.Width * .20 * Math.Clamp(offset, -100, 100) / 100.0);
        double w = Math.Max(1, box.Width - 2 * Math.Abs(dx) - 2),
            h = Math.Max(1, box.Height - 2);
        float scale = (float)
            Math.Min(
                fraction * Math.Max(box.Width, box.Height) / Math.Max(src.Width, src.Height),
                Math.Min(w / rw, h / rh)
            );
        var state = g.Save();
        g.TranslateTransform(box.X + box.Width / 2 + dx, box.Y + box.Height / 2);
        g.RotateTransform(rotation);
        g.DrawImage(
            src,
            new RectangleF(
                -src.Width * scale / 2,
                -src.Height * scale / 2,
                src.Width * scale,
                src.Height * scale
            ),
            new RectangleF(0, 0, src.Width, src.Height),
            GraphicsUnit.Pixel
        );
        g.Restore(state);
    }

    internal static Bitmap LoadArtwork()
    {
        using var src = new Bitmap(
            Path.Combine(AppContext.BaseDirectory, "WebWallpaper", "app-icon.png")
        );
        int left = src.Width,
            top = src.Height,
            right = 0,
            bottom = 0;
        for (int y = 0; y < src.Height; y++)
        for (int x = 0; x < src.Width; x++)
        {
            var c = src.GetPixel(x, y);
            if (c.A > 0)
            {
                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x + 1);
                bottom = Math.Max(bottom, y + 1);
            }
        }
        if (right <= left || bottom <= top)
            throw new IOException("Logo artwork is empty");
        return src.Clone(Rectangle.FromLTRB(left, top, right, bottom), PixelFormat.Format32bppArgb);
    }

    internal static void CreateArtwork(string path, int size, int offset, int rotation)
    {
        using var src = LoadArtwork();
        var crop = new Rectangle(0, 0, src.Width, src.Height);
        int[] sizes = [16, 24, 32, 48, 64, 96, 128, 256];
        var images = new List<byte[]>();
        foreach (int n in sizes)
        {
            using var bm = new Bitmap(n, n, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(bm);
            g.Clear(Color.Transparent);
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            DrawArtwork(
                g,
                src,
                new RectangleF(0, 0, n, n),
                ArtworkFraction(size),
                offset,
                rotation
            );
            using var ms = new MemoryStream();
            bm.Save(ms, ImageFormat.Png);
            images.Add(ms.ToArray());
        }
        using (var w = new BinaryWriter(File.Create(path + ".tmp")))
        {
            w.Write((ushort)0);
            w.Write((ushort)1);
            w.Write((ushort)sizes.Length);
            int payloadOffset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)(sizes[i] == 256 ? 0 : sizes[i]));
                w.Write((byte)(sizes[i] == 256 ? 0 : sizes[i]));
                w.Write((byte)0);
                w.Write((byte)0);
                w.Write((ushort)1);
                w.Write((ushort)32);
                w.Write(images[i].Length);
                w.Write(payloadOffset);
                payloadOffset += images[i].Length;
            }
            foreach (var b in images)
                w.Write(b);
        }
        File.Move(path + ".tmp", path, true);
    }

    public static void SetRecycle(
        bool enabled,
        int artworkSize = 50,
        int offset = 0,
        int rotation = 0
    )
    {
        offset = Math.Clamp(offset, -100, 100);
        rotation = ((rotation % 360) + 360) % 360;
        if (!enabled && !File.Exists(BinJournal))
            return;
        Directory.CreateDirectory(Root);
        using var key = Registry.CurrentUser.CreateSubKey(BinKey);
        if (enabled)
        {
            string artwork = ArtworkPath(artworkSize, offset, rotation);
            if (!File.Exists(artwork))
                CreateArtwork(artwork, artworkSize, offset, rotation);
            if (!File.Exists(BinJournal))
                Write(
                    BinJournal,
                    Names
                        .Select(n => new IconValue(
                            n,
                            key.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames)
                                as string,
                            key.GetValueNames().Contains(n)
                                ? (int)key.GetValueKind(n)
                                : (int)RegistryValueKind.String
                        ))
                        .ToArray()
                );
            string value = artwork + ",0";
            bool changed = false;
            try
            {
                foreach (string n in Names)
                    if (!Equals(key.GetValue(n), value))
                    {
                        key.SetValue(n, value, RegistryValueKind.String);
                        changed = true;
                    }
                if (Names.Any(n => !Equals(key.GetValue(n), value)))
                    throw new IOException("Recycle Bin icon verification failed");
            }
            catch
            {
                try
                {
                    SetRecycle(false);
                }
                catch { }
                throw;
            }
            if (changed)
                SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
            try
            {
                foreach (
                    var f in new DirectoryInfo(Root)
                        .GetFiles("black-hole-v4-*.ico")
                        .OrderByDescending(x => x.LastWriteTimeUtc)
                        .Skip(96)
                )
                    if (!string.Equals(f.FullName, artwork, StringComparison.OrdinalIgnoreCase))
                        f.Delete();
            }
            catch { }
        }
        else if (File.Exists(BinJournal))
        {
            var originals = Read<IconValue[]>(BinJournal)
                ?? throw new IOException("Invalid Recycle Bin icon backup");
            foreach (var v in originals)
                if (OwnedIcon(key.GetValue(v.Name)))
                {
                    if (v.Value == null)
                        key.DeleteValue(v.Name, false);
                    else
                        key.SetValue(v.Name, v.Value, (RegistryValueKind)v.Kind);
                }
            File.Delete(BinJournal);
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }
    }
}
