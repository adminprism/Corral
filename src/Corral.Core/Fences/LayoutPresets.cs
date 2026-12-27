using Corral.Desktop;
using Corral.Models;

namespace Corral.Fences;

internal static class LayoutPresets
{
    public const string Right = "right";
    public const string Left = "left";
    public const string TopBottom = "top-bottom";
    public const string Corners = "corners";

    public static IReadOnlyList<PixelRect> Regions(string name, PixelRect work)
    {
        const int margin = 12;
        const int columnFloor = 220;
        int minWidth = IconGrid.MinWidth;
        int left = work.X;
        int top = work.Y;
        int innerWidth = Math.Max(1, work.Width);
        int innerHeight = Math.Max(1, work.Height);
        if (work.Width > margin * 2 + 1)
        {
            left = work.X + margin;
            innerWidth = work.Width - margin * 2;
        }

        if (work.Height > margin * 2 + 1)
        {
            top = work.Y + margin;
            innerHeight = work.Height - margin * 2;
        }

        int column = Math.Min(innerWidth, Math.Max(minWidth, Math.Max(columnFloor, (int)(innerWidth * 0.28))));
        return name switch
        {
            Left => [new PixelRect(left, top, column, innerHeight)],
            TopBottom => Bands(left, top, innerWidth, innerHeight),
            Corners => CornerRegions(left, top, innerWidth, innerHeight),
            _ => [new PixelRect(left + innerWidth - column, top, column, innerHeight)]
        };
    }

    internal static List<PixelRect> Slice(PixelRect slot, int count, bool vertical)
    {
        var cells = new List<PixelRect>(count);
        if (count <= 0) return cells;
        const int gap = 8;
        int start = vertical ? slot.Y : slot.X;
        int span = Math.Max(1, (vertical ? slot.Bottom : slot.Right) - start);
        int across = Math.Max(1, vertical ? slot.Width : slot.Height);
        int fixedAt = vertical ? slot.X : slot.Y;
        int split = count > 1 && span > gap * (count - 1) + count ? gap : 0;
        int content = span - split * (count - 1);
        if (content < count)
        {
            split = 0;
            content = span;
        }

        int size = Math.Max(1, content / count);
        int remainder = content - size * count;
        if (remainder < 0)
        {
            size = 1;
            remainder = 0;
        }

        int origin = start;
        int end = start + span;
        for (int index = 0; index < count; index++)
        {
            int cell = size + (index < remainder ? 1 : 0);
            if (origin >= end)
            {
                origin = end - 1;
                cell = 1;
            }
            else if (index == count - 1)
            {
                cell = end - origin;
            }

            cells.Add(vertical
                ? new PixelRect(fixedAt, origin, across, cell)
                : new PixelRect(origin, fixedAt, cell, across));
            origin += cell + split;
        }

        return cells;
    }

    private static PixelRect[] Bands(int left, int top, int width, int height)
    {
        var (_, first, second) = Split(height);
        return
        [
            new PixelRect(left, top, width, first),
            new PixelRect(left, top + height - second, width, second)
        ];
    }

    private static PixelRect[] CornerRegions(int left, int top, int width, int height)
    {
        var (_, w, rightWidth) = Split(width);
        var (_, h, bottomHeight) = Split(height);
        int right = left + width - rightWidth;
        int bottom = top + height - bottomHeight;
        return
        [
            new PixelRect(left, top, w, h),
            new PixelRect(right, top, rightWidth, h),
            new PixelRect(left, bottom, w, bottomHeight),
            new PixelRect(right, bottom, rightWidth, bottomHeight)
        ];
    }

    private static (int Split, int First, int Second) Split(int span)
    {
        const int gap = 16;
        int split = span > gap + 1 ? gap : 0;
        int first = Math.Max(1, (span - split) / 2);
        int second = span - first - split;
        if (second < 1)
        {
            split = 0;
            first = Math.Max(1, span / 2);
            second = Math.Max(1, span - first);
        }

        return (split, first, second);
    }
}
