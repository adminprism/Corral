using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Corral.Models;

namespace Corral.Fences;

internal static class FencePainter
{
    public const int ContentInset = 1;
    public const int BorderInset = 3;

    public static int TitleCover(int windowHeight, int titleHeight)
    {
        int band = Math.Max(1, titleHeight);
        int cover = ContentInset + band + 1;
        return Math.Min(Math.Max(1, windowHeight), cover);
    }

    public static void Draw(Graphics graphics, int width, int height, Color color, string title, int titleHeight, FenceCorner corner, bool border, int scrollVisible, int scrollTotal, int scrollOffset, double? thumbFraction = null, IReadOnlyList<string>? tabs = null, int activeTab = 0)
    {
        graphics.Clear(Color.Magenta);
        var bounds = ContentBounds(width, height);
        int radius = Radius(corner, bounds.Width, bounds.Height);
        graphics.SmoothingMode = SmoothingMode.None;
        graphics.PixelOffsetMode = PixelOffsetMode.Default;
        using var brush = new SolidBrush(Color.FromArgb(255, color));
        using var band = new SolidBrush(Color.FromArgb(255, Shade(color)));
        FillBody(graphics, bounds, radius, brush, band, titleHeight);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        DrawSeparator(graphics, bounds, titleHeight);
        if (border) DrawBorder(graphics, bounds, radius);
        if (TryScrollBar(width, height, titleHeight, scrollVisible, scrollTotal, scrollOffset, out var scroll, thumbFraction))
            DrawScroll(graphics, scroll);
        if (TryGrip(width, height, titleHeight, corner, out int gripRight, out int gripBottom, out int gripSize))
            DrawGrip(graphics, gripRight, gripBottom, gripSize);
        DrawTitle(graphics, width, color, title, titleHeight, tabs, activeTab);
    }

    public static int TabIndex(int width, int titleHeight, int count, int x, int y)
    {
        if (count < 2 || width <= 0 || titleHeight <= 0) return -1;
        if (x < 0 || y < 0 || x >= width || y >= titleHeight) return -1;
        int index = x * count / width;
        return index >= count ? count - 1 : index;
    }

    private static void TabSlot(int width, int count, int index, out int x0, out int x1)
    {
        x0 = index <= 0 ? 0 : (index * width + count - 1) / count;
        x1 = index >= count - 1 ? width : ((index + 1) * width + count - 1) / count;
        if (x1 < x0) x1 = x0;
    }

