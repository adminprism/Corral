using Corral.Models;

namespace Corral.Fences;

internal static class IconGrid
{
    public static int TitleHeight(uint dpi) => Math.Max(28, (int)(32 * dpi / 96.0));

    public const int MinWidth = 180;
    public const int MinBody = 80;
    public const int Pad = 10;
    public const int BarWidth = 10;
    public const int BarSlack = 8;

    public static int MinHeight(uint dpi) => TitleHeight(dpi) + MinBody;

    public static int EdgeGrip(uint dpi) => Math.Max(10, (int)(12 * dpi / 96.0));

    public static int TopGrip(uint dpi) => Math.Max(4, EdgeGrip(dpi) / 2);

    public readonly record struct Grid(PixelRect Content, int Columns, int VisibleRows, int TotalRows, int Scroll, int SpacingX, int SpacingY, int IconSize)
    {
        public bool CanScroll => TotalRows > VisibleRows;
    }

    public static PixelRect Content(PixelRect screen, int titleHeight) => Content(screen, titleHeight, false);

    public static PixelRect Content(PixelRect screen, int titleHeight, bool scrolling)
    {
        int right = Pad + (scrolling ? BarWidth + BarSlack : 0);
        int width = Math.Max(0, screen.Width - Pad - right);
        int height = Math.Max(0, screen.Height - titleHeight - Pad);
        return new PixelRect(screen.X + Pad, screen.Y + titleHeight, width, height);
    }

    public static Grid Layout(PixelRect screen, int titleHeight, int count, int spacingX, int spacingY, int iconSize, int scroll)
    {
        spacingX = Math.Max(iconSize, spacingX);
        spacingY = Math.Max(iconSize, spacingY);
        var wide = Build(Content(screen, titleHeight, false), count, spacingX, spacingY, iconSize, scroll);
        if (!wide.CanScroll) return wide;
        return Build(Content(screen, titleHeight, true), count, spacingX, spacingY, iconSize, scroll);
    }

    public static bool TryCell(Grid grid, int index, out PixelPoint point)
    {
        point = default;
        if (index < 0 || grid.Columns <= 0) return false;
        int column = index % grid.Columns;
        int row = index / grid.Columns;
        if (row < grid.Scroll || row >= grid.Scroll + grid.VisibleRows) return false;
        int inset = Math.Max(0, (grid.SpacingX - grid.IconSize) / 2);
        point = new PixelPoint(
            grid.Content.X + column * grid.SpacingX + inset,
            grid.Content.Y + (row - grid.Scroll) * grid.SpacingY + 2);
        return true;
    }

    public static int IndexAt(Grid grid, PixelPoint point, int count)
    {
        if (count <= 0 || grid.Columns <= 0) return 0;
        int spacingX = Math.Max(1, grid.SpacingX);
        int spacingY = Math.Max(1, grid.SpacingY);
        int column = Math.Clamp((point.X - grid.Content.X) / spacingX, 0, grid.Columns - 1);
        int visualRow = Math.Clamp((point.Y - grid.Content.Y) / spacingY, 0, Math.Max(0, grid.VisibleRows - 1));
        return Math.Clamp((visualRow + grid.Scroll) * grid.Columns + column, 0, count);
    }

    private static Grid Build(PixelRect content, int count, int spacingX, int spacingY, int iconSize, int scroll)
    {
        int columns = Math.Max(1, content.Width / Math.Max(1, spacingX));
        int visible = Math.Max(1, content.Height / Math.Max(1, spacingY));
        int total = count <= 0 ? 0 : (count + columns - 1) / columns;
        int maxScroll = Math.Max(0, total - visible);
        return new Grid(content, columns, visible, total, Math.Clamp(scroll, 0, maxScroll), spacingX, spacingY, iconSize);
    }
}
