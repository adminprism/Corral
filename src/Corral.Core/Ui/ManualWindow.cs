using System.Drawing;
using Corral.Desktop;
using Corral.Models;
using Padding = System.Windows.Forms.Padding;

namespace Corral.Ui;

internal sealed class ManualWindow : System.Windows.Forms.Form
{
    private static Color Page => Chrome.ColorOf(Chrome.Current.Page);
    private static Color Ink => Chrome.ColorOf(Chrome.Current.Ink);
    private static Color Primary => Chrome.ColorOf(Chrome.Current.Primary);
    private static Color OnPrimary => Chrome.ColorOf(Chrome.Current.OnPrimary);

    private readonly System.Windows.Forms.Panel _scroll = new()
    {
        Dock = System.Windows.Forms.DockStyle.Fill,
        AutoScroll = true,
        BackColor = Page
    };

    private readonly System.Windows.Forms.Panel _host = new() { BackColor = Page };
    private readonly System.Windows.Forms.Panel _bar = new()
    {
        Dock = System.Windows.Forms.DockStyle.Bottom,
        Height = 56,
        BackColor = Page
    };

    private readonly System.Windows.Forms.Button _close;
    private Font? _headingFont;
    private Font? _retireBody;
    private bool _allowClose;

    public ManualWindow()
    {
        FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog;
        StartPosition = System.Windows.Forms.FormStartPosition.Manual;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = true;
        BackColor = Page;
        ForeColor = Ink;
        Font = new Font(Phrases.UiFont, 10f);
        _close = new System.Windows.Forms.Button
        {
            AutoSize = true,
            AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(88, 32),
            Padding = new Padding(14, 4, 14, 4),
            FlatStyle = System.Windows.Forms.FlatStyle.Flat,
            UseVisualStyleBackColor = false,
            BackColor = Primary,
            ForeColor = OnPrimary,
            Anchor = System.Windows.Forms.AnchorStyles.None
        };
        _close.FlatAppearance.BorderSize = 0;
        _close.UseCompatibleTextRendering = false;
        _close.Click += (_, _) => Hide();
        _bar.Controls.Add(_close);
        _bar.Layout += (_, _) => PlaceClose();
        _close.SizeChanged += (_, _) => PlaceClose();
        _scroll.Controls.Add(_host);
        Controls.Add(_scroll);
        Controls.Add(_bar);
    }

    public void AllowClose() => _allowClose = true;

    public void Reveal()
    {
        if (Visible)
        {
            Activate();
            return;
        }

        Place();
        ApplyLanguage();
        Show();
        Activate();
    }

    public void ApplyLanguage()
    {
        Text = Phrases.Get("menu.guide");
        _close.Text = Phrases.Get("menu.close");
        Fill();
        PlaceClose();
    }

    public void ApplyChrome()
    {
        BackColor = Page;
        ForeColor = Ink;
        _scroll.BackColor = Page;
        _host.BackColor = Page;
        _bar.BackColor = Page;
        _close.BackColor = Primary;
        _close.ForeColor = OnPrimary;
        foreach (System.Windows.Forms.Control child in _host.Controls)
        {
            child.BackColor = Page;
            child.ForeColor = Ink;
        }

        if (IsHandleCreated)
            Chrome.Caption(Handle);
    }

