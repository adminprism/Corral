using Corral.Desktop;
using Corral.Fences;
using Corral.Models;
using Corral.Storage;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Corral.Tests;

[TestClass]
public class LayoutTests
{
    private static DesktopIcon Icon(string key, PixelPoint position = default) =>
        new(key, key, key, position);

    [TestMethod]
    public void EmptySnapshotDoesNotEraseMembershipOrScroll()
    {
        var area = new FenceModel { Icons = ["one", "two"], Scroll = 1 };
        var engine = new LayoutEngine(new AppState { Fences = [area] });
        Assert.AreEqual(0, engine.Plan([], false).Count);
        CollectionAssert.AreEqual(new[] { "one", "two" }, area.Icons);
        Assert.AreEqual(1, area.Scroll);
    }

    [TestMethod]
    public void AutomaticSortPreservesManualOrder()
    {
        var area = new FenceModel { Icons = ["b", "a"], Sort = SortMode.Name };
        var engine = new LayoutEngine(new AppState { Fences = [area] });
        DesktopIcon[] icons = [Icon("a"), Icon("b")];
        engine.Plan(icons, false);
        Assert.AreEqual("a", engine.PeekOf(area, icons).Glyphs[0].Name);
        area.Sort = SortMode.Manual;
        Assert.AreEqual("b", engine.PeekOf(area, icons).Glyphs[0].Name);
    }

    [TestMethod]
    public void ExitReturnsOverflowAndInactiveTabsToDistinctDesktopPositions()
    {
        var active = new FenceModel { Width = 180, Height = 145, GroupId = "g", TabActive = true, Icons = ["a", "b", "c"], Scroll = 1 };
        var inactive = new FenceModel { Width = 180, Height = 145, GroupId = "g", Icons = ["d", "e"] };
        var engine = new LayoutEngine(new AppState { Fences = [active, inactive], QuickHidden = true });
        var icons = "abcde".Select((key, index) => Icon(key.ToString(), Monitors.Park(index))).ToArray();
        var moves = engine.ExitPositions(icons);
        Assert.AreEqual(icons.Length, moves.Count);
        Assert.IsFalse(moves.Values.Any(Monitors.IsOffScreen));
        Assert.AreEqual(icons.Length, moves.Values.Distinct().Count());
        Assert.AreEqual(1, active.Scroll);
    }

    [TestMethod]
    public void RecreatedShortcutUsesRuleAgain()
    {
        var area = new FenceModel { RuleId = "programs", RolledUp = true };
        var engine = new LayoutEngine(new AppState { Fences = [area] });
        var other = Icon("other");
        var link = Icon("new.lnk", Monitors.Primary.Work.Location + new PixelPoint(450, 200));
        engine.MarkSeen([other]);
        engine.Plan([other, link], false);
        Assert.AreSame(area, engine.OwnerOf(link.Key));
        engine.Plan([other], false);
        Assert.IsNull(engine.OwnerOf(link.Key));
        engine.Plan([other, link], false);
        Assert.AreSame(area, engine.OwnerOf(link.Key));
    }

    [TestMethod]
    public void RestoreRepairsInvalidEntriesAndKeepsSnapshotsIndependent()
    {
        var state = LayoutStore.Clone(new AppState
        {
            DefaultColor = "invalid",
            Fences =
            [
                new() { Id = "a", Icons = ["one", "ONE", null!], TabActive = true, TabOrder = 8 },
                new() { Id = "a", Icons = ["One", "two"] },
                new() { Id = null!, Icons = null! }
            ],
            Snapshots = [new() { Name = "layout", Fences = [new() { Id = "a", Icons = ["one"] }] }]
        });
        Assert.AreEqual(FenceLimits.DefaultColor, state.DefaultColor);
        Assert.AreEqual(3, state.Fences.Select(f => f.Id).Distinct().Count());
        Assert.IsFalse(state.Fences.Any(f => string.IsNullOrEmpty(f.Id) || f.TabActive || f.TabOrder != 0));
        CollectionAssert.AreEqual(new[] { "one", "two" }, state.Fences.SelectMany(f => f.Icons).ToArray());
        Assert.AreEqual("one", state.Snapshots.Single().Fences.Single().Icons.Single());
    }

    [TestMethod]
    public void RestoreHandlesExplicitNullCollections()
    {
        var state = LayoutStore.Clone(new AppState { Fences = null!, Snapshots = null!, FreePositions = null! });
        Assert.IsNotNull(state.Fences);
        Assert.IsNotNull(state.Snapshots);
        Assert.IsNotNull(state.FreePositions);
    }

    [TestMethod]
    public void ParkingMovesEvenByOneSlot()
    {
        var area = new FenceModel { RolledUp = true, Icons = ["b", "a"] };
        var engine = new LayoutEngine(new AppState { Fences = [area] });
        var moves = engine.Place([Icon("a", Monitors.Park(0)), Icon("b", Monitors.Park(1))]);
        Assert.AreEqual(Monitors.Park(0), moves["b"]);
        Assert.AreEqual(Monitors.Park(1), moves["a"]);
    }

