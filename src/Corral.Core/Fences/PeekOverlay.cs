using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using Corral.Desktop;
using Corral.Models;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Corral.Fences;

internal readonly record struct PeekGlyph(string Name, string? Path, int X, int Y);

internal readonly record struct PeekView(PeekGlyph[] Glyphs, int VisibleRows, int TotalRows, int Scroll, int IconSize, int SpacingX, int SpacingY)
{
    public static PeekView Empty { get; } = new([], 0, 0, 0, 0, 0, 0);
}

internal sealed class PeekOverlay : INativeWindow
{
    private const int PaintMessage = 0x000F;
    private const int MouseActivate = 0x0021;
    private const int HitTest = 0x0084;
    private const int NoActivate = 3;
    private const int TransparentHit = -1;

    private HWND _body;
    private HWND _title;
    private PixelRect _visual;
    private int _titleHeight;
    private System.Drawing.Color _color;
    private string _caption = "";
    private FenceCorner _corner;
    private bool _border;
    private int _visibleRows;
    private int _totalRows;
    private int _scroll;
    private byte _bodyAlpha;
    private byte _titleAlpha;
    private bool _failed;
    private PeekGlyph[] _glyphs = [];
    private int _iconSize;
    private int _spacingX;
    private int _spacingY;
    private string[] _tabs = [];
    private int _activeTab;

    public void Update(PixelRect visual, FenceModel model, FenceCorner corner, bool rested, PeekView icons, IReadOnlyList<string>? tabs = null, int activeTab = 0)
    {
        int titleHeight = IconGrid.TitleHeight(Monitors.FromRect(visual).Dpi);
        var color = FencePainter.Parse(model.Color);
        if (rested) color = FencePainter.Lighten(color);
        byte body = rested ? FencePainter.RestedAlpha(model.Opacity) : FencePainter.BodyAlpha(model.Opacity);
        if (_visual == visual && _titleHeight == titleHeight && _color == color && _bodyAlpha == body &&
            _caption == model.Title && _activeTab == activeTab && _corner == corner && _border == model.ShowBorder &&
            _visibleRows == icons.VisibleRows && _totalRows == icons.TotalRows && _scroll == icons.Scroll &&
            _iconSize == icons.IconSize && _spacingX == icons.SpacingX && _spacingY == icons.SpacingY &&
            _glyphs.AsSpan().SequenceEqual(icons.Glyphs) && _tabs.SequenceEqual(tabs ?? []) &&
            PInvoke.IsWindow(_body).Value != 0 && PInvoke.IsWindow(_title).Value != 0) return;
        _visual = visual;
        _titleHeight = titleHeight;
        _color = color;
        _caption = model.Title;
        _tabs = tabs == null || tabs.Count < 2 ? [] : tabs.ToArray();
        _activeTab = activeTab;
        _corner = corner;
        _border = model.ShowBorder;
        _visibleRows = icons.VisibleRows;
        _totalRows = icons.TotalRows;
        _scroll = icons.Scroll;
        _glyphs = icons.Glyphs ?? [];
        _iconSize = icons.IconSize;
        _spacingX = icons.SpacingX;
        _spacingY = icons.SpacingY;
        if (!Ensure(ref _body, visual, ref _bodyAlpha)) return;
        Apply(_body, body, ref _bodyAlpha);
        Paint(_body);
        int cover = FencePainter.TitleCover(visual.Height, _titleHeight);
        var band = new PixelRect(visual.X, visual.Y, visual.Width, cover);
        if (!Ensure(ref _title, band, ref _titleAlpha)) return;
        Apply(_title, FencePainter.TitleFrom(body), ref _titleAlpha);
        Paint(_title);
    }

    public void Close()
    {
        Windowing.Destroy(_title);
        Windowing.Destroy(_body);
        _title = default;
        _body = default;
        _bodyAlpha = 0;
        _titleAlpha = 0;
    }

    public nint HandleMessage(nint hwnd, uint message, nuint wParam, nint lParam)
    {
        if (message == HitTest) return TransparentHit;
        if (message == MouseActivate) return NoActivate;
        if (message == PaintMessage)
        {
            PaintFrame(new HWND(hwnd));
            return 0;
        }

        return PInvoke.DefWindowProc(new HWND(hwnd), message, wParam, lParam);
    }

