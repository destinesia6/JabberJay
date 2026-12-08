using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace JabberJay.Helpers;

/// <summary>
/// An <see cref="ObservableCollection{T}"/> supporting single-notification batch replacement.
/// </summary>
public class BatchObservableCollection<T> : ObservableCollection<T>
{
  private static readonly PropertyChangedEventArgs CountPropertyChanged = new("Count");
  private static readonly PropertyChangedEventArgs IndexerPropertyChanged = new("Item[]");
  private static readonly NotifyCollectionChangedEventArgs ResetCollectionChanged = new(NotifyCollectionChangedAction.Reset);

  /// <summary>
  /// Replaces all items in the collection and raises a single reset notification.
  /// </summary>
  public void ReplaceAll(IEnumerable<T> items)
  {
    CheckReentrancy();

    Items.Clear();
    foreach (T item in items)
    {
      Items.Add(item);
    }

    OnPropertyChanged(CountPropertyChanged);
    OnPropertyChanged(IndexerPropertyChanged);
    OnCollectionChanged(ResetCollectionChanged);
  }
}
