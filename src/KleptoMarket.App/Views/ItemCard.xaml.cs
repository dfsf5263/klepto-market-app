using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using KleptoMarket.App.Collector;
using KleptoMarket.App.Settings;
using KleptoMarket.App.ViewModels;
using Microsoft.Web.WebView2.Core;

namespace KleptoMarket.App.Views;

/// <summary>
/// Shows an item's box with the script Wowhead offers for other sites. Nothing from it is read or kept by the app.
/// With no connection, or an item Wowhead doesn't know, it takes up no room.
/// </summary>
public partial class ItemCard
{
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(nameof(Item), typeof(ItemKey), typeof(ItemCard),
        new PropertyMetadata(null, (card, _) => ((ItemCard)card).ItemChanged()));

    /// <summary>At no height at all, the browser counts as hidden and stops running the page.</summary>
    private const double Shut = 1, Tallest = 3000;
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private Task<bool>? _ready;

    public ItemKey? Item
    {
        get => (ItemKey?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    public ItemCard()
    {
        InitializeComponent();
        // Waits a moment, so moving quickly down the list doesn't ask for every item passed.
        _settle.Tick += async (_, _) =>
        {
            _settle.Stop();
            await ShowAsync();
        };
    }

    private void ItemChanged()
    {
        if (Item is null) Height = Shut;
        _settle.Stop();
        _settle.Start();
    }

    private async Task ShowAsync()
    {
        if (Item is null || !await (_ready ??= StartAsync())) return;
        if (Item is { } item) Browser.NavigateToString(Page(item));
    }

    private async Task<bool> StartAsync()
    {
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(SettingsStore.DefaultFolder, "browser"));
            await Browser.EnsureCoreWebView2Async(environment);
        }
        catch (Exception) // no WebView2 on this PC; the button to open the page still works
        {
            return false;
        }
        var web = Browser.CoreWebView2;
        web.Settings.AreDevToolsEnabled = web.Settings.AreDefaultContextMenusEnabled = web.Settings.AreHostObjectsAllowed = web.Settings.IsStatusBarEnabled = web.Settings.IsZoomControlEnabled = false;
        web.NewWindowRequested += (_, e) => e.Handled = true;
        web.NavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith("data:", StringComparison.Ordinal) && e.Uri != "about:blank"; // only the page below
        web.WebMessageReceived += (_, e) =>
        {
            // "item:height"
            var parts = e.TryGetWebMessageAsString().Split(':');
            if (parts.Length == 2 && Item is { } item && parts[0] == Mark(item) && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var height))
                Height = Math.Clamp(height, Shut, Tallest);
        };
        return true;
    }

    /// <summary>Tells the page's messages apart when the item changes.</summary>
    private static string Mark(ItemKey item) => $"{item.ItemId}-{Uri.EscapeDataString(item.Variant)}";

    /// <summary>
    /// Wowhead's box normally follows the mouse. This opens it once and keeps it still. The box grows as its parts arrive,
    /// so the page reports its height every time it changes.
    /// </summary>
    public static string Page(ItemKey item) => $$"""
        <!doctype html><meta charset="utf-8">
        <style>
          html, body { margin: 0; background: #14161b; overflow: hidden; }
          #item { position: absolute; opacity: 0; pointer-events: none; }
          body > :not(.wowhead-tooltip) { display: none !important; }
          body > #item { display: block !important; }
          .wowhead-tooltip ~ .wowhead-tooltip { display: none !important; }
          .wowhead-tooltip { position: static !important; visibility: visible !important; max-width: 100% !important; }
        </style>
        <a id="item" href="{{MarketItem.Wowhead(item)}}">item</a>
        <script>const whTooltips = { colorLinks: false, iconizeLinks: false, renameLinks: false };</script>
        <script src="https://wow.zamimg.com/widgets/power.js"></script>
        <script>
          const link = document.getElementById('item');
          let tries = 0;
          const tell = height => window.chrome.webview.postMessage('{{Mark(item)}}:' + height);
          const timer = setInterval(() => {
            const box = document.querySelector('.wowhead-tooltip');
            if (box && box.textContent.trim().length > 12) {
              clearInterval(timer);
              new ResizeObserver(() => tell(Math.ceil(box.getBoundingClientRect().height) + 1)).observe(box, { box: 'border-box' });
              return;
            }
            if (tries % 5 === 0) {
              link.dispatchEvent(new MouseEvent('mouseover', { bubbles: true, clientX: 5, clientY: 5 }));
            }
            if (++tries > 40) {
              clearInterval(timer);
              tell(0);
            }
          }, 200);
        </script>
        """;
}
