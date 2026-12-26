using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KleptoMarket.App.Collector;

namespace KleptoMarket.App.ViewModels;

/// <summary>Anything on screen that stands for an item in a house, so it can be starred, opened or looked up from anywhere.</summary>
public abstract partial class MarketItem(MainViewModel main, int houseId, ItemKey key, string? name, string? quality) : ObservableObject
{
    public MainViewModel Main => main;
    public int HouseId => houseId;
    public ItemKey Key => key;
    public string Name { get; } = name ?? $"Item {key.ItemId}";

    /// <summary>The rarity, which gives the name its color.</summary>
    public string? Quality { get; protected set; } = quality;

    /// <summary>Blizzard only gives a number for each version of gear with random stats.</summary>
    public string Version => key.Variant;
    public bool IsFavorite => main.Favorites.Has(houseId, key);
    public string WowheadPage => string.Create(CultureInfo.InvariantCulture, $"https://www.wowhead.com/forever/item={key.ItemId}");

    /// <summary>What screen readers say.</summary>
    public override string ToString() => Name;

    public void FavoritesChanged() => OnPropertyChanged(nameof(IsFavorite));
    public bool Is(int house, ItemKey item) => house == houseId && item == key;

    /// <summary>Opens the item's page in your own browser.</summary>
    [RelayCommand]
    private void OpenWowhead() => Process.Start(new ProcessStartInfo(WowheadPage) { UseShellExecute = true });
}
