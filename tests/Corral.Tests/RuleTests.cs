using Corral.Desktop;
using Corral.Fences;
using Corral.Models;
using Corral.Storage;
using Corral.Ui;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Corral.Tests;

[TestClass]
public class RuleTests
{
    private readonly FenceModel _first = new() { Title = "A", RuleId = "programs" };
    private readonly FenceModel _second = new() { Title = "B", RuleId = "incoming", X = 380 };
    private static DesktopIcon Icon(string name) =>
        new(name, Path.GetFileNameWithoutExtension(name), Path.Combine(@"C:\Desktop", name), Monitors.Primary.Work.Location + new PixelPoint(450, 200));

    [TestMethod]
    public void FirstMatchingEnabledRuleWinsAndUsesFullFileName()
    {
        var matcher = new IconRules(
        [
            new() { TargetId = _second.Id, Include = "*", Enabled = false },
            new() { TargetId = _first.Id, Include = "  *.PDF ; Снимок??.png, *.docx ", Exclude = "личное*, м?й.*" },
            new() { Include = "Skip*" },
            new() { TargetId = _second.Id, Include = "*" }
        ], [_first, _second]);
        Assert.AreSame(_first, matcher.Match(Icon("ReadMe.pdf")));
        Assert.AreSame(_first, matcher.Match(Icon("снимок01.PNG")));
        Assert.AreSame(_first, matcher.Match(Icon("file.DoCx")));
        Assert.AreSame(_second, matcher.Match(Icon("Снимок1.png")));
        Assert.AreSame(_second, matcher.Match(Icon("Личное письмо.docx")));
        Assert.AreSame(_second, matcher.Match(Icon("Мой.pdf")));
        Assert.IsNull(matcher.Match(Icon("skip.txt")));
    }

    [TestMethod]
    public void DeletedLegacyAreaDoesNotRedirectToIncoming()
    {
        FenceModel[] fences = [_first, _second];
        var matcher = new IconRules(IconRules.Defaults(fences), fences);
        Assert.IsNull(matcher.Match(Icon("missing.png")));
        Assert.AreSame(_first, matcher.Match(Icon("app.URL")));
        Assert.AreSame(_second, matcher.Match(Icon("a.zip")));
    }

    [TestMethod]
    public void ExplorerPlacementOverTitleUsesRulesButExplicitDropWins()
    {
        var state = new AppState { Fences = [_first, _second], Rules = [new() { TargetId = _second.Id, Include = "*.txt" }] };
        var engine = new LayoutEngine(state);
        _first.RolledUp = true;
        _first.Y = 14;
        var title = engine.ScreenOf(_first).Location + new PixelPoint(46, 12);
        var created = Icon("created.txt") with { Position = title - new PixelPoint(24, 24) };
        engine.Plan([created], false);
        Assert.AreSame(_second, engine.OwnerOf(created.Key));

        engine.RememberDown([created]);
        engine.NoteDrop(created.Key, title, created.Position);
        engine.Plan([created], false);
        Assert.AreSame(_first, engine.OwnerOf(created.Key));
    }

    [TestMethod]
    public void ManualPlacementAndExplicitApplicationAreIndependent()
    {
        var state = new AppState { Fences = [_first, _second], Rules = [new() { TargetId = _second.Id, Include = "*" }] };
        var engine = new LayoutEngine(state);
        var icon = Icon("a.pdf") with { Position = engine.ScreenOf(_first).Location + new PixelPoint(24, 50) };
        engine.Plan([icon], false);
        Assert.AreSame(_first, engine.OwnerOf(icon.Key));
        var preview = engine.PreviewRules(state.Rules, [icon]);
        Assert.AreEqual(1, preview.Count);
        Assert.AreSame(_first, engine.OwnerOf(icon.Key));
        engine.ApplyRules(preview);
        engine.ApplyRules(preview);
        Assert.AreSame(_second, engine.OwnerOf(icon.Key));
        Assert.AreEqual(0, _first.Icons.Count);
        Assert.AreEqual(1, _second.Icons.Count);
        Assert.AreEqual(0, engine.PreviewRules(state.Rules, [icon]).Count);
    }

