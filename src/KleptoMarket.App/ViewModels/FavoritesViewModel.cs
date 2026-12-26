using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KleptoMarket.App.Collector;
using KleptoMarket.App.Settings;

namespace KleptoMarket.App.ViewModels;

/// <summary>One favorite, as shown in its list and in the ticker.</summary>
public sealed partial class FavoriteLine(MainViewModel main, Favorite favorite) : MarketItem(main, favorite.House, new ItemKey(favorite.ItemId, favorite.Variant), favorite.Name, favorite.Quality)
{
    private ItemPrice? _price;
    private bool _known, _told;

    public Favorite Favorite { get; private set; } = favorite;
    public string HouseName => Main.Prices.HouseName(HouseId);

    /// <summary>The house is only named when it isn't the main one.</summary>
    public string Elsewhere => Main.Prices.Houses is [{ } first, ..] && first.Id != HouseId ? HouseName : "";
    public string Market => _price is { } p ? Show.Money(p.MarketValue) : _known ? "None listed" : "-";
    public string Cheapest => _price is { } p ? Show.Money(p.Lowest) : "-";
    /// <summary>Against the data before this.</summary>
    public bool IsUp => _price is { MarketValueBefore: { } before } p && p.MarketValue > before;
    public bool IsDown => _price is { MarketValueBefore: { } before } p && p.MarketValue < before;
    // For the card that appears over the ticker. What isn't known is empty, and then its line is left out.
    public bool IsListed => _price is not null;
    public string Before => _price?.MarketValueBefore is { } c ? Show.Money(c) : "";
    public string DayAgo => _price?.MarketValueDayAgo is { } c ? Show.Money(c) : "";
    public string Listed => _price is { } p ? Show.Number(p.Units) : "";
    public string NotListed => _known ? "None listed right now" : "Waiting for prices";
    public bool HasTarget => Favorite.AtOrBelow is not null || Favorite.AtOrAbove is not null;

    /// <summary>The cheapest one has reached a price you asked to be told about.</summary>
    public bool IsReached => _price is { } p && (p.Lowest <= Favorite.AtOrBelow || p.Lowest >= Favorite.AtOrAbove);
    public bool IsUnseen { get; set; }
    public string Status => !IsReached ? "" : _told ? "Reached your price" : "Already there. The banner turns gold with the next data if it still is.";

    public string AtOrBelow
    {
        get => Favorite.AtOrBelow is { } c ? Show.Money(c) : "";
        set => Ask(value, c => Favorite with { AtOrBelow = c });
    }
    public string AtOrAbove
    {
        get => Favorite.AtOrAbove is { } c ? Show.Money(c) : "";
        set => Ask(value, c => Favorite with { AtOrAbove = c });
    }

    /// <summary>Something that isn't money puts the old price back.</summary>
    private void Ask(string text, Func<long?, Favorite> change)
    {
        var empty = string.IsNullOrWhiteSpace(text);
        if ((empty || Show.ParseMoney(text) is > 0) && change(empty ? null : Show.ParseMoney(text)) is var asked && asked != Favorite)
        {
            Use(asked);
            Main.Favorites.Changing(new FavoriteChange(ChangeKind.SetPrices, HouseId, Key.ItemId, Key.Variant, asked.AtOrBelow, asked.AtOrAbove));
        }
        OnPropertyChanged("");
    }

    private void Use(Favorite asked)
    {
        Favorite = asked;
        IsUnseen = _told = false; // the next data can turn the banner gold, even for a price it has reached already
    }

    /// <summary>The prices to be told about, as the account has them.</summary>
    public void Take(long? atOrBelow, long? atOrAbove)
    {
        if ((atOrBelow, atOrAbove) == (Favorite.AtOrBelow, Favorite.AtOrAbove)) return;
        Use(Favorite with { AtOrBelow = atOrBelow, AtOrAbove = atOrAbove });
        OnPropertyChanged("");
    }

    /// <summary>While the prices are away, what was reached before is remembered, so it isn't told twice.</summary>
    public void ShowPrice()
    {
        _known = Main.Prices.Has(HouseId);
        if (_known)
        {
            _price = Main.Prices.Find(HouseId, Key);
            // Remembered, so they are right before the prices arrive and while none are listed.
            (Name, Quality) = (_price?.Name ?? Name, _price?.Quality ?? Quality);
            Favorite = Favorite with { Name = Name, Quality = Quality };
            IsUnseen = IsReached && (IsUnseen || !_told);
            _told = IsReached;
        }
        OnPropertyChanged("");
    }
}

