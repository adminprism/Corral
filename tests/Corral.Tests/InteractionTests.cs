using System.Runtime.InteropServices;
using Corral.Desktop;
using Corral.Fences;
using Corral.Models;
using Corral.Ui;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Corral.Tests;

[TestClass]
public class InteractionTests
{
    [TestMethod]
    public void WindowClassHasNativeX64Size() =>
        Assert.AreEqual(80, Marshal.SizeOf<WNDCLASSEXW>());

    [TestMethod]
    public void ResizeAtMinimumKeepsOppositeCornerFixed()
    {
        var rect = new PixelRect(-850, 100, 400, 600);
        var first = FenceDrag.Resize(rect, FenceEdge.BottomRight, -800, -900, 180, 112);
        var second = FenceDrag.Resize(rect, FenceEdge.TopLeft, 800, 900, 180, 112);
        Assert.AreEqual(rect.WithSize(180, 112), first);
        Assert.AreEqual(new PixelRect(rect.Right - 180, rect.Bottom - 112, 180, 112), second);
    }

    [TestMethod]
    public void VisibleCellsMapToTheirOriginalIndex()
    {
        foreach (var dpi in new uint[] { 96, 120, 144, 192 })
        foreach (int width in new[] { 180, 240, 260, 440, 768 })
        foreach (int scroll in new[] { 0, 3, 500 })
        {
            var rect = new PixelRect(-1024, -60, width, 400);
            int title = IconGrid.TitleHeight(dpi);
            var grid = IconGrid.Layout(rect, title, 46, 75, 101, 48, scroll);
            for (int i = 0; i < 46; i++)
            {
                if (!IconGrid.TryCell(grid, i, out var point)) continue;
                Assert.IsTrue(grid.Content.Contains(point));
                Assert.AreEqual(i, IconGrid.IndexAt(grid, point, 46));
            }
            Assert.AreEqual(grid.CanScroll, FencePainter.TryScrollBar(rect.Width, rect.Height, title,
                grid.VisibleRows, grid.TotalRows, grid.Scroll, out _));
        }
    }

    [TestMethod]
    public void LargeDesktopAndParkingDistancesDoNotOverflow()
    {
        Assert.AreEqual(60000, new PixelPoint(-30000, 0).DistanceTo(new PixelPoint(30000, 0)));
        var bounds = Monitors.VirtualBounds;
        var positions = Enumerable.Range(0, 5000).Select(Monitors.Park).ToHashSet();
        Assert.AreEqual(5000, positions.Count);
        Assert.IsTrue(positions.All(point => Monitors.IsOffScreen(point) &&
            point.X - bounds.X >= short.MinValue && point.Y - bounds.Y >= short.MinValue));
    }

    [TestMethod]
    public void OriginalLayoutAlsoRecoversNewParkedIcons()
    {
        var engine = new LayoutEngine(new AppState());
        var work = Monitors.Primary.Work;
        var saved = work.Location + new PixelPoint(8, 8);
        var backup = new IconBackup { Icons = [new() { Key = "old", X = saved.X, Y = saved.Y }, new() { Key = "deleted" }] };
        var moves = engine.OriginalPositions(backup,
        [
            new DesktopIcon("OLD", "old", null, Monitors.Park(0)),
            new DesktopIcon("added", "added", null, Monitors.Park(1)),
            new DesktopIcon("later", "later", null, saved)
        ]);
        Assert.AreEqual(3, moves.Count);
        Assert.AreEqual(saved, moves["old"]);
        Assert.AreEqual(3, moves.Values.Distinct().Count());
        Assert.IsFalse(moves.Values.Any(Monitors.IsOffScreen));
    }

    [TestMethod]
    public void AppearanceSynchronizesAreasWithoutOverridingPortalOpacity()
    {
        var area = new FenceModel { ShowBorder = true };
        var portal = new FenceModel { Kind = FenceKind.Portal, Opacity = 0.6, Corner = FenceCorner.Soft };
        var state = new AppState { Fences = [area, portal], ShowBorder = false };
        int repaints = 0;
        var settings = new AppearanceSettings(state, () => repaints++);
        settings.ShowBorder = false;
        settings.ShowBorder = false;
        Assert.AreEqual(1, repaints);
        Assert.IsFalse(area.ShowBorder || portal.ShowBorder);
        var theme = AreaThemes.All.First();
        settings.ApplyTheme(theme);
        Assert.AreEqual(2, repaints);
        Assert.AreEqual(theme.Opacity, area.Opacity);
        Assert.AreEqual(theme.Border, portal.ShowBorder);
        Assert.AreEqual(area.Color, portal.Color);
        Assert.AreEqual(0.6, portal.Opacity);
        Assert.AreEqual(FenceCorner.Soft, portal.Corner);
    }

    [TestMethod]
    public void ThemesAndManualAreAvailableInAllLanguages()
    {
        string previous = Phrases.Language;
        try
        {
            foreach (var (code, _) in Phrases.Choices)
            {
                Phrases.Use(code);
                Assert.AreEqual(code, Phrases.Language);
                foreach (var theme in AreaThemes.All)
                {
                    var key = "theme." + theme.Id;
                    Assert.AreNotEqual(key, Phrases.Get(key));
                    Assert.AreEqual(theme, AreaThemes.Match(theme.Color, theme.Opacity, theme.Border, theme.Corner));
                }
                foreach (var section in ManualText.Sections)
                {
                    Assert.IsFalse(string.IsNullOrWhiteSpace(ManualText.Heading(section)));
                    Assert.IsFalse(string.IsNullOrWhiteSpace(ManualText.Body(section)));
                }
            }
        }
        finally
        {
            Phrases.Use(previous);
        }
    }
}
