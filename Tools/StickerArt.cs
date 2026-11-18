using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// The letter stickers' pictures (Assets/Resources/Stickers/A.png .. Z.png), drawn in the style of the owner's picture:
// a light lilac letter, a rough dark grey-purple blotchy band just inside its edge, a thin broken light outline right on
// the edge, transparent outside. Tools/make_stickers.ps1 compiles this file (Windows PowerShell 5.1, System.Drawing)
// and calls Make for each letter. Each picture is drawn at twice its size and halved, for smooth edges.
// Not part of the game: Unity never compiles it (it is outside Assets).
// (Windows PowerShell compiles this with C# 5: no "=>" members, no $"" strings.)
public static class StickerArt
{
    public const int Size = 256;                 // the finished picture, in px (square)
    const int Work = Size * 2;                   // drawn at this size, then halved

    // Lengths are in px of the finished 256 px picture.
    public static float CapHeight = 208f;        // height of a capital H: one scale for every letter, so strokes match
    public static float MaxWidth = 244f;         // the widest a letter may be; a wider one (W) is made smaller and narrower
    public static float Narrow = 1f;             // 0..1: how much of that is done by narrowing (the rest by shrinking:
                                                 // 1 keeps the W as tall as the others, on the same line, so words read)
    public static float Margin = 6f;             // the least clear space round a letter
    public static float Wobble = 0.5f;           // how far the outline wanders from the font's, so it looks cut by hand
    public static float BandDark = 1.4f;         // how dark the band is right at the edge, on average (0 lilac .. 1 dark)
    public static float BandEnd = 8f;            // how far in from the edge the band reaches, on average
    public static float Rough = 2.2f;            // how blotchy the band is (strength of the noise that breaks it up)
    public static float Speckle = 5.5f;          // size of the band's blotches
    public static float Grain = 0.45f;           // 0..1: the share of big blotches (the rest are finer specks)
    public static float Reach = 0.2f;            // how much deeper the band reaches in some places than in others
    public static float OutlineWidth = 1.6f;     // the light outline's width
    public static float OutlineCut = 0.2f;       // 0..1: the share of the light outline that is missing
    public static float Mottle = 0.005f;         // faint unevenness of the lilac (share of its brightness)
    // These were matched to the owner's picture scaled to the same letter height (the darkness at each depth in from
    // the edge, the outline's brightness), then the band made a little wider and darker than the picture's average (its
    // darkest blotches reach as deep, about 7% of the letter's height): a gun's letters are only 30-50 px tall in first
    // person, where a thinner band blurs away and leaves a pale letter on a light gun.

    // Colours taken from the owner's picture (R, G, B).
    public static float[] Fill = { 212, 198, 215 };    // the lilac letter
    public static float[] Dark = { 90, 83, 92 };       // the band's darkest blotches
    public static float[] Light = { 246, 245, 248 };   // the outline

    // One letter's picture: 256 x 256, 32-bit, transparent outside the letter. The same seed gives the same picture.
    public static Bitmap Make(char letter, FontFamily family, FontStyle style, int seed)
    {
        float[] cover = Cover(Outline(letter, family, style, seed));
        float[] inside = DistanceInside(cover);
        const float k = Work / (float)Size;      // work px per finished px
        var big = new float[Work * Work * 4];
        for (int y = 0; y < Work; y++)
            for (int x = 0; x < Work; x++)
            {
                int i = y * Work + x;
                float a = cover[i];
                if (a <= 0f) continue;
                float px = x / k, py = y / k, d = inside[i] / k;   // finished-size position and depth in from the edge

                // The dark band: deeper in some places than in others, broken up into soft blotches.
                float reach = 1f + Reach * (Value(px / 36f, py / 36f, seed + 5) - 0.4f);
                float depth = d / Math.Max(0.3f, reach);
                float n = Grain * Value(px / Speckle, py / Speckle, seed + 11)
                        + (1f - Grain) * 0.55f * Value(px / (Speckle * 0.5f), py / (Speckle * 0.5f), seed + 12)
                        + (1f - Grain) * 0.45f * Value(px / (Speckle * 0.25f), py / (Speckle * 0.25f), seed + 13);
                float dark = Clamp01(BandDark * (1f - depth / BandEnd) + Rough * (n - 0.5f));

                float shade = 1f + Mottle * 2f * (Value(px / 20f, py / 20f, seed + 41) - 0.5f);
                float r = Lerp(Fill[0] * shade, Dark[0], dark), g = Lerp(Fill[1] * shade, Dark[1], dark), b = Lerp(Fill[2] * shade, Dark[2], dark);

                // The light outline right on the edge: brighter here, greyer there, missing in places.
                if (d < OutlineWidth + 0.75f)
                {
                    float edge = 1f - Smooth(OutlineWidth * 0.5f, OutlineWidth + 0.75f, d);
                    float bright = Value(px / 6f + 3f, py / 6f + 9f, seed + 23);
                    float keep = Smooth(OutlineCut - 0.08f, OutlineCut + 0.08f, Value(px / 16f + 17f, py / 16f + 3f, seed + 29));
                    float o = edge * (0.2f + 0.8f * keep) * Math.Min(1f, 0.45f + 0.75f * bright);
                    r = Lerp(r, Light[0], o); g = Lerp(g, Light[1], o); b = Lerp(b, Light[2], o);
                }
                big[i * 4] = r * a; big[i * 4 + 1] = g * a; big[i * 4 + 2] = b * a; big[i * 4 + 3] = a;
            }
        return Halve(big);
    }

