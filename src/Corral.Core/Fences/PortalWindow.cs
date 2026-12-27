using System.Runtime.InteropServices;
using Corral.Desktop;
using Corral.Models;
using Corral.Ui;
using Vanara.Windows.Forms;
using Vanara.Windows.Shell;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Corral.Fences;

internal sealed class PortalWindow : System.Windows.Forms.Form
{
    internal const int MinWidth = 280;
    internal const int MinHeight = 220;

    private const int Line = 2;

    private readonly FenceModel _model;
    private readonly ExplorerBrowser _browser = new();
    private readonly System.Windows.Forms.Panel _frame = new() { Dock = System.Windows.Forms.DockStyle.Fill };
    private readonly System.Windows.Forms.Panel _header;
    private readonly System.Windows.Forms.Label _title = new();
    private bool _updating;
    private bool _rolled;
    private bool _rested;
    private bool _loaded;
    private bool _fitting;
    private bool _sizing;
    private int _floorWidth = MinWidth;
    private int _floorHeight = MinHeight;
    private readonly PortalShade _shade = new();

    public bool IsInteracting { get; private set; }
    // Возврат окон по горячей клавише не должен перехватывать ввод
    // у текущего приложения. Клик по папке активирует её как обычно.
    protected override bool ShowWithoutActivation => true;
    internal bool Uses(FenceModel model) => ReferenceEquals(_model, model);
    public bool IsRested => _rested;

    public PortalWindow(FenceModel model)
    {
        _model = model;
        FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = System.Windows.Forms.FormStartPosition.Manual;
        BackColor = System.Drawing.Color.FromArgb(32, 32, 32);
        Font = new System.Drawing.Font("Segoe UI", 9f);

        _header = new System.Windows.Forms.Panel { Dock = System.Windows.Forms.DockStyle.Top, Height = IconGrid.TitleHeight(Monitors.Primary.Dpi) };
        _header.Paint += (_, args) =>
        {
            using var brush = new System.Drawing.SolidBrush(AreaColor());
            args.Graphics.FillRectangle(brush, _header.ClientRectangle);
            if (!_rolled || !_model.ShowBorder) return;
            using var pen = new System.Drawing.Pen(System.Drawing.Color.White, Line);
            args.Graphics.DrawLine(pen, 0, 1, _header.Width, 1);
            int y = Math.Max(1, _header.Height - Line);
            args.Graphics.DrawLine(pen, 0, y, _header.Width, y);
        };
        _header.MouseDown += HeaderMouseDown;

        _title.AutoSize = false;
        _title.BackColor = System.Drawing.Color.Transparent;
        _title.UseMnemonic = false;
        _title.Dock = System.Windows.Forms.DockStyle.Fill;
        _title.ForeColor = System.Drawing.Color.White;
        _title.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
        _title.Padding = new System.Windows.Forms.Padding(12, 0, 0, 0);
        _title.Text = model.Title;
        _title.MouseDown += HeaderMouseDown;

        var up = MakeButton("↑");
        up.Click += (_, _) => NavigateUp();
        var close = MakeButton("×");
        close.Click += (_, _) => CloseRequested?.Invoke();
        _header.Controls.Add(_title);
        _header.Controls.Add(up);
        _header.Controls.Add(close);

        _browser.Dock = System.Windows.Forms.DockStyle.Fill;
        _browser.PaneVisibility.Navigation = PaneVisibilityState.Hide;
        _browser.PaneVisibility.Commands = PaneVisibilityState.Hide;
        _browser.PaneVisibility.CommandsOrganize = PaneVisibilityState.Hide;
        _browser.PaneVisibility.CommandsView = PaneVisibilityState.Hide;
        _browser.PaneVisibility.Details = PaneVisibilityState.Hide;
        _browser.PaneVisibility.Preview = PaneVisibilityState.Hide;
        _browser.PaneVisibility.Query = PaneVisibilityState.Hide;
        _browser.PaneVisibility.AdvancedQuery = PaneVisibilityState.Hide;
        _browser.PaneVisibility.Ribbon = PaneVisibilityState.Hide;
        _browser.PaneVisibility.StatusBar = PaneVisibilityState.Hide;
        _browser.Navigated += (_, args) => Remember(args.NewLocation);

        _frame.Controls.Add(_browser);
        _frame.Controls.Add(_header);
        Controls.Add(_frame);
    }

