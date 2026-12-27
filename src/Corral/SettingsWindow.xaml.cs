using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using Corral.Models;
using Corral.Ui;

namespace Corral;

public partial class SettingsWindow : Window
{
    private readonly AppController _controller;
    private bool _ready;
    private bool _syncing;

    public SettingsWindow(AppController controller)
    {
        _controller = controller;
        InitializeComponent();
        foreach (var choice in Phrases.Choices)
            LanguageBox.Items.Add(new ComboBoxItem { Content = choice.Name, Tag = choice.Code });
        SelectLanguage(controller.Language);
        StartupBox.IsChecked = controller.LaunchAtStartup;
        OpacitySlider.Minimum = FenceLimits.MinOpacity;
        OpacitySlider.Maximum = FenceLimits.MaxOpacity;
        OpacitySlider.Value = controller.DefaultOpacity;
        ApplyPalette();
        FadeBox.IsChecked = controller.FadeWhenIdle;
        DarkBox.IsChecked = controller.DarkInterface;
        ApplyTexts();
        _ready = true;
        ShowColor(controller.DefaultColor);
        AutoRollupBox.IsChecked = controller.AutoRollup;
        BorderBox.IsChecked = controller.ShowBorder;
        SelectCorner(controller.CornerStyle);
        HighlightThemes();
        Loaded += (_, _) => FitWorkArea();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyCaption();
    }

    private void FitWorkArea()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        double sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1;
        double sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1;
        if (!TryWorkPixels(sx, sy, out var work))
        {
            var area = SystemParameters.WorkArea;
            MaxHeight = Math.Max(480, area.Height - 8);
            SizeToContent = SizeToContent.Height;
            UpdateLayout();
            Shift(area.Left, area.Top, area.Right, area.Bottom, 1, 1);
            return;
        }

