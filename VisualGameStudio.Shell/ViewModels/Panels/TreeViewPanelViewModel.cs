using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VisualGameStudio.Core.Abstractions.ViewModels;

namespace VisualGameStudio.Shell.ViewModels.Panels;

/// <summary>What a tree an extension made asks of that extension. A row is known by the id it came with.</summary>
public interface IExtensionTree
{
    /// <summary>The rows under one, or the top ones for null.</summary>
    Task<JsonElement?> GetChildrenAsync(string? itemId);

    /// <summary>Runs the command of a row.</summary>
    Task RunAsync(string itemId);

    /// <param name="kind">"select", "expand", "collapse" or "visibility".</param>
    Task ChangedAsync(string kind, string? itemId, bool visible);
}

/// <summary>A tree an extension made with <c>vscode.window.createTreeView()</c>.</summary>
public partial class TreeViewPanelViewModel : ViewModelBase
{
    private readonly IExtensionTree _tree;
    private int _loads;

    [ObservableProperty]
    private string _title;

    [ObservableProperty]
    private string _description = "";

    /// <summary>What the extension wants to say above the tree.</summary>
    [ObservableProperty]
    private string _message = "";

    [ObservableProperty]
    private TreeViewItemViewModel? _selectedItem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private bool _isLoading;

    public string ViewId { get; }

    public string ExtensionId { get; }

    public ObservableCollection<TreeViewItemViewModel> RootItems { get; } = new();

    /// <summary>Whether its rows were ever asked for.</summary>
    public bool WasLoaded => _loads > 0;

    public bool IsEmpty => !IsLoading && RootItems.Count == 0 && Message.Length == 0;

