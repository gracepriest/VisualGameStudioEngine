using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using VisualGameStudio.Core.Abstractions.Services;

namespace VisualGameStudio.Shell.ViewModels.Dialogs;

/// <summary>A list an extension lets the user pick from, narrowed by typing.</summary>
public partial class ExtensionPickViewModel : ObservableObject
{
    private readonly ExtensionPick _pick;
    private readonly List<ExtensionPickRow> _all;

    [ObservableProperty]
    private string _filter = "";

    [ObservableProperty]
    private ExtensionPickRow? _selected;

    public ExtensionPickViewModel(ExtensionPick pick)
    {
        _pick = pick;
        _all = pick.Items.Select((item, index) => new ExtensionPickRow(item, index, pick.CanPickMany)).ToList();
        ShowMatches();
        Selected = Rows.FirstOrDefault(r => r.Item.Picked && !r.Item.IsSeparator) ?? Selected;
    }

    public string Title => _pick.Title.Length > 0 ? _pick.Title : "Select";

    public string PlaceHolder => _pick.PlaceHolder;

    public bool CanPickMany => _pick.CanPickMany;

    public ObservableCollection<ExtensionPickRow> Rows { get; } = new();

    /// <summary>The places of what is picked, in the list's own order. Null when nothing can be answered yet.</summary>
    public IReadOnlyList<int>? Answer() =>
        CanPickMany ? _all.Where(r => r.IsChecked).Select(r => r.Index).ToList()
        : Selected is { Item.IsSeparator: false } row ? new[] { row.Index }
        : null;

    /// <summary>Moves the selection, stepping over the separators.</summary>
    public void Move(int step)
    {
        var at = Selected == null ? -1 : Rows.IndexOf(Selected);
        for (var next = at + step; next >= 0 && next < Rows.Count; next += step)
        {
            if (Rows[next].Item.IsSeparator) continue;
            Selected = Rows[next];
            return;
        }
    }

    partial void OnFilterChanged(string value) => ShowMatches();

    private void ShowMatches()
    {
        Rows.Clear();
        foreach (var row in _all.Where(Matches)) Rows.Add(row);
        Selected = Rows.FirstOrDefault(r => !r.Item.IsSeparator);
    }

    private bool Matches(ExtensionPickRow row)
    {
        if (Filter.Length == 0) return true;
        if (row.Item.IsSeparator) return false;
        bool Has(string text) => text.Contains(Filter, StringComparison.CurrentCultureIgnoreCase);
        return Has(row.Item.Label)
               || (_pick.MatchOnDescription && Has(row.Item.Description))
               || (_pick.MatchOnDetail && Has(row.Item.Detail));
    }
}

public partial class ExtensionPickRow : ObservableObject
{
    [ObservableProperty]
    private bool _isChecked;

    public ExtensionPickRow(ExtensionPickItem item, int index, bool canCheck)
    {
        Item = item;
        Index = index;
        CanCheck = canCheck && !item.IsSeparator;
        _isChecked = CanCheck && item.Picked;
        Label = ExtensionText.WithoutIcons(item.Label);
        Description = ExtensionText.WithoutIcons(item.Description);
        Detail = ExtensionText.WithoutIcons(item.Detail);
    }

    public ExtensionPickItem Item { get; }
    public int Index { get; }
    public bool CanCheck { get; }
    public string Label { get; }
    public string Description { get; }
    public string Detail { get; }
}

public static class ExtensionText
{
    /// <summary>Takes out <c>$(name)</c>, which is a picture in VS Code's icon font. The IDE does not have that font.</summary>
    public static string WithoutIcons(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"\$\([a-zA-Z0-9~-]+\)\s?", "").Trim();
}

/// <summary>A line of text an extension asks for.</summary>
public partial class ExtensionInputViewModel : ObservableObject
{
    private readonly ExtensionInput _input;
    private readonly Func<string, Task<string?>> _validate;
    private int _checks;

    [ObservableProperty]
    private string _value;

    /// <summary>What is wrong with the text, or null.</summary>
    [ObservableProperty]
    private string? _problem;

    public ExtensionInputViewModel(ExtensionInput input, Func<string, Task<string?>> validate)
    {
        _input = input;
        _validate = validate;
        _value = input.Value;
        _ = CheckAsync();
    }

    public string Title => _input.Title.Length > 0 ? _input.Title : "Input";
    public string Prompt => _input.Prompt;
    public string PlaceHolder => _input.PlaceHolder;
    public char PasswordChar => _input.Password ? '*' : '\0';

    partial void OnValueChanged(string value) => _ = CheckAsync();

    /// <summary>Asks the extension about the text. True when it will do.</summary>
    public async Task<bool> CheckAsync()
    {
        var check = ++_checks;
        string? problem;
        try { problem = await _validate(Value); }
        catch (Exception ex) { problem = $"The extension could not check this: {ex.Message}"; }

        if (check != _checks) return false; // typed on in the meantime: this answer is about an older text
        Problem = string.IsNullOrEmpty(problem) ? null : problem;
        return Problem == null;
    }
}