    private bool Ensure(ref HWND hwnd, PixelRect rect, ref byte alpha)
    {
        if (hwnd.IsNull || PInvoke.IsWindow(hwnd).Value == 0)
        {
            hwnd = Windowing.Create(
                Windowing.PeekClass,
                WINDOW_EX_STYLE.WS_EX_LAYERED | WINDOW_EX_STYLE.WS_EX_TRANSPARENT | WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOACTIVATE,
                WINDOW_STYLE.WS_POPUP,
                rect.X,
                rect.Y,
                rect.Width,
                rect.Height,
                this);
            alpha = 0;
        }

        if (hwnd.IsNull) return false;
        PInvoke.SetWindowPos(
            hwnd,
            new HWND(new IntPtr(-1)),
            rect.X,
            rect.Y,
            Math.Max(1, rect.Width),
            Math.Max(1, rect.Height),
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);
        return true;
    }

    private void Apply(HWND hwnd, byte alpha, ref byte applied)
    {
        if (hwnd.IsNull || applied == alpha) return;
        var keyed = PInvoke.SetLayeredWindowAttributes(
            hwnd,
            (COLORREF)0x00FF00FFu,
            alpha,
            LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_COLORKEY | LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);
        if (keyed.Value != 0)
            applied = alpha;
        else if (!_failed)
        {
            _failed = true;
            Log.Error("Показа поверх окон не удалось задать прозрачность.");
        }
    }

    private void Paint(HWND hwnd)
    {
        if (hwnd.IsNull) return;
        var dc = PInvoke.GetDC(hwnd);
        try
        {
            Draw(dc, hwnd == _body);
        }
        finally
        {
            if (!dc.IsNull) PInvoke.ReleaseDC(hwnd, dc);
        }
    }

    private void PaintFrame(HWND hwnd)
    {
        var info = new PaintInfo();
        var dc = BeginPaint(hwnd, ref info);
        try
        {
            Draw((HDC)dc, hwnd == _body);
        }
        finally
        {
            EndPaint(hwnd, ref info);
        }
    }

    private void Draw(HDC dc, bool icons)
    {
        if (dc.IsNull || _visual.Width <= 0 || _visual.Height <= 0) return;
        using var graphics = System.Drawing.Graphics.FromHdc(dc);
        FencePainter.Draw(graphics, _visual.Width, _visual.Height, _color, _caption, _titleHeight, _corner, _border, _visibleRows, _totalRows, _scroll, null, _tabs.Length > 1 ? _tabs : null, _activeTab);
        if (icons) DrawGlyphs(graphics);
    }

    private void DrawGlyphs(Graphics graphics)
    {
        if (_glyphs.Length == 0 || _iconSize <= 0 || _spacingX <= 0) return;
        graphics.CompositingMode = CompositingMode.SourceOver;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        float text = Math.Max(12f, _iconSize * 0.28f);
        using var font = new Font("Segoe UI", text, FontStyle.Regular, GraphicsUnit.Pixel);
        using var format = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Near,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.LineLimit
        };
        using var shadow = new SolidBrush(Color.FromArgb(170, 0, 0, 0));
        using var ink = new SolidBrush(Color.White);
        int inset = Math.Max(0, (_spacingX - _iconSize) / 2);
        foreach (var glyph in _glyphs)
        {
            var image = ShellIcons.Get(glyph.Path, _iconSize);
            if (image != null)
                graphics.DrawImage(image, new Rectangle(glyph.X, glyph.Y, _iconSize, _iconSize));
            if (string.IsNullOrWhiteSpace(glyph.Name)) continue;
            int labelWidth = Math.Max(8, _spacingX - 4);
            var rect = new RectangleF(glyph.X - inset + 2, glyph.Y + _iconSize + 2, labelWidth, Math.Max(8, _spacingY - _iconSize - 6));
            graphics.DrawString(glyph.Name, font, shadow, new RectangleF(rect.X + 1, rect.Y + 1, rect.Width, rect.Height), format);
            graphics.DrawString(glyph.Name, font, ink, rect, format);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint BeginPaint(HWND hwnd, ref PaintInfo paint);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int EndPaint(HWND hwnd, ref PaintInfo paint);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct PaintInfo
    {
        public nint Hdc;
        public int Erase;
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int Restore;
        public int IncUpdate;
        public long Reserved0;
        public long Reserved1;
        public long Reserved2;
        public long Reserved3;
    }
}
