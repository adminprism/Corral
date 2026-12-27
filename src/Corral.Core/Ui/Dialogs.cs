using System.Drawing;
using System.Linq;
using Padding = System.Windows.Forms.Padding;
using Corral.Fences;
using Corral.Models;

namespace Corral.Ui;

internal static class Dialogs
{
    private const int FieldWidth = 380;

    private static Color PageColor => Chrome.ColorOf(Chrome.Current.Page);
    private static Color InkColor => Chrome.ColorOf(Chrome.Current.Ink);
    private static Color LineColor => Chrome.ColorOf(Chrome.Current.Line);
    private static Color CardColor => Chrome.ColorOf(Chrome.Current.Card);
    private static Color PrimaryColor => Chrome.ColorOf(Chrome.Current.Primary);
    private static Color OnPrimaryColor => Chrome.ColorOf(Chrome.Current.OnPrimary);

    public static string? Prompt(string title, string label, string value)
    {
        using var form = Create(title);
        var caption = new System.Windows.Forms.Label
        {
            AutoSize = true,
            MaximumSize = new Size(FieldWidth, 0),
            Text = label,
            Margin = new Padding(0, 0, 0, 8)
        };
        var box = new System.Windows.Forms.TextBox
        {
            Width = FieldWidth,
            Text = value,
            Margin = new Padding(0, 0, 0, 16)
        };
        var buttons = Buttons();
        var layout = Column(caption, box, buttons);
        form.Controls.Add(layout);
        form.AcceptButton = (System.Windows.Forms.IButtonControl)buttons.Controls[0];
        form.CancelButton = (System.Windows.Forms.IButtonControl)buttons.Controls[1];
        PaintChrome(form, null);
        Fit(form, layout);
        return form.ShowDialog() == System.Windows.Forms.DialogResult.OK ? box.Text.Trim() : null;
    }

