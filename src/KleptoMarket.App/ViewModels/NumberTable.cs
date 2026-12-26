using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace KleptoMarket.App.ViewModels;

/// <summary>A plain table that starts short and grows when asked.</summary>
public sealed partial class NumberTable(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows) : ObservableObject
{
    private int _count = 10;
    public IReadOnlyList<string> Headers => headers;
    public IReadOnlyList<IReadOnlyList<string>> Shown => [.. rows.Take(_count)];
    public bool HasMore => _count < rows.Count;

    [RelayCommand]
    private void ShowMore()
    {
        _count += 50;
        OnPropertyChanged(nameof(Shown));
        OnPropertyChanged(nameof(HasMore));
    }
}
