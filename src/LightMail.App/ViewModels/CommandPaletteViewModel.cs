using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace LightMail.App.ViewModels;

public sealed record CommandPaletteItem(
    string Title,
    string Category,
    string Subtitle,
    string ShortcutHint,
    Action ExecuteAction);

public sealed partial class CommandPaletteViewModel : ObservableObject
{
    private List<CommandPaletteItem> _allItems = [];
    private Func<string, Action>? _searchFallbackFactory;

    public ObservableCollection<CommandPaletteItem> FilteredItems { get; } = [];

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _query = string.Empty;
    [ObservableProperty] private CommandPaletteItem? _selectedItem;

    public void Open(IEnumerable<CommandPaletteItem> items, Func<string, Action>? searchFallbackFactory = null)
    {
        _allItems = items.ToList();
        _searchFallbackFactory = searchFallbackFactory;
        Query = string.Empty;
        IsOpen = true;
        RefreshFilter();
    }

    [RelayCommand]
    public void Close()
    {
        IsOpen = false;
        Query = string.Empty;
    }

    partial void OnQueryChanged(string value) => RefreshFilter();

    public void RefreshFilter()
    {
        var q = Query.Trim();
        var matches = FilterItems(_allItems, q).ToList();

        if (!string.IsNullOrWhiteSpace(q) && _searchFallbackFactory is not null)
        {
            matches.Add(new CommandPaletteItem(
                Title: $"Search mail for \"{q}\"",
                Category: "Search",
                Subtitle: "Run instant SQLite FTS5 search across all folders",
                ShortcutHint: "Enter",
                ExecuteAction: _searchFallbackFactory(q)));
        }

        FilteredItems.Clear();
        foreach (var item in matches.Take(14))
        {
            FilteredItems.Add(item);
        }

        SelectedItem = FilteredItems.FirstOrDefault();
    }

    public static IEnumerable<CommandPaletteItem> FilterItems(IEnumerable<CommandPaletteItem> source, string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return source;
        }

        var tokens = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return source
            .Select(item => new
            {
                Item = item,
                Score = ScoreMatch(item, tokens)
            })
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Item.Title, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Item);
    }

    private static int ScoreMatch(CommandPaletteItem item, string[] tokens)
    {
        var score = 0;
        foreach (var token in tokens)
        {
            if (item.Title.StartsWith(token, StringComparison.OrdinalIgnoreCase))
            {
                score += 10;
            }
            else if (item.Title.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                score += 6;
            }
            else if (item.Category.Contains(token, StringComparison.OrdinalIgnoreCase) ||
                     item.Subtitle.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                score += 3;
            }
            else
            {
                return 0;
            }
        }

        return score;
    }

    public void MoveSelection(int delta)
    {
        if (FilteredItems.Count == 0)
        {
            return;
        }

        var currentIndex = SelectedItem is null ? -1 : FilteredItems.IndexOf(SelectedItem);
        var nextIndex = (currentIndex + delta + FilteredItems.Count) % FilteredItems.Count;
        SelectedItem = FilteredItems[nextIndex];
    }

    [RelayCommand]
    public void ExecuteItem(CommandPaletteItem? item)
    {
        var target = item ?? SelectedItem;
        if (target is null)
        {
            return;
        }

        Close();
        target.ExecuteAction();
    }
}
