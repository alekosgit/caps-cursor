// Generates the CapsCursor assets:
//   caps_ibeam.cur  - standard Windows text (I-beam) cursor with a capital "A" at the top right
//   app_on.ico      - tray/app icon while Caps Lock or Shift is active
//   app_off.ico     - tray icon while inactive
// Usage: AssetGen.exe <outputFolder>
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

static class AssetGen
{
    static int Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : ".";
        Directory.CreateDirectory(outDir);

        // ---- Cursor: multiple sizes so it stays sharp at every DPI / cursor-size setting.
        // Built from the real Windows text cursor (an inverting monochrome cursor) plus an "A".
        int[] curSizes = { 32, 48, 64, 96, 128, 256 };
        var curImages = new List<MaskedImage>();
        foreach (int s in curSizes) curImages.Add(BuildCapsCursor(s));
        WriteCursorFile(Path.Combine(outDir, "caps_ibeam.cur"), curImages);
        curImages[0].Preview(4).Save(Path.Combine(outDir, "preview_cursor_32_x4.png"), ImageFormat.Png);

        // ---- Icons
        int[] icoSizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        var on = new List<Bitmap>();
        var off = new List<Bitmap>();
        foreach (int s in icoSizes)
        {
            on.Add(DrawAppIcon(s, true));
            off.Add(DrawAppIcon(s, false));
        }
        WriteIconFile(Path.Combine(outDir, "app_on.ico"), on, null, false);
        WriteIconFile(Path.Combine(outDir, "app_off.ico"), off, null, false);

        // PNG previews (handy to look at)
        curImages[2].Preview(2).Save(Path.Combine(outDir, "preview_cursor_64_x2.png"), ImageFormat.Png);
        on[on.Count - 1].Save(Path.Combine(outDir, "preview_icon_on.png"), ImageFormat.Png);
        off[off.Count - 1].Save(Path.Combine(outDir, "preview_icon_off.png"), ImageFormat.Png);