    public static (string Color, double Opacity, bool Border, FenceCorner Corner)? Style(string color, double opacity, bool border, FenceCorner corner)
    {
        using var form = Create(Phrases.Get("menu.style"));
        var chosen = FencePainter.Parse(color);
        var themeLabel = new System.Windows.Forms.Label
        {
            AutoSize = true,
            Text = Phrases.Get("settings.themes"),
            Margin = new Padding(0, 0, 0, 8)
        };
        var themes = new System.Windows.Forms.TableLayoutPanel
        {
            ColumnCount = 2,
            AutoSize = true,
            AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(FieldWidth, 0),
            Margin = new Padding(0, 0, 0, 8),
            Anchor = System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right | System.Windows.Forms.AnchorStyles.Top,
            GrowStyle = System.Windows.Forms.TableLayoutPanelGrowStyle.AddRows
        };
        themes.ColumnStyles.Clear();
        themes.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 50f));
        themes.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 50f));
        var preview = new System.Windows.Forms.Panel
        {
            Width = 28,
            Height = 28,
            BackColor = chosen,
            Margin = new Padding(0)
        };
        using var swatches = new FlowPanel(chosen, preview);
        var custom = Button(Phrases.Get("settings.customColor"), primary: false);
        custom.Margin = new Padding(0, 0, 0, 14);
        custom.Click += (_, _) =>
        {
            var picked = PickColor(FencePainter.Format(swatches.Selected));
            if (picked == null) return;
            var next = FencePainter.Parse(picked);
            swatches.Choose(next);
            preview.BackColor = next;
        };
        int opacityMin = (int)Math.Round(FenceLimits.MinOpacity * 100);
        int opacityMax = (int)Math.Round(FenceLimits.MaxOpacity * 100);
        var caption = new System.Windows.Forms.Label
        {
            AutoSize = true,
            Text = Phrases.Get("dialog.opacity"),
            Margin = new Padding(0, 0, 0, 4)
        };
        var slider = new System.Windows.Forms.TrackBar
        {
            Width = FieldWidth,
            MinimumSize = new Size(FieldWidth, 45),
            TickFrequency = 10,
            Maximum = opacityMax,
            Minimum = opacityMin,
            Value = (int)Math.Clamp(Math.Round(opacity * 100), opacityMin, opacityMax),
            Margin = new Padding(0, 0, 0, 8)
        };
        var frame = new System.Windows.Forms.CheckBox
        {
            AutoSize = true,
            Text = Phrases.Get("settings.border"),
            Checked = border,
            Margin = new Padding(0, 0, 0, 16)
        };
        int themeIndex = 0;
        foreach (var theme in AreaThemes.All)
        {
            var picked = theme;
            var chip = Button(Phrases.Get("theme." + theme.Id), primary: false);
            chip.BackColor = FencePainter.Parse(theme.Color);
            chip.ForeColor = Color.White;
            chip.FlatAppearance.BorderSize = 0;
            chip.AutoSize = false;
            chip.Dock = System.Windows.Forms.DockStyle.Fill;
            chip.Anchor = System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right
                | System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom;
            chip.TextAlign = ContentAlignment.MiddleCenter;
            chip.Margin = new Padding(0, 0, themeIndex % 2 == 0 ? 8 : 0, 8);
            chip.MinimumSize = new Size(0, 32);
            chip.Click += (_, _) =>
            {
                var paint = FencePainter.Parse(picked.Color);
                swatches.Choose(paint);
                preview.BackColor = paint;
                int next = (int)Math.Clamp(Math.Round(picked.Opacity * 100), opacityMin, opacityMax);
                slider.Value = next;
                frame.Checked = picked.Border;
                corner = picked.Corner;
            };
            themes.Controls.Add(chip, themeIndex % 2, themeIndex / 2);
            themeIndex++;
        }

        int themeRows = (themeIndex + 1) / 2;
        themes.RowCount = themeRows;
        themes.RowStyles.Clear();
        for (int themeRow = 0; themeRow < themeRows; themeRow++)
            themes.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 40f));
        themes.AutoSize = false;
        themes.Height = themeRows * 40;

        var held = swatches.Controls.Cast<System.Windows.Forms.Control>().ToList();
        foreach (var button in held)
            swatches.Controls.Remove(button);
        var palette = new System.Windows.Forms.TableLayoutPanel
        {
            ColumnCount = held.Count + 1,
            RowCount = 1,
            Width = FieldWidth,
            Height = 36,
            Margin = new Padding(0, 0, 0, 12),
            Anchor = System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right | System.Windows.Forms.AnchorStyles.Top
        };
        palette.ColumnStyles.Clear();
        palette.RowStyles.Clear();
        palette.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 36f));
        for (int column = 0; column < palette.ColumnCount; column++)
            palette.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100f));
        preview.Anchor = System.Windows.Forms.AnchorStyles.None;
        palette.Controls.Add(preview, 0, 0);
        for (int index = 0; index < held.Count; index++)
        {
            held[index].Margin = new Padding(0);
            held[index].Anchor = System.Windows.Forms.AnchorStyles.None;
            palette.Controls.Add(held[index], index + 1, 0);
        }

        var buttons = Buttons();
        var layout = Column(themeLabel, themes, palette, custom, caption, slider, frame, buttons);
        form.Controls.Add(layout);
        form.AcceptButton = (System.Windows.Forms.IButtonControl)buttons.Controls[0];
        form.CancelButton = (System.Windows.Forms.IButtonControl)buttons.Controls[1];
        PaintChrome(form, preview);
        Fit(form, layout);
        if (form.ShowDialog() != System.Windows.Forms.DialogResult.OK) return null;
        return (FencePainter.Format(swatches.Selected), slider.Value / 100.0, frame.Checked, corner);
    }

    public static string? PickColor(string current)
    {
        using var dialog = new System.Windows.Forms.ColorDialog
        {
            Color = FencePainter.Parse(current),
            FullOpen = true,
            AnyColor = true,
            SolidColorOnly = true
        };
        return dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK
            ? FencePainter.Format(dialog.Color)
            : null;
    }

    public static bool Confirm(string text, string[]? details = null)
    {
        using var form = Create("Corral");
        var caption = new System.Windows.Forms.Label
        {
            AutoSize = true,
            MaximumSize = new Size(FieldWidth, 0),
            Text = text,
            Margin = new Padding(0, 0, 0, 16)
        };
        var buttons = Buttons();
        System.Windows.Forms.TableLayoutPanel layout;
        if (details is { Length: > 0 })
        {
            var list = new System.Windows.Forms.ListBox
            {
                Font = form.Font, HorizontalScrollbar = true, IntegralHeight = false,
                SelectionMode = System.Windows.Forms.SelectionMode.None,
                BackColor = CardColor, ForeColor = InkColor,
                Margin = new Padding(0, 0, 0, 16)
            };
            list.Items.AddRange(details);
            list.Height = list.ItemHeight * Math.Min(details.Length, 7) +
                System.Windows.Forms.SystemInformation.HorizontalScrollBarHeight + 4;
            layout = Column(caption, list, buttons);
        }
        else
            layout = Column(caption, buttons);
        form.Controls.Add(layout);
        form.AcceptButton = (System.Windows.Forms.IButtonControl)buttons.Controls[0];
        form.CancelButton = (System.Windows.Forms.IButtonControl)buttons.Controls[1];
        PaintChrome(form, null);
        Fit(form, layout);
        return form.ShowDialog() == System.Windows.Forms.DialogResult.OK;
    }

    private static System.Windows.Forms.Form Create(string title)
    {
        var font = new Font(Phrases.UiFont, 10f);
        var form = new System.Windows.Forms.Form
        {
            Text = title,
            FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog,
            StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            AutoSize = false,
            Font = font,
            BackColor = PageColor,
            ForeColor = InkColor,
            Padding = Padding.Empty
        };
        form.HandleCreated += (_, _) => Chrome.Caption(form.Handle);
        return form;
    }

    private static System.Windows.Forms.TableLayoutPanel Column(params System.Windows.Forms.Control[] rows)
    {
        var layout = new System.Windows.Forms.TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = rows.Length,
            Margin = new Padding(0)
        };
        layout.ColumnStyles.Clear();
        layout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100f));
        for (int index = 0; index < rows.Length; index++)
        {
            rows[index].Anchor = System.Windows.Forms.AnchorStyles.Left
                | System.Windows.Forms.AnchorStyles.Right
                | System.Windows.Forms.AnchorStyles.Top;
            layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
            layout.Controls.Add(rows[index], 0, index);
        }

        return layout;
    }

    private static void Fit(System.Windows.Forms.Form form, System.Windows.Forms.TableLayoutPanel body)
    {
        form.AutoSize = false;
        form.Padding = Padding.Empty;
        form.MinimumSize = Size.Empty;
        if (!form.IsHandleCreated)
            _ = form.Handle;

        const int pad = 20;
        int caption = System.Windows.Forms.TextRenderer.MeasureText(form.Text, SystemFonts.CaptionFont).Width;
        int chrome = System.Windows.Forms.SystemInformation.CaptionButtonSize.Width + 64;
        int clientW = Math.Max(FieldWidth + pad * 2, caption + chrome);
        int inner = clientW - pad * 2;
        body.ColumnStyles.Clear();
        body.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100f));
        foreach (System.Windows.Forms.Control child in body.Controls)
        {
            child.Anchor = System.Windows.Forms.AnchorStyles.Left
                | System.Windows.Forms.AnchorStyles.Right
                | System.Windows.Forms.AnchorStyles.Top;
            if (child.Width < inner)
                child.Width = inner;
        }

        body.AutoSize = false;
        int height = body.GetPreferredSize(new Size(inner, 0)).Height;
        body.Bounds = new Rectangle(pad, pad, inner, Math.Max(40, height));
        body.PerformLayout();
        int bottom = 0;
        foreach (System.Windows.Forms.Control child in body.Controls)
            bottom = Math.Max(bottom, child.Bottom + child.Margin.Bottom);
        if (bottom > body.Height)
            body.Height = bottom;
        form.ClientSize = new Size(clientW, body.Bottom + pad);
    }

    private static System.Windows.Forms.Control Buttons()
    {
        var ok = Button(Phrases.Get("dialog.ok"), primary: true);
        var cancel = Button(Phrases.Get("dialog.cancel"), primary: false);
        ok.DialogResult = System.Windows.Forms.DialogResult.OK;
        cancel.DialogResult = System.Windows.Forms.DialogResult.Cancel;
        ok.Anchor = System.Windows.Forms.AnchorStyles.None;
        cancel.Anchor = System.Windows.Forms.AnchorStyles.None;
        var row = new System.Windows.Forms.Panel
        {
            Width = FieldWidth,
            Height = 40,
            Margin = new Padding(0)
        };
        row.Controls.Add(ok);
        row.Controls.Add(cancel);
        void Place()
        {
            ok.Top = Math.Max(0, (row.Height - ok.Height) / 2);
            cancel.Top = Math.Max(0, (row.Height - cancel.Height) / 2);
            ok.Left = Math.Max(0, row.ClientSize.Width - ok.Width);
            cancel.Left = Math.Max(0, ok.Left - 8 - cancel.Width);
        }

        row.Layout += (_, _) => Place();
        ok.SizeChanged += (_, _) => Place();
        cancel.SizeChanged += (_, _) => Place();
        return row;
    }

    private static System.Windows.Forms.Button Button(string text, bool primary)
    {
        var button = new System.Windows.Forms.Button
        {
            AutoSize = true,
            AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink,
            Text = text,
            MinimumSize = new Size(88, 32),
            Padding = new Padding(14, 4, 14, 4),
            Margin = new Padding(8, 0, 0, 0),
            FlatStyle = System.Windows.Forms.FlatStyle.Flat,
            UseVisualStyleBackColor = false,
            BackColor = primary ? PrimaryColor : CardColor,
            ForeColor = primary ? OnPrimaryColor : InkColor
        };
        button.FlatAppearance.BorderSize = primary ? 0 : 1;
        button.FlatAppearance.BorderColor = primary ? PrimaryColor : LineColor;
        return button;
    }

    private static void PaintChrome(System.Windows.Forms.Control control, System.Windows.Forms.Control? keep)
    {
        if (ReferenceEquals(control, keep) || control is System.Windows.Forms.Button)
            return;
        if (control is System.Windows.Forms.TrackBar)
            control.BackColor = PageColor;
        else if (control is System.Windows.Forms.TextBox)
        {
            control.BackColor = CardColor;
            control.ForeColor = InkColor;
        }
        else
        {
            control.BackColor = PageColor;
            control.ForeColor = InkColor;
        }

        foreach (System.Windows.Forms.Control child in control.Controls)
            PaintChrome(child, keep);
    }

    private sealed class FlowPanel : System.Windows.Forms.FlowLayoutPanel
    {
        private readonly List<System.Windows.Forms.Button> _buttons = [];

        public FlowPanel(Color selected, System.Windows.Forms.Panel preview)
        {
            AutoSize = true;
            WrapContents = false;
            Selected = selected;
            foreach (var color in FenceLimits.Palette.Select(FencePainter.Parse))
            {
                var button = new System.Windows.Forms.Button
                {
                    BackColor = color,
                    FlatStyle = System.Windows.Forms.FlatStyle.Flat,
                    Size = new Size(28, 28),
                    Margin = new Padding(0, 4, 8, 0),
                    Text = string.Empty,
                    UseVisualStyleBackColor = false
                };
                button.FlatAppearance.BorderSize = 2;
                button.Click += (_, _) =>
                {
                    Selected = color;
                    preview.BackColor = color;
                    PaintSelection();
                };
                _buttons.Add(button);
                Controls.Add(button);
            }

            PaintSelection();
        }

        public void Choose(Color color)
        {
            Selected = color;
            PaintSelection();
        }

        public Color Selected { get; private set; }

        private void PaintSelection()
        {
            foreach (var button in _buttons)
            {
                bool on = button.BackColor.ToArgb() == Selected.ToArgb();
                button.FlatAppearance.BorderColor = on ? InkColor : LineColor;
            }
        }
    }
}
