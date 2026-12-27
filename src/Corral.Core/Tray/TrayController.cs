using System.Drawing;
using System.Drawing.Drawing2D;
using Corral.Fences;
using Corral.Models;
using Corral.Ui;

namespace Corral.Tray;

internal sealed class TrayController : IDisposable
{
    private readonly System.Windows.Forms.NotifyIcon _icon;
    private readonly System.Windows.Forms.ContextMenuStrip _menu = new();
    private ManualWindow? _manual;
    private bool _hidden;

    public TrayController()
    {
        _icon = new System.Windows.Forms.NotifyIcon
        {
            Icon = CreateIcon(),
            Visible = true,
            Text = "Corral",
            ContextMenuStrip = _menu
        };
        MenuLook.Prepare(_menu);
        _menu.Opening += (_, _) => Rebuild();
        _icon.DoubleClick += (_, _) => ToggleHide?.Invoke();
    }

    public event Action? NewFence;
    public event Action? NewPortal;
    public event Action? ToggleHide;
    public event Action<string>? Preset;
    public event Action? SaveSnapshot;
    public event Action<string>? LoadSnapshot;
    public event Action? RestoreOriginal;
    public event Action? Settings;
    public event Action? Rules;
    public event Action? Exit;

    public IReadOnlyList<string> Snapshots { get; set; } = [];

    public void SetHidden(bool hidden) => _hidden = hidden;

    public void ShowGuide()
    {
        if (_manual == null || _manual.IsDisposed)
            _manual = new ManualWindow();
        _manual.Reveal();
    }

    public void ApplyLanguage()
    {
        if (_manual != null && !_manual.IsDisposed)
            _manual.ApplyLanguage();
    }

    public void ApplyChrome()
    {
        MenuLook.Apply(_menu);
        if (_manual != null && !_manual.IsDisposed)
            _manual.ApplyChrome();
    }

    public void Balloon(string text) => _icon.ShowBalloonTip(4000, "Corral", text, System.Windows.Forms.ToolTipIcon.Info);

    public void Dispose()
    {
        if (_manual != null && !_manual.IsDisposed)
        {
            _manual.AllowClose();
            _manual.Dispose();
        }

        _icon.Visible = false;
        _icon.Icon?.Dispose();
        _icon.Dispose();
        _menu.Dispose();
    }

    private void Rebuild()
    {
        if (!string.Equals(_menu.Font.Name, Phrases.UiFont, StringComparison.OrdinalIgnoreCase))
        {
            var previous = _menu.Font;
            _menu.Font = new Font(Phrases.UiFont, 10f);
            previous.Dispose();
        }

        MenuLook.Apply(_menu);
        while (_menu.Items.Count > 0) _menu.Items[^1].Dispose();
        Item(Phrases.Get("menu.newArea"), () => NewFence?.Invoke());
        Item(Phrases.Get("menu.newPortal"), () => NewPortal?.Invoke());
        _menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        Item(Phrases.Get(_hidden ? "menu.showWindows" : "menu.hideWindows"), () => ToggleHide?.Invoke());
        var layouts = new System.Windows.Forms.ToolStripMenuItem(Phrases.Get("menu.layouts"));
        MenuLook.Pad(layouts);
        layouts.DropDownItems.Add(Choice(Phrases.Get("menu.right"), () => Preset?.Invoke(LayoutPresets.Right)));
        layouts.DropDownItems.Add(Choice(Phrases.Get("menu.left"), () => Preset?.Invoke(LayoutPresets.Left)));
        layouts.DropDownItems.Add(Choice(Phrases.Get("menu.topBottom"), () => Preset?.Invoke(LayoutPresets.TopBottom)));
        layouts.DropDownItems.Add(Choice(Phrases.Get("menu.corners"), () => Preset?.Invoke(LayoutPresets.Corners)));
        layouts.DropDownItems.Add(new System.Windows.Forms.ToolStripSeparator());
        MenuLook.Apply(layouts.DropDown);
        layouts.DropDownItems.Add(Choice(Phrases.Get("menu.saveLayout"), () => SaveSnapshot?.Invoke()));
        foreach (var name in Snapshots)
        {
            var snapshot = name;
            layouts.DropDownItems.Add(Choice(snapshot, () => LoadSnapshot?.Invoke(snapshot)));
        }

        _menu.Items.Add(layouts);
        _menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        Item(Phrases.Get("menu.restore"), () => RestoreOriginal?.Invoke());
        Item(Phrases.Get("menu.rules"), () => Rules?.Invoke());
        Item(Phrases.Get("menu.settings"), () => Settings?.Invoke());
        Item(Phrases.Get("menu.guide"), ShowGuide);
        Item(Phrases.Get("menu.exit"), () => Exit?.Invoke());
    }

    private void Item(string text, Action action)
    {
        var item = Choice(text, action);
        _menu.Items.Add(item);
    }

    private static System.Windows.Forms.ToolStripMenuItem Choice(string text, Action action)
    {
        var item = new System.Windows.Forms.ToolStripMenuItem(text);
        MenuLook.Pad(item);
        item.Click += (_, _) => action();
        return item;
    }

    private static Icon CreateIcon()
    {
        try
        {
            var path = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(path))
            {
                var extracted = Icon.ExtractAssociatedIcon(path);
                if (extracted != null) return extracted;
            }
        }
        catch (ArgumentException)
        {
        }

        return DrawMark();
    }

    private static Icon DrawMark()
    {
        using var bitmap = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.Clear(Color.Transparent);
            using var pen = new Pen(ColorTranslator.FromHtml(FenceLimits.DefaultColor), 4.5f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            graphics.DrawLine(pen, 7, 6, 7, 26);
            graphics.DrawLine(pen, 7, 6, 26, 6);
            graphics.DrawLine(pen, 7, 26, 26, 26);
        }

        nint handle = bitmap.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint handle);
}