/// <summary>The starred items, their prices to be told about, and the rules for deals.</summary>
public sealed partial class FavoritesViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private HashSet<(int, ItemKey)> _keys = [];

    /// <summary>Something was starred or unstarred.</summary>
    public event Action? Changed;
    public ObservableCollection<FavoriteLine> Lines { get; } = [];
    [ObservableProperty] public partial bool IsEmpty { get; private set; }

    public FavoritesViewModel(MainViewModel main)
    {
        _main = main;
        foreach (var f in main.Settings.Favorites) Lines.Add(new FavoriteLine(main, f));
        Listed();
        main.Prices.Changed += house =>
        {
            foreach (var line in Lines.Where(l => l.HouseId == house)) line.ShowPrice();
            if (main.Settings.Favorites.SequenceEqual(Lines.Select(l => l.Favorite))) main.ShowAlerts();
            else Keep();
        };
    }

    public bool Has(int house, ItemKey item) => _keys.Contains((house, item));
    public bool HasAnywhere(ItemKey item) => Lines.Any(l => l.Key == item);

    [RelayCommand]
    private void Toggle(MarketItem item)
    {
        var line = Lines.FirstOrDefault(l => l.Is(item.HouseId, item.Key));
        var change = new FavoriteChange(line is null ? ChangeKind.Add : ChangeKind.Remove, item.HouseId, item.Key.ItemId, item.Key.Variant);
        if (line is not null) Lines.Remove(line);
        else
        {
            line = new FavoriteLine(_main, new Favorite(item.HouseId, item.Key.ItemId, item.Key.Variant, item.Name, item.Quality));
            line.ShowPrice();
            Lines.Add(line);
        }
        Listed();
        Changing(change);
        Changed?.Invoke();
        _main.Refresh();
    }

    private void Listed()
    {
        _keys = [.. Lines.Select(l => (l.HouseId, l.Key))];
        IsEmpty = Lines.Count == 0;
    }

    /// <summary>Keeps them on this PC.</summary>
    private void Keep()
    {
        if (!_main.Settings.Favorites.SequenceEqual(Lines.Select(l => l.Favorite))) _main.Settings = _main.Settings with { Favorites = [.. Lines.Select(l => l.Favorite)] };
        _main.ShowAlerts();
    }

    /// <summary>What to say about prices reached and not looked at yet.</summary>
    public string? Alert => Lines.Where(l => l.IsUnseen).ToList() switch
    {
        [] => null,
        [var one] => $"{one.Name} reached your price: {one.Cheapest}",
        var many => $"{many.Count} favorites reached your price",
    };

    public void Seen()
    {
        foreach (var line in Lines) line.IsUnseen = false;
    }
}

/// <summary>The deal rules, saved as soon as they change.</summary>
public sealed class AlertRulesViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public AlertRulesViewModel(MainViewModel main)
    {
        _main = main;
        main.Favorites.RulesChanged += () => OnPropertyChanged("");
    }

    private AlertRules Rules
    {
        get => _main.Settings.Alerts;
        set
        {
            if (value != _main.Settings.Alerts) _main.Favorites.ChangeRules(value);
            OnPropertyChanged("");
        }
    }

    public bool Low { get => Rules.Confidence == Confidence.Low; set { if (value) Rules = Rules with { Confidence = Confidence.Low }; } }
    public bool Medium { get => Rules.Confidence == Confidence.Medium; set { if (value) Rules = Rules with { Confidence = Confidence.Medium }; } }
    public bool High { get => Rules.Confidence == Confidence.High; set { if (value) Rules = Rules with { Confidence = Confidence.High }; } }
    public bool Flips { get => Rules.Flips; set => Rules = Rules with { Flips = value }; }
    public bool BlackwaterToAlliance { get => Rules.BlackwaterToAlliance; set => Rules = Rules with { BlackwaterToAlliance = value }; }
    public bool Vendor { get => Rules.Vendor; set => Rules = Rules with { Vendor = value }; }
    public bool Weekly { get => Rules.Weekly; set => Rules = Rules with { Weekly = value }; }
    public bool AnyForFavorites { get => Rules.AnyForFavorites; set => Rules = Rules with { AnyForFavorites = value }; }
    public string MinProfit { get => Show.Plain(Rules.MinProfitGold); set => Rules = Show.Amount(value) is { } n ? Rules with { MinProfitGold = n } : Rules; }
    public string MinReturn { get => Show.Plain(Rules.MinReturn); set => Rules = Show.Amount(value) is { } n ? Rules with { MinReturn = n } : Rules; }
}

/// <summary>The Favorites screen: a list to star items in, the favorites, and the rules.</summary>
public sealed class FavoritesScreenViewModel(MainViewModel main)
{
    public ItemPicker Picker { get; } = new(main);
    public FavoritesViewModel Favorites => main.Favorites;
    public AlertRulesViewModel Rules { get; } = new(main);
}