        MaxHeight = Math.Max(480, work.Height / sy - 8);
        SizeToContent = SizeToContent.Height;
        UpdateLayout();
        Shift(work.X, work.Y, work.Right, work.Bottom, sx, sy);
    }

    private void Shift(double areaLeft, double areaTop, double areaRight, double areaBottom, double sx, double sy)
    {
        double width = ActualWidth > 0 ? ActualWidth : Width;
        double height = ActualHeight;
        if (double.IsNaN(Left))
            Left = areaLeft / sx;
        else if (width > 0)
        {
            double left = Left * sx;
            double right = left + width * sx;
            double dx = 0;
            if (width * sx >= areaRight - areaLeft || left < areaLeft)
                dx = (areaLeft - left) / sx;
            else if (right > areaRight)
                dx = (areaRight - right) / sx;
            if (Math.Abs(dx) >= 0.5)
                Left += dx;
        }

        if (double.IsNaN(Top))
            Top = areaTop / sy;
        else if (height > 0)
        {
            double top = Top * sy;
            double bottom = top + height * sy;
            double dy = 0;
            if (height * sy >= areaBottom - areaTop || top < areaTop)
                dy = (areaTop - top) / sy;
            else if (bottom > areaBottom)
                dy = (areaBottom - bottom) / sy;
            if (Math.Abs(dy) >= 0.5)
                Top += dy;
        }
    }

    private bool TryWorkPixels(double sx, double sy, out PixelBox work)
    {
        work = default;
        double width = ActualWidth > 0 ? ActualWidth : Width;
        double height = ActualHeight > 0 ? ActualHeight : 0;
        if (double.IsNaN(Left) || double.IsNaN(Top) || width <= 0 || height <= 0)
            return false;

        var rect = new NativeRect
        {
            Left = (int)Math.Round(Left * sx),
            Top = (int)Math.Round(Top * sy),
            Right = (int)Math.Round((Left + width) * sx),
            Bottom = (int)Math.Round((Top + height) * sy)
        };
        var monitor = MonitorFromRect(ref rect, 2);
        if (monitor == 0) return false;
        var info = new NativeMonitor { Size = Marshal.SizeOf<NativeMonitor>() };
        if (!GetMonitorInfo(monitor, ref info)) return false;
        int boxWidth = info.Work.Right - info.Work.Left;
        int boxHeight = info.Work.Bottom - info.Work.Top;
        if (boxWidth <= 0 || boxHeight <= 0) return false;
        work = new PixelBox(info.Work.Left, info.Work.Top, boxWidth, boxHeight);
        return true;
    }

    [DllImport("user32.dll")]
    private static extern nint MonitorFromRect(ref NativeRect rect, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(nint monitor, ref NativeMonitor info);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMonitor
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    private readonly struct PixelBox
    {
        public PixelBox(int x, int y, int width, int height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public int X { get; }
        public int Y { get; }
        public int Width { get; }
        public int Height { get; }
        public int Right => X + Width;
        public int Bottom => Y + Height;
    }

    private void SelectLanguage(string code)
    {
        var wanted = Phrases.Normalize(code);
        foreach (ComboBoxItem item in LanguageBox.Items)
        {
            if (item.Tag is string tag && tag == wanted)
            {
                LanguageBox.SelectedItem = item;
                return;
            }
        }

        LanguageBox.SelectedIndex = 0;
    }

    private void LanguageOpened(object sender, EventArgs e)
    {
        if (LanguageBox.Template.FindName("PART_Popup", LanguageBox) is not Popup { Child: Border border }) return;
        border.Background = LanguageBox.Background;
        border.BorderBrush = LanguageBox.BorderBrush;
        if (LanguageBox.ActualWidth > 0)
            border.MinWidth = LanguageBox.ActualWidth;
    }

    private void LanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        if (LanguageBox.SelectedItem is not ComboBoxItem { Tag: string code }) return;
        _controller.Language = code;
        ApplyTexts();
    }

    private void ApplyTexts()
    {
        FontFamily = new FontFamily(Phrases.UiFont);
        SubtitleText.Text = Phrases.Get("settings.subtitle");
        GeneralHeading.Text = Phrases.Get("settings.general");
        LanguageLabel.Text = Phrases.Get("settings.language");
        DarkBox.Content = Phrases.Get("settings.dark");
        DarkHint.Text = Phrases.Get("settings.darkHint");
        StartupBox.Content = Phrases.Get("settings.startup");
        LookHeading.Text = Phrases.Get("settings.look");
        ShapeLabel.Text = Phrases.Get("settings.shape");
        ShapeHint.Text = Phrases.Get("settings.shapeHint");
        RoundShape.Content = Phrases.Get("settings.round");
        SoftShape.Content = Phrases.Get("settings.soft");
        SquareShape.Content = Phrases.Get("settings.square");
        ThemesLabel.Text = Phrases.Get("settings.themes");
        ThemesHint.Text = Phrases.Get("settings.themesHint");
        BuildThemes();
        ColorLabel.Text = Phrases.Get("settings.color");
        ColorHint.Text = Phrases.Get("settings.colorHint");
        CustomColorButton.Content = Phrases.Get("settings.customColor");
        BorderBox.Content = Phrases.Get("settings.border");
        OpacityLabel.Text = Phrases.Get("settings.opacity");
        OpacityHint.Text = Phrases.Get("settings.opacityHint");
        BehaviorHeading.Text = Phrases.Get("settings.behavior");
        AutoRollupBox.Content = Phrases.Get("settings.rollup");
        RollupHint.Text = Phrases.Get("settings.rollupHint");
        FadeBox.Content = Phrases.Get("settings.fade");
        FadeHint.Text = Phrases.Get("settings.fadeHint");
        DoneButton.Content = Phrases.Get("settings.done");
        ApplyChrome();
        if (IsLoaded) FitWorkArea();
    }

    private void DarkClick(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        _controller.DarkInterface = DarkBox.IsChecked == true;
        ApplyChrome();
    }

    private void SelectCorner(FenceCorner corner)
    {
        _syncing = true;
        RoundShape.IsChecked = corner == FenceCorner.Round;
        SoftShape.IsChecked = corner == FenceCorner.Soft;
        SquareShape.IsChecked = corner == FenceCorner.Square;
        _syncing = false;
    }

    private void ShapeClick(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        if (sender is not RadioButton { IsChecked: true, Tag: string tag }) return;
        _controller.CornerStyle = tag switch
        {
            "soft" => FenceCorner.Soft,
            "square" => FenceCorner.Square,
            _ => FenceCorner.Round
        };
        HighlightThemes();
    }

    private void AutoRollupClick(object sender, RoutedEventArgs e)
    {
        _controller.AutoRollup = AutoRollupBox.IsChecked == true;
    }

    private void FadeClick(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        _controller.FadeWhenIdle = FadeBox.IsChecked == true;
    }

    private void ColorClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string color })
        {
            _controller.ApplyColor(color);
            ShowColor(color);
        }
    }

    private void CustomColorClick(object sender, RoutedEventArgs e)
    {
        var picked = _controller.ChooseColor();
        if (picked == null) return;
        _controller.ApplyColor(picked);
        ShowColor(picked);
    }

    private void BorderClick(object sender, RoutedEventArgs e)
    {
        if (_syncing || !_ready) return;
        _controller.ShowBorder = BorderBox.IsChecked == true;
        HighlightThemes();
    }

    private void OpacityChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _syncing) return;
        _controller.ApplyOpacity(OpacitySlider.Value);
        HighlightThemes();
    }

    private void ThemeClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id }) return;
        var theme = AreaThemes.All.First(item => item.Id == id);
        _controller.ApplyTheme(theme);
        ShowLook(theme);
    }

    private void ShowLook(AreaTheme theme)
    {
        _ready = false;
        _syncing = true;
        OpacitySlider.Value = theme.Opacity;
        BorderBox.IsChecked = theme.Border;
        SelectCorner(theme.Corner);
        ShowColor(theme.Color);
        _syncing = false;
        _ready = true;
        HighlightThemes();
    }

    private void BuildThemes()
    {
        ThemeRow.Children.Clear();
        var style = (Style)FindResource("ThemeButton");
        int index = 0;
        foreach (var theme in AreaThemes.All)
        {
            var chip = new Border
            {
                Width = 14,
                Height = 14,
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(Parse(theme.Color)),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var label = new TextBlock
            {
                Text = Phrases.Get("theme." + theme.Id),
                VerticalAlignment = VerticalAlignment.Center
            };
            var face = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            face.Children.Add(chip);
            face.Children.Add(label);
            var button = new Button
            {
                Tag = theme.Id,
                Content = face,
                Style = style,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, index % 2 == 0 ? 8 : 0, 8)
            };
            button.Click += ThemeClick;
            ThemeRow.Children.Add(button);
            index++;
        }
    }

    private void HighlightThemes()
    {
        string? id = AreaThemes.Match(_controller.DefaultColor, _controller.DefaultOpacity, _controller.ShowBorder, _controller.CornerStyle)?.Id;
        var ink = BrushOf(Chrome.Current.Ink);
        var line = BrushOf(Chrome.Current.Line);
        foreach (var button in ThemeRow.Children.OfType<Button>())
            button.BorderBrush = button.Tag is string tag && tag == id ? ink : line;
    }

    private void SaveClick(object sender, RoutedEventArgs e)
    {
        if (!_controller.SaveSettings(StartupBox.IsChecked == true))
        {
            MessageBox.Show(this, Phrases.Get("settings.startupFailed"), "Corral", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        DialogResult = true;
    }

    private void ApplyPalette()
    {
        var buttons = ColorRow.Children.OfType<Button>().Where(button => button.Tag is string).ToList();
        for (int index = 0; index < buttons.Count && index < FenceLimits.Palette.Length; index++)
        {
            string color = FenceLimits.Palette[index];
            buttons[index].Tag = color;
            buttons[index].Background = new SolidColorBrush(Parse(color));
        }
    }

    private void ShowColor(string color)
    {
        Highlight(color);
        CustomSwatch.Background = new SolidColorBrush(Parse(color));
        HighlightThemes();
    }

    private void Highlight(string color)
    {
        foreach (var button in ColorRow.Children.OfType<Button>())
        {
            if (button.Tag is not string tag) continue;
            button.BorderBrush = string.Equals(tag, color, StringComparison.OrdinalIgnoreCase)
                ? BrushOf(Chrome.Current.Ink)
                : Brushes.Transparent;
        }
    }

    private void ApplyChrome()
    {
        var chrome = Chrome.Current;
        var page = BrushOf(chrome.Page);
        var card = BrushOf(chrome.Card);
        var ink = BrushOf(chrome.Ink);
        var muted = BrushOf(chrome.Muted);
        var line = BrushOf(chrome.Line);
        Background = page;
        Foreground = ink;
        HostScroll.Background = page;
        foreach (var border in new[] { GeneralCard, LookCard, BehaviorCard })
        {
            border.Background = card;
            border.BorderBrush = line;
        }

        var hint = (Style)FindResource("Hint");
        PaintText(this, ink, muted, hint);

        DoneButton.Background = BrushOf(chrome.Primary);
        DoneButton.Foreground = BrushOf(chrome.OnPrimary);
        CustomColorButton.Background = card;
        CustomColorButton.Foreground = ink;
        CustomColorButton.BorderBrush = line;
        CustomSwatch.BorderBrush = ink;
        LanguageBox.Background = card;
        LanguageBox.Foreground = ink;
        LanguageBox.BorderBrush = line;
        PaintLanguageItems(ink, BrushOf(chrome.Hover));
        foreach (var button in ThemeRow.Children.OfType<Button>())
            button.Background = card;
        ShowColor(_controller.DefaultColor);
        ApplyCaption();
    }

    private void PaintLanguageItems(Brush ink, Brush hover)
    {
        var face = new FrameworkElementFactory(typeof(Border));
        face.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        face.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var text = new FrameworkElementFactory(typeof(ContentPresenter));
        text.SetBinding(ContentPresenter.ContentProperty, new Binding(nameof(ContentControl.Content))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
        });
        text.SetValue(TextElement.ForegroundProperty, new TemplateBindingExtension(Control.ForegroundProperty));
        text.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        face.AppendChild(text);
        var template = new ControlTemplate(typeof(ComboBoxItem)) { VisualTree = face };

        var style = new Style(typeof(ComboBoxItem));
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        style.Setters.Add(new Setter(Control.ForegroundProperty, ink));
        style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 6, 10, 6)));
        var over = new Trigger { Property = ComboBoxItem.IsHighlightedProperty, Value = true };
        over.Setters.Add(new Setter(Control.BackgroundProperty, hover));
        over.Setters.Add(new Setter(Control.ForegroundProperty, ink));
        style.Triggers.Add(over);
        var chosen = new Trigger { Property = ComboBoxItem.IsSelectedProperty, Value = true };
        chosen.Setters.Add(new Setter(Control.BackgroundProperty, hover));
        chosen.Setters.Add(new Setter(Control.ForegroundProperty, ink));
        style.Triggers.Add(chosen);
        foreach (ComboBoxItem item in LanguageBox.Items)
            item.Style = style;
    }

    private void ApplyCaption()
    {
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        Chrome.Caption(handle);
    }

    private static SolidColorBrush BrushOf(string hex) => new(Parse(hex));

    private void PaintText(DependencyObject root, Brush ink, Brush muted, Style hint)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject node) continue;
            if (node is TextBlock block)
                block.Foreground = ReferenceEquals(block, SubtitleText) || block.Style == hint ? muted : ink;
            else if (node is CheckBox or RadioButton)
                ((Control)node).Foreground = ink;
            PaintText(node, ink, muted, hint);
        }
    }

    private static Color Parse(string hex)
    {
        var converted = ColorConverter.ConvertFromString(hex);
        if (converted is Color color) return color;
        var fallback = ColorConverter.ConvertFromString(FenceLimits.DefaultColor);
        return fallback is Color safe ? safe : Color.FromRgb(58, 123, 213);
    }
}
