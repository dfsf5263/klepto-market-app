using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KleptoMarket.App.Collector;

namespace KleptoMarket.App.ViewModels;

public sealed class ItemLine(MainViewModel main, int house, ItemPrice price) : MarketItem(main, house, new ItemKey(price.ItemId, price.Variant), price.Name, price.Quality)
{
    public ItemPrice Price => price;
    public bool HasName => price.Name is not null;
    public string Lowest => Show.Money(price.Lowest);
    public string Units => Show.Number(price.Units);
}

public sealed partial class HouseChoice(int id, string name) : ObservableObject
{
    public int Id => id;
    public string Name => name;
    [ObservableProperty] public partial bool IsChosen { get; set; }
}

/// <summary>Finds an item in one house's list. The Items and Favorites screens each have one.</summary>
public sealed partial class ItemPicker : ObservableObject
{
    private readonly MainViewModel _main;
    private IReadOnlyList<ItemLine> _all = [];

    public ObservableCollection<HouseChoice> Houses { get; } = [];
    [ObservableProperty] public partial int? HouseId { get; private set; }
    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<ItemLine> Lines { get; private set; } = [];
    [ObservableProperty] public partial ItemLine? Selected { get; set; }
    [ObservableProperty] public partial string Summary { get; private set; } = "Waiting for prices from the Collector.";

    public ItemPicker(MainViewModel main)
    {
        _main = main;
        main.Prices.Changed += house => { if (house == HouseId) Read(); };
        main.Favorites.Changed += () => { foreach (var line in _all) line.FavoritesChanged(); };
    }

    /// <summary>The first house is chosen until another one is.</summary>
    public void ShowHouses()
    {
        if (!Houses.Select(h => (h.Id, h.Name)).SequenceEqual(_main.Prices.Houses.Select(h => (h.Id, h.Name))))
        {
            Houses.Clear();
            foreach (var h in _main.Prices.Houses) Houses.Add(new HouseChoice(h.Id, h.Name) { IsChosen = h.Id == HouseId });
        }
        if (Houses.Count > 0 && Houses.All(h => h.Id != HouseId)) ChooseHouse(Houses[0].Id);
    }

    [RelayCommand]
    public void ChooseHouse(int id)
    {
        if (id == HouseId) return;
        HouseId = id;
        foreach (var h in Houses) h.IsChosen = h.Id == id;
        Read();
        _main.Refresh();
    }

    private void Read()
    {
        _all = HouseId is not { } house ? [] : [.. _main.Prices.Items(house).Select(p => new ItemLine(_main, house, p))
            .OrderBy(l => !l.HasName).ThenBy(l => l.Name, StringComparer.OrdinalIgnoreCase).ThenBy(l => l.Version, StringComparer.Ordinal)];
        Fill();
    }

    partial void OnSearchChanged(string value) => Fill();

    private void Fill()
    {
        var chosen = Selected;
        var search = Search.Trim();
        Lines = search.Length == 0 ? _all : [.. _all.Where(l => l.Name.Contains(search, StringComparison.OrdinalIgnoreCase))];
        Select(chosen);
        Summary = HouseId is not { } house || !_main.Prices.Has(house) ? "Waiting for prices from the Collector." : Lines.Count == 0 ? "Nothing listed with that name." : $"{Lines.Count:N0} listed";
    }

    /// <summary>Marks this item in the list, if it is there.</summary>
    public void Select(MarketItem? item) => Selected = item is null ? null : Lines.FirstOrDefault(l => l.Is(item.HouseId, item.Key));
}
