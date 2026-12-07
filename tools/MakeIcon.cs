// Builds the RetardedRecorder icon from the user's emoji artwork (assets\source.png, checkerboard baked in).
// 1) removes the grey/white checkerboard + drop shadow by flood-filling low-saturation pixels from the borders
// 2) crops to the emoji, centers it on a square canvas, optionally adds the red REC dot
// 3) writes app.ico (16..256) + preview PNGs
// Build: csc /r:System.Drawing.dll MakeIcon.cs   Run: MakeIcon.exe <source.png> <outDir> [--no-rec]
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class MakeIcon
{
    static void Main(string[] args)
    {
        string src = args[0], dir = args[1];
        bool rec = Array.IndexOf(args, "--no-rec") < 0;
        Directory.CreateDirectory(dir);

        using (var cut = CutOut(new Bitmap(src)))
        using (var master = Compose(cut, 1024, rec))
        {
            int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };
            var pngs = new List<byte[]>();
            foreach (int s in sizes)
            {
                using (var bmp = Scale(master, s))
                {
                    var ms = new MemoryStream();
                    bmp.Save(ms, ImageFormat.Png);
                    pngs.Add(ms.ToArray());
                    if (s == 256 || s == 64 || s == 32 || s == 16) bmp.Save(Path.Combine(dir, "icon" + s + ".png"), ImageFormat.Png);
                }
            }
            WriteIco(Path.Combine(dir, "app.ico"), sizes, pngs);
        }
    }

    static bool IsBackground(Color c)
    {
        int max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B));
        return max - min < 22 && max > 120; // grey/white, not saturated, not dark
    }

    static Bitmap CutOut(Bitmap img)
    {
        int w = img.Width, h = img.Height;
        var px = new Color[w, h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[x, y] = img.GetPixel(x, y);

        var bg = new bool[w, h];
        var q = new Queue<Point>();
        Action<int, int> seed = (x, y) => { if (!bg[x, y] && IsBackground(px[x, y])) { bg[x, y] = true; q.Enqueue(new Point(x, y)); } };
        for (int x = 0; x < w; x++) { seed(x, 0); seed(x, h - 1); }
        for (int y = 0; y < h; y++) { seed(0, y); seed(w - 1, y); }
        int[] dx = { 1, -1, 0, 0 }, dy = { 0, 0, 1, -1 };
        while (q.Count > 0)
        {
            var p = q.Dequeue();
            for (int k = 0; k < 4; k++)
            {
                int nx = p.X + dx[k], ny = p.Y + dy[k];
                if (nx < 0 || ny < 0 || nx >= w || ny >= h || bg[nx, ny]) continue;
                if (IsBackground(px[nx, ny])) { bg[nx, ny] = true; q.Enqueue(new Point(nx, ny)); }
            }
        }

        // keep only the largest foreground blob's bounding box (the emoji); erode 2px to drop grey fringe
        int minX = w, minY = h, maxX = 0, maxY = 0;
        var keep = new bool[w, h];
        for (int y = 2; y < h - 2; y++)
            for (int x = 2; x < w - 2; x++)
            {
                if (bg[x, y]) continue;
                bool edge = false;
                for (int e = -2; e <= 2 && !edge; e++) if (bg[x + e, y] || bg[x, y + e]) edge = true;
                if (edge) continue;
                keep[x, y] = true;
                if (x < minX) minX = x; if (x > maxX) maxX = x; if (y < minY) minY = y; if (y > maxY) maxY = y;
            }

        var outBmp = new Bitmap(maxX - minX + 1, maxY - minY + 1, PixelFormat.Format32bppArgb);
        for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
                outBmp.SetPixel(x - minX, y - minY, keep[x, y] ? px[x, y] : Color.Transparent);

        // soften the cut edge: pixels next to transparency get partial alpha
        var soft = (Bitmap)outBmp.Clone();
        for (int y = 1; y < outBmp.Height - 1; y++)
            for (int x = 1; x < outBmp.Width - 1; x++)
            {
                Color c = outBmp.GetPixel(x, y);
                if (c.A == 0) continue;
                int clear = 0;
                for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) if (outBmp.GetPixel(x + i, y + j).A == 0) clear++;
                if (clear > 0) soft.SetPixel(x, y, Color.FromArgb(255 - clear * 22, c));
            }
        outBmp.Dispose();
        img.Dispose();
        return soft;
    }

    static Bitmap Compose(Bitmap cut, int size, bool rec)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            float margin = size * 0.03f;
            float scale = Math.Min((size - 2 * margin) / cut.Width, (size - 2 * margin) / cut.Height);
            float w = cut.Width * scale, h = cut.Height * scale;
            g.DrawImage(cut, (size - w) / 2f, (size - h) / 2f, w, h);

            if (rec)
            {
                float r = size * 0.17f, cx = size - r - size * 0.02f, cy = size - r - size * 0.02f;
                g.FillEllipse(Brushes.White, cx - r, cy - r, 2 * r, 2 * r);
                float ir = r * 0.78f;
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(cx - ir, cy - ir, 2 * ir, 2 * ir);
                    using (var br = new PathGradientBrush(path))
                    {
                        br.CenterPoint = new PointF(cx - ir * 0.3f, cy - ir * 0.35f);
                        br.CenterColor = Color.FromArgb(255, 110, 100);
                        br.SurroundColors = new[] { Color.FromArgb(200, 20, 25) };
                        g.FillPath(br, path);
                    }
                }
                using (var hi = new SolidBrush(Color.FromArgb(110, 255, 255, 255)))
                    g.FillEllipse(hi, cx - ir * 0.55f, cy - ir * 0.65f, ir * 0.55f, ir * 0.38f);
            }
        }
        return bmp;
    }

    static Bitmap Scale(Bitmap master, int s)
    {
        var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.Clear(Color.Transparent);
            g.DrawImage(master, 0, 0, s, s);
        }
        return bmp;
    }

    static void WriteIco(string path, int[] sizes, List<byte[]> pngs)
    {
        using (var fs = File.Create(path))
        using (var w = new BinaryWriter(fs))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                int s = sizes[i];
                w.Write((byte)(s >= 256 ? 0 : s)); w.Write((byte)(s >= 256 ? 0 : s));
                w.Write((byte)0); w.Write((byte)0);
                w.Write((short)1); w.Write((short)32);
                w.Write(pngs[i].Length); w.Write(offset);
                offset += pngs[i].Length;
            }
            foreach (var p in pngs) w.Write(p);
        }
    }
}