    protected override void OnFormClosing(System.Windows.Forms.FormClosingEventArgs e)
    {
        if (!_allowClose && e.CloseReason == System.Windows.Forms.CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        Font? retired = null;
        Font? font = null;
        if (disposing)
        {
            ClearSections();
            _headingFont?.Dispose();
            _headingFont = null;
            retired = _retireBody;
            _retireBody = null;
            font = Font;
        }

        base.Dispose(disposing);
        if (retired != null && !ReferenceEquals(retired, font))
            retired.Dispose();
        font?.Dispose();
    }

    private void Place()
    {
        if (!IsHandleCreated) CreateHandle();
        var cursor = System.Windows.Forms.Cursor.Position;
        var work = Monitors.FromPoint(new PixelPoint(cursor.X, cursor.Y)).Work;
        int chromeW = Math.Max(0, Width - ClientSize.Width);
        int chromeH = Math.Max(0, Height - ClientSize.Height);
        int width = Math.Min(520, Math.Max(360, work.Width - chromeW - 16));
        int height = Math.Min(680, Math.Max(420, work.Height - chromeH - 16));
        width = Math.Min(width, Math.Max(1, work.Width - chromeW));
        height = Math.Min(height, Math.Max(1, work.Height - chromeH));
        ClientSize = new Size(width, height);
        int x = cursor.X;
        int y = cursor.Y;
        if (x + Width > work.Right) x = work.Right - Width;
        if (y + Height > work.Bottom) y = work.Bottom - Height;
        if (x < work.X) x = work.X;
        if (y < work.Y) y = work.Y;
        Location = new Point(x, y);
        Chrome.Caption(Handle);
    }

    private void ClearSections()
    {
        while (_host.Controls.Count > 0) _host.Controls[^1].Dispose();
    }

    private void Fill()
    {
        ClearSections();
        EnsureFonts();
        int inner = Math.Max(280, ClientSize.Width - 16 - System.Windows.Forms.SystemInformation.VerticalScrollBarWidth);
        int textWidth = Math.Max(240, inner - 32);
        _host.Width = inner;
        int y = 8;
        var flags = System.Windows.Forms.TextFormatFlags.WordBreak | System.Windows.Forms.TextFormatFlags.TextBoxControl;
        foreach (var section in ManualText.Sections)
        {
            string title = ManualText.Heading(section);
            int titleHeight = Measure(title, _headingFont!, textWidth, flags) + 2;
            var heading = new System.Windows.Forms.Label
            {
                AutoSize = false,
                UseCompatibleTextRendering = false,
                Font = _headingFont,
                ForeColor = Ink,
                BackColor = Page,
                Text = title,
                Location = new Point(16, y),
                Size = new Size(textWidth, Math.Max(1, titleHeight))
            };
            _host.Controls.Add(heading);
            y += heading.Height + 6;
            string copy = ManualText.Body(section);
            int copyHeight = Measure(copy, Font, textWidth, flags) + 4;
            var body = new System.Windows.Forms.Label
            {
                AutoSize = false,
                UseCompatibleTextRendering = false,
                Font = Font,
                ForeColor = Ink,
                BackColor = Page,
                Text = copy,
                Location = new Point(16, y),
                Size = new Size(textWidth, Math.Max(1, copyHeight))
            };
            _host.Controls.Add(body);
            y += body.Height + 18;
        }

        _close.Font = Font;
        _host.Height = y;
        _scroll.AutoScrollPosition = new Point(0, 0);
        _retireBody?.Dispose();
        _retireBody = null;
    }

    private void EnsureFonts()
    {
        if (_headingFont != null
            && string.Equals(Font.Name, Phrases.UiFont, StringComparison.OrdinalIgnoreCase)
            && string.Equals(_headingFont.Name, Phrases.UiFont, StringComparison.OrdinalIgnoreCase))
            return;

        var nextBody = new Font(Phrases.UiFont, 10f);
        var nextHeading = new Font(Phrases.UiFont, 12f, FontStyle.Bold);
        var oldBody = Font;
        var oldHeading = _headingFont;
        if (!nextBody.Equals(oldBody))
        {
            Font = nextBody;
            if (_retireBody != null && !ReferenceEquals(_retireBody, oldBody))
                _retireBody.Dispose();
            _retireBody = oldBody;
        }
        else
            nextBody.Dispose();
        _headingFont = nextHeading;
        oldHeading?.Dispose();
    }

    private static int Measure(string text, Font font, int width, System.Windows.Forms.TextFormatFlags flags)
    {
        var size = System.Windows.Forms.TextRenderer.MeasureText(text, font, new Size(width, 4096), flags);
        return Math.Max(1, size.Height);
    }

    private void PlaceClose()
    {
        _close.Top = Math.Max(0, (_bar.Height - _close.Height) / 2);
        _close.Left = Math.Max(16, _bar.ClientSize.Width - _close.Width - 16);
    }
}