    // The letter's outline in work px: one scale for all letters (from the capital H), centred across, its capitals
    // centred up and down (so letters in a row share a baseline), kept inside the margin, edges moved a little by noise.
    static GraphicsPath Outline(char letter, FontFamily family, FontStyle style, int seed)
    {
        const float k = Work / (float)Size;
        RectangleF cap = Bounds("H", family, style);
        var path = new GraphicsPath();
        path.AddString(letter.ToString(), family, (int)style, 1000f, new PointF(0f, 0f), StringFormat.GenericTypographic);
        RectangleF b = path.GetBounds();
        float scale = CapHeight * k / cap.Height, sx = scale, sy = scale;
        float room = (Size - 2f * Margin) * k, widest = Math.Min(MaxWidth * k, room);
        if (b.Width * scale > widest)
        {
            float fit = widest / (b.Width * scale);                     // the letter must become this much narrower
            sx = scale * fit;
            sy = scale * (float)Math.Pow(fit, 1f - Narrow);
        }
        if (b.Height * sy > room) { float f = room / (b.Height * sy); sx *= f; sy *= f; }
        float top = Work / 2f - (cap.Y + cap.Height / 2f - b.Y) * sy;  // the letter's top when the capitals are centred
        top = Math.Max(Margin * k, Math.Min(top, Work - Margin * k - b.Height * sy));
        var m = new Matrix();
        m.Translate(Work / 2f - b.Width * sx / 2f, top);
        m.Scale(sx, sy);
        m.Translate(-b.X, -b.Y);
        path.Transform(m);
        path.Flatten(null, 0.2f);
        return Roughen(path, seed);
    }

    static RectangleF Bounds(string text, FontFamily family, FontStyle style)
    {
        using (var p = new GraphicsPath())
        {
            p.AddString(text, family, (int)style, 1000f, new PointF(0f, 0f), StringFormat.GenericTypographic);
            return p.GetBounds();
        }
    }

    // Each closed figure of the outline as points every 3 px, each moved a little by smooth noise (straight edges stay
    // nearly straight: the noise changes slowly along them).
    static GraphicsPath Roughen(GraphicsPath path, int seed)
    {
        var rough = new GraphicsPath(FillMode.Winding);   // like the font itself: overlapping outlines stay filled
        PointF[] points = path.PathPoints;
        byte[] types = path.PathTypes;
        var figure = new List<PointF>();
        for (int i = 0; i < points.Length; i++)
        {
            if ((types[i] & 0x07) == 0 && figure.Count > 0) { AddRough(rough, figure, seed); figure.Clear(); }
            figure.Add(points[i]);
            if ((types[i] & 0x80) != 0) { AddRough(rough, figure, seed); figure.Clear(); }
        }
        if (figure.Count > 0) AddRough(rough, figure, seed);
        return rough;
    }

    static void AddRough(GraphicsPath rough, List<PointF> figure, int seed)
    {
        if (figure.Count < 3) return;
        const float k = Work / (float)Size;
        var moved = new List<PointF>();
        for (int i = 0; i < figure.Count; i++)
        {
            PointF a = figure[i], b = figure[(i + 1) % figure.Count];
            float length = (float)Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            int steps = Math.Max(1, (int)Math.Ceiling(length / 3f));
            for (int s = 0; s < steps; s++)
            {
                float f = s / (float)steps, x = a.X + (b.X - a.X) * f, y = a.Y + (b.Y - a.Y) * f;
                float dx = (Value(x / (40f * k), y / (40f * k), seed + 101) - 0.5f) * 2f * Wobble * k;
                float dy = (Value(x / (40f * k) + 31f, y / (40f * k) + 11f, seed + 103) - 0.5f) * 2f * Wobble * k;
                moved.Add(new PointF(x + dx, y + dy));
            }
        }
        rough.AddPolygon(moved.ToArray());
    }