    public static byte[] Rubber(int width, int height)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        using var bitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);
            var bounds = new Rectangle(1, 1, width - 3, height - 3);
            var tint = Parse(FenceLimits.DefaultColor);
            using var brush = new SolidBrush(Color.FromArgb(60, tint));
            using var pen = new Pen(Color.FromArgb(220, 186, 214, 255), 2);
            graphics.FillRectangle(brush, bounds);
            graphics.DrawRectangle(pen, bounds);
        }

        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        try
        {
            var bytes = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
                Marshal.Copy(data.Scan0 + y * data.Stride, bytes, y * width * 4, width * 4);
            return bytes;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    public static byte BodyAlpha(double opacity)
    {
        double span = Math.Clamp(opacity, FenceLimits.MinOpacity, FenceLimits.MaxOpacity) * 255;
        return (byte)Math.Clamp(span, 0, 255);
    }

    public static byte TitleAlpha(double opacity) => TitleFrom(BodyAlpha(opacity));

    public static byte RestedFrom(byte alpha) => (byte)Math.Clamp(alpha / 5, 18, 255);

    public static byte RestedAlpha(double opacity) => RestedFrom(BodyAlpha(opacity));

    public static byte TitleFrom(byte body) => (byte)Math.Min(255, body + 90);

    public static Color Lighten(Color color) =>
        Color.FromArgb(
            color.R + (255 - color.R) * 65 / 100,
            color.G + (255 - color.G) * 65 / 100,
            color.B + (255 - color.B) * 65 / 100);

    public static Color Parse(string hex)
    {
        if (TryHex(hex, out var color)) return color;
        if (TryHex(FenceLimits.DefaultColor, out color)) return color;
        return Color.FromArgb(58, 123, 213);
    }

    private static bool TryHex(string hex, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        hex = hex.Trim();
        if (hex.StartsWith('#')) hex = hex[1..];
        if (hex.Length != 6 || !int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out int value))
            return false;
        color = Color.FromArgb((value >> 16) & 255, (value >> 8) & 255, value & 255);
        return true;
    }

    public static string Format(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    private static int Radius(FenceCorner corner, int width, int height)
    {
        int limit = Math.Max(1, Math.Min(width, height) / 2);
        return corner switch
        {
            FenceCorner.Square => 0,
            FenceCorner.Soft => Math.Min(8, limit),
            _ => Math.Min(18, limit)
        };
    }

    private static void FillBody(Graphics graphics, Rectangle bounds, int radius, Brush fill, Brush band, int titleHeight)
    {
        int bandHeight = Math.Clamp(titleHeight, 1, Math.Max(1, bounds.Height));
        var title = new Rectangle(bounds.X, bounds.Y, bounds.Width, bandHeight);
        if (radius <= 0)
        {
            graphics.FillRectangle(fill, bounds);
            graphics.FillRectangle(band, title);
            return;
        }

        using var path = Rounded(bounds, radius);
        graphics.FillPath(fill, path);
        graphics.SetClip(path);
        graphics.FillRectangle(band, title);
        graphics.ResetClip();
    }

    private static void DrawSeparator(Graphics graphics, Rectangle bounds, int titleHeight)
    {
        int bandHeight = Math.Clamp(titleHeight, 1, Math.Max(1, bounds.Height));
        if (bandHeight >= bounds.Height - 4) return;
        using var line = new Pen(Color.FromArgb(90, Color.White), 1f);
        int y = bounds.Y + bandHeight;
        graphics.DrawLine(line, bounds.X + 10, y, bounds.Right - 10, y);
    }

    private static void DrawBorder(Graphics graphics, Rectangle bounds, int radius)
    {
        var inner = Rectangle.Inflate(bounds, -BorderInset, -BorderInset);
        if (inner.Width < 2 || inner.Height < 2) return;
        using var pen = new Pen(Color.White, 1.5f);
        int innerRadius = Math.Max(0, radius - BorderInset);
        if (innerRadius <= 0)
        {
            graphics.DrawRectangle(pen, inner);
            return;
        }

        using var path = Rounded(inner, innerRadius);
        graphics.DrawPath(pen, path);
    }

    public readonly record struct ScrollBar(int TrackX, int TrackY, int TrackWidth, int TrackHeight, int ThumbY, int ThumbHeight);

    public static bool TryScrollBar(int width, int height, int titleHeight, int visible, int total, int offset, out ScrollBar bar, double? thumbFraction = null)
    {
        bar = default;
        if (total <= visible || visible <= 0 || height <= titleHeight + 24) return false;
        int trackWidth = IconGrid.BarWidth;
        int x = width - (IconGrid.Pad + trackWidth + IconGrid.BarSlack / 2);
        int y = titleHeight + 6;
        int trackHeight = height - y - 20;
        if (trackHeight < 24) return false;
        int thumb = Math.Max(22, trackHeight * visible / total);
        thumb = Math.Min(thumb, trackHeight);
        int max = Math.Max(1, total - visible);
        int travel = Math.Max(1, trackHeight - thumb);
        double along = thumbFraction ?? Math.Clamp(offset, 0, max) / (double)max;
        int thumbY = y + (int)Math.Round(travel * Math.Clamp(along, 0, 1));
        bar = new ScrollBar(x, y, trackWidth, trackHeight, thumbY, thumb);
        return true;
    }

    public static bool OverScroll(int width, int height, int titleHeight, int visible, int total, int offset, int x, int y)
    {
        if (!TryScrollBar(width, height, titleHeight, visible, total, offset, out var bar)) return false;
        return x >= bar.TrackX - 4 && x <= bar.TrackX + bar.TrackWidth + 4 && y >= bar.TrackY && y <= bar.TrackY + bar.TrackHeight;
    }

    public static double ScrollFraction(ScrollBar bar, int y)
    {
        int travel = Math.Max(1, bar.TrackHeight - bar.ThumbHeight);
        return Math.Clamp((y - bar.ThumbHeight / 2.0 - bar.TrackY) / travel, 0, 1);
    }

    public static bool OverGrip(int width, int height, int titleHeight, FenceCorner corner, int x, int y)
    {
        if (!TryGrip(width, height, titleHeight, corner, out int right, out int bottom, out int size))
            return false;
        int dx = right - x;
        int dy = bottom - y;
        return dx >= -2 && dy >= -2 && dx <= size + 2 && dy <= size + 2 && dx + dy <= size + 3;
    }

    private static bool TryGrip(int width, int height, int titleHeight, FenceCorner corner, out int right, out int bottom, out int size)
    {
        right = 0;
        bottom = 0;
        size = 11;
        if (width < 56 || height <= titleHeight + 12) return false;
        var bounds = ContentBounds(width, height);
        int radius = Radius(corner, bounds.Width, bounds.Height);
        int pull = radius <= 0 ? 6 : Math.Max(7, (int)Math.Ceiling(radius * 0.4));
        right = bounds.Right - pull;
        bottom = bounds.Bottom - pull;
        return true;
    }

    private static void DrawScroll(Graphics graphics, ScrollBar bar)
    {
        using var track = new SolidBrush(Color.FromArgb(120, Color.Black));
        using var thumb = new SolidBrush(Color.White);
        using var edge = new Pen(Color.FromArgb(180, Color.Black));
        graphics.FillRectangle(track, bar.TrackX, bar.TrackY, bar.TrackWidth, bar.TrackHeight);
        var knob = new Rectangle(bar.TrackX + 1, bar.ThumbY, Math.Max(1, bar.TrackWidth - 2), Math.Max(1, bar.ThumbHeight));
        graphics.FillRectangle(thumb, knob);
        graphics.DrawRectangle(edge, knob);
    }

    private static void DrawGrip(Graphics graphics, int right, int bottom, int size)
    {
        using var brush = new SolidBrush(Color.FromArgb(210, Color.White));
        var corner = new Point[]
        {
            new(right - size, bottom),
            new(right, bottom),
            new(right, bottom - size)
        };
        graphics.FillPolygon(brush, corner);
    }

    private static void DrawTitle(Graphics graphics, int width, Color color, string title, int titleHeight, IReadOnlyList<string>? tabs, int activeTab)
    {
        float textSize = Math.Max(12f, titleHeight * 0.42f);
        using var font = new Font("Segoe UI", textSize, FontStyle.Regular, GraphicsUnit.Pixel);
        using var textBrush = new SolidBrush(Color.White);
        if (tabs == null || tabs.Count < 2)
        {
            var measured = graphics.MeasureString(title, font);
            graphics.DrawString(title, font, textBrush, ContentInset + 12, ContentInset + Math.Max(0, (titleHeight - measured.Height) / 2f));
            return;
        }

        int count = tabs.Count;
        int top = 4;
        int height = Math.Max(1, titleHeight - 8);
        int radius = Math.Min(6, height / 2);
        using var format = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };
        using var activeFill = new SolidBrush(Shift(color, 36));
        using var idleFill = new SolidBrush(Shade(Shade(color)));
        using var edge = new Pen(Color.White, 1.5f);
        for (int index = 0; index < count; index++)
        {
            // Те же границы, что у TabIndex: индекс равен x * count / width.
            TabSlot(width, count, index, out int x0, out int x1);
            var pill = new Rectangle(x0 + 3, top, Math.Max(1, x1 - x0 - 6), height);
            bool active = index == activeTab;
            if (radius <= 0)
                graphics.FillRectangle(active ? activeFill : idleFill, pill);
            else
            {
                using var path = Rounded(pill, radius);
                graphics.FillPath(active ? activeFill : idleFill, path);
                if (active) graphics.DrawPath(edge, path);
            }

            var text = new RectangleF(pill.X + 4, pill.Y, Math.Max(1, pill.Width - 8), pill.Height);
            graphics.DrawString(tabs[index] ?? "", font, textBrush, text, format);
        }
    }

    private static Color Shift(Color color, int delta) =>
        Color.FromArgb(Math.Clamp(color.R + delta, 0, 255), Math.Clamp(color.G + delta, 0, 255), Math.Clamp(color.B + delta, 0, 255));

    private static Rectangle ContentBounds(int width, int height) =>
        new(ContentInset, ContentInset, Math.Max(1, width - ContentInset * 2 - 1), Math.Max(1, height - ContentInset * 2 - 1));

    private static Color Shade(Color color) =>
        Color.FromArgb(color.A, Math.Max(0, color.R - 36), Math.Max(0, color.G - 36), Math.Max(0, color.B - 36));

    private static GraphicsPath Rounded(Rectangle bounds, int radius)
    {
        int diameter = Math.Max(2, radius * 2);
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}
