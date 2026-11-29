using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Models;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class LayoutHistoryManagerTests
{
    [TestMethod]
    public void InitialState_HasNothingToUndoOrRedo()
    {
        var manager = new LayoutHistoryManager();

        Assert.IsFalse(manager.CanUndo);
        Assert.IsFalse(manager.CanRedo);
        Assert.IsNull(manager.Undo());
        Assert.IsNull(manager.Redo());
    }

    [TestMethod]
    public void FirstSnapshot_DoesNotCreateUndoEntry()
    {
        var manager = new LayoutHistoryManager();
        manager.SaveSnapshot(CreateProfile("first"));

        Assert.IsFalse(manager.CanUndo);
        Assert.IsFalse(manager.CanRedo);
    }

    [TestMethod]
    public void UndoAndRedo_RestoreSnapshotsInOrder()
    {
        var manager = new LayoutHistoryManager();
        manager.SaveSnapshot(CreateProfile("first"));
        manager.SaveSnapshot(CreateProfile("second"));
        manager.SaveSnapshot(CreateProfile("third"));

        var second = manager.Undo();
        Assert.IsNotNull(second);
        Assert.AreEqual("second", second.Name);
        Assert.IsTrue(manager.CanUndo);
        Assert.IsTrue(manager.CanRedo);

        var first = manager.Undo();
        Assert.IsNotNull(first);
        Assert.AreEqual("first", first.Name);
        Assert.IsFalse(manager.CanUndo);

        var backToSecond = manager.Redo();
        Assert.IsNotNull(backToSecond);
        Assert.AreEqual("second", backToSecond.Name);

        var backToThird = manager.Redo();
        Assert.IsNotNull(backToThird);
        Assert.AreEqual("third", backToThird.Name);
        Assert.IsFalse(manager.CanRedo);
    }

    [TestMethod]
    public void NewSnapshotAfterUndo_ClearsRedoStack()
    {
        var manager = new LayoutHistoryManager();
        manager.SaveSnapshot(CreateProfile("first"));
        manager.SaveSnapshot(CreateProfile("second"));
        manager.Undo();

        manager.SaveSnapshot(CreateProfile("branch"));

        Assert.IsFalse(manager.CanRedo);
        Assert.AreEqual("first", manager.Undo()?.Name);
    }

    [TestMethod]
    public void ConsecutiveIdenticalSnapshots_AreIgnored()
    {
        var manager = new LayoutHistoryManager();
        var profile = CreateProfile("first");
        manager.SaveSnapshot(profile);

        profile.Name = "second";
        manager.SaveSnapshot(profile);
        manager.SaveSnapshot(profile);

        Assert.AreEqual("first", manager.Undo()?.Name);
        Assert.IsFalse(manager.CanUndo);
    }

    [TestMethod]
    public void NullProfile_IsIgnored()
    {
        var manager = new LayoutHistoryManager();
        manager.SaveSnapshot(null!);

        Assert.IsFalse(manager.CanUndo);
    }

    [TestMethod]
    public void Clear_RemovesEverySnapshot()
    {
        var manager = new LayoutHistoryManager();
        manager.SaveSnapshot(CreateProfile("first"));
        manager.SaveSnapshot(CreateProfile("second"));

        manager.Clear();

        Assert.IsFalse(manager.CanUndo);
        Assert.IsFalse(manager.CanRedo);
        Assert.IsNull(manager.Undo());
    }

    [TestMethod]
    public void UndoRestoresComponentPlacements()
    {
        var manager = new LayoutHistoryManager();
        var profile = CreateProfile("first");
        profile.Placements.Add(new ComponentPlacement
        {
            ComponentType = BetterLyrics.Core.Enums.ComponentType.Lyrics,
            Row = 0,
            Column = 0
        });
        manager.SaveSnapshot(profile);

        profile.Placements.Add(new ComponentPlacement
        {
            ComponentType = BetterLyrics.Core.Enums.ComponentType.AlbumArt,
            Row = 1,
            Column = 1
        });
        manager.SaveSnapshot(profile);

        var restored = manager.Undo();

        Assert.IsNotNull(restored);
        Assert.AreEqual(1, restored.Placements.Count);
        Assert.AreEqual(BetterLyrics.Core.Enums.ComponentType.Lyrics, restored.Placements[0].ComponentType);
    }

    private static LayoutProfile CreateProfile(string name)
    {
        return new LayoutProfile { Name = name };
    }
}