    // How much of each work pixel the letter covers (0..1), drawn smooth (anti-aliased).
    static float[] Cover(GraphicsPath path)
    {
        using (var bmp = new Bitmap(Work, Work, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                g.FillPath(Brushes.White, path);
            }
            var data = bmp.LockBits(new Rectangle(0, 0, Work, Work), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var bytes = new byte[Work * Work * 4];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            bmp.UnlockBits(data);
            var cover = new float[Work * Work];
            for (int i = 0; i < cover.Length; i++) cover[i] = bytes[i * 4 + 3] / 255f;
            return cover;
        }
    }

    // Distance (work px) from each pixel inside the letter to its edge: the exact distance to the nearest outside
    // pixel (two passes of the 1D squared-distance transform, Felzenszwalb and Huttenlocher), less half a pixel.
    static float[] DistanceInside(float[] cover)
    {
        const double Far = 1e12;
        var d2 = new double[Work * Work];
        for (int i = 0; i < d2.Length; i++) d2[i] = cover[i] >= 0.5f ? Far : 0.0;
        var f = new double[Work]; var o = new double[Work]; var v = new int[Work]; var z = new double[Work + 1];
        for (int x = 0; x < Work; x++)
        {
            for (int y = 0; y < Work; y++) f[y] = d2[y * Work + x];
            Squared(f, o, v, z);
            for (int y = 0; y < Work; y++) d2[y * Work + x] = o[y];
        }
        for (int y = 0; y < Work; y++)
        {
            Array.Copy(d2, y * Work, f, 0, Work);
            Squared(f, o, v, z);
            Array.Copy(o, 0, d2, y * Work, Work);
        }
        var result = new float[d2.Length];
        for (int i = 0; i < d2.Length; i++) result[i] = d2[i] <= 0.0 ? 0f : Math.Max(0f, (float)Math.Sqrt(d2[i]) - 0.5f);
        return result;
    }

    static void Squared(double[] f, double[] o, int[] v, double[] z)
    {
        int n = f.Length, k = 0;
        v[0] = 0; z[0] = double.NegativeInfinity; z[1] = double.PositiveInfinity;
        for (int q = 1; q < n; q++)
        {
            double s = ((f[q] + q * q) - (f[v[k]] + v[k] * v[k])) / (2.0 * (q - v[k]));
            while (s <= z[k]) { k--; s = ((f[q] + q * q) - (f[v[k]] + v[k] * v[k])) / (2.0 * (q - v[k])); }
            k++; v[k] = q; z[k] = s; z[k + 1] = double.PositiveInfinity;
        }
        k = 0;
        for (int q = 0; q < n; q++)
        {
            while (z[k + 1] < q) k++;
            o[q] = (q - v[k]) * (double)(q - v[k]) + f[v[k]];
        }
    }

    // Work size -> finished size: each pixel the average of four (colours were stored times their coverage).
    static Bitmap Halve(float[] big)
    {
        var bytes = new byte[Size * Size * 4];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float r = 0f, g = 0f, b = 0f, a = 0f;
                for (int dy = 0; dy < 2; dy++)
                    for (int dx = 0; dx < 2; dx++)
                    {
                        int i = ((y * 2 + dy) * Work + x * 2 + dx) * 4;
                        r += big[i]; g += big[i + 1]; b += big[i + 2]; a += big[i + 3];
                    }
                int o = (y * Size + x) * 4;
                // Outside the letter the colour is the band's dark one (filtering never adds a light fringe).
                if (a <= 0.0001f) { bytes[o] = (byte)Dark[2]; bytes[o + 1] = (byte)Dark[1]; bytes[o + 2] = (byte)Dark[0]; bytes[o + 3] = 0; continue; }
                bytes[o] = Byte(b / a);                     // GDI+ keeps pixels as B, G, R, A
                bytes[o + 1] = Byte(g / a);
                bytes[o + 2] = Byte(r / a);
                bytes[o + 3] = Byte(a / 4f * 255f);
            }
        var bmp = new Bitmap(Size, Size, PixelFormat.Format32bppArgb);
        var data = bmp.LockBits(new Rectangle(0, 0, Size, Size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(bytes, 0, data.Scan0, bytes.Length);
        bmp.UnlockBits(data);
        return bmp;
    }

    static byte Byte(float v) { return (byte)Math.Max(0f, Math.Min(255f, v + 0.5f)); }

    // Smooth value noise in 0..1 (one random value per whole-number point, blended between them).
    static float Value(float x, float y, int seed)
    {
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        float a = Hash(x0, y0, seed), b = Hash(x0 + 1, y0, seed), c = Hash(x0, y0 + 1, seed), e = Hash(x0 + 1, y0 + 1, seed);
        return Lerp(Lerp(a, b, fx), Lerp(c, e, fx), fy);
    }

    static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }
    }

    static float Lerp(float a, float b, float t) { return a + (b - a) * t; }
    static float Clamp01(float v) { return v < 0f ? 0f : v > 1f ? 1f : v; }
    static float Smooth(float a, float b, float v) { float t = Clamp01((v - a) / (b - a)); return t * t * (3f - 2f * t); }

    // All the stickers on one black sheet (like the owner's picture), perRow to a row, to look them over.
    public static Bitmap Sheet(Bitmap[] stickers, int perRow)
    {
        int size = stickers[0].Width, rows = (stickers.Length + perRow - 1) / perRow;
        var sheet = new Bitmap(perRow * size, rows * size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(sheet))
        {
            g.Clear(Color.Black);
            for (int i = 0; i < stickers.Length; i++) g.DrawImage(stickers[i], (i % perRow) * size, (i / perRow) * size, size, size);
        }
        return sheet;
    }
}
