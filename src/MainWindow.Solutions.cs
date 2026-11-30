using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PulseCheck;

/// <summary>Top of the Improvements tab: the best upgrade for this usage and why, then the four parts at a glance.</summary>
public partial class MainWindow
{
    static readonly (Part part, string title)[] PartTitles =
    {
        (Part.Gpu, "a.cmp.t_gpu"), (Part.Cpu, "a.cmp.t_cpu"), (Part.Memory, "a.cmp.t_ram"), (Part.Storage, "a.cmp.t_storage"),
    };

    string PartDetail(Part p) => p switch
    {
        Part.Gpu => hw!.GpuTier is int g ? Loc.T("a.cmp.gpu", hw.GpuName, g) : hw.GpuName,
        Part.Cpu => Loc.T("a.cmp.cpu", hw!.CpuName, hw.Cores),
        Part.Memory => Loc.T("a.cmp.ram", (int)hw!.RamGB, hw.RamType, hw.RamSpeed),
        _ => Loc.T("a.cmp.storage", hw!.HasSsd ? "SSD" : hw.HasHdd ? "HDD" : "?", (int)hw.SysFreeGB),
    };

    /// <summary>Adds the "best investment" sentence and the parts table. Returns the best suggestion (shown by the caller as a card).</summary>
    Suggestion? AddBestInvestment(List<Suggestion> all)
    {
        var best = Advisor.Best(all);
        var weak = all.Where(s => s.Kind == SugKind.Upgrade).Select(Advisor.PartOf).Where(p => p != null).Select(p => p!.Value).ToHashSet();
        var bestPart = best == null ? (Part?)null : Advisor.PartOf(best);

        ResultsPanel.Children.Add(Text(Loc.T("a.best.title"), 18, FontWeights.Bold, "Ink", new Thickness(2, 0, 0, 4)));
        if (best != null && bestPart is Part bp)
        {
            string name = Loc.T(PartTitles.First(x => x.part == bp).title);
            ResultsPanel.Children.Add(Text(Loc.T("a.best.sub", Loc.T(Advisor.ProfileKey(usage)), name), 13.5, null, "Muted", new Thickness(2, 0, 0, 10)));
            var card = SuggestionCard(best);
            if (card is Border b) { b.BorderBrush = Theme.Br("Accent"); b.BorderThickness = new Thickness(2); }
            ResultsPanel.Children.Add(card);
        }
        else
        {
            ResultsPanel.Children.Add(Text(Loc.T("a.best.none"), 13.5, null, "Muted", new Thickness(2, 0, 0, 10)));
        }

        ResultsPanel.Children.Add(Text(Loc.T("a.cmp.heading"), 15, FontWeights.SemiBold, "Ink", new Thickness(2, 8, 0, 8)));
        var list = new StackPanel();
        for (int i = 0; i < PartTitles.Length; i++)
        {
            var (part, titleKey) = PartTitles[i];
            bool isWeak = weak.Contains(part), isFirst = bestPart == part;
            string tone = isFirst ? "Accent" : isWeak ? "Warn" : "Ok";
            string label = isFirst ? "a.cmp.first" : isWeak ? "a.cmp.weak" : "a.cmp.ok";

            var grid = new Grid { Margin = new Thickness(16, 11, 16, 11) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var dot = new Ellipse { Width = 11, Height = 11, Fill = Theme.Br(tone), VerticalAlignment = VerticalAlignment.Center };
            var title = Text(Loc.T(titleKey), 14, FontWeights.SemiBold); title.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(title, 1);
            var detail = Text(PartDetail(part), 13, null, "Muted"); detail.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(detail, 2);
            var chip = Chip(Loc.T(label), tone); chip.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(chip, 3);
            grid.Children.Add(dot); grid.Children.Add(title); grid.Children.Add(detail); grid.Children.Add(chip);
            list.Children.Add(new Border { BorderBrush = Theme.Br("Line"), BorderThickness = new Thickness(0, 0, 0, i == PartTitles.Length - 1 ? 0 : 1), Child = grid });
        }
        ResultsPanel.Children.Add(Card(list));
        return best;
    }
}