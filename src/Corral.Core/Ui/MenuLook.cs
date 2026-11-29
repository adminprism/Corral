using System.Drawing;
using System.Drawing.Drawing2D;
using Padding = System.Windows.Forms.Padding;

namespace Corral.Ui;

internal static class MenuLook
{
    public static void Prepare(System.Windows.Forms.ContextMenuStrip menu)
    {
        menu.Font = new Font(Phrases.UiFont, 10f);
        Apply(menu);
    }

    public static void Apply(System.Windows.Forms.ToolStripDropDown menu)
    {
        menu.Renderer = new CleanRenderer();
        menu.BackColor = Chrome.ColorOf(Chrome.Current.Card);
        menu.ForeColor = Chrome.ColorOf(Chrome.Current.Ink);
        menu.Padding = new Padding(4, 6, 4, 6);
    }

    public static void Pad(System.Windows.Forms.ToolStripItem item) =>
        item.Padding = new Padding(8, 5, 12, 5);

    private sealed class CleanRenderer : System.Windows.Forms.ToolStripProfessionalRenderer
    {
        public CleanRenderer() : base(new CleanColors())
        {
        }

        protected override void OnRenderItemText(System.Windows.Forms.ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = Chrome.ColorOf(Chrome.Current.Ink);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(System.Windows.Forms.ToolStripItemImageRenderEventArgs e)
        {
            var box = e.ImageRectangle;
            if (box.Width < 4 || box.Height < 4) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(Chrome.ColorOf(Chrome.Current.Ink), 2f);
            int x = box.Left;
            int y = box.Top;
            int w = box.Width;
            int h = box.Height;
            e.Graphics.DrawLines(pen, new Point[]
            {
                new(x + w / 5, y + h / 2),
                new(x + w * 2 / 5, y + h * 3 / 4),
                new(x + w * 4 / 5, y + h / 4)
            });
        }
    }

    private sealed class CleanColors : System.Windows.Forms.ProfessionalColorTable
    {
        private static Color Tone(string hex) => Chrome.ColorOf(hex);

        public override Color MenuItemSelected => Tone(Chrome.Current.Hover);
        public override Color MenuItemSelectedGradientBegin => Tone(Chrome.Current.Hover);
        public override Color MenuItemSelectedGradientEnd => Tone(Chrome.Current.Hover);
        public override Color MenuItemPressedGradientBegin => Tone(Chrome.Current.Hover);
        public override Color MenuItemPressedGradientMiddle => Tone(Chrome.Current.Hover);
        public override Color MenuItemPressedGradientEnd => Tone(Chrome.Current.Hover);
        public override Color MenuItemBorder => Tone(Chrome.Current.Hover);
        public override Color MenuBorder => Tone(Chrome.Current.Line);
        public override Color ToolStripDropDownBackground => Tone(Chrome.Current.Card);
        public override Color ImageMarginGradientBegin => Tone(Chrome.Current.Card);
        public override Color ImageMarginGradientMiddle => Tone(Chrome.Current.Card);
        public override Color ImageMarginGradientEnd => Tone(Chrome.Current.Card);
        public override Color SeparatorDark => Tone(Chrome.Current.Line);
        public override Color SeparatorLight => Tone(Chrome.Current.Line);
        public override Color CheckBackground => Tone(Chrome.Current.Card);
        public override Color CheckSelectedBackground => Tone(Chrome.Current.Hover);
        public override Color CheckPressedBackground => Tone(Chrome.Current.Hover);
    }
}
