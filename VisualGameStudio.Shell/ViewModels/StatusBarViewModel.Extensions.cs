using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Shell.ViewModels.Dialogs;

namespace VisualGameStudio.Shell.ViewModels;

/// <summary>What an extension put in the status bar.</summary>
public sealed record StatusBarExtensionItem(string Id, string Text, string? Tooltip, bool HasCommand, int Priority);

public partial class StatusBarViewModel
{
    public ObservableCollection<StatusBarExtensionItem> ExtensionItemsLeft { get; } = new();

    public ObservableCollection<StatusBarExtensionItem> ExtensionItemsRight { get; } = new();

    public event EventHandler<string>? ExtensionItemClicked;

    [RelayCommand]
    private void RunExtensionItem(string id) => ExtensionItemClicked?.Invoke(this, id);

    public void SetExtensionItem(ExtensionStatusBarItem item)
    {
        RemoveExtensionItem(item.Id);
        var shown = new StatusBarExtensionItem(
            item.Id, ExtensionText.WithoutIcons(item.Text), item.Tooltip, item.HasCommand, item.Priority);

        // As in VS Code, a higher priority is further to the left on either side.
        var side = item.OnRight ? ExtensionItemsRight : ExtensionItemsLeft;
        var place = side.TakeWhile(other => other.Priority >= item.Priority).Count();
        side.Insert(place, shown);
    }

    public void RemoveExtensionItem(string id)
    {
        foreach (var side in new[] { ExtensionItemsLeft, ExtensionItemsRight })
        {
            if (side.FirstOrDefault(i => i.Id == id) is { } item) side.Remove(item);
        }
    }

    public void ClearExtensionItems()
    {
        ExtensionItemsLeft.Clear();
        ExtensionItemsRight.Clear();
    }
}