    public event Action? CloseRequested;
    public event Action<PixelRect, bool>? BoundsChanged;
    public event Action<string>? PathChanged;
    public event Action? KeepVisibleRequested;

    public void Open(PixelRect screen) => ShowAt(screen);

    public void Reveal()
    {
        if (!IsHandleCreated) CreateHandle();
        if (!Visible) Show();
        if (_loaded || _rolled) return;
        _loaded = true;
        Navigate(_model.PortalPath);
    }

    public void ShowAt(PixelRect screen)
    {
        if (IsInteracting) return;
        _updating = true;
        _fitting = true;
        try
        {
            _rolled = _model.RolledUp;
            ApplyChrome(screen);
            _browser.Visible = !_rolled;
            int height = DisplayHeight(screen, _rolled);
            Bounds = new System.Drawing.Rectangle(screen.X, screen.Y, Math.Max(1, screen.Width), height);
        }
        finally
        {
            _fitting = false;
            _updating = false;
        }
    }

    public bool Matches(PixelRect screen)
    {
        if (IsDisposed) return false;
        bool rolled = _model.RolledUp;
        int title = IconGrid.TitleHeight(Monitors.FromRect(screen).Dpi);
        int height = rolled ? title : Math.Max(title, screen.Height);
        if (_rolled != rolled || _header.Height != title) return false;
        if (Left != screen.X || Top != screen.Y || Width != screen.Width || Height != height) return false;
        int rim = Rim(Monitors.FromRect(screen).Dpi);
        int vertical = rolled ? 0 : rim;
        if (Padding.Left != rim || Padding.Right != rim || Padding.Top != vertical || Padding.Bottom != vertical)
            return false;
        var area = AreaColor();
        if (BackColor.ToArgb() != area.ToArgb()) return false;
        int line = _model.ShowBorder ? Line : 0;
        int frameVertical = rolled ? 0 : line;
        var expected = _model.ShowBorder ? System.Drawing.Color.White : area;
        return _frame.Padding.Left == line
            && _frame.Padding.Right == line
            && _frame.Padding.Top == frameVertical
            && _frame.Padding.Bottom == frameVertical
            && _frame.BackColor.ToArgb() == expected.ToArgb();
    }

    public void ApplyTitle()
    {
        _title.Text = _model.Title;
        if (_rested) PlaceShade();
    }

    public void ApplyColor()
    {
        _updating = true;
        ApplyChrome(new PixelRect(Left, Top, Math.Max(1, Width), Math.Max(1, Height)));
        _updating = false;
        Invalidate(true);
        if (_rested) PlaceShade();
    }

    public void SetRolled(bool rolled)
    {
        _rolled = rolled;
        _browser.Visible = !rolled;
        var stored = new PixelRect(Left, Top, Math.Max(1, Width), Math.Max(1, _model.Height));
        _updating = true;
        _fitting = true;
        try
        {
            ApplyChrome(stored);
            Height = DisplayHeight(stored, rolled);
        }
        finally
        {
            _fitting = false;
            _updating = false;
        }
    }

    private void ApplyChrome(PixelRect screen)
    {
        int title = IconGrid.TitleHeight(Monitors.FromRect(screen).Dpi);
        if (_header.Height != title) _header.Height = title;
        int rim = Rim(Monitors.FromRect(screen).Dpi);
        int vertical = _rolled ? 0 : rim;
        var padding = new System.Windows.Forms.Padding(rim, vertical, rim, vertical);
        if (Padding != padding) Padding = padding;
        var area = AreaColor();
        if (BackColor.ToArgb() != area.ToArgb()) BackColor = area;
        int line = _model.ShowBorder ? Line : 0;
        int frameVertical = _rolled ? 0 : line;
        var framePadding = new System.Windows.Forms.Padding(line, frameVertical, line, frameVertical);
        if (_frame.Padding != framePadding) _frame.Padding = framePadding;
        var frameColor = _model.ShowBorder ? System.Drawing.Color.White : area;
        if (_frame.BackColor.ToArgb() != frameColor.ToArgb()) _frame.BackColor = frameColor;
        _header.Invalidate();
    }

