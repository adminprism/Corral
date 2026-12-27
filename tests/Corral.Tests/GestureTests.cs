using Corral.Desktop;
using Corral.Fences;
using Corral.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Corral.Tests;

[TestClass]
public class GestureTests
{
    private static FenceWindow Window() => new(new DesktopHost(), new FenceModel());

    [TestMethod]
    public void WheelCoalescesPerWindowAndRespectsCancel()
    {
        var first = Window();
        var second = Window();
        var scroll = new ScrollGesture();
        var calls = new Dictionary<FenceWindow, int>();
        scroll.Wheel += (window, steps) => calls.Add(window, steps);
        scroll.AddWheel(first, -240);
        scroll.AddWheel(second, 30);
        scroll.AddWheel(first, 120);
        scroll.Flush();
        Assert.AreEqual(1, calls[first]);
        Assert.AreEqual(-1, calls[second]);
        scroll.AddWheel(first, -120);
        scroll.Cancel();
        scroll.Flush();
        Assert.AreEqual(2, calls.Count);
    }

    [TestMethod]
    public void CompletedScrollSurvivesImmediateSecondPress()
    {
        var first = Window();
        var second = Window();
        var scroll = new ScrollGesture();
        var calls = new List<(FenceWindow, PixelPoint, bool)>();
        scroll.ScrollTo += (window, point, ended) => calls.Add((window, point, ended));
        var end = new PixelPoint(41, 5);
        var next = new PixelPoint(115, 8);
        scroll.Begin(first, default);
        scroll.End(end);
        scroll.Begin(second, default);
        scroll.Move(next);
        scroll.Flush();
        Assert.AreEqual((first, end, true), calls[0]);
        Assert.AreEqual((second, next, false), calls[1]);
        Assert.IsTrue(scroll.Active);
        scroll.End(default);
        scroll.Flush();
        scroll.Flush();
        Assert.AreEqual((second, default(PixelPoint), true), calls[2]);
        Assert.AreEqual(3, calls.Count);
        Assert.IsFalse(scroll.Active);
    }

    [TestMethod]
    public void SelectionUsesLastCornerAndCancelledSelectionIsIgnored()
    {
        using var selection = new SelectionBand();
        var areas = new List<PixelRect>();
        selection.FenceDrawn += areas.Add;
        selection.Begin(new PixelPoint(-50, 180));
        selection.Move(new PixelPoint(-270, 90));
        selection.End(new PixelPoint(-50, 180));
        selection.Flush();
        selection.Begin(default);
        selection.End(new PixelPoint(200, 300), cancel: true);
        selection.Flush();
        CollectionAssert.AreEqual(new[] { new PixelRect(-270, 90, 220, 90) }, areas);
        Assert.IsFalse(selection.Finishing || selection.Active);
    }

    [TestMethod]
    public void VerticalTabDragDetachesOnlyThePressedTab()
    {
        var drag = new FenceDrag();
        var rect = new PixelRect(0, 0, 360, 240);
        var start = new PixelPoint(185, 15);
        drag.Begin(FenceEdge.Title, start, rect, rect, 3, false);
        Assert.IsNull(drag.Move(new PixelPoint(187, 20), 30, false, 3, out int index));
        Assert.AreEqual(-1, index);
        Assert.IsNull(drag.Move(new PixelPoint(187, 51), 30, false, 3, out index));
        Assert.AreEqual(1, index);
        Assert.AreEqual(rect, drag.Origin);
        Assert.IsFalse(drag.Active);
        Assert.IsFalse(drag.TakeTitleDrop(out _));
    }

    [TestMethod]
    public void HorizontalTabDragMovesGroupAndOnlyCommittedDropCanJoin()
    {
        var drag = new FenceDrag();
        var rect = new PixelRect(0, 0, 360, 240);
        var start = new PixelPoint(85, 15);
        var end = new PixelPoint(124, 90);
        foreach (bool commit in new[] { false, true })
        {
            drag.Begin(FenceEdge.Title, start, rect, rect, 3, false);
            Assert.IsNotNull(drag.Move(new PixelPoint(122, 16), 30, false, 3, out int index));
            Assert.AreEqual(-1, index);
            Assert.IsNotNull(drag.Move(end, 30, false, 3, out index));
            Assert.AreEqual(-1, index);
            drag.End(end, commit);
            Assert.AreEqual(commit, drag.TakeTitleDrop(out var drop));
            if (commit) Assert.AreEqual(end, drop);
            Assert.IsFalse(drag.TakeTitleDrop(out _));
        }
    }
}
