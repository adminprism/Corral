using System.Drawing;
using System.Runtime.InteropServices;

namespace Corral.Ui;

public readonly record struct ChromePalette(
    string Page,
    string Card,
    string Ink,
    string Muted,
    string Line,
    string Hover,
    string Primary,
    string OnPrimary);

public static class Chrome
{
    public static readonly ChromePalette Light = new(
        "#F5F6F8",
        "#FFFFFF",
        "#1C2430",
        "#5C6570",
        "#E4E7EC",
        "#E8EEF6",
        "#1C2430",
        "#FFFFFF");

    public static readonly ChromePalette Night = new(
        "#1C2430",
        "#2A3340",
        "#F5F6F8",
        "#B7C0CC",
        "#3E4A5C",
        "#3A4A62",
        "#F5F6F8",
        "#1C2430");

    public static bool Dark { get; private set; }

    public static ChromePalette Current => Dark ? Night : Light;

    public static void Use(bool dark) => Dark = dark;

    public static Color ColorOf(string hex)
    {
        if (hex.Length == 7 && hex[0] == '#')
        {
            int rgb = Convert.ToInt32(hex.Substring(1), 16);
            return Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
        }

        return Color.FromArgb(0x1C, 0x24, 0x30);
    }

    public static void Caption(nint hwnd)
    {
        if (hwnd == 0) return;
        int flag = Dark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, 20, ref flag, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
