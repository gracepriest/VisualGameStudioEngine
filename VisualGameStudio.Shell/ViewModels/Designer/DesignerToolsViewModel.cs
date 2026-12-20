using System;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using VisualGameStudio.Shell.ViewModels.Documents;

namespace VisualGameStudio.Shell.ViewModels.Designer;

/// <summary>
/// What the docked Toolbox and Properties windows show: the ACTIVE form's own toolbox and property grid (plan Task 4.3).
/// ⛔ It holds no selection and no copy of anything: the windows bind straight to <see cref="Form"/>'s view models, so the
/// document's one selection store drives the canvas, the tray and the docked grid alike (spec §5.4; CLAUDE.md records
/// what two stores did).
/// </summary>
public sealed partial class DesignerToolsViewModel : ObservableObject
{
    private readonly Func<object?> _activeDocument;
    private CodeEditorDocumentViewModel? _watched;

    /// <param name="activeDocument">The document in the active editor group, as the dock answers it.</param>
    public DesignerToolsViewModel(Func<object?> activeDocument) => _activeDocument = activeDocument;

    /// <summary>The active document when it is a form in Design view; otherwise null, never the last one shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasForm))]
    private CodeEditorDocumentViewModel? _form;

    public bool HasForm => Form != null;

    /// <summary>Asks the dock again which document is active. Called whenever the active or focused tab changes.</summary>
    public void Refresh()
    {
        var active = _activeDocument() as CodeEditorDocumentViewModel;
        if (!ReferenceEquals(active, _watched))
        {
            if (_watched != null) _watched.PropertyChanged -= OnWatchedChanged;
            _watched = active;
            if (_watched != null) _watched.PropertyChanged += OnWatchedChanged;
        }
        Form = Shows(active) ? active : null;
    }

    private static bool Shows(CodeEditorDocumentViewModel? document) =>
        document is { IsFormDocument: true, IsDesignMode: true, DesignDocument: not null };

    private void OnWatchedChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CodeEditorDocumentViewModel.IsDesignMode) or nameof(CodeEditorDocumentViewModel.DesignDocument)
            or null or "")
            Form = Shows(_watched) ? _watched : null;
    }
}

/// <summary>
/// Which docked designer windows are on screen. While one is, the form designer hides its own column of the same thing,
/// so a form never shows two toolboxes. A window counts from the moment its view is in the visual tree: a Dock tab that
/// is not the selected one has no view, and the form's own column comes back.
/// </summary>
public static class DesignerDocking
{
    private static int _toolbox;
    private static int _properties;

    public static bool ToolboxShown => _toolbox > 0;
    public static bool PropertiesShown => _properties > 0;

    public static event EventHandler? Changed;

    /// <summary>Marks a docked window as on screen until the returned token is disposed.</summary>
    public static IDisposable Show(bool toolbox)
    {
        Adjust(toolbox, +1);
        return new Token(toolbox);
    }

    private static void Adjust(bool toolbox, int by)
    {
        if (toolbox) _toolbox += by; else _properties += by;
        Changed?.Invoke(null, EventArgs.Empty);
    }

    private sealed class Token : IDisposable
    {
        private readonly bool _toolbox;
        private bool _disposed;
        public Token(bool toolbox) => _toolbox = toolbox;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Adjust(_toolbox, -1);
        }
    }
}