    [TestMethod]
    public void EmptyRulesAndSnapshotTargetsSurviveSerialization()
    {
        var state = new AppState
        {
            Fences = [_first],
            Rules = [],
            Snapshots = [new() { Name = "both", Fences = [_first, _second],
                Rules = [new() { TargetId = _second.Id, Include = "*.txt", Exclude = "x*", Enabled = false }] }]
        };
        var restored = LayoutStore.Clone(state);
        Assert.AreEqual(0, restored.Rules!.Count);
        Assert.AreEqual(state.Snapshots[0].Rules![0], restored.Snapshots[0].Rules![0]);
        Assert.IsNull(LayoutStore.Clone(new AppState()).Rules);
    }

    [TestMethod]
    public void ClosingOrRenamingATargetNeverRedirectsByTitle()
    {
        var state = new AppState
        {
            Fences = [_first, _second],
            Rules = [new() { TargetId = _first.Id, Include = "*.txt" }, new() { TargetId = _second.Id, Include = "*" }]
        };
        _first.Title = _second.Title;
        Assert.AreSame(_first, new IconRules(state.Rules, state.Fences).Match(Icon("x.txt")));
        new LayoutEngine(state).Close(_first);
        Assert.AreEqual("", state.Rules[0].TargetId);
        Assert.IsNull(new IconRules(state.Rules, state.Fences).Match(Icon("x.txt")));
    }

    [TestMethod]
    public void InvalidMasksAndPortalDestinationsAreRejected()
    {
        var portal = new FenceModel { Kind = FenceKind.Portal };
        var rules = IconRules.Repair([null!, new() { Include = " ,; " }, new() { Include = @"C:\*" },
            new() { TargetId = portal.Id, Include = "*", Exclude = null! }], [portal]);
        Assert.IsNotNull(rules);
        Assert.AreEqual("", rules.Single().TargetId);
        Assert.AreEqual("", rules.Single().Exclude);
    }

    [STATestMethod]
    public void EditorUsesIndependentDraftForEveryLanguage()
    {
        var state = new AppState { Fences = [_first, _second] };
        string previous = Phrases.Language;
        try
        {
            foreach (var (language, _) in Phrases.Choices)
            {
                Phrases.Use(language);
                foreach (string key in new[] { "menu.rules", "rules.hint", "rules.confirm", "rules.confirmOne", "rules.apply", "rules.error", "rules.unavailable" })
                    Assert.AreNotEqual(key, Phrases.Get(key));
                using var editor = new RuleEditor(state, (_, _) => throw new AssertFailedException());
                var draft = editor.Draft();
                CollectionAssert.AreEqual(IconRules.Defaults(state.Fences), draft);
                draft.Clear();
                Assert.IsNull(state.Rules);
                Assert.AreEqual(3, editor.Draft().Count);
            }
        }
        finally
        {
            Phrases.Use(previous);
        }
    }

    [STATestMethod]
    public void EditorReordersAndRemovesWithoutMutatingSavedRules()
    {
        var state = new AppState { Fences = [_first, _second], Rules = IconRules.Defaults([_first, _second]) };
        using var editor = new RuleEditor(state, (_, _) => throw new AssertFailedException());
        using var panel = new System.Windows.Forms.Panel { Size = editor.ClientSize };
        var layout = (System.Windows.Forms.TableLayoutPanel)editor.Controls[0];
        panel.Controls.Add(layout);
        panel.CreateControl();
        var tools = layout.GetControlFromPosition(0, 3)!;
        void Click(string key) => tools.Controls.OfType<System.Windows.Forms.Button>()
            .Single(button => button.Text == Phrases.Get(key)).PerformClick();
        Click("rules.down");
        Assert.AreEqual(_first.Id, editor.Draft()[1].TargetId);
        Click("rules.remove");
        Assert.AreEqual(2, editor.Draft().Count);
        Click("rules.add");
        Assert.AreEqual("", editor.Draft()[1].Include);
        Assert.AreEqual("*", editor.Draft()[2].Include);
        Click("rules.reset");
        CollectionAssert.AreEqual(state.Rules, editor.Draft());
        Assert.AreEqual(_first.Id, state.Rules[0].TargetId);
    }
}