    private static int DisplayHeight(PixelRect screen, bool rolled)
    {
        int title = IconGrid.TitleHeight(Monitors.FromRect(screen).Dpi);
        return rolled ? title : Math.Max(title, screen.Height);
    }

    private static int Rim(uint dpi) => Math.Max(6, (int)Math.Round(6 * dpi / 96.0));

    private System.Drawing.Color AreaColor()
    {
        var color = FencePainter.Parse(_model.Color);
        return _rested ? FencePainter.Lighten(color) : color;
    }

    public bool SetRested(bool rested)
    {
        if (IsInteracting) rested = false;
        if (_rested == rested) return false;
        _rested = rested;
        if (IsHandleCreated) ApplyIdleLook();
        return true;
    }

    private void ApplyIdleLook()
    {
        _updating = true;
        ApplyChrome(new PixelRect(Left, Top, Math.Max(1, Width), Math.Max(1, Height)));
        _updating = false;
        _header.Invalidate();
        if (IsHandleCreated)
        {
            double target = _rested ? FencePainter.RestedFrom(255) / 255d : 1d;
            if (Math.Abs(Opacity - target) > 0.01)
                Opacity = target;
        }

        if (_rested && Visible)
            PlaceShade();
        else
            _shade.Hide();
    }

    private void PlaceShade()
    {
        if (!_rested || !IsHandleCreated || !Visible || _header.Width <= 0 || _header.Height <= 0)
        {
            _shade.Hide();
            return;
        }

        var origin = _header.PointToScreen(System.Drawing.Point.Empty);
        _shade.Show(Handle, origin.X, origin.Y, _header.Width, _header.Height, AreaColor(), _model.Title);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (_rested) ApplyIdleLook();
    }

    protected override void OnFormClosing(System.Windows.Forms.FormClosingEventArgs e)
    {
        _shade.Close();
        base.OnFormClosing(e);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        _shade.Close();
        base.OnHandleDestroyed(e);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (_rested) ApplyIdleLook();
        else _shade.Hide();
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        if (_rested) PlaceShade();
        if (IsInteracting) Report(false);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (_rested) PlaceShade();
        if (IsInteracting) Report(false);
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        Report(true);
    }

