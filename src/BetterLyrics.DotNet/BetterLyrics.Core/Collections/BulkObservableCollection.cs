using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace BetterLyrics.Core.Collections;

/// <summary>
/// 支持整体替换的集合：多次增删只发一次 Reset 通知，
/// 避免大批量导入时每个元素都触发一次界面重建。
/// </summary>
public class BulkObservableCollection<T> : ObservableCollection<T>
{
    private bool _suppressNotification;

    public BulkObservableCollection()
    {
    }

    public BulkObservableCollection(IEnumerable<T> items) : base(items)
    {
    }

    public BulkObservableCollection(List<T> list) : base(list)
    {
    }

    protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        if (_suppressNotification)
        {
            return;
        }

        base.OnCollectionChanged(e);
    }

    public void ReplaceAll(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        var snapshot = items as IList<T> ?? items.ToList();
        if (snapshot.Count == Count && snapshot.SequenceEqual(this))
        {
            return;
        }

        CheckReentrancy();

        _suppressNotification = true;
        try
        {
            ClearItems();
            foreach (var item in snapshot)
            {
                InsertItem(Count, item);
            }
        }
        finally
        {
            _suppressNotification = false;
        }

        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}