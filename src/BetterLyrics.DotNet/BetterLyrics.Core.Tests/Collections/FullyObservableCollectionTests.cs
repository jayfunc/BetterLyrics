using BetterLyrics.Core.Collections;
using System.Collections.Specialized;
using System.ComponentModel;

namespace BetterLyrics.Core.Tests.Collections;

[TestClass]
public sealed class FullyObservableCollectionTests
{
    [TestMethod]
    public void AddingItem_SubscribesToItsPropertyChanges()
    {
        var collection = new FullyObservableCollection<Item>();
        var changes = new List<ItemPropertyChangedEventArgs>();
        collection.ItemPropertyChanged += (_, e) => changes.Add(e);

        var item = new Item { Name = "before" };
        collection.Add(item);
        item.Name = "after";

        Assert.AreEqual(1, changes.Count);
        Assert.AreEqual(0, changes[0].CollectionIndex);
        Assert.AreEqual(nameof(Item.Name), changes[0].PropertyName);
    }

    [TestMethod]
    public void RemovingItem_UnsubscribesFromItsPropertyChanges()
    {
        var collection = new FullyObservableCollection<Item>();
        var item = new Item { Name = "before" };
        collection.Add(item);

        var changes = 0;
        collection.ItemPropertyChanged += (_, _) => changes++;

        collection.Remove(item);
        item.Name = "after";

        Assert.AreEqual(0, changes);
    }

    [TestMethod]
    public void ClearItems_UnsubscribesEveryItem()
    {
        var collection = new FullyObservableCollection<Item>();
        var first = new Item();
        var second = new Item();
        collection.Add(first);
        collection.Add(second);

        var changes = 0;
        collection.ItemPropertyChanged += (_, _) => changes++;

        collection.Clear();
        first.Name = "changed";
        second.Name = "changed";

        Assert.AreEqual(0, changes);
    }

    [TestMethod]
    public void Refresh_RaisesResetNotification()
    {
        var collection = new FullyObservableCollection<Item>();
        var action = (NotifyCollectionChangedAction?)null;
        collection.CollectionChanged += (_, e) => action = e.Action;

        collection.Refresh();

        Assert.AreEqual(NotifyCollectionChangedAction.Reset, action);
    }

    [TestMethod]
    public void RemoveAll_RemovesMatchingItems()
    {
        var collection = new FullyObservableCollection<Item>
        {
            new() { Name = "keep" },
            new() { Name = "drop" },
            new() { Name = "drop" }
        };

        collection.RemoveAll(item => item.Name == "drop");

        Assert.AreEqual(1, collection.Count);
        Assert.AreEqual("keep", collection[0].Name);
    }

    private sealed class Item : INotifyPropertyChanged
    {
        private string _name = "";

        public string Name
        {
            get => _name;
            set
            {
                if (_name == value)
                {
                    return;
                }

                _name = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}