    public void SetAbove(bool above)
    {
        if (!IsHandleCreated) return;
        var after = new Windows.Win32.Foundation.HWND(new IntPtr(above ? -1 : -2));
        PInvoke.SetWindowPos(new Windows.Win32.Foundation.HWND(Handle), after,
            0, 0, 0, 0, SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        if (_rested) PlaceShade();
    }

    protected override void WndProc(ref System.Windows.Forms.Message message)
    {
        const int hitTest = 0x84;
        const int getMinMax = 0x0024;
        const int enterSize = 0x0231;
        const int exitSize = 0x0232;
        if (message.Msg == enterSize)
        {
            IsInteracting = true;
            _sizing = true;
            _floorWidth = Math.Min(MinWidth, Math.Max(1, Width));
            _floorHeight = Math.Min(MinHeight, Math.Max(1, Height));
        }
        else if (message.Msg == exitSize)
        {
            base.WndProc(ref message);
            _sizing = false;
            IsInteracting = false;
            return;
        }
        else if (message.Msg == getMinMax)
        {
            base.WndProc(ref message);
            var info = System.Runtime.InteropServices.Marshal.PtrToStructure<MinMaxInfo>(message.LParam);
            int title = Math.Max(1, _header.Height);
            int minWidth = _sizing ? _floorWidth : Math.Min(MinWidth, Math.Max(1, Width));
            int minHeight = _rolled ? title : (_sizing ? _floorHeight : Math.Min(MinHeight, Math.Max(1, Height)));
            if (_fitting)
            {
                minWidth = 1;
                minHeight = 1;
            }

            info.MinTrackSize = new System.Drawing.Point(Math.Max(1, minWidth), Math.Max(1, minHeight));
            System.Runtime.InteropServices.Marshal.StructureToPtr(info, message.LParam, false);
            return;
        }
        else if (message.Msg == hitTest)
        {
            var cursor = PointToClient(System.Windows.Forms.Cursor.Position);
            int rim = Rim(Monitors.FromRect(new PixelRect(Left, Top, Math.Max(1, Width), Math.Max(1, Height))).Dpi);
            bool left = cursor.X < rim;
            bool right = cursor.X >= Width - rim;
            bool top = !_rolled && cursor.Y < rim;
            bool bottom = !_rolled && cursor.Y >= Height - rim;
            int hit = 0;
            if (top && left) hit = 13;
            else if (top && right) hit = 14;
            else if (bottom && left) hit = 16;
            else if (bottom && right) hit = 17;
            else if (left) hit = 10;
            else if (right) hit = 11;
            else if (top) hit = 12;
            else if (bottom) hit = 15;
            if (hit != 0)
            {
                message.Result = hit;
                return;
            }
        }

        base.WndProc(ref message);
    }

    private void Report(bool final)
    {
        if (_updating || !IsHandleCreated) return;
        int height = _rolled ? _model.Height : Height;
        BoundsChanged?.Invoke(new PixelRect(Left, Top, Width, height), final);
    }

    private void Navigate(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;
        try
        {
            _browser.Navigate(new ShellItem(path));
        }
        catch (Exception exception)
        {
            Log.Error("Портал не открыл папку.", exception);
        }
    }

    private void NavigateUp()
    {
        if (string.IsNullOrWhiteSpace(_model.PortalPath)) return;
        var parent = Directory.GetParent(_model.PortalPath);
        if (parent == null) return;
        Navigate(parent.FullName);
    }

    private void Remember(ShellItem? location)
    {
        if (location == null) return;
        string? path = null;
        try
        {
            path = location.FileSystemPath;
        }
        catch
        {
            path = location.ParsingName;
        }

        if (string.IsNullOrWhiteSpace(path)) return;
        _model.PortalPath = path;
        _model.Title = string.IsNullOrWhiteSpace(location.Name) ? _model.Title : location.Name;
        _title.Text = _model.Title;
        PathChanged?.Invoke(path);
    }

    private void HeaderMouseDown(object? sender, System.Windows.Forms.MouseEventArgs args)
    {
        if (args.Button == System.Windows.Forms.MouseButtons.Right)
        {
            ShowMenu();
            return;
        }

        if (args.Button != System.Windows.Forms.MouseButtons.Left) return;
        if (args.Clicks >= 2)
        {
            _model.RolledUp = !_rolled;
            SetRolled(_model.RolledUp);
            BoundsChanged?.Invoke(new PixelRect(Left, Top, Width, _model.Height), true);
            return;
        }

        ReleaseCapture();
        SendMessage(Handle, 0xA1, 2, 0);
    }

    private void ShowMenu()
    {
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Closed += (_, _) => menu.Dispose();
        MenuLook.Prepare(menu);
        var keep = new System.Windows.Forms.ToolStripMenuItem(Phrases.Get("menu.keep")) { Checked = _model.KeepVisible };
        MenuLook.Pad(keep);
        keep.Click += (_, _) => KeepVisibleRequested?.Invoke();
        menu.Items.Add(keep);
        var cursor = System.Windows.Forms.Cursor.Position;
        menu.Show(cursor.X, cursor.Y);
    }

    private System.Windows.Forms.Button MakeButton(string text)
    {
        return new System.Windows.Forms.Button
        {
            Text = text,
            Dock = System.Windows.Forms.DockStyle.Right,
            Width = 36,
            FlatStyle = System.Windows.Forms.FlatStyle.Flat,
            ForeColor = System.Drawing.Color.White,
            BackColor = System.Drawing.Color.Transparent
        };
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint hwnd, int message, nint wParam, nint lParam);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public System.Drawing.Point Reserved;
        public System.Drawing.Point MaxSize;
        public System.Drawing.Point MaxPosition;
        public System.Drawing.Point MinTrackSize;
        public System.Drawing.Point MaxTrackSize;
    }
}
