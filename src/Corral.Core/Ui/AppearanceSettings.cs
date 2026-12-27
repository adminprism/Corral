using Corral.Fences;
using Corral.Models;

namespace Corral.Ui;

internal sealed class AppearanceSettings(AppState state, Action changedAppearance)
{
    public double DefaultOpacity => state.DefaultOpacity;

    public void ApplyOpacity(double opacity)
    {
        opacity = Math.Clamp(opacity, FenceLimits.MinOpacity, FenceLimits.MaxOpacity);
        bool changed = Math.Abs(state.DefaultOpacity - opacity) > 0.001;
        state.DefaultOpacity = opacity;
        foreach (var fence in state.Fences)
        {
            if (fence.Kind != FenceKind.Icons) continue;
            if (Math.Abs(fence.Opacity - opacity) > 0.001) changed = true;
            fence.Opacity = opacity;
        }

        if (!changed) return;
        changedAppearance();
    }

    public string DefaultColor
    {
        get => state.DefaultColor;
        set => ApplyColor(value);
    }

    public bool ShowBorder
    {
        get => state.ShowBorder;
        set
        {
            if (state.ShowBorder == value && state.Fences.All(fence => fence.ShowBorder == value)) return;
            state.ShowBorder = value;
            foreach (var fence in state.Fences)
                fence.ShowBorder = value;
            changedAppearance();
        }
    }

    public void ApplyColor(string hex)
    {
        var color = FencePainter.Format(FencePainter.Parse(hex));
        bool changed = !string.Equals(state.DefaultColor, color, StringComparison.OrdinalIgnoreCase);
        state.DefaultColor = color;
        foreach (var fence in state.Fences)
        {
            if (!string.Equals(fence.Color, color, StringComparison.OrdinalIgnoreCase))
                changed = true;
            fence.Color = color;
        }

        if (!changed) return;
        changedAppearance();
    }

    public string? ChooseColor() => Dialogs.PickColor(state.DefaultColor);

    public FenceCorner CornerStyle
    {
        get => state.CornerStyle;
        set
        {
            bool changed = state.CornerStyle != value;
            state.CornerStyle = value;
            foreach (var fence in state.Fences)
            {
                if (fence.Kind != FenceKind.Icons) continue;
                if (fence.Corner != value) changed = true;
                fence.Corner = value;
            }

            if (!changed) return;
            changedAppearance();
        }
    }

    public void ApplyTheme(AreaTheme theme)
    {
        var color = FencePainter.Format(FencePainter.Parse(theme.Color));
        double opacity = Math.Clamp(theme.Opacity, FenceLimits.MinOpacity, FenceLimits.MaxOpacity);
        state.DefaultColor = color;
        state.DefaultOpacity = opacity;
        state.ShowBorder = theme.Border;
        state.CornerStyle = theme.Corner;
        foreach (var fence in state.Fences)
        {
            fence.Color = color;
            fence.ShowBorder = theme.Border;
            if (fence.Kind != FenceKind.Icons) continue;
            fence.Opacity = opacity;
            fence.Corner = theme.Corner;
        }

        changedAppearance();
    }
}