    public TreeViewPanelViewModel(string viewId, string title, string extensionId, IExtensionTree tree)
    {
        ViewId = viewId;
        ExtensionId = extensionId;
        _title = title;
        _tree = tree;
        RootItems.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));
    }

    partial void OnMessageChanged(string value) => OnPropertyChanged(nameof(IsEmpty));

    partial void OnSelectedItemChanged(TreeViewItemViewModel? value)
    {
        // Loading the tree again takes the selection away for a moment; the user did not.
        if (!IsLoading) _ = _tree.ChangedAsync("select", value?.Id, true);
    }

    /// <summary>The panel came on the screen, or left it.</summary>
    public Task SetVisibleAsync(bool visible) => _tree.ChangedAsync("visibility", null, visible);

    /// <summary>Loads the whole tree, keeping the rows that were open open and the selected one selected.</summary>
    public async Task LoadRootItemsAsync()
    {
        var load = ++_loads;
        var open = new HashSet<string>();
        CollectOpen(RootItems, open);
        var selected = SelectedItem?.Id;

        IsLoading = true;
        try
        {
            var rows = await ReadRowsAsync(null);
            if (load != _loads) return; // another refresh came in the meantime, and has newer rows

            RootItems.Clear();
            foreach (var row in rows) RootItems.Add(row);
            await OpenAsync(RootItems, open);
            if (selected != null && load == _loads) SelectedItem = FindItem(RootItems, selected);
        }
        finally
        {
            if (load == _loads) IsLoading = false;
        }
    }

    public async Task LoadChildrenAsync(TreeViewItemViewModel parent)
    {
        if (parent.ChildrenLoaded) return;
        parent.ChildrenLoaded = true; // first: opening a row twice must not load it twice

        var rows = await ReadRowsAsync(parent.Id);
        parent.Children.Clear();
        foreach (var row in rows) parent.Children.Add(row);
        await OpenAsync(parent.Children, new HashSet<string>());
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadRootItemsAsync();

    /// <summary>Loads the rows under one again, or the whole tree for null.</summary>
    public async Task RefreshElementAsync(string? itemId)
    {
        if (itemId == null)
        {
            await LoadRootItemsAsync();
            return;
        }
        if (FindItem(RootItems, itemId) is not { } item) return;

        // The row itself can have changed too, and only its parent's rows say how.
        var parent = ParentOf(RootItems, item);
        var siblings = await ReadRowsAsync(parent?.Id);
        if (siblings.FirstOrDefault(s => s.Id == itemId) is not { } now) return;

        var open = new HashSet<string>();
        CollectOpen(item.Children, open);
        item.TakeLookOf(now);
        item.ChildrenLoaded = false;
        item.Children.Clear();
        foreach (var placeholder in now.Children) item.Children.Add(placeholder);
        if (!item.IsExpanded || !item.HasChildren) return;
        await LoadChildrenAsync(item);
        await OpenAsync(item.Children, open);
    }

    /// <summary>Opens the rows on the way to one and selects it.</summary>
    public async Task RevealAsync(IReadOnlyList<string> path, bool select, bool expand)
    {
        if (RootItems.Count == 0) await LoadRootItemsAsync();

        IEnumerable<TreeViewItemViewModel> level = RootItems;
        for (var i = 0; i < path.Count; i++)
        {
            if (level.FirstOrDefault(r => r.Id == path[i]) is not { } row) return;
            var last = i == path.Count - 1;
            if (!last || expand)
            {
                await LoadChildrenAsync(row);
                row.IsExpanded = true;
            }
            if (last && select) SelectedItem = row;
            level = row.Children;
        }
    }

    [RelayCommand]
    private async Task ItemClicked(TreeViewItemViewModel? item)
    {
        if (item is { HasCommand: true }) await _tree.RunAsync(item.Id);
    }

    private async void OnExpandedChanged(TreeViewItemViewModel item)
    {
        _ = _tree.ChangedAsync(item.IsExpanded ? "expand" : "collapse", item.Id, true);
        if (!item.IsExpanded) return;
        try
        {
            await LoadChildrenAsync(item);
        }
        catch (Exception ex)
        {
            // ⛔ Nobody awaits this, so it would end the IDE. Opening the row again asks again.
            item.ChildrenLoaded = false;
            System.Diagnostics.Debug.WriteLine($"[ExtensionTree] {ViewId}: {ex.Message}");
        }
    }

    private async Task OpenAsync(IEnumerable<TreeViewItemViewModel> rows, HashSet<string> open)
    {
        foreach (var row in rows.ToList())
        {
            if (!row.HasChildren || !(row.IsExpanded || open.Contains(row.Id))) continue;
            await LoadChildrenAsync(row);
            row.IsExpanded = true;
            await OpenAsync(row.Children, open);
        }
    }

    private async Task<List<TreeViewItemViewModel>> ReadRowsAsync(string? parentId)
    {
        var rows = new List<TreeViewItemViewModel>();
        if (await _tree.GetChildrenAsync(parentId) is not { ValueKind: JsonValueKind.Array } answer) return rows;

        foreach (var json in answer.EnumerateArray())
        {
            if (json.ValueKind == JsonValueKind.Object) rows.Add(ReadRow(json));
        }
        return rows;
    }

    private TreeViewItemViewModel ReadRow(JsonElement json)
    {
        string Text(string name) =>
            json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

        var state = json.TryGetProperty("collapsibleState", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt32() : 0;
        var row = new TreeViewItemViewModel
        {
            Id = Text("id"),
            Label = Text("label"),
            Description = Text("description"),
            Tooltip = Text("tooltip") is { Length: > 0 } tip ? tip : null,
            HasCommand = json.TryGetProperty("hasCommand", out var has) && has.ValueKind == JsonValueKind.True,
            HasChildren = state > 0,
            IsExpanded = state == 2
        };
        row.IconKind = IconKindOf(Text("themeIcon") is { Length: > 0 } icon ? icon : Path.GetFileName(Text("iconPath")), row.HasChildren);
        if (row.HasChildren) row.Children.Add(new TreeViewItemViewModel { Label = "Loading..." });
        row.ExpandedChanged = OnExpandedChanged; // last: what it starts with is not a change
        return row;
    }

    /// <summary>A letter, as the other trees have: the IDE does not have VS Code's icon font.</summary>
    private static string IconKindOf(string icon, bool hasChildren)
    {
        icon = icon.ToLowerInvariant();
        (string Part, string Letter)[] letters =
        {
            ("folder", "D"), ("file", "F"), ("class", "C"), ("method", "m"), ("function", "m"), ("property", "P"),
            ("variable", "v"), ("field", "v"), ("interface", "I"), ("enum", "E"), ("warning", "!"), ("error", "x"), ("info", "i")
        };
        foreach (var (part, letter) in letters)
        {
            if (icon.Contains(part)) return letter;
        }
        return hasChildren ? "D" : "F";
    }

    private static void CollectOpen(IEnumerable<TreeViewItemViewModel> rows, HashSet<string> open)
    {
        foreach (var row in rows.Where(r => r.IsExpanded))
        {
            open.Add(row.Id);
            CollectOpen(row.Children, open);
        }
    }

    private static TreeViewItemViewModel? FindItem(IEnumerable<TreeViewItemViewModel> rows, string id)
    {
        foreach (var row in rows)
        {
            if (row.Id == id) return row;
            if (FindItem(row.Children, id) is { } found) return found;
        }
        return null;
    }

    private static TreeViewItemViewModel? ParentOf(IEnumerable<TreeViewItemViewModel> rows, TreeViewItemViewModel item)
    {
        foreach (var row in rows)
        {
            if (row.Children.Contains(item)) return row;
            if (ParentOf(row.Children, item) is { } found) return found;
        }
        return null;
    }
}

public partial class TreeViewItemViewModel : ObservableObject
{
    [ObservableProperty]
    private string _label = "";

    [ObservableProperty]
    private string _description = "";

    [ObservableProperty]
    private string? _tooltip;

    [ObservableProperty]
    private string _iconKind = "F";

    [ObservableProperty]
    private bool _isExpanded;

    public string Id { get; init; } = "";

    public bool HasCommand { get; set; }

    public bool HasChildren { get; set; }

    /// <summary>Whether the rows under this one were asked for.</summary>
    public bool ChildrenLoaded { get; set; }

    public ObservableCollection<TreeViewItemViewModel> Children { get; } = new();

    public Action<TreeViewItemViewModel>? ExpandedChanged { get; set; }

    partial void OnIsExpandedChanged(bool value) => ExpandedChanged?.Invoke(this);

    public void TakeLookOf(TreeViewItemViewModel other)
    {
        Label = other.Label;
        Description = other.Description;
        Tooltip = other.Tooltip;
        IconKind = other.IconKind;
        HasCommand = other.HasCommand;
        HasChildren = other.HasChildren;
    }
}
