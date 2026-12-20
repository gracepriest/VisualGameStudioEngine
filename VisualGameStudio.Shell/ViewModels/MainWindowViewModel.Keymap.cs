using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Shell.Services;

namespace VisualGameStudio.Shell.ViewModels;

/// <summary>
/// The keymap (plan Phase 6): which keys the IDE answers to. The window builds its keys from
/// <see cref="ActiveKeymap"/> and rebuilds them when it changes; this side only follows <c>workbench.keymap</c>.
/// </summary>
public partial class MainWindowViewModel
{
    /// <summary>The keymap in force. Follows <c>workbench.keymap</c> live.</summary>
    [ObservableProperty]
    private KeymapKind _activeKeymap = KeymapKind.VSCode;

    /// <summary>Names the keymap's consumer for the settings contract test, without building this (heavy) view model.</summary>
    public static void RegisterKeymapSettingsConsumer() =>
        SettingsConsumerRegistry.RegisterConsumer(Keymaps.SettingKey,
            "MainWindowViewModel.ActiveKeymap → MainWindow key bindings, chords and menu hints (KeymapBinder)");

    private void InitializeKeymap()
    {
        RegisterKeymapSettingsConsumer();
        if (_settingsService == null) return;
        ActiveKeymap = Keymaps.Parse(_settingsService.Get(Keymaps.SettingKey, "vscode", SettingsScope.User));
        _settingsService.SettingChanged += OnKeymapSettingChanged;
    }

    private void OnKeymapSettingChanged(object? sender, SettingChangedEventArgs e)
    {
        if (e.Key != Keymaps.SettingKey || _settingsService == null) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            ActiveKeymap = Keymaps.Parse(_settingsService.Get(Keymaps.SettingKey, "vscode", SettingsScope.User)));
    }

    /// <summary>
    /// Once, on the first start with Phase 6 (plan Task 6.3): say that the keys now follow VS Code and how to get the old
    /// ones back. Remembered in user settings, so it is said once whatever happens next. Someone who has already picked
    /// the original keys has nothing to be told.
    /// </summary>
    public void ShowKeymapNoticeOnce()
    {
        if (_settingsService == null || _settingsService.Get(Keymaps.NoticeShownKey, false, SettingsScope.User)) return;
        _settingsService.Set(Keymaps.NoticeShownKey, true, SettingsScope.User);
        if (ActiveKeymap != KeymapKind.VSCode) return;

        ShowNotification(
            "Keyboard shortcuts now follow VS Code (F1 is the Command Palette, F2 is Rename, Ctrl+K Ctrl+S lists every key). "
            + "To get the old keys back, set Keyboard Shortcuts to \"original\" in Settings > Workbench.",
            "info",
            new List<NotificationAction>
            {
                new("Use the original keys", () => _settingsService.Set(Keymaps.SettingKey, "original", SettingsScope.User)),
                new("Show all keys", () => ShowKeyboardShortcutsCommand.Execute(null)),
            },
            autoDismiss: false);
    }
}
