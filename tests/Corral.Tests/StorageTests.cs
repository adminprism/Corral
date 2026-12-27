using Corral.Models;
using Corral.Storage;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Corral.Tests;

[TestClass]
public class StorageTests
{
    private DirectoryInfo _directory = null!;
    private LayoutStore _store = null!;

    [TestInitialize]
    public void Initialize()
    {
        _directory = Directory.CreateTempSubdirectory("CorralTests-");
        _store = new LayoutStore(_directory.FullName);
    }

    [TestCleanup]
    public void CleanUp() => _directory.Delete(recursive: true);

    [TestMethod]
    public void CorruptJsonSurvivesFirstSave()
    {
        const string broken = "{ \"Fences\": [";
        File.WriteAllText(_store.LayoutPath, broken);
        var state = _store.Load();
        _store.Save(state);
        Assert.AreEqual(broken, File.ReadAllText(_directory.GetFiles("*.invalid").Single().FullName));
        Assert.AreEqual(0, _store.Load().Fences.Count);
    }

    [TestMethod]
    public void LockedLayoutSurvivesFailedSave()
    {
        _store.Save(new AppState { Language = "ru" });
        using (File.Open(_store.LayoutPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsException<IOException>(() => _store.Load());
            try
            {
                _store.Save(new AppState());
                Assert.Fail("A locked file was replaced.");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Windows can report either a sharing violation or access denied on replacement.
            }
        }
        Assert.AreEqual("ru", _store.Load().Language);
        Assert.AreEqual(0, _directory.GetFiles("*.tmp").Length);
    }

    [TestMethod]
    public void OriginalBackupIsNotReplacedAndKeysAreUnique()
    {
        _store.SaveBackup(new IconBackup
        {
            FolderFlags = 5,
            Icons = [new() { Key = "link", X = -123 }, new() { Key = "LINK" }, null!]
        });
        Assert.ThrowsException<IOException>(() => _store.SaveBackup(new IconBackup()));
        var backup = _store.LoadBackup()!;
        Assert.AreEqual(5u, backup.FolderFlags);
        Assert.AreEqual(-123, backup.Icons.Single().X);
    }

    [TestMethod]
    public void LoadRepairsTabsInCurrentAndSavedLayouts()
    {
        var tabs = new List<FenceModel>
        {
            new() { GroupId = "g", TabOrder = 8, KeepVisible = true, TabActive = true },
            new() { GroupId = "g", TabOrder = 1, X = 55, RolledUp = true, TabActive = true },
            new() { GroupId = "g", Kind = FenceKind.Portal, TabActive = true },
            new() { GroupId = "solo", TabActive = true }
        };
        _store.Save(new AppState
        {
            Fences = tabs,
            Snapshots = [new() { Name = "copy", Fences = tabs }],
            FreePositions = { ["Alpha"] = new() { X = 10 } }
        });
        var state = _store.Load();
        Assert.AreEqual(10, state.FreePositions["alpha"].X);
        foreach (var list in new[] { state.Fences, state.Snapshots.Single().Fences })
        {
            Assert.AreSame(list[1], list.Single(item => item.TabActive));
            Assert.AreEqual(1, list[0].TabOrder);
            Assert.AreEqual(55, list[0].X);
            Assert.IsTrue(list[0].RolledUp && list[1].KeepVisible);
            Assert.AreEqual("", list[2].GroupId);
            Assert.AreEqual("", list[3].GroupId);
        }
        Assert.AreNotSame(state.Fences[0], state.Snapshots.Single().Fences[0]);
    }
}
