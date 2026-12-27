using System.Diagnostics;
using Corral.Desktop;
using Corral.Fences;
using Corral.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Corral.Tests;

[TestClass]
public class PerformanceTests
{
    [TestMethod]
    public void ChangesCoalesceAndOverflowTriggersFullRefresh()
    {
        int signals = 0;
        using var changes = new DesktopChanges(() => signals++);
        changes.Notify("one");
        changes.Notify("ONE");
        changes.Notify("other");
        var paths = new List<string?>();
        changes.Drain(paths.Add);
        Assert.AreEqual(1, signals);
        Assert.AreEqual(2, paths.Count);
        paths.Clear();
        for (int i = 0; i < 500; i++) changes.Notify(i.ToString());
        changes.Drain(paths.Add);
        Assert.AreEqual(2, signals);
        Assert.IsNull(paths.Single());
        changes.Dispose();
        changes.Notify("late");
        Assert.AreEqual(2, signals);
    }

    [TestMethod]
    public void FirstNonemptySnapshotDistinguishesCreatedFilesFromExistingIcons()
    {
        using var changes = new DesktopChanges(() => { });
        var old = new DesktopIcon("old", "old", @"C:\Desktop\old.txt", default);
        var added = new DesktopIcon("new", "new", @"C:\Desktop\new.txt", default);
        changes.Notify(old.FilePath);
        changes.Notify(@"C:\Desktop\NEW.txt", created: true);
        changes.Drain(_ => { });
        CollectionAssert.AreEqual(new[] { old }, changes.InitialIcons([old, added]).ToArray());
    }

    [TestMethod]
    public void RapidMoveBackUsesLastSubmittedPosition()
    {
        var area = new FenceModel { Icons = ["a"] };
        var engine = new LayoutEngine(new AppState { Fences = [area] });
        List<DesktopIcon> icons = [new("a", "A", null, Monitors.Park(0))];
        DesktopSession.UpdatePositions(icons, engine.Place(icons));
        var origin = icons[0].Position;
        engine.SetAdjusting(area.Id, true);
        area.X += 3;
        DesktopSession.UpdatePositions(icons, engine.Place(icons));
        Assert.AreEqual(origin.X + 3, icons[0].Position.X);
        area.X -= 3;
        Assert.AreEqual(origin, engine.Place(icons)["a"]);
    }

    [TestMethod]
    public void SizeSortRefreshesAfterFileChange()
    {
        var dir = Directory.CreateTempSubdirectory("CorralCache-");
        try
        {
            string a = Path.Combine(dir.FullName, "a.txt");
            string b = Path.Combine(dir.FullName, "b.txt");
            File.WriteAllText(a, "1");
            File.WriteAllText(b, "22");
            var area = new FenceModel { Icons = ["key-a", "key-b"], Sort = SortMode.Size };
            var engine = new LayoutEngine(new AppState { Fences = [area] });
            DesktopIcon[] icons = [new("key-a", "A", a, default), new("key-b", "B", b, default)];
            Assert.AreEqual("B", engine.PeekOf(area, icons).Glyphs.First().Name);
            File.WriteAllText(a, "333");
            engine.ForgetMetadata(a);
            Assert.AreEqual("A", engine.PeekOf(area, icons).Glyphs.First().Name);
        }
        finally
        {
            dir.Delete(true);
        }
    }

    [TestMethod]
    public void CachedGridStillCorrectsDisplacementAndTracksResize()
    {
        var area = new FenceModel { Icons = ["a", "b"], Width = 260 };
        var engine = new LayoutEngine(new AppState { Fences = [area] });
        DesktopIcon[] icons = [new("a", "A", null, Monitors.Park(0)), new("b", "B", null, Monitors.Park(1))];
        var initial = engine.Place(icons);
        icons[0] = icons[0] with { Position = initial["a"] };
        var moves = engine.Place(icons);
        Assert.AreEqual(initial["b"], moves.Single().Value);
        area.X += 60;
        Assert.AreEqual(initial["a"].X + 60, engine.Place(icons)["a"].X);
        area.Icons.Reverse();
        Assert.AreEqual(initial["a"].X + 60, engine.Place(icons)["b"].X);
    }

    [DataTestMethod]
    [DataRow(100)]
    [DataRow(500)]
    [DataRow(1000)]
    public void StableLayout(int count)
    {
        var state = new AppState();
        for (int i = 0; i < 5; i++)
            state.Fences.Add(new FenceModel { X = 10 + i * 190, Width = 180, Height = 320, Sort = SortMode.Name });
        var icons = Enumerable.Range(0, count).Select(i =>
        {
            string key = $"item-{count - i:D4}.txt";
            state.Fences[i % 5].Icons.Add(key);
            return new DesktopIcon(key, key, null, Monitors.Park(i + count));
        }).ToArray();
        var engine = new LayoutEngine(state);
        engine.MarkSeen(icons);
        var initial = engine.Plan(icons, false);
        var stable = icons.Select(icon => icon with { Position = initial.GetValueOrDefault(icon.Key, icon.Position) }).ToArray();
        for (int i = 0; i < 8; i++) Assert.AreEqual(0, engine.Plan(stable, false).Count);
        const int rounds = 100;
        var stopwatch = new Stopwatch();
        long start = GC.GetAllocatedBytesForCurrentThread();
        stopwatch.Start();
        int moves = 0;
        for (int i = 0; i < rounds; i++) moves += engine.Plan(stable, false).Count;
        stopwatch.Stop();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Console.WriteLine($"{count} icons, mean {stopwatch.Elapsed.TotalMilliseconds / rounds:F3} ms, {allocated / rounds} bytes per Plan");
        Assert.AreEqual(0, moves);
    }
}
