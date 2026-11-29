using System.Collections.Specialized;
using BetterLyrics.Core.Collections;

namespace BetterLyrics.Core.Tests.Collections;

[TestClass]
public sealed class BulkObservableCollectionTests
{
    [TestMethod]
    public void ReplaceAll_RaisesSingleResetNotification()
    {
        var collection = new BulkObservableCollection<int> { 1, 2 };
        var actions = new List<NotifyCollectionChangedAction>();
        collection.CollectionChanged += (_, e) => actions.Add(e.Action);

        collection.ReplaceAll([10, 20, 30]);

        CollectionAssert.AreEqual(new[] { NotifyCollectionChangedAction.Reset }, actions);
        CollectionAssert.AreEqual(new[] { 10, 20, 30 }, collection.ToArray());
    }

    [TestMethod]
    public void ReplaceAll_WithSameSequence_DoesNotNotify()
    {
        var collection = new BulkObservableCollection<int> { 1, 2, 3 };
        var notified = false;
        collection.CollectionChanged += (_, _) => notified = true;

        collection.ReplaceAll([1, 2, 3]);

        Assert.IsFalse(notified);
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, collection.ToArray());
    }

    [TestMethod]
    public void ReplaceAll_NullThrows()
    {
        var collection = new BulkObservableCollection<int>();

        Assert.ThrowsExactly<ArgumentNullException>(() => collection.ReplaceAll(null!));
    }

    [TestMethod]
    public void NormalAdd_StillRaisesAddNotification()
    {
        var collection = new BulkObservableCollection<int>();
        var action = (NotifyCollectionChangedAction?)null;
        collection.CollectionChanged += (_, e) => action = e.Action;

        collection.Add(1);

        Assert.AreEqual(NotifyCollectionChangedAction.Add, action);
    }
}