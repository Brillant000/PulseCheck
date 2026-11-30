using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace PulseCheck;

/// <summary>The "Go Premium" screen above Settings: the offer, what Premium adds and what stays free.</summary>
public partial class MainWindow
{
    RadioButton? viewPremium;

    UIElement Bullets(string[] keys, string tone)
    {
        var sp = new StackPanel { Margin = new Thickness(18, 4, 18, 14) };
        foreach (var k in keys)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 5) };
            row.Children.Add(new TextBlock { Text = "✓", Foreground = Theme.Br(tone), FontSize = 15, FontWeight = FontWeights.Bold, Width = 24, VerticalAlignment = VerticalAlignment.Top });
            var t = new StackPanel { MaxWidth = 700 };
            t.Children.Add(Text(Loc.T(k), 14, FontWeights.SemiBold));
            t.Children.Add(Text(Loc.T(k + "_d"), 12.5, null, "Muted", new Thickness(0, 1, 0, 0)));
            ((TextBlock)t.Children[1]).TextWrapping = TextWrapping.Wrap;
            row.Children.Add(t);
            sp.Children.Add(row);
        }
        return sp;
    }

    Border OfferChip(string text, string tone) => new()
    {
        Background = Theme.Br("Soft"), BorderBrush = Theme.Br(tone), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
        Padding = new Thickness(11, 5, 11, 5), Margin = new Thickness(0, 0, 8, 6), Child = Text(text, 12.5, FontWeights.SemiBold, tone),
    };

    void RenderPremium()
    {
        ResultsPanel.Children.Add(Text(Loc.T("pr.title"), 18, FontWeights.Bold, "Ink", new Thickness(2, 0, 0, 4)));
        ResultsPanel.Children.Add(Text(Loc.T("pr.sub"), 13, null, "Muted", new Thickness(2, 0, 0, 12)));

        // the offer
        var offer = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        offer.Children.Add(Text(Loc.T("pr.offer"), 13, FontWeights.SemiBold, "Accent"));
        var price = Text(Loc.T("pr.price"), 30, FontWeights.Bold, "Ink", new Thickness(0, 2, 0, 8));
        offer.Children.Add(price);
        var chips = new WrapPanel();
        chips.Children.Add(OfferChip(Loc.T("pr.chip_trial"), "Ok"));
        chips.Children.Add(OfferChip(Loc.T("pr.chip_free"), "Accent"));
        chips.Children.Add(OfferChip(Loc.T("pr.chip_cancel"), "Accent"));
        offer.Children.Add(chips);

        bool on = Licensing.Enabled;
        if (on && license == LicenseState.Subscribed)
        {
            offer.Children.Add(Text("✓  " + Loc.T("pr.subscribed"), 14, FontWeights.SemiBold, "Ok", new Thickness(0, 10, 0, 0)));
        }
        else
        {
            var go = new Button
            {
                Style = (Style)FindResource("Primary"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0), MinWidth = 220,
                Content = Loc.T(on ? "pr.btn_start" : "pr.btn_soon"), IsEnabled = on,
            };
            go.Click += async (_, _) =>
            {
                if (!PackageInfo.IsPackaged)
                {
                    try { Process.Start(new ProcessStartInfo($"ms-windows-store://pdp/?productid={Licensing.StoreProductId}") { UseShellExecute = true }); } catch { }
                    return;
                }
                var err = await StoreLicense.PurchaseAsync(Licensing.AddOnToken, new WindowInteropHelper(this).Handle);
                if (err == null) await RefreshLicense();
                else MessageBox.Show(this, Loc.T("lic.err", err), Loc.T("lic.title"), MessageBoxButton.OK, MessageBoxImage.Warning);
            };
            offer.Children.Add(go);
            if (!on) offer.Children.Add(Text(Loc.T("pr.soon_note"), 12.5, null, "Muted", new Thickness(0, 8, 0, 0)));
        }
        var card = Card(offer); card.CornerRadius = new CornerRadius(16);
        ResultsPanel.Children.Add(card);

        // what Premium adds
        ResultsPanel.Children.Add(Text(Loc.T("pr.adv_title"), 15, FontWeights.SemiBold, "Ink", new Thickness(2, 14, 0, 6)));
        ResultsPanel.Children.Add(Card(Bullets(new[] { "pr.a1", "pr.a2", "pr.a3" }, "Accent")));

        // what stays free
        ResultsPanel.Children.Add(Text(Loc.T("pr.free_title"), 15, FontWeights.SemiBold, "Ink", new Thickness(2, 14, 0, 6)));
        ResultsPanel.Children.Add(Card(Bullets(new[] { "pr.f1", "pr.f2", "pr.f3" }, "Ok")));
    }
}