        Console.WriteLine("Assets written to " + Path.GetFullPath(outDir));
        return 0;
    }

    // ------------------------------------------------------------------ cursor
    // A cursor image in classic AND/XOR form: screen = (screen AND and) XOR xor.
    //   and=1, xor=white -> inverts what's underneath (how the Windows I-beam is drawn)
    //   and=1, xor=black -> transparent
    //   and=0, xor=rgb   -> solid colour
    sealed class MaskedImage
    {
        public int Size;
        public bool[,] And;
        public Color[,] Xor;
        public Point Hotspot;

        public MaskedImage(int size)
        {
            Size = size; And = new bool[size, size]; Xor = new Color[size, size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) { And[x, y] = true; Xor[x, y] = Color.Black; }
        }

        // Renders over a split white/dark background so the inversion is visible.
        public Bitmap Preview(int zoom)
        {
            var b = new Bitmap(Size * 2 * zoom, Size * zoom);
            for (int half = 0; half < 2; half++)
            {
                Color bg = half == 0 ? Color.White : Color.FromArgb(40, 44, 52);
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                    {
                        Color s = And[x, y] ? bg : Color.Black;
                        Color c = Color.FromArgb(s.R ^ Xor[x, y].R, s.G ^ Xor[x, y].G, s.B ^ Xor[x, y].B);
                        for (int dy = 0; dy < zoom; dy++)
                            for (int dx = 0; dx < zoom; dx++)
                                b.SetPixel((half * Size + x) * zoom + dx, y * zoom + dy, c);
                    }
            }
            return b;
        }
    }

    const uint OCR_IBEAM = 32513, IMAGE_CURSOR = 2;

    [StructLayout(LayoutKind.Sequential)]
    struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }

    [DllImport("user32.dll")] static extern IntPtr LoadImage(IntPtr h, IntPtr name, uint type, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr h, out ICONINFO info);
    [DllImport("user32.dll")] static extern bool DestroyCursor(IntPtr h);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);

    static MaskedImage BuildCapsCursor(int size)
    {
        MaskedImage img = LoadSystemBeam(size) ?? DrawFallbackBeam(size);
        float k = size / 32f;

        // Find the beam's bounding box and put the "A" just to the right of its top end.
        int minX = size, minY = size, maxX = 0;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                if (!(img.And[x, y] && img.Xor[x, y].ToArgb() == Color.Black.ToArgb()))
                { minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); }

        float h = 12f * k, w = 11f * k;
        float left = Math.Min(maxX + 2.5f * k, size - w - 1f * k);
        float top = Math.Max(1f * k, minY - 2f * k);

        using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = LetterPath("A", new RectangleF(left, top, w, h)))
            {
                using (var outline = new Pen(Color.White, Math.Max(2f, 2.2f * k)) { LineJoin = LineJoin.Round })
                    g.DrawPath(outline, path);
                using (var fill = new SolidBrush(Color.FromArgb(255, 0, 90, 200)))
                    g.FillPath(fill, path);
            }
            // Cursors with an AND mask have no partial transparency: threshold the letter.
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Color c = bmp.GetPixel(x, y);
                    if (c.A < 110) continue;
                    img.And[x, y] = false;
                    img.Xor[x, y] = Color.FromArgb(255, c.R, c.G, c.B);
                }
        }
        return img;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight; public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint start, uint lines, [Out] int[] bits, ref BITMAPINFOHEADER bi, uint usage);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

    static MaskedImage systemBeam32;
    static bool systemBeamTried;

    // The standard Windows text cursor is built into Windows and only available at 32x32,
    // so it's read once and scaled pixel-for-pixel (nearest neighbour) to the larger sizes.
    static MaskedImage LoadSystemBeam(int size)
    {
        if (!systemBeamTried) { systemBeamTried = true; systemBeam32 = ReadSystemBeam32(); }
        if (systemBeam32 == null) return null;
        int src = systemBeam32.Size;
        var img = new MaskedImage(size);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int sx = x * src / size, sy = y * src / size;
                img.And[x, y] = systemBeam32.And[sx, sy];
                img.Xor[x, y] = systemBeam32.Xor[sx, sy];
            }
        img.Hotspot = new Point(systemBeam32.Hotspot.X * size / src + (size / src) / 2,
                                systemBeam32.Hotspot.Y * size / src + (size / src) / 2);
        return img;
    }

    static MaskedImage ReadSystemBeam32()
    {
        const uint LR_SHARED = 0x8000;
        IntPtr hc = LoadImage(IntPtr.Zero, (IntPtr)OCR_IBEAM, IMAGE_CURSOR, 32, 32, LR_SHARED);
        if (hc == IntPtr.Zero) return null;
        ICONINFO ii;
        if (!GetIconInfo(hc, out ii)) return null;
        IntPtr dc = GetDC(IntPtr.Zero);
        try
        {
            int[] mask = ReadBits(dc, ii.hbmMask);
            if (mask == null) return null;
            int s = 32;
            bool stacked = ii.hbmColor == IntPtr.Zero; // monochrome: AND on top, XOR below
            int[] color = stacked ? null : ReadBits(dc, ii.hbmColor);
            if (!stacked && color == null) return null;
            if (stacked && mask.Length != s * s * 2) return null;
            if (!stacked && (mask.Length != s * s || color.Length != s * s)) return null;
            if (!stacked)
                foreach (int c in color)
                    if (((uint)c >> 24) != 0) return null; // alpha cursor (custom scheme): use fallback

            var img = new MaskedImage(s);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    img.And[x, y] = (mask[y * s + x] & 0xFFFFFF) != 0;
                    int xr = stacked ? mask[(y + s) * s + x] : color[y * s + x];
                    img.Xor[x, y] = Color.FromArgb(255, (xr >> 16) & 255, (xr >> 8) & 255, xr & 255);
                }
            img.Hotspot = new Point(ii.xHotspot, ii.yHotspot);
            Console.WriteLine("  using the system text cursor (hotspot " + ii.xHotspot + "," + ii.yHotspot + ")");
            return img;
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, dc);
            if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
            if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
        }
    }

    // Returns the bitmap as top-down 32bpp pixels.
    static int[] ReadBits(IntPtr dc, IntPtr hbm)
    {
        var bi = new BITMAPINFOHEADER { biSize = 40 };
        // Query the size first (zero buffer is allowed when bits == null)
        if (GetDIBits(dc, hbm, 0, 0, null, ref bi, 0) == 0) return null;
        int w = bi.biWidth, h = Math.Abs(bi.biHeight);
        bi = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        var bits = new int[w * h];
        if (GetDIBits(dc, hbm, 0, (uint)h, bits, ref bi, 0) == 0) return null;
        return bits;
    }

    // Classic inverting I-beam drawn by hand, used if the system one can't be read.
    static MaskedImage DrawFallbackBeam(int size)
    {
        Console.WriteLine("  using drawn I-beam at " + size + "px");
        var img = new MaskedImage(size);
        using (var bmp = DrawCursor(size))
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    if (bmp.GetPixel(x, y).A > 127 && bmp.GetPixel(x, y).R < 128)
                        img.Xor[x, y] = Color.White; // and stays 1 -> invert
        img.Hotspot = new Point((int)(13.5f * size / 32f), size / 2);
        return img;
    }

    static void WriteCursorFile(string path, List<MaskedImage> images)
    {
        using (var fs = File.Create(path))
        using (var bw = new BinaryWriter(fs))
        {
            var blobs = new List<byte[]>();
            foreach (var im in images) blobs.Add(ToMaskedDib(im));
            bw.Write((ushort)0); bw.Write((ushort)2); bw.Write((ushort)images.Count);
            int offset = 6 + 16 * images.Count;
            for (int i = 0; i < images.Count; i++)
            {
                int s = images[i].Size;
                bw.Write((byte)(s >= 256 ? 0 : s)); bw.Write((byte)(s >= 256 ? 0 : s));
                bw.Write((byte)0); bw.Write((byte)0);
                bw.Write((ushort)images[i].Hotspot.X); bw.Write((ushort)images[i].Hotspot.Y);
                bw.Write(blobs[i].Length); bw.Write(offset);
                offset += blobs[i].Length;
            }
            foreach (var b in blobs) bw.Write(b);
        }
    }

    // 24bpp colour (XOR) bitmap + 1bpp AND mask: no alpha, so inversion works.
    static byte[] ToMaskedDib(MaskedImage im)
    {
        int s = im.Size;
        int stride = ((s * 3) + 3) & ~3;
        int maskStride = ((s + 31) / 32) * 4;
        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms))
        {
            bw.Write(40); bw.Write(s); bw.Write(s * 2);
            bw.Write((ushort)1); bw.Write((ushort)24);
            bw.Write(0); bw.Write(stride * s + maskStride * s);
            bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
            for (int y = s - 1; y >= 0; y--)
            {
                var row = new byte[stride];
                for (int x = 0; x < s; x++)
                {
                    Color c = im.Xor[x, y];
                    row[x * 3] = c.B; row[x * 3 + 1] = c.G; row[x * 3 + 2] = c.R;
                }
                bw.Write(row);
            }
            for (int y = s - 1; y >= 0; y--)
            {
                var row = new byte[maskStride];
                for (int x = 0; x < s; x++)
                    if (im.And[x, y]) row[x >> 3] |= (byte)(0x80 >> (x & 7));
                bw.Write(row);
            }
            bw.Flush();
            return ms.ToArray();
        }
    }

    // Hand-drawn classic beam on a 32px grid (black stem with serifs), used by the fallback.
    static Bitmap DrawCursor(int size)
    {
        float k = size / 32f;
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.PixelOffsetMode = PixelOffsetMode.Half;

            // Beam geometry in 32px units (x, y, w, h)
            RectangleF[] beam =
            {
                new RectangleF(11, 7, 2, 1),   // top serif left
                new RectangleF(14, 7, 2, 1),   // top serif right
                new RectangleF(13, 8, 1, 16),  // stem
                new RectangleF(11, 24, 2, 1),  // bottom serif left
                new RectangleF(14, 24, 2, 1),  // bottom serif right
            };

            g.SmoothingMode = SmoothingMode.None;
            using (var black = new SolidBrush(Color.Black))
                foreach (var r in beam) g.FillRectangle(black, Scale(r, k));
        }
        return bmp;
    }

        static RectangleF Scale(RectangleF r, float k) { return new RectangleF(r.X * k, r.Y * k, r.Width * k, r.Height * k); }

    // Build a glyph outline and fit it exactly into the target box
    static GraphicsPath LetterPath(string text, RectangleF box)
    {
        var path = new GraphicsPath();
        FontFamily ff;
        try { ff = new FontFamily("Segoe UI"); } catch { ff = FontFamily.GenericSansSerif; }
        path.AddString(text, ff, (int)FontStyle.Bold, 100f, new PointF(0, 0), StringFormat.GenericTypographic);
        RectangleF b = path.GetBounds();
        float sc = Math.Min(box.Width / b.Width, box.Height / b.Height);
        var m = new Matrix();
        m.Translate(box.X + (box.Width - b.Width * sc) / 2f, box.Y + (box.Height - b.Height * sc) / 2f);
        m.Scale(sc, sc);
        m.Translate(-b.X, -b.Y);
        path.Transform(m);
        return path;
    }

    // ------------------------------------------------------------------ app icon
    static Bitmap DrawAppIcon(int size, bool active)
    {
        float k = size / 32f;
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            // Rounded gradient tile
            var tile = new RectangleF(0.5f * k, 0.5f * k, 31f * k, 31f * k);
            using (var rr = RoundRect(tile, 7.5f * k))
            {
                Color c1 = active ? Color.FromArgb(255, 37, 99, 235) : Color.FromArgb(255, 100, 116, 139);
                Color c2 = active ? Color.FromArgb(255, 124, 58, 237) : Color.FromArgb(255, 51, 65, 85);
                using (var br = new LinearGradientBrush(new PointF(0, 0), new PointF(size, size), c1, c2))
                    g.FillPath(br, rr);
                // subtle top highlight
                using (var hl = new LinearGradientBrush(new RectangleF(0, -1, size, size + 2), Color.White, Color.White, 90f))
                {
                    var cb = new ColorBlend(3);
                    cb.Colors = new[] { Color.FromArgb(70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) };
                    cb.Positions = new[] { 0f, 0.6f, 1f };
                    hl.InterpolationColors = cb;
                    g.FillPath(hl, rr);
                }
            }

            // White I-beam
            float w = Math.Max(1.6f, 2.6f * k);
            using (var pen = new Pen(Color.White, w) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(pen, 10.5f * k, 9f * k, 10.5f * k, 25f * k);
                g.DrawLine(pen, 6.5f * k, 7.5f * k, 14.5f * k, 7.5f * k);
                g.DrawLine(pen, 6.5f * k, 26.5f * k, 14.5f * k, 26.5f * k);
            }

            // Letter: "A" when active, "a" when not
            string letter = active ? "A" : "a";
            RectangleF box = active
                ? new RectangleF(15.5f * k, 4f * k, 13.5f * k, 15f * k)
                : new RectangleF(16.5f * k, 8f * k, 11.5f * k, 11f * k);
            using (var p = LetterPath(letter, box))
            using (var fill = new SolidBrush(active ? Color.FromArgb(255, 253, 224, 71) : Color.White))
                g.FillPath(fill, p);
        }
        return bmp;
    }

    static GraphicsPath RoundRect(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    // ------------------------------------------------------------------ .ico / .cur writer
    // Uses 32bpp DIB entries (with AND mask); the 256px entry of an .ico is PNG-compressed.
    static void WriteIconFile(string path, List<Bitmap> images, List<Point> hotspots, bool isCursor)
    {
        var blobs = new List<byte[]>();
        for (int i = 0; i < images.Count; i++)
        {
            bool png = !isCursor && images[i].Width >= 256;
            blobs.Add(png ? ToPng(images[i]) : ToDib(images[i]));
        }

        using (var fs = File.Create(path))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write((ushort)0);
            bw.Write((ushort)(isCursor ? 2 : 1));
            bw.Write((ushort)images.Count);
            int offset = 6 + 16 * images.Count;
            for (int i = 0; i < images.Count; i++)
            {
                int s = images[i].Width;
                bw.Write((byte)(s >= 256 ? 0 : s));
                bw.Write((byte)(s >= 256 ? 0 : s));
                bw.Write((byte)0); // colour count
                bw.Write((byte)0); // reserved
                if (isCursor)
                {
                    bw.Write((ushort)hotspots[i].X);
                    bw.Write((ushort)hotspots[i].Y);
                }
                else
                {
                    bw.Write((ushort)1);  // planes
                    bw.Write((ushort)32); // bpp
                }
                bw.Write(blobs[i].Length);
                bw.Write(offset);
                offset += blobs[i].Length;
            }
            foreach (var b in blobs) bw.Write(b);
        }
    }

    static byte[] ToPng(Bitmap bmp)
    {
        using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
    }

    static byte[] ToDib(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        int maskStride = ((w + 31) / 32) * 4;
        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms))
        {
            // BITMAPINFOHEADER
            bw.Write(40); bw.Write(w); bw.Write(h * 2);
            bw.Write((ushort)1); bw.Write((ushort)32);
            bw.Write(0); bw.Write(w * h * 4 + maskStride * h);
            bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);

            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var px = new byte[data.Stride * h];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, px.Length);
            bmp.UnlockBits(data);

            // XOR (colour) bitmap, bottom-up BGRA
            for (int y = h - 1; y >= 0; y--)
                bw.Write(px, y * data.Stride, w * 4);

            // AND mask, bottom-up, 1 = transparent
            for (int y = h - 1; y >= 0; y--)
            {
                var row = new byte[maskStride];
                for (int x = 0; x < w; x++)
                    if (px[y * data.Stride + x * 4 + 3] == 0)
                        row[x >> 3] |= (byte)(0x80 >> (x & 7));
                bw.Write(row);
            }
            bw.Flush();
            return ms.ToArray();
        }
    }
}