    [TestMethod]
    public void DragWithinLastRowKeepsScrollAndManualPosition()
    {
        var area = new FenceModel { Icons = ["1", "2", "3", "4", "5"], Width = 200, Height = 140, Scroll = 2 };
        var engine = new LayoutEngine(new AppState { Fences = [area] });
        DesktopIcon[] icons = area.Icons.Select((key, index) => Icon(key, Monitors.Park(index))).ToArray();
        var placed = engine.Place(icons);
        var last = placed["5"];
        icons[4] = Icon("5", last);
        engine.RememberDown(icons);
        engine.NoteDrop("5", last + new PixelPoint(15, 15), last);
        engine.Plan(icons, false);
        Assert.AreEqual("5", area.Icons.Last());
        Assert.AreEqual(2, area.Scroll);
    }

    [TestMethod]
    public void TabsShareWindowStateAndSeparateCleanly()
    {
        var a = new FenceModel { Icons = ["a"] };
        var b = new FenceModel { Icons = ["b"], KeepVisible = true };
        var c = new FenceModel { Icons = ["c"] };
        var engine = new LayoutEngine(new AppState { Fences = [a, b, c] });
        engine.Join(b, a);
        engine.Join(c, a);
        engine.Activate(b);
        engine.SetRolled(b, true);
        engine.ApplyPreset(LayoutPresets.Left, Monitors.Primary.Work, Monitors.Primary.Device);
        Assert.IsTrue(engine.TabsOf(a).All(tab => tab.KeepVisible && tab.RolledUp && engine.ScreenOf(tab) == engine.ScreenOf(a)));
        Assert.AreSame(b, engine.TabsOf(c).Single(engine.IsWindow));
        engine.Detach(b);
        Assert.AreSame(a, engine.TabsOf(c).Single(engine.IsWindow));
        engine.Close(a);
        Assert.IsTrue(engine.IsWindow(b) && engine.IsWindow(c));
        Assert.AreEqual("", c.GroupId);
        Assert.IsFalse(c.TabActive);
    }

    [TestMethod]
    public void PresetTreatsDisconnectedMonitorAsPrimary()
    {
        var a = new FenceModel { MonitorDevice = "missing-display", X = 100000, Y = 100000 };
        var b = new FenceModel { MonitorDevice = Monitors.Primary.Device };
        var engine = new LayoutEngine(new AppState { Fences = [a, b] });
        var work = Monitors.Primary.Work;
        Assert.IsTrue(work.Intersects(engine.ScreenOf(a)));
        Assert.AreEqual("missing-display", a.MonitorDevice);
        engine.ApplyPreset(LayoutPresets.Left, work, Monitors.Primary.Device);
        Assert.AreEqual(Monitors.Primary.Device, a.MonitorDevice);
        Assert.IsFalse(engine.ScreenOf(a).Intersects(engine.ScreenOf(b)));
    }

    [TestMethod]
    public void InactiveTabHasNoPreviewAndCannotReceiveDrop()
    {
        var a = new FenceModel { GroupId = "g", TabActive = true, Icons = ["a"] };
        var b = new FenceModel { GroupId = "g", Icons = ["b"] };
        var engine = new LayoutEngine(new AppState { Fences = [a, b] });
        var point = engine.ScreenOf(a).Location + new PixelPoint(60, 60);
        DesktopIcon[] icons = [Icon("a"), Icon("b"), Icon("c", point)];
        engine.NoteDrop("c", point, point);
        engine.Plan(icons, false);
        Assert.AreSame(a, engine.OwnerOf("c"));
        Assert.AreEqual(0, engine.PeekOf(b, icons).Glyphs.Length);
    }

    [TestMethod]
    public void ExitDoesNotStackOverlappingAreasOnFreeIcons()
    {
        var a = new FenceModel { Icons = ["a"] };
        var b = new FenceModel { Icons = ["b"] };
        var engine = new LayoutEngine(new AppState { Fences = [a, b] });
        var first = Icon("a", Monitors.Park(0));
        var second = Icon("b", Monitors.Park(1));
        var cell = engine.Place([first, second])["a"];
        var moves = engine.ExitPositions([first, second, Icon("free", cell)]);
        Assert.AreEqual(3, moves.Values.Append(cell).Distinct().Count());
        Assert.IsFalse(moves.ContainsKey("free"));
    }

    [TestMethod]
    public void MembershipChangesAreSavedEvenWithoutMoves()
    {
        var area = new FenceModel();
        var engine = new LayoutEngine(new AppState { Fences = [area] });
        int notifications = 0;
        engine.MembershipChanged += () => notifications++;
        var grid = IconGrid.Layout(engine.ScreenOf(area), IconGrid.TitleHeight(Monitors.Primary.Dpi), 1, 75, 101, 48, 0);
        Assert.IsTrue(IconGrid.TryCell(grid, 0, out var cell));
        var placed = Icon("placed", cell);
        var free = Icon("other", Monitors.Primary.Work.Location + new PixelPoint(450, 180));
        engine.MarkSeen([free]);
        Assert.AreEqual(0, engine.Plan([placed, free], false).Count);
        Assert.AreEqual(1, notifications);
        engine.Plan([placed, free], false);
        Assert.AreEqual(1, notifications);
        Assert.AreEqual(0, engine.Plan([free], false).Count);
        Assert.AreEqual(2, notifications);
    }
}
