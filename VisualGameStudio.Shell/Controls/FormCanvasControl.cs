using System.Globalization;
using System.Security.Cryptography;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using BasicLang.Forms;
using VisualGameStudio.Shell.ViewModels.Designer;

namespace VisualGameStudio.Shell.Controls;

/// <summary>
/// The designer canvas: a <b>schematic</b> of a form document, drawn directly.
///
/// <para>⛔ A schematic, not a preview — and the spec says so (D-WYSIWYG): the IDE has no browser
/// and no WinForms surface, so nothing here can show what the running program looks like. F5 to the
/// real target is the renderer. Drawing rectangles that merely suggest a preview would be worse
/// than drawing obvious boxes, because the user would trust it.</para>
///
/// <para>⛔ Lives in <c>VisualGameStudio.Shell</c>, not <c>VisualGameStudio.Editor</c>, which has no
/// reference to <c>BasicLang/Forms/</c> and so cannot see a <see cref="FormDocument"/> at all.</para>
///
/// <para>⛔ <b>This used to say "not visually verified — what the canvas LOOKS like is checked by
/// running the IDE and nothing else". That is no longer true, and believing it cost real defects.</b>
/// <c>Avalonia.Headless</c> + <c>Avalonia.Skia</c> drive this control and render real pixels:
/// <c>FormCanvasRenderTests</c> renders every catalog kind and hashes the frames. It was written
/// after the canvas was found drawing all ten kinds as one identical grey box — invisible to every
/// existing test, because they all asked about geometry and hit-testing, never about what was
/// DRAWN. <see cref="FormCanvasTransform"/> remains separately covered, since a drift there has no
/// visual symptom at all.</para>
/// </summary>
public partial class FormCanvasControl : Control
{
    public static readonly StyledProperty<FormDocument?> DocumentProperty =
        AvaloniaProperty.Register<FormCanvasControl, FormDocument?>(nameof(Document));

    public static readonly StyledProperty<FormControl?> SelectedControlProperty =
        AvaloniaProperty.Register<FormCanvasControl, FormControl?>(
            nameof(SelectedControl), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    /// <summary>
    /// Bumped by the host whenever the MODEL changed without the document reference changing.
    ///
    /// <para>⛔⛔ Without this the canvas never redraws after a property-grid edit. The grid
    /// mutates <c>FormControl.Properties</c> IN PLACE — deliberately, so the canvas, the grid and
    /// the writer all share one object graph — so <see cref="DocumentProperty"/> still holds the
    /// same reference, <c>AffectsRender</c> sees no change, and nothing invalidates. The user
    /// types a new caption, the document and the file both update, and the box on the canvas keeps
    /// the old text. Handing the canvas a fresh copy instead would fix the paint and break the
    /// selection, which is the trade the shared graph exists to avoid.</para>
    /// </summary>
    public static readonly StyledProperty<int> ModelRevisionProperty =
        AvaloniaProperty.Register<FormCanvasControl, int>(nameof(ModelRevision));

    /// <summary>
    /// Invoked with a <see cref="FormControlDropRequest"/> when a toolbox control is dropped.
    ///
    /// <para>⛔ A COMMAND, not an event, and that is deliberate. This control's contract is "state
    /// arrives through styled properties, redraws come from AffectsRender, input comes from an
    /// override" — precisely so it holds nothing that needs tearing down when Dock re-attaches the
    /// same instance on a tab drag or a panel maximize. A C# event here would need the host to
    /// subscribe, and the host has no single place to unsubscribe; the symptom of getting that
    /// wrong is one extra handler per re-dock, so a single drop eventually places two or three
    /// controls. A bound command has no such lifetime.</para>
    /// </summary>
    public static readonly StyledProperty<ICommand?> DropCommandProperty =
        AvaloniaProperty.Register<FormCanvasControl, ICommand?>(nameof(DropCommand));

    /// <summary>
    /// Invoked ONCE when a move or resize drag ends, so the host writes the document.
    ///
    /// <para>⛔⛔ Once, on RELEASE — not per pointer-move. A commit per move would run the
    /// structure-preserving writer, re-serialize the document and reset the editor's text on every
    /// mouse event: dozens of writes per drag, dozens of undo entries to get back one nudge, and
    /// the text of the file changing under the user's own Code view while they are still holding
    /// the button down. The model is mutated live so the canvas repaints; only the FILE waits.</para>
    /// </summary>
    public static readonly StyledProperty<ICommand?> CommitGeometryCommandProperty =
        AvaloniaProperty.Register<FormCanvasControl, ICommand?>(nameof(CommitGeometryCommand));

    /// <summary>
    /// The drag payload a toolbox item carries: the catalog kind, as a string.
    ///
    /// <para>⚠ A private format rather than <c>DataFormats.Text</c>. Dragging text out of the
    /// editor — or in from another application — would otherwise look exactly like a toolbox drag,
    /// and dropping a paragraph of prose on the form would place a control named after its first
    /// word, or refuse with a message about a control kind the user never mentioned.</para>
    /// </summary>
    public const string ControlKindFormat = "vgs/form-control-kind";

    /// <summary>Beside <see cref="ControlKindFormat"/> on a NewCOM toolbox drag: the installed control's clsid.</summary>
    public const string NewComClsidFormat = "vgs/newcom-clsid";

    static FormCanvasControl()
    {
        // Re-draw when what is drawn changes. Without this the canvas keeps showing the previous
        // document after a switch, which reads as "the designer opened the wrong file".
        AffectsRender<FormCanvasControl>(
            DocumentProperty, SelectedControlProperty, ModelRevisionProperty, TypeHereHostProperty,
            EditingItemProperty);
    }

    public FormDocument? Document
    {
        get => GetValue(DocumentProperty);
        set => SetValue(DocumentProperty, value);
    }

    public FormControl? SelectedControl
    {
        get => GetValue(SelectedControlProperty);
        set => SetValue(SelectedControlProperty, value);
    }

    public int ModelRevision
    {
        get => GetValue(ModelRevisionProperty);
        set => SetValue(ModelRevisionProperty, value);
    }

    public ICommand? DropCommand
    {
        get => GetValue(DropCommandProperty);
        set => SetValue(DropCommandProperty, value);
    }

    public ICommand? CommitGeometryCommand
    {
        get => GetValue(CommitGeometryCommandProperty);
        set => SetValue(CommitGeometryCommandProperty, value);
    }

    /// <summary>
    /// Invoked when Delete is pressed with a control selected.
    ///
    /// <para>⛔ A command rather than the canvas removing the control itself. Deleting changes the
    /// document's SHAPE, not just a geometry field: the selection has to be cleared, the designer
    /// region regenerated and the file written. The canvas mutates geometry in place because the
    /// host owns the same object graph; it does not get to restructure it.</para>
    /// </summary>
    public static readonly StyledProperty<ICommand?> DeleteCommandProperty =
        AvaloniaProperty.Register<FormCanvasControl, ICommand?>(nameof(DeleteCommand));

    public ICommand? DeleteCommand
    {
        get => GetValue(DeleteCommandProperty);
        set => SetValue(DeleteCommandProperty, value);
    }

    /// <summary>
    /// Invoked when a control is double-clicked, with that control as the parameter — VS's "open my
    /// handler" gesture (Task 22).
    ///
    /// <para>⛔ A command, for the same reason as <see cref="DeleteCommand"/>, only more so.
    /// Answering this gesture writes a SECOND file (the user's <c>.bas</c>), opens a document and
    /// moves a caret. None of that belongs to a drawing surface; the canvas reports the gesture and
    /// which control it landed on, and the host decides what it means.</para>
    ///
    /// <para>⚠ The parameter is the control, never null-meaning-"use the selection". A double-click
    /// on the form's background is not a gesture on a control, and passing the previous selection
    /// would open a handler for something the user was not pointing at.</para>
    /// </summary>
    public static readonly StyledProperty<ICommand?> ActivateControlCommandProperty =
        AvaloniaProperty.Register<FormCanvasControl, ICommand?>(nameof(ActivateControlCommand));

    public ICommand? ActivateControlCommand
    {
        get => GetValue(ActivateControlCommandProperty);
        set => SetValue(ActivateControlCommandProperty, value);
    }

    /// <summary>
    /// Slice 5 D-9: invoked (no parameter) when the FORM's own surface is double-clicked — no control under the point, the
    /// point inside <see cref="FormCanvasTransform.SurfaceRect"/> — VS's "open the form's Load". ⛔ The grey canvas OUTSIDE
    /// the form also hit-tests no control and must still do nothing. <see cref="ActivateControlCommand"/> keeps its
    /// meaning (a control, never null).
    /// </summary>
    public static readonly StyledProperty<ICommand?> ActivateFormCommandProperty =
        AvaloniaProperty.Register<FormCanvasControl, ICommand?>(nameof(ActivateFormCommand));

    public ICommand? ActivateFormCommand
    {
        get => GetValue(ActivateFormCommandProperty);
        set => SetValue(ActivateFormCommandProperty, value);
    }

    /// <summary>
    /// The multi-selection (Task 20). <see cref="SelectedControl"/> remains its PRIMARY.
    ///
    /// <para>⚠ Owned by the HOST, not by the canvas, because the align, size, z-order and clipboard
    /// commands all operate on it and they live on the view model. The canvas is what mutates it —
    /// clicks and the rubber band are gestures — but it is not what it belongs to.</para>
    ///
    /// <para>⛔ This is the one external object the canvas subscribes to, so it is also the one it
    /// has to UNSUBSCRIBE from: <see cref="OnPropertyChanged"/> detaches the old selection when the
    /// property changes. Without that, re-docking or switching documents leaves a handler per past
    /// selection alive and every repaint fires all of them.</para>
    /// </summary>
    public static readonly StyledProperty<FormSelection?> SelectionProperty =
        AvaloniaProperty.Register<FormCanvasControl, FormSelection?>(nameof(Selection));

    public FormSelection? Selection
    {
        get => GetValue(SelectionProperty);
        set => SetValue(SelectionProperty, value);
    }

    /// <summary>Ctrl+C, Ctrl+X, Ctrl+V. Commands for the same reason <see cref="DeleteCommand"/> is.</summary>
    public static readonly StyledProperty<ICommand?> CopyCommandProperty =
        AvaloniaProperty.Register<FormCanvasControl, ICommand?>(nameof(CopyCommand));

    public static readonly StyledProperty<ICommand?> CutCommandProperty =
        AvaloniaProperty.Register<FormCanvasControl, ICommand?>(nameof(CutCommand));

    public static readonly StyledProperty<ICommand?> PasteCommandProperty =
        AvaloniaProperty.Register<FormCanvasControl, ICommand?>(nameof(PasteCommand));

    public ICommand? CopyCommand
    {
        get => GetValue(CopyCommandProperty);
        set => SetValue(CopyCommandProperty, value);
    }

    public ICommand? CutCommand
    {
        get => GetValue(CutCommandProperty);
        set => SetValue(CutCommandProperty, value);
    }

    public ICommand? PasteCommand
    {
        get => GetValue(PasteCommandProperty);
        set => SetValue(PasteCommandProperty, value);
    }

    /// <summary>
    /// Task 21 (commit 24d). The host whose Type Here slot is currently being edited: the canvas
    /// highlights that slot and reports its rectangle through <see cref="TypeHereBounds"/>.
    ///
    /// <para>⛔ In <c>AffectsRender</c> because it is an INPUT to drawing — and it is the ONLY thing
    /// that changes on the real gesture. A slot exists only for the selected strip, so by the time
    /// the host begins editing it is ALREADY the selection: neither <c>Document</c> nor
    /// <c>SelectedControl</c> changes, nothing else invalidates, and without this registration no
    /// render would run — leaving <see cref="TypeHereBounds"/> at its previous value and the overlay
    /// editor over the wrong rectangle, or over none at all.</para>
    ///
    /// <para>⚠ Matched by REFERENCE against a slot entry's <c>Host</c>, never against its
    /// <c>Control</c> — a slot entry's Control is always null. See the predicate in <c>Render</c>.</para>
    /// </summary>
    public static readonly StyledProperty<FormControl?> TypeHereHostProperty =
        AvaloniaProperty.Register<FormCanvasControl, FormControl?>(nameof(TypeHereHost));

    public FormControl? TypeHereHost
    {
        get => GetValue(TypeHereHostProperty);
        set => SetValue(TypeHereHostProperty, value);
    }

    /// <summary>
    /// Task 21 (commit 24d). An OUTPUT, not an input: the CANVAS rectangle of the Type Here slot
    /// <see cref="TypeHereHost"/> names, so a bound overlay control can be positioned exactly over
    /// it, and <c>default</c> when no such slot is on screen. Correct after every render; normally
    /// already correct before one, because each input republishes it as it changes.
    ///
    /// <para>⛔⛔ Never CHANGED from inside <c>Render</c> — its subscriber lays out a TextBox, and a
    /// layout invalidation during the render pass throws inside the binding, where it is swallowed
    /// (the owner's "typed NOT in the Type Here"). See <c>PublishTypeHereBoundsFromRender</c>. And
    /// deliberately NOT in <c>AffectsRender</c>: it is an output of the same walk Render does.</para>
    ///
    /// <para>⚠ Canvas pixels, not form units. The overlay is a sibling of this control in the visual
    /// tree, so it is positioned in the same space this control is drawn in — a rectangle in form
    /// units would be right at 1:1 zoom and wrong at every other, which is the class of bug that
    /// only appears on someone else's monitor.</para>
    /// </summary>
    public static readonly StyledProperty<Rect> TypeHereBoundsProperty =
        AvaloniaProperty.Register<FormCanvasControl, Rect>(nameof(TypeHereBounds));

    public Rect TypeHereBounds
    {
        get => GetValue(TypeHereBoundsProperty);
        set => SetValue(TypeHereBoundsProperty, value);
    }

    /// <summary>
    /// Task 21 (commit 24d). Invoked with the HOST when a left press lands on that host's Type Here
    /// slot — the gesture that turns the slot into an editor.
    ///
    /// <para>⛔ A command, for <see cref="DeleteCommand"/>'s reason: answering this opens a text
    /// editor over the canvas, moves focus and eventually restructures the document. The canvas
    /// reports which host was pointed at; the host decides what that means.</para>
    ///
    /// <para>⚠ The press check that fires it runs BEFORE the handle test in
    /// <see cref="OnPointerPressed"/> — see the comment at that site for why the ordering is
    /// load-bearing in two different ways.</para>
    /// </summary>
    public static readonly StyledProperty<ICommand?> BeginTypeHereCommandProperty =
        AvaloniaProperty.Register<FormCanvasControl, ICommand?>(nameof(BeginTypeHereCommand));

    public ICommand? BeginTypeHereCommand
    {
        get => GetValue(BeginTypeHereCommandProperty);
        set => SetValue(BeginTypeHereCommandProperty, value);
    }

    /// <summary>
    /// "Can't edit a menu item once it is entered" (owner's report, 2026-09-23). Invoked with an
    /// EXISTING item when the user's rename gesture lands on it — a SECOND single click on a cell
    /// that is already the selection, or F2 with an item selected — as opposed to
    /// <see cref="BeginTypeHereCommand"/>, which is the Type Here SLOT's "create a new item" press.
    /// Offered only for an item <see cref="FormCanvasTransform.IsRenamableItem"/> accepts (never a
    /// separator). See <see cref="OfferRename"/> for how it stays apart from a double-click.
    /// </summary>
    public static readonly StyledProperty<ICommand?> EditItemCommandProperty =
        AvaloniaProperty.Register<FormCanvasControl, ICommand?>(nameof(EditItemCommand));

    public ICommand? EditItemCommand
    {
        get => GetValue(EditItemCommandProperty);
        set => SetValue(EditItemCommandProperty, value);
    }

    /// <summary>
    /// The item currently being RENAMED in place (bound to <c>StripEditor.EditTarget</c>), or null.
    ///
    /// <para>An INPUT to drawing (in <c>AffectsRender</c>): while it is set, <see cref="TypeHereBounds"/>
    /// publishes the ITEM's OWN cell (<see cref="FormCanvasTransform.EditBoxBounds"/>) and no Type
    /// Here slot is highlighted — in rename mode <see cref="TypeHereHost"/> is the item too, and its
    /// open dropdown's slot is hosted by it.</para>
    ///
    /// <para>⚠ TwoWay BY DEFAULT, like a selection: the canvas writes it when it offers a rename and
    /// CLEARS it when the second press of a double-click arrives, and the view model's
    /// <c>OnEditTargetChanged</c> closes the editor on that withdrawal. The AXAML binding carries no
    /// <c>Mode</c>, so the mode lives here.</para>
    /// </summary>
    public static readonly StyledProperty<FormControl?> EditingItemProperty =
        AvaloniaProperty.Register<FormCanvasControl, FormControl?>(
            nameof(EditingItem), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public FormControl? EditingItem
    {
        get => GetValue(EditingItemProperty);
        set => SetValue(EditingItemProperty, value);
    }

    /// <summary>
    /// The item the user's PREVIOUS primary press on this canvas landed on and left as the sole
    /// selection — the only thing that arms VS's "click again to rename" (owner's report,
    /// 2026-09-24: "not able to edit an existing item at all").
    ///
    /// <para>⛔⛔ <c>ReferenceEquals(hit, SelectedControl)</c> alone is NOT the rule. A Type Here
    /// commit selects the item it just created, through the view model's one selection store and
    /// the TwoWay <c>SelectedControl</c> binding, before the user has clicked it at all — so the
    /// user's FIRST physical click on it looked like a second one, opened the rename silently, and
    /// the user's next click closed it again. Selection that arrives by ANY route other than a
    /// press here (Type Here commit, property grid, undo, tray, keyboard, a document switch) must
    /// never arm a rename, so <see cref="OnPropertyChanged"/> disarms on every
    /// <see cref="SelectedControl"/> change that <see cref="OnPointerPressed"/> did not make, and
    /// every press consumes the armed state before deciding anything.</para>
    ///
    /// <para>F2 does not read this: it is an explicit request, not an inference from clicks.</para>
    /// </summary>
    private FormControl? _renameArmedFor;

    /// <summary>True only while <see cref="OnPointerPressed"/> itself is changing the selection, so
    /// that change — and only that change — does not disarm <see cref="_renameArmedFor"/>.</summary>
    private bool _pressIsSelecting;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        // See _renameArmedFor: a selection this canvas's own press did not make never arms a rename.
        if ((change.Property == SelectedControlProperty && !_pressIsSelecting) ||
            change.Property == DocumentProperty ||
            change.Property == SelectionProperty)
        {
            _renameArmedFor = null;
        }

        // Every input to TypeHereBounds — the AffectsRender list above plus the size Fit reads —
        // republishes it HERE, outside the render pass. See PublishTypeHereBoundsFromRender.
        if (change.Property == DocumentProperty ||
            change.Property == SelectedControlProperty ||
            change.Property == ModelRevisionProperty ||
            change.Property == TypeHereHostProperty ||
            change.Property == EditingItemProperty ||
            change.Property == BoundsProperty)
        {
            RefreshTypeHereBounds();
        }

        if (change.Property != SelectionProperty)
        {
            return;
        }

        if (change.OldValue is FormSelection old)
        {
            old.Changed -= OnSelectionChanged;
        }

        if (change.NewValue is FormSelection next)
        {
            next.Changed += OnSelectionChanged;
        }

        InvalidateVisual();
    }

    private void OnSelectionChanged(object? sender, EventArgs e)
    {
        // The primary is what the property grid shows, so it follows the selection rather than being
        // set separately at every call site.
        SelectedControl = Selection?.Primary;
        InvalidateVisual();
    }

    /// <summary>
    /// Everything currently selected — the multi-selection when there is one, otherwise just the
    /// primary, so a canvas with no host-supplied <see cref="Selection"/> still behaves.
    /// </summary>
    private IReadOnlyList<FormControl> SelectedSet =>
        Selection is { IsEmpty: false } selection
            ? selection.Controls
            : SelectedControl is { } single
                ? new[] { single }
                : Array.Empty<FormControl>();

    public FormCanvasControl()
    {
        // ⚠ These two handlers are on THIS control's own attached routed events — they live and die
        // with the instance and are not the external subscription the note below warns about. The
        // canvas still holds no handler on anything it does not own.
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);

        // ⚠ Gestures.DoubleTappedEvent rather than an OnDoubleTapped override: Control does not
        // offer one, and the gesture is raised by the recognizer, not by the pointer events above.
        AddHandler(Gestures.DoubleTappedEvent, OnCanvasDoubleTapped);

        // ⛔ Focusable so the design view's Ctrl+Z reaches it. A Control is not focusable by
        // default, so without this the keyboard focus stays on the code editor UNDERNEATH the
        // design overlay: Ctrl+Z would run the EDITOR's undo, which now shares this document's
        // undo stack, so the text would rewind correctly and the canvas would keep drawing the
        // control where it used to be.
        Focusable = true;

        // ⛔⛔ F2 is a KEY BINDING on this control, not an OnKeyDown arm — measured against
        // Avalonia 11.3.13's KeyboardDevice.ProcessRawEvent: on KeyDown it walks the KeyBindings of
        // the focused element and then every VISUAL ANCESTOR up to the window, nearest first, and
        // only THEN raises KeyDownEvent — already Handled if any binding's command ran. So
        // MainWindow's own <KeyBinding Gesture="F2" Command="{Binding NextBookmarkCommand}"/> ran
        // and consumed F2 before this control's OnKeyDown (or even a Tunnel handler, which could
        // only observe a key the window had already acted on) ever saw it. A binding on the focused
        // element itself is the one thing tried before the window's. Its CanExecute is the whole
        // "does the designer want this F2" test: false leaves the key unhandled, so the walk goes
        // on to the window and F2 is Next Bookmark again. SolutionExplorerView coexists with the
        // same window binding the same way.
        KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.F2),
            Command = new RenameOnF2Command(this)
        });
    }

    /// <summary>
    /// F2's command: rename the selected item in place, the keyboard half of VS's rename gesture —
    /// the second click's equivalent.
    ///
    /// <para>⛔ <see cref="CanExecute"/> must be exactly "F2 would open a rename", never looser:
    /// <see cref="KeyBinding.TryHandle"/> marks the key Handled whenever it is true, and a handled
    /// F2 never reaches the window's Next Bookmark binding.</para>
    /// </summary>
    private sealed class RenameOnF2Command : ICommand
    {
        private readonly FormCanvasControl _canvas;

        public RenameOnF2Command(FormCanvasControl canvas) => _canvas = canvas;

        // KeyBinding asks CanExecute at the moment of the key press, so there is nothing to raise.
        public event EventHandler? CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object? parameter) =>
            _canvas.Document != null &&
            _canvas.SelectedControl is { } control &&
            FormCanvasTransform.IsRenamableItem(control) &&
            _canvas.EditItemCommand?.CanExecute(control) == true;

        public void Execute(object? parameter)
        {
            if (CanExecute(parameter))
            {
                _canvas.OfferRename(_canvas.SelectedControl!);
            }
        }
    }

    /// <summary>
    /// The one mapping, shared by <see cref="Render"/> and <see cref="OnPointerPressed"/>.
    ///
    /// <para>⛔⛔ Never re-derive this inline. <c>MinimapControl</c> hand-duplicates its own
    /// transform at three sites and the copies drifted; the symptom there — and here — is that the
    /// picture looks right and the clicks land somewhere else.</para>
    /// </summary>
    private FormCanvasTransform _transform = new();

    /// <summary>Where a rubber-band drag started, in CANVAS units, or null when none is running.</summary>
    private Point? _marqueeOrigin;

    private Point _marqueeCurrent;

    /// <summary>
    /// Every selected control's geometry as the drag began, keyed by control.
    ///
    /// <para>⛔ Re-derived from these and the TOTAL delta on every move, never nudged frame by
    /// frame — the same rule the single-control drag follows. Nudging compounds each clamp, so
    /// dragging a group into an edge and back leaves it displaced from the pointer by however much
    /// the edge held it.</para>
    /// </summary>
    private readonly Dictionary<FormControl, (int X, int Y, int Width, int Height)> _dragStarts = new();

    // ⛔ No _cachedBitmap / _bitmapDirty here, deliberately. MinimapControl carries both plus two
    // companions and caches NOTHING: the bitmap is never created and the dirty flag is never read.
    // Copying that pattern would import four dead fields and the appearance of an optimisation.

    // ==================================================================
    // Attach / detach — READ THIS BEFORE ADDING A SUBSCRIPTION
    // ==================================================================
    //
    // ⛔⛔ This control deliberately holds NO event subscriptions, timers or external handlers.
    // State arrives through styled properties, redraws come from AffectsRender, and input comes
    // from an override — none of which needs tearing down. So there is no OnAttachedToVisualTree
    // override here, because an empty one that calls an empty Subscribe() is the dead scaffolding
    // this file already refuses to copy from MinimapControl.
    //
    // ⛔ THE MOMENT YOU ADD ONE, add the guard with it: Dock re-attaches the SAME control instance
    // on a tab drag, a float/re-dock and a panel maximize (CodeEditorControl.axaml.cs:762-767), and
    // OnDetachedFromVisualTree is not guaranteed to have run in between. So attach must
    // DETACH FIRST — unsubscribe, then subscribe — and OnDetachedFromVisualTree must unsubscribe.
    // Without that you get one extra handler per gesture, and a single click eventually applies an
    // edit two or three times. The only visible symptom is an undo stack that needs several
    // presses to undo one action, which nobody reads as a subscription leak.

    // ==================================================================
    // Input
    // ==================================================================

    /// <summary>
    /// The keyboard half of the designer, which did not exist: a control could be dragged and could
    /// not be DELETED, and nothing could be nudged a pixel.
    ///
    /// <para>Visual Studio's bindings, because they are the ones in muscle memory: arrows move by
    /// one, <b>Ctrl</b>+arrows move by a grid step, <b>Shift</b>+arrows resize, Delete removes.</para>
    ///
    /// <para>⚠ Web controls are moved by CELL, so a one-pixel nudge means nothing to them — arrows
    /// step them a whole cell instead, and Shift does not resize what has no size of its own.</para>
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        var document = Document;
        if (document == null)
        {
            return;
        }

        // ⚠ Esc clears, and is handled even with nothing selected — otherwise the key falls through
        // to the editor underneath the design overlay, where it means something else entirely.
        if (e.Key == Key.Escape)
        {
            if (_marqueeOrigin != null)
            {
                _marqueeOrigin = null;
                InvalidateVisual();
            }
            else
            {
                Selection?.Clear();
                SelectedControl = null;
            }

            e.Handled = true;
            return;
        }

        // ⚠ Before the SelectedControl guard: PASTE is the one clipboard gesture that is meaningful
        // with nothing selected, and guarding it behind a selection would make Ctrl+V dead on an
        // empty form — exactly when someone is most likely to use it.
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            var clipboard = e.Key switch
            {
                Key.C => CopyCommand,
                Key.X => CutCommand,
                Key.V => PasteCommand,
                _ => null
            };

            if (clipboard?.CanExecute(null) == true)
            {
                clipboard.Execute(null);
                e.Handled = true;
                return;
            }
        }

        // Ctrl+A: every control on the form. The tray is a separate surface; components join the
        // selection through the tray itself.
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key == Key.A && Selection is { } selectAll)
        {
            selectAll.SetRange(document.AllControls().ToList());
            SelectedControl = selectAll.Primary;
            e.Handled = true;
            return;
        }

        if (SelectedControl is not { } control)
        {
            return;
        }

        // ⛔ F2 is NOT handled here — see RenameOnF2Command and the KeyBinding in the constructor.
        // A window-level F2 binding runs before OnKeyDown, so an arm here was dead in the IDE. An
        // F2 that reaches this point is one the designer declined; leave it unhandled.
        if (e.Key == Key.F2)
        {
            return;
        }

        if (e.Key == Key.Delete)
        {
            var command = DeleteCommand;
            if (command?.CanExecute(control) == true)
            {
                command.Execute(control);
                e.Handled = true;
            }

            return;
        }

        var (dx, dy) = e.Key switch
        {
            Key.Left => (-1, 0),
            Key.Right => (1, 0),
            Key.Up => (0, -1),
            Key.Down => (0, 1),
            _ => (0, 0)
        };

        if (dx == 0 && dy == 0)
        {
            return;
        }

        var resize = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var coarse = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var step = coarse ? (int)GridStep : 1;

        // ⛔ Slice 6 D-11 (VS): every TOP-LEVEL member of the selection moves (a child whose container is also selected
        // rides along with it — FormSelectionTopLevel, the helper Delete uses too), each parent-relative; a member with no
        // geometry (a strip, an item) is skipped by the switch, and a DOCKED pixel member by FormGeometryEdit's own guard —
        // the ONE docked rule (MoveTo/Resize refuse it), never a second copy here. ONE commit for the press, one undo step.
        var changed = false;
        foreach (var member in FormSelectionTopLevel.Of(document, SelectedSet))
        {
            switch (member.Geometry)
            {
                // One CELL per press; Shift does nothing, because a cell has no size of its own to grow.
                case GridGeometry grid when !resize:
                {
                    var col = Math.Max(0, grid.Col + dx);
                    var row = Math.Max(0, grid.Row + dy);
                    changed |= col != grid.Col || row != grid.Row;
                    grid.Col = col;
                    grid.Row = row;
                    break;
                }

                // ⚠ MoveTo, not MoveToForm. A nudge is parent-relative and must NOT re-parent: arrowing
                // a control one pixel past a Panel's edge should move it one pixel, not move it into
                // the Panel — a drag says where the pointer is, a keypress says how far.
                case PixelGeometry pixel:
                    changed |= resize
                        ? FormGeometryEdit.Resize(
                            document, member, FormResizeHandle.BottomRight, dx * step, dy * step)
                        : FormGeometryEdit.MoveTo(
                            document, member, pixel.X + (dx * step), pixel.Y + (dy * step));
                    break;
            }
        }

        if (changed)
        {
            InvalidateVisual();

            // ⚠ Committed per KEYPRESS, unlike a drag which commits once on release. A keypress is
            // already a discrete edit — there is no "still holding it" state to wait for, and not
            // committing would leave the file behind the canvas until the user happened to drag
            // something.
            var commit = CommitGeometryCommand;
            if (commit?.CanExecute(null) == true)
            {
                commit.Execute(null);
            }
        }

        e.Handled = true;
    }

    /// <summary>
    /// VS's most-used designer gesture: double-click a control, land in its handler.
    ///
    /// <para>⚠ Hit-tested afresh rather than trusting <see cref="SelectedControl"/>. The first click
    /// of the pair does set the selection, but a double-click that began on the background would
    /// otherwise open a handler for whatever was selected before — on a control the user is not even
    /// pointing at.</para>
    /// </summary>
    private void OnCanvasDoubleTapped(object? sender, TappedEventArgs e)
    {
        var document = Document;
        if (document == null)
        {
            return;
        }

        // ⚠ The CURRENT selection goes in, exactly as OnPointerPressed's hit test does: a dropdown
        // exists in the layout only for the selection that opened it, and the first click of the
        // pair is what opened it. Without it this can never find a nested item and "double-click a
        // menu item to reach its handler" is dead for everything except a top-level one.
        var point = e.GetPosition(this);
        var control = _transform.HitTest(document, point, SelectedControl);
        if (control == null)
        {
            // Slice 5 D-9: the form's surface opens the form's Load; the canvas outside it does nothing.
            if (FormCanvasTransform.SurfaceRect(document).Contains(_transform.ToForm(point)) &&
                ActivateFormCommand is { } formCommand && formCommand.CanExecute(null))
            {
                formCommand.Execute(null);
                e.Handled = true;
            }

            return;
        }

        SelectForGesture(control);

        // A double-click is its own gesture, not a selecting press: the click after it starts
        // afresh rather than reading as the "second click" of a rename.
        _renameArmedFor = null;

        // ⛔ The FIRST press of this pair landed on an already-selected item and offered a rename
        // (OfferRename). A double-click opens the handler and must not leave that edit open behind
        // it, so the rename is WITHDRAWN here — through the TwoWay binding, whose view-model side
        // closes the editor. (When the overlay has already covered the cell, the second press lands
        // on IT instead; FormTypeHereEditor forwards the double-click for the same reason.)
        if (EditingItem != null)
        {
            EditingItem = null;
        }

        var command = ActivateControlCommand;
        if (command?.CanExecute(control) == true)
        {
            command.Execute(control);
        }

        e.Handled = true;
    }

    /// <summary>
    /// Offers an in-place rename of <paramref name="item"/>: marks it <see cref="EditingItem"/> and
    /// runs <see cref="EditItemCommand"/>. Returns whether the command ran.
    ///
    /// <para>⛔ Keeping this apart from a DOUBLE-click: the rename is offered on the FIRST press of a
    /// pair (<c>ClickCount == 1</c> on an already-selected item) — immediately, not after a
    /// double-click-time delay, because a delay makes the gesture feel dead and cannot be driven by a
    /// synchronous test. The SECOND press of a double-click has <c>ClickCount == 2</c>, never offers
    /// a rename, and <c>OnCanvasDoubleTapped</c> WITHDRAWS the one the first press offered before it
    /// opens the handler. So a double-click always ends with the handler open and no edit.</para>
    ///
    /// <para>⚠ EditingItem is written BEFORE the command runs, through its TwoWay binding: the view
    /// model's <c>BeginEditItem</c> then finds its target already named, and withdraws it if it
    /// refuses. The canvas asks <see cref="FormCanvasTransform.IsRenamableItem"/> first, the same
    /// question the view model asks, so a refusal is not expected.</para>
    /// </summary>
    private bool OfferRename(FormControl item)
    {
        var command = EditItemCommand;
        if (command?.CanExecute(item) != true)
        {
            return false;
        }

        EditingItem = item;
        command.Execute(item);
        return true;
    }

    /// <summary>
    /// What a click does to the selection.
    ///
    /// <para>⛔ Clicking a control that is ALREADY part of a multi-selection must not collapse the
    /// selection to it — that is how a drag of three controls becomes a drag of one, and the user
    /// cannot move a group at all. It PROMOTES the control to primary instead and keeps the group
    /// (slice 6 D-13, VS).</para>
    /// </summary>
    private void ApplyClickSelection(FormControl? hit, bool add, bool toggle)
    {
        var selection = Selection;
        if (selection == null)
        {
            SelectedControl = hit;
            return;
        }

        if (hit == null)
        {
            selection.Clear();
            return;
        }

        if (toggle)
        {
            selection.Toggle(hit);
        }
        else if (add)
        {
            selection.Add(hit);
        }
        else if (!selection.Contains(hit))
        {
            selection.Set(hit);
        }
        else
        {
            // Already selected: keep the group, and make this the primary so align and size use the
            // control the user just pointed at — which is what VS does (slice 6 D-13). ⛔ No collapse on
            // release any more: VS keeps the group (click empty canvas or an unselected control to start
            // over), and a collapse would destroy the group between the two clicks of a double-click on a
            // member, before the double-tap could wire every member (D-8).
            selection.Promote(hit);
        }

        SelectedControl = selection.Primary;
    }

    /// <summary>
    /// What a right-click or a double-click does to the selection: it lands on <paramref name="hit"/>
    /// THROUGH the one selection store, exactly as a left click does via <see cref="ApplyClickSelection"/>.
    ///
    /// <para>⛔⛔ Never <c>SelectedControl = hit</c> alone. SelectedControl is TwoWay-bound to the
    /// property grid, so writing it without <see cref="Selection"/> made the grid show B while the
    /// store still held A — and Cut, Delete and Arrange, which read the store, acted on A (the defect
    /// CLAUDE.md's one-selection-store rule exists for).</para>
    ///
    /// <para>A control already in the selection keeps the group, as VS does for a right-click on one
    /// member of a multi-selection; empty background clears it, which puts the form in the grid.</para>
    /// </summary>
    private void SelectForGesture(FormControl? hit)
    {
        var selection = Selection;
        if (selection == null)
        {
            SelectedControl = hit;
            return;
        }

        if (hit == null)
        {
            selection.Clear();
        }
        else if (!selection.Contains(hit))
        {
            selection.Set(hit);
        }

        SelectedControl = selection.Primary;
    }

    private void BeginMarquee(Point point)
    {
        _marqueeOrigin = point;
        _marqueeCurrent = point;
        Focus();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        var document = Document;
        if (document == null)
        {
            return;
        }

        var point = e.GetPosition(this);

        // Take focus so the design view's key bindings (Ctrl+Z, Ctrl+Y) are on this element's
        // route rather than the hidden editor's.
        Focus();
        _dragGridPanel = null;
        _gridTrackPanel = null;
        _gridHeaderDragPanel = null;

        // ⛔ Every press CONSUMES the rename arming — a right press, a Type Here press, a handle or
        // grip press, a background press. Only the ordinary item press below re-arms it, so "the
        // PREVIOUS press landed on this item" is literally what the second-click test reads.
        var renameArmedFor = _renameArmedFor;
        _renameArmedFor = null;

        // ⚠ Left button only. Arming a drag on a right-click means the context menu gesture also
        // moves the control the user was about to right-click.
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            SelectForGesture(_transform.HitTest(document, point, SelectedControl));
            e.Handled = true;
            return;
        }

        // GridPanel track chrome is an overlay ON TOP of the cells. Test it before the Type Here
        // slot/control hit test so a boundary drag does not select the control underneath it.
        if (TryGridChromeAction(document, point, e))
        {
            e.Handled = true;
            return;
        }

        if (TryBeginGridTrackResize(document, point, e))
        {
            e.Handled = true;
            return;
        }

        // ⛔⛔ The Type Here slot FIRST — ahead of the handle test, the form grips, the ordinary hit
        // test and the marquee branch. Two separate ways a later check goes wrong, both silent:
        //
        // • This is STRICTER than the spec's "before the marquee branch", deliberately. A slot sits
        //   flush against the right edge of the last cell in its band, so when that cell is the
        //   SELECTION its right-hand handle straddles the shared edge and reaches HandleReach px
        //   INTO the slot. A handle test first would swallow a click 1–4 px inside the slot and arm
        //   a resize on a control that has no geometry to resize — the slot would be unreachable
        //   along the one edge the user aims at coming off the last menu.
        // • A late check fails in a way that looks like nothing at all. A BAND slot's rectangle lies
        //   entirely INSIDE the band, so HitTest resolves the point to the STRIP and the press is
        //   merely a selection: BeginTypeHereCommand never fires, nothing throws, and the whole
        //   symptom is that clicking "Type Here" selects the menu bar.
        var slotHost = _transform.TypeHereAt(document, point, SelectedControl);
        if (slotHost != null)
        {
            BeginTypeHereCommand?.Execute(slotHost);
            e.Handled = true;
            return;
        }

        // A handle of the CURRENT selection wins over what is underneath it. Handles straddle the
        // border, so the outer half of one sits over whatever is behind the control — hit-testing
        // first would make every handle on a control's outer edge unusable.
        var handle = HandleUnder(document, point);

        // ⚠ AFTER the control's handles, before selection. A control sitting against the form's
        // right edge puts its own grips on top of the form's; the control's win, because that is
        // what the user was looking at when they selected it. Pixel documents only
        // (`FormVocabulary.IsPixel` — a .blform or a Canvas page): a Grid/Flow page has no design size to drag.
        if (handle == FormResizeHandle.None && FormVocabulary.IsPixel(document))
        {
            var grip = FormGripAt(SurfaceCanvasRect(document), point);
            if (grip != FormResizeHandle.None)
            {
                _formGrip = grip;
                _dragOrigin = point;
                _formStart = (
                    (int)FormCanvasTransform.SurfaceSize(document).Width,
                    (int)FormCanvasTransform.SurfaceSize(document).Height);
                _dragChanged = false;
                e.Pointer.Capture(this);
                e.Handled = true;
                return;
            }
        }

        if (handle == FormResizeHandle.None)
        {
            // The SAME transform the last Render used, so selection cannot disagree with the
            // picture — and the SAME selection, so it cannot disagree with which dropdowns are
            // open either. Layout yields a dropdown's rows only for the selection that opened it,
            // so without SelectedControl here a press on a menu the canvas is plainly showing hits
            // NOTHING, starts a rubber band, and the empty-band release clears the selection
            // outright: the open menu vanishes as you click on it.
            var hit = _transform.HitTest(document, point, SelectedControl);
            var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            var extend = shift || ctrl;

            if (hit == null && !extend)
            {
                // ⚠ Empty background with no modifier starts a RUBBER BAND rather than clearing
                // immediately. Clearing happens on release if the band caught nothing, so a click
                // that turns out to be a drag does not flash the selection away first.
                BeginMarquee(point);
                e.Handled = true;
                return;
            }

            // VS's rename gesture: a SECOND single click on the item that is already the whole
            // selection. Decided BEFORE ApplyClickSelection, which is what makes the first click's
            // target the selection. ClickCount == 1 is what keeps it apart from a double-click —
            // see OfferRename.
            // ⛔⛔ AND the user's PREVIOUS press must have landed on this same item (renameArmedFor).
            // Being selected is not enough: a Type Here commit selects the new item before any
            // click, and without this the first click on it opened a rename — see _renameArmedFor.
            var secondClick = !extend && e.ClickCount == 1 && hit != null &&
                              ReferenceEquals(hit, renameArmedFor) &&
                              ReferenceEquals(hit, SelectedControl) &&
                              (Selection == null || Selection.Controls.Count <= 1) &&
                              FormCanvasTransform.IsRenamableItem(hit);

            _pressIsSelecting = true;
            try
            {
                ApplyClickSelection(hit, shift, ctrl);
            }
            finally
            {
                _pressIsSelecting = false;
            }

            var renameOffered = secondClick && OfferRename(hit!);

            // Arm the NEXT press: this one landed on an item and left it as the sole selection.
            // Checked AFTER OfferRename, so a view model that moved the selection in answer to it
            // (which disarms through OnPropertyChanged) is read as it now stands.
            // ⛔⛔ But NOT when this press OPENED a rename — like a double-click, a rename is its own
            // gesture and the click after it starts afresh. Armed, the first click after committing
            // a rename re-opened the rename box at once over the (still selected) item, the user's
            // intended second click then landed IN that box and dropped the caret mid-caption,
            // un-selecting the pre-filled text: "&Save" renamed to "&Sa&SaveAgainve". Invisible until
            // the overlay actually sat over the cell (see PublishTypeHereBoundsFromRender); pinned
            // by FormDesignerRealViewTests.RenamingTheSameItemTwiceThenADifferentItem_ViaSecondClick.
            if (!renameOffered && !extend && hit != null &&
                ReferenceEquals(hit, SelectedControl) &&
                (Selection == null || Selection.Controls.Count <= 1))
            {
                _renameArmedFor = hit;
            }
        }

        // ⚠ A band, a strip's item and a dropdown row all fall through BOTH branches below with no
        // guard of their own, and that is measured rather than assumed: their Geometry is null, so
        // neither `is GridGeometry` nor `is PixelGeometry` matches, no pointer capture is taken and
        // no drag origin is recorded. HandleUnder says None for the same reason. Pressing a menu
        // item therefore selects it and nothing else — pinned by
        // FormStripCanvasTests.PressingMnuFilesCell_SelectsIt_AndArmsNoDrag, because "no drag was
        // armed" is otherwise indistinguishable from "a drag was armed and moved nothing".
        if (SelectedControl?.Geometry is GridGeometry)
        {
            // A web control has no pixel geometry to rewind to and no handles to grab: the whole
            // gesture is "which cell is the pointer over", answered afresh on every move.
            _dragHandle = FormResizeHandle.None;
            _dragOrigin = point;
            _dragStart = default;
            _dragStartForm = default;
            _dragChanged = false;
            e.Pointer.Capture(this);
        }
        // ⛔ Not for a DOCKED primary (spec §7a, pre-flight B4): "a drag starting on it selects only". FormGeometryEdit
        // refuses to move it anyway, but a drag armed here would still carry every OTHER selected control along.
        else if (SelectedControl is { } cellChild && cellChild.GridCell != null &&
                 document.ParentOf(cellChild) is { } cellPanel && FormGridPanel.Is(cellPanel))
        {
            // A GridPanel child moves between CELLS; it has no pixel geometry to rewind.
            _dragHandle = FormResizeHandle.None;
            _dragOrigin = point;
            _dragGridPanel = cellPanel;
            _dragChanged = false;
            e.Pointer.Capture(this);
        }
        else if (SelectedControl?.Geometry is PixelGeometry pixel && FormDockLayout.EdgeOf(SelectedControl) == null)
        {
            _dragHandle = handle;
            _dragOrigin = point;
            _dragStart = (pixel.X, pixel.Y, pixel.Width, pixel.Height);

            // ⛔ The ABSOLUTE position too, because a move is tracked in form space so it can cross
            // a container boundary: the control's own X/Y mean something different on each side of
            // one, and a drag that re-bases them halfway through would jump.
            _dragStartForm = FormBoundsOf(document, SelectedControl)?.TopLeft
                             ?? new Point(pixel.X, pixel.Y);

            // Every OTHER selected control's starting geometry, so a group drag is re-derived from
            // the start and the total delta exactly as the primary's is.
            _dragStarts.Clear();
            foreach (var other in SelectedSet)
            {
                if (other.Geometry is PixelGeometry g)
                {
                    _dragStarts[other] = (g.X, g.Y, g.Width, g.Height);
                }
            }

            _dragChanged = false;
            e.Pointer.Capture(this);
        }

        e.Handled = true;
    }

    /// <summary>
    /// Drags the selection. The geometry is recomputed from where the drag STARTED each time, never
    /// nudged by the last step.
    ///
    /// <para>⛔ Applying each frame's delta to the current geometry compounds every clamp: drag a
    /// control into the left edge, keep pulling, come back, and it has crept away from the pointer
    /// by exactly as much as the edge held it. Re-deriving from the start point and the TOTAL delta
    /// makes the control track the pointer exactly, and makes a drag that returns to where it began
    /// a genuine no-op.</para>
    /// </summary>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        var document = Document;
        if (document == null)
        {
            return;
        }

        // A GridPanel header drag owns the pointer before the marquee, form-grip and control paths.
        if (_gridHeaderDragPanel != null)
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                _gridHeaderDragPanel = null;
                return;
            }

            UpdateGridHeaderDrag(document, e);
            return;
        }

        // A GridPanel track drag owns the pointer before the marquee, form-grip and control paths.
        if (_gridTrackPanel != null)
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                _gridTrackPanel = null;
                _dragOrigin = null;
                _dragChanged = false;
                return;
            }

            UpdateGridTrackDrag(document, e);
            return;
        }

        // ⚠ BEFORE every other gesture. A rubber band has no selected control and no drag origin,
        // so any guard that checks those first would drop it on its first move.
        if (_marqueeOrigin != null)
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                _marqueeOrigin = null;
                InvalidateVisual();
                return;
            }

            _marqueeCurrent = e.GetPosition(this);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // ⚠ BEFORE the SelectedControl guard below. A form resize has no selected control, so
        // checking it first would drop the gesture on its first move.
        if (_formGrip != FormResizeHandle.None && _dragOrigin != null)
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                _formGrip = FormResizeHandle.None;
                _dragOrigin = null;
                _dragChanged = false;
                return;
            }

            var moved = _transform.ToForm(e.GetPosition(this)) - _transform.ToForm(_dragOrigin.Value);

            // Re-derived from the START size and the TOTAL delta, never nudged by the last frame —
            // the same rule the control drag follows, and for the same reason: clamping at the
            // minimum would otherwise compound and the edge would creep away from the pointer.
            var width = _formGrip == FormResizeHandle.Bottom
                ? _formStart.Width
                : Math.Max(MinimumFormSide, _formStart.Width + (int)Math.Round(moved.X));
            var height = _formGrip == FormResizeHandle.Right
                ? _formStart.Height
                : Math.Max(MinimumFormSide, _formStart.Height + (int)Math.Round(moved.Y));

            if (width != document.Width || height != document.Height)
            {
                document.Width = width;
                document.Height = height;
                _dragChanged = true;
                InvalidateVisual();
            }

            e.Handled = true;
            return;
        }

        if (_dragOrigin == null || SelectedControl is not { } control)
        {
            UpdateCursor(document, e.GetPosition(this));
            return;
        }

        // ⚠ Capture can be lost without a release — the window deactivates, another control grabs
        // the pointer, the platform cancels the gesture. Without this the canvas keeps "dragging"
        // on every subsequent mouse move with no button held: the control follows the pointer
        // around the screen and only stops when the user clicks, which reads as the IDE going mad.
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _dragOrigin = null;
            _dragHandle = FormResizeHandle.None;
            _dragChanged = false;
            return;
        }

        var start = _dragStart;
        var total = _transform.ToForm(e.GetPosition(this)) - _transform.ToForm(_dragOrigin.Value);
        var dx = (int)Math.Round(total.X);
        var dy = (int)Math.Round(total.Y);

        if (_dragGridPanel is { } draggedPanel && control.GridCell is { } draggedCell)
        {
            var panelEntry = FormCanvasTransform.Layout(document)
                .FirstOrDefault(entry => ReferenceEquals(entry.Control, draggedPanel));
            if (panelEntry.Control != null)
            {
                var pointer = _transform.ToForm(e.GetPosition(this));
                var local = new Point(pointer.X - panelEntry.Bounds.X, pointer.Y - panelEntry.Bounds.Y);
                var target = FormGridLayout.CellAt(
                    FormGridPanel.LayoutOf(draggedPanel), panelEntry.Bounds.Size, local);
                if (target is { } next &&
                    next.Col + draggedCell.ColSpan <= FormGridPanel.ColumnCount(draggedPanel) &&
                    next.Row + draggedCell.RowSpan <= FormGridPanel.RowCount(draggedPanel))
                {
                    var candidate = new GridCell
                    {
                        Col = next.Col, Row = next.Row,
                        ColSpan = draggedCell.ColSpan, RowSpan = draggedCell.RowSpan
                    };
                    var occupied = draggedPanel.Children.Any(child =>
                        !ReferenceEquals(child, control) &&
                        child.GridCell is { } other &&
                        FormGridPanel.Overlaps(candidate, other));
                    if (!occupied && (draggedCell.Col != next.Col || draggedCell.Row != next.Row))
                    {
                        draggedCell.Col = next.Col;
                        draggedCell.Row = next.Row;
                        _dragChanged = true;
                        InvalidateVisual();
                    }
                }
            }

            e.Handled = true;
            return;
        }

        bool changed;
        if (control.Geometry is GridGeometry)
        {
            // ⛔ The pointer's own position, NOT the drag-start origin plus a delta. See
            // FormGeometryEdit.MoveToCell: on a grid you point at the cell you want.
            var pointer = _transform.ToForm(e.GetPosition(this));
            changed = FormGeometryEdit.MoveToCell(
                document, control, (int)Math.Round(pointer.X), (int)Math.Round(pointer.Y));
        }
        else if (_dragHandle == FormResizeHandle.None)
        {
            // Absolute, so the control re-parents when the pointer crosses into or out of a Panel.
            // ⚠ Snapped on the RESULT, not on the delta: snapping the delta would carry the
            // control's original off-grid offset forward for ever, so a control that started at 13
            // would land on 21 and never on 16.
            // ⚠ ONE dock resolve per pointer move, for the primary AND every other member — never one per member.
            // Valid across the whole loop: a docked control is never moved, and moving (or re-parenting) an
            // undocked one changes no docked rectangle and no container's client size.
            var dock = FormDockLayout.Resolve(document, FormDockMode.Designer);

            changed = FormGeometryEdit.MoveToForm(
                document, control,
                Snap(_dragStartForm.X + dx, e.KeyModifiers),
                Snap(_dragStartForm.Y + dy, e.KeyModifiers),
                dock);

            // ⛔ The REST of a multi-selection moves by the same delta, and NOT through MoveToForm.
            // The primary re-parents when the pointer crosses a Panel boundary because the pointer
            // is over that Panel; the others are somewhere else entirely, and re-parenting each of
            // them to whatever happens to be under its own new position would scatter a group drag
            // across containers the user never pointed at.
            foreach (var other in SelectedSet)
            {
                if (ReferenceEquals(other, control) ||
                    other.Geometry is not PixelGeometry geometry ||
                    !_dragStarts.TryGetValue(other, out var from))
                {
                    continue;
                }

                var x = Snap(from.X + dx, e.KeyModifiers);
                var y = Snap(from.Y + dy, e.KeyModifiers);
                if (x == geometry.X && y == geometry.Y)
                {
                    continue;
                }

                changed |= FormGeometryEdit.MoveTo(document, other, x, y, dock);
            }
        }
        else
        {
            // Rewind to the geometry the drag began with, then apply the whole delta once.
            if (control.Geometry is PixelGeometry pixel)
            {
                (pixel.X, pixel.Y, pixel.Width, pixel.Height) = start;
            }

            changed = FormGeometryEdit.Resize(document, control, _dragHandle, dx, dy);
        }

        if (changed)
        {
            _dragChanged = true;

            // The model was mutated in place behind an unchanged Document reference, so nothing
            // invalidates on its own — the same reason ModelRevision exists for the property grid.
            InvalidateVisual();
        }

        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (_gridHeaderDragPanel != null)
        {
            e.Pointer.Capture(null);
            FinishGridHeaderDrag();
            e.Handled = true;
            return;
        }

        if (_gridTrackPanel != null)
        {
            _gridTrackPanel = null;
            _dragOrigin = null;
            e.Pointer.Capture(null);

            if (_dragChanged)
            {
                _dragChanged = false;
                var trackCommit = CommitGeometryCommand;
                if (trackCommit?.CanExecute(null) == true)
                {
                    trackCommit.Execute(null);
                }
            }

            e.Handled = true;
            return;
        }

        // A rubber band selects on release rather than live, so a band dragged across the form does
        // not thrash the property grid through every control it passes over.
        if (_marqueeOrigin is { } origin)
        {
            var band = new Rect(origin, _marqueeCurrent);
            _marqueeOrigin = null;

            if (Document is { } doc)
            {
                Selection?.SetRange(FormCanvasTransform.ControlsIn(doc, _transform.ToForm(band)));
                SelectedControl = Selection?.Primary;
            }

            InvalidateVisual();
            e.Handled = true;
            return;
        }

        var wasDragging = _dragOrigin != null;
        _dragOrigin = null;
        _dragHandle = FormResizeHandle.None;
        _dragGridPanel = null;
        _formGrip = FormResizeHandle.None;
        e.Pointer.Capture(null);

        if (!wasDragging || !_dragChanged)
        {
            return;
        }

        _dragChanged = false;

        var command = CommitGeometryCommand;
        if (command?.CanExecute(null) == true)
        {
            command.Execute(null);
        }

        e.Handled = true;
    }

    /// <summary>
    /// The pointer is the only thing telling the user a control can be resized at all — there is no
    /// tooltip and no status bar for it. A wrong cursor here is a feature nobody discovers.
    /// </summary>
    private void UpdateCursor(FormDocument document, Point point)
    {
        var handle = HandleUnder(document, point);

        // ⛔ Cached and assigned only on CHANGE. A Cursor wraps a platform handle, and this runs on
        // every pointer move across the canvas — building a new one each time allocates a native
        // object per mouse event and churns the cursor while the user is trying to aim at a handle
        // four pixels wide.
        var cursor = handle switch
        {
            FormResizeHandle.Left or FormResizeHandle.Right => WestEastCursor,
            FormResizeHandle.Top or FormResizeHandle.Bottom => NorthSouthCursor,
            FormResizeHandle.None => ArrowCursor,
            _ => SizeAllCursor
        };

        if (!ReferenceEquals(Cursor, cursor))
        {
            Cursor = cursor;
        }
    }

    /// <summary>
    /// The handle of the current selection under a canvas point.
    ///
    /// <para>⚠ Returns None when the selection has no drawn rectangle — a web control, say. Testing
    /// against a default <c>Rect</c> instead would put a phantom set of handles at the canvas
    /// origin, where a click would arm a resize on something that has no pixel geometry AND skip
    /// the hit-test that should have changed the selection.</para>
    /// </summary>
    private FormResizeHandle HandleUnder(FormDocument document, Point point)
    {
        // ⚠ Pixel geometry only. A web control's size IS its cell, so there is no edge to drag —
        // and since the canvas now lays web controls out, CanvasBoundsOf returns a rectangle for
        // them too. Without this guard a click near a cell edge would arm a resize that can never
        // do anything AND swallow the move the user was starting.
        if (!HasHandles(SelectedControl) || CanvasBoundsOf(document, SelectedControl!) is not { } bounds)
        {
            return FormResizeHandle.None;
        }

        return FormCanvasTransform.HandleAt(bounds, point);
    }

    /// <summary>
    /// ⛔ ONE predicate for "does this control get resize handles", asked by <see cref="HandleUnder"/> (the gesture)
    /// and by Render (the picture), so the two can never disagree. Pixel geometry only — a Grid page's control IS its
    /// cell — and never a DOCKED control (spec 2026-09-27 §7a): its rectangle comes from docking, and
    /// <c>FormGeometryEdit</c> refuses to move or resize it.
    /// </summary>
    private static bool HasHandles(FormControl? control) =>
        control?.Geometry is PixelGeometry && FormDockLayout.EdgeOf(control) == null;

    /// <summary>The form's client rectangle in CANVAS space.</summary>
    private Rect SurfaceCanvasRect(FormDocument document)
    {
        var size = FormCanvasTransform.SurfaceSize(document);
        return _transform.ToCanvas(new Rect(0, 0, size.Width, size.Height));
    }

    /// <summary>Centre of one form grip, in canvas space.</summary>
    private static Point FormGripCentre(Rect surface, FormResizeHandle grip) => grip switch
    {
        FormResizeHandle.Right => new Point(surface.Right, surface.Center.Y),
        FormResizeHandle.Bottom => new Point(surface.Center.X, surface.Bottom),
        _ => surface.BottomRight
    };

    /// <summary>
    /// Which form grip the pointer is over, or None.
    ///
    /// <para>⚠ The corner is tested FIRST. It overlaps both edge grips, and a corner drag is the one
    /// the user meant if they aimed at the corner — losing it to the edge underneath would make the
    /// only two-axis resize unreachable.</para>
    /// </summary>
    private static FormResizeHandle FormGripAt(Rect surface, Point point)
    {
        var reach = FormCanvasTransform.HandleReach;

        foreach (var grip in new[]
                 { FormResizeHandle.BottomRight, FormResizeHandle.Right, FormResizeHandle.Bottom })
        {
            var centre = FormGripCentre(surface, grip);
            if (Math.Abs(point.X - centre.X) <= reach && Math.Abs(point.Y - centre.Y) <= reach)
            {
                return grip;
            }
        }

        return FormResizeHandle.None;
    }

    /// <summary>A control's rectangle in CANVAS space, or null when it has no pixel geometry.</summary>
    private Rect? CanvasBoundsOf(FormDocument document, FormControl control) =>
        FormBoundsOf(document, control) is { } bounds ? _transform.ToCanvas(bounds) : null;

    /// <summary>
    /// A control's ABSOLUTE rectangle in form space — its own coordinates plus every container
    /// origin above it. <c>Layout</c> already walks that chain, so this asks it rather than adding
    /// a second accumulation that could drift from the one the canvas draws with.
    ///
    /// <para>⛔ It asks under the CURRENT <see cref="SelectedControl"/> — the very picture
    /// <see cref="Render"/> paints and <c>HitTest</c> resolves against — which is the whole reason
    /// this stopped being static when Task 20 made <c>Layout</c> selection-dependent. A dropdown's
    /// rows exist in the layout only for the selection that opens that dropdown, so a call with no
    /// selection answers "no bounds" for every row of the menu the canvas is currently showing, and
    /// this one control would be holding two different pictures at once. The visible cost today is
    /// small and real — the secondary outline of a multi-selected dropdown item would simply not be
    /// drawn, with nothing failing — and it is the same drift <see cref="FormCanvasTransform"/>
    /// exists to prevent, so it is not left for a later caller to rediscover.</para>
    ///
    /// <para>⚠ Nothing else changes: <c>Layout</c> yields positioned controls first and bands after
    /// them, so a positioned control's and a band cell's first match are exactly what they were.</para>
    /// </summary>
    private Rect? FormBoundsOf(FormDocument document, FormControl control)
    {
        foreach (var entry in FormCanvasTransform.Layout(document, SelectedControl))
        {
            if (ReferenceEquals(entry.Control, control))
            {
                return entry.Bounds;
            }
        }

        return null;
    }

    /// <summary>
    /// Each control's FIRST rectangle in <paramref name="layout"/> — <see cref="FormBoundsOf"/>'s answer for every
    /// control at once, from one layout. ⚠ First match (TryAdd), exactly as FormBoundsOf returns at its first hit.
    /// ⚠ Built per frame from that frame's layout and never kept: the model is mutated in place, so a cached lookup
    /// would be a staleness bug (pre-flight C8).
    /// </summary>
    private static Dictionary<FormControl, Rect> FirstBoundsByControl(IReadOnlyList<FormLayoutEntry> layout)
    {
        var first = new Dictionary<FormControl, Rect>(ReferenceEqualityComparer.Instance);
        foreach (var entry in layout)
        {
            if (entry.Control != null)
            {
                first.TryAdd(entry.Control, entry.Bounds);
            }
        }

        return first;
    }

    private Point? _dragOrigin;
    private Point _dragStartForm;
    private FormResizeHandle _dragHandle;
    private (int X, int Y, int Width, int Height) _dragStart;
    private bool _dragChanged;

    /// <summary>The GridPanel whose cell is being dragged, or null for an ordinary pixel/grid drag.</summary>
    private FormControl? _dragGridPanel;

    /// <summary>The GridPanel whose track boundary is being resized, and which axis/index.</summary>
    private FormControl? _gridTrackPanel;
    private bool _gridTrackColumns;
    private int _gridTrackIndex = -1;

    /// <summary>The track whose header is selected, so its insert/delete badges are showing.</summary>
    private FormControl? _gridSelectedTrackPanel;
    private bool _gridSelectedTrackColumns;
    private int _gridSelectedTrackIndex = -1;

    /// <summary>A header press that may become a track reorder.</summary>
    private FormControl? _gridHeaderDragPanel;
    private bool _gridHeaderDragColumns;
    private int _gridHeaderDragFrom = -1;
    private int _gridHeaderDragTo = -1;

    /// <summary>
    /// Which edge of the FORM is being dragged, or None. Separate from <see cref="_dragHandle"/>,
    /// which is a control's.
    /// </summary>
    private FormResizeHandle _formGrip;

    private (int Width, int Height) _formStart;

    /// <summary>
    /// ⛔ A form is anchored at its top-left, so only the three grips that grow it are drawn — east,
    /// south, south-east. VB6 does the same, and for the same reason: dragging the top edge would
    /// have to move the form's origin, which does not exist. Grips that cannot do anything are worse
    /// than no grips (see the title-bar buttons, which are decoration and say so).
    /// </summary>
    private static readonly FormResizeHandle[] FormGrips =
    {
        FormResizeHandle.Right, FormResizeHandle.Bottom, FormResizeHandle.BottomRight
    };

    /// <summary>Smallest form the grips will produce. Below this the title bar has nowhere to go.</summary>
    private const int MinimumFormSide = 48;

    /// <summary>
    /// Shows the "you can drop here" cursor only where a drop would actually do something.
    ///
    /// <para>⚠ Without this, Avalonia's default is NO drop effect and the drag is refused with no
    /// explanation — the user drags a Button across the canvas, the cursor says no, and there is
    /// nothing to read. The inverse is worse: advertising a drop on a document that will refuse it.
    /// So the answer is the same one the drop itself will give.</para>
    /// </summary>
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = CanAccept(e) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        if (!CanAccept(e))
        {
            e.DragEffects = DragDropEffects.None;
            return;
        }

        var kind = (string)e.Data.Get(ControlKindFormat)!;

        // ⛔ Through the SAME transform that rendered, so the control lands under the pointer at
        // any zoom or pan. Re-deriving the mapping here is the drift this type exists to prevent.
        // ⚠ Snapped like a drag, so a dropped control lands on the same grid a dragged one does —
        // otherwise every control arrives off-grid and has to be nudged before it lines up.
        var point = _transform.ToForm(e.GetPosition(this));
        var request = new FormControlDropRequest(
            kind, Snap(point.X, e.KeyModifiers), Snap(point.Y, e.KeyModifiers),
            e.Data.Contains(NewComClsidFormat) ? e.Data.Get(NewComClsidFormat) as string : null);

        var command = DropCommand;
        if (command?.CanExecute(request) == true)
        {
            command.Execute(request);
        }

        e.DragEffects = DragDropEffects.Copy;
    }

    private bool CanAccept(DragEventArgs e) =>
        Document != null &&
        DropCommand != null &&
        e.Data.Contains(ControlKindFormat) &&
        e.Data.Get(ControlKindFormat) is string kind &&
        !string.IsNullOrEmpty(kind);

    // ==================================================================
    // Render
    // ==================================================================

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        // ⛔ The whole viewport, transparent, FIRST — and it is input, not decoration. A Control
        // that draws nothing at a point is not hit-testable there, so without this the canvas
        // receives pointer and drop events only over the rectangles it painted: dropping a Button
        // on the empty margin around the form would do nothing at all, and the failure would look
        // exactly like a drag-and-drop that was never wired up. Costs no pixels.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));

        // The schematic probe (see RenderSchematicForTest): ONE shape, at the bounds asked for, with
        // no document at all. Honoured only when non-null, so a canvas that was never handed one
        // behaves exactly as before — and the probe still reaches the shape through the seam
        // DrawControl uses, rather than through a copy of it that could drift.
        if (_schematicOverride is { } probe)
        {
            // ⚠ The ONLY place a caption origin is retained. It is recorded here, inside the branch
            // that is already probe-only, rather than beside the DrawText call — so the live draw
            // path below stays free of it.
            _probeResult = new SchematicProbeResult(DrawSchematic(
                context, probe.Schematic, probe.Bounds, probe.Label, SurfaceBrush, WindowBrush, LabelBrush)?.Origin);
            return;
        }

        var document = Document;
        if (document == null)
        {
            return;
        }

        _transform = Fit(document, Bounds.Size);

        DrawSurface(context, document);

        // ⛔⛔ ONE answer to "is this the slot being edited", asked by BOTH the highlight below and
        // the TypeHereBounds published at the end of this method.
        //
        // ⛔ It is the entry's HOST, never its Control — and the plan text spells it both ways in
        // two consecutive sentences. `Control == TypeHereHost` is a DEFECT: a slot entry is always
        // (Control: null, Bounds, Role: TypeHere, Host: host), so that comparison is true exactly
        // when TypeHereHost is NULL. The highlight would appear on every slot while nothing was
        // being edited and vanish the moment something was — and the bounds, spelled the other way
        // one sentence later, would disagree with the pixels. One predicate, so they cannot.
        //
        // ⛔ While an item is being RENAMED there is no edited slot at all: TypeHereHost is then the
        // item itself, which hosts its own open dropdown's slot — matching on it would highlight
        // that slot and publish ITS rectangle, parking the overlay a row below the caption being
        // edited.
        // The predicate itself lives in EditedRectOf, shared with ComputeTypeHereBounds — the
        // eager, outside-the-render copy of this same walk. See PublishTypeHereBoundsFromRender.
        var renaming = EditingItem;
        var typeHereHost = TypeHereHost;

        // The canvas rectangle of the slot TypeHereHost names, or default when it names none —
        // captured here and published at the very END of this method. See the assignment there.
        var editedSlot = default(Rect);

        // ⛔ ONE layout per frame (Task 9 review): the draw loop, the selection outlines and the handles all read
        // this list. Each CanvasBoundsOf call used to run the whole Layout — a dock resolve and a parent map
        // included — so a select-all of N controls paid N+2 layouts per frame. FirstBoundsByControl keeps
        // FormBoundsOf's FIRST-match rule, so every rectangle is exactly the one it was.
        var layout = FormCanvasTransform.Layout(document, SelectedControl).ToList();
        var formBounds = FirstBoundsByControl(layout);
        Rect? CanvasBoundsInFrame(FormControl control) =>
            formBounds.TryGetValue(control, out var b) ? _transform.ToCanvas(b) : null;

        // ⚠ A positioned control is CLIPPED to the form surface, as WinForms clips it: an overflowing dock (negative
        // X/Y, or past the far edge) is never painted outside the form. Chrome — bands, cells, dropdowns, the Type
        // Here slot — is not clipped; HitTest applies the same rule.
        var surfaceClip = SurfaceCanvasRect(document);

        // ⚠ Containers before their children — Layout guarantees that order, and drawing a
        // container after its children would paint over them.
        foreach (var entry in layout)
        {
            var bounds = _transform.ToCanvas(entry.Bounds);
            var editedRect = EditedRectOf(entry, bounds, typeHereHost, renaming, _transform.Zoom);
            if (editedRect is { } rect)
            {
                editedSlot = rect;
            }

            if (entry.Role == FormLayoutRole.TypeHere)
            {
                var edited = editedRect != null;

                var slotCaption = DrawTypeHereSlot(context, bounds, edited, entry.Host, _transform.Zoom);
                _captionLog?.Add(new CaptionRecord(null, entry.Host, bounds, FormCanvasTransform.TypeHereCaption, slotCaption));
                continue;
            }

            // ⛔ Band, Control and Cell alike go through DrawControl, which is the ONE place a
            // control's shape is decided — and it decides it from the CATALOG ROW
            // (FormControlCatalog.Find(kind)?.Schematic), never from a switch over control.Kind.
            //
            // ⚠ The plan asks for a Cell to call DrawSchematic DIRECTLY with "the item schematic".
            // Taken literally that needs a second copy of DrawControl's label rule (Text ?? Id) and
            // its BackColor/ForeColor lookup right here — a second list of the same answers — and
            // the first thing it costs is the caption: a menu item would draw as an empty cell
            // where "&File" should be. Same catalog lookup, one copy of it.
            if (entry.Control != null)
            {
                CaptionDraw? drawn;
                if (entry.Role == FormLayoutRole.Control)
                {
                    using (context.PushClip(surfaceClip))
                    {
                        drawn = DrawControl(context, entry.Control, bounds);
                    }
                }
                else
                {
                    drawn = DrawControl(context, entry.Control, bounds);
                }

                _captionLog?.Add(new CaptionRecord(entry.Control, null, bounds, CaptionForTest(entry.Control), drawn));
            }
        }

        // Handles LAST, over everything. Drawn in the loop they would be painted over by the next
        // control, so the selection's handles would disappear behind whatever overlaps it — which
        // is exactly when you most need to grab them.
        // ⚠ Handles only where they DO something. A web control lives in a grid cell — its size is
        // the cell's, so there is nothing to drag an edge of, and OnPointerPressed will not arm a
        // resize for it. Drawing eight grips on it would advertise a gesture that silently does
        // nothing, which is worse than drawing none.
        // ⚠ Every SECONDARY member of a multi-selection gets an outline but no handles — VS's
        // convention, and an honest one: only the primary can be resized by dragging, so only the
        // primary advertises grips. Outlining them all is what tells the user a group command will
        // affect more than the one control they can see handles on.
        foreach (var member in SelectedSet)
        {
            if (!ReferenceEquals(member, SelectedControl) &&
                CanvasBoundsInFrame(member) is { } outline)
            {
                context.DrawRectangle(null, SecondarySelectionPen, outline);
            }
        }

        if (HasHandles(SelectedControl) && CanvasBoundsInFrame(SelectedControl!) is { } selection)
        {
            DrawHandles(context, selection);
        }
        else if (SelectedControl?.Geometry is PixelGeometry && CanvasBoundsInFrame(SelectedControl) is { } docked)
        {
            // A DOCKED primary (spec §7a): selected, but not draggable — outlined like a secondary member, never
            // handled. Without this a click on a docked Panel shows nothing at all (pre-flight decision 1).
            context.DrawRectangle(null, SecondarySelectionPen, docked);
        }
        else if (SelectedControl?.GridCell != null && CanvasBoundsInFrame(SelectedControl) is { } gridChild)
        {
            // A GridPanel child has no pixel geometry (its cell is the position), so it gets no
            // resize handles. It must still show that it is selected.
            context.DrawRectangle(null, SecondarySelectionPen, gridChild);
        }

        // The rubber band, over everything — it is transient and must never be hidden behind a
        // control it is being dragged across.
        if (_marqueeOrigin is { } bandOrigin)
        {
            var band = new Rect(bandOrigin, _marqueeCurrent);
            context.DrawRectangle(MarqueeBrush, MarqueePen, band);
        }

        // The GridPanel's track labels and resize grips, over its cells. They exist only for the
        // selected panel (or the panel that owns the selected child) — the rest of the canvas is
        // ordinary control interaction.
        DrawGridChrome(context, document);

        // The form's own grips — on every document that has a design size (a .blform or a Canvas page) — last of
        // all. Unlike the title-bar buttons these are REAL: they resize the form, so drawing them is a promise the
        // canvas keeps.
        if (FormVocabulary.IsPixel(document))
        {
            var surface = SurfaceCanvasRect(document);
            var reach = FormCanvasTransform.HandleReach;
            foreach (var grip in FormGrips)
            {
                var centre = FormGripCentre(surface, grip);
                context.DrawRectangle(HandleBrush, HandlePen, new Rect(
                    centre.X - reach, centre.Y - reach, reach * 2, reach * 2));
            }
        }

        // ⚠ Published UNCONDITIONALLY, including the `default` case. Clearing TypeHereHost — or
        // selecting something that makes that slot disappear from the layout altogether — must move
        // the editor off it, not leave it parked over a rectangle that is no longer on screen.
        // ⛔⛔ But never WRITTEN from here when it changes — see PublishTypeHereBoundsFromRender.
        PublishTypeHereBoundsFromRender(editedSlot);
    }

    /// <summary>
    /// The rectangle <paramref name="entry"/> contributes to <see cref="TypeHereBounds"/>, or null.
    /// The ONE predicate for "is this what the overlay sits on", asked by Render (for the slot
    /// highlight and the published rectangle) and by <see cref="ComputeTypeHereBounds"/>.
    ///
    /// <para>⛔ A slot matches by its HOST, never its Control (always null on a slot) — see the
    /// comment in <c>Render</c>. And while an item is being RENAMED no slot matches at all: the
    /// rectangle is the item's OWN cell, at the height the overlay recovers its zoom from
    /// (<see cref="FormCanvasTransform.EditBoxBounds"/> states why it is not the bare cell).</para>
    /// </summary>
    private static Rect? EditedRectOf(
        FormLayoutEntry entry, Rect canvasBounds, FormControl? typeHereHost, FormControl? renaming, double zoom)
    {
        if (entry.Role == FormLayoutRole.TypeHere)
        {
            return renaming == null && typeHereHost is { } host && ReferenceEquals(entry.Host, host)
                ? canvasBounds
                : null;
        }

        if (renaming != null && entry.Control != null && entry.Role == FormLayoutRole.Cell &&
            ReferenceEquals(entry.Control, renaming))
        {
            return FormCanvasTransform.EditBoxBounds(renaming, canvasBounds, zoom);
        }

        return null;
    }

    /// <summary>
    /// What <c>Render</c> will publish as <see cref="TypeHereBounds"/> for the canvas as it stands
    /// now — the same Fit, the same Layout and the same <see cref="EditedRectOf"/> — or null when
    /// Render would publish nothing (no document, the schematic probe) or there is no size to fit
    /// into yet.
    /// </summary>
    private Rect? ComputeTypeHereBounds()
    {
        if (_schematicOverride != null || Document is not { } document ||
            Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return null;
        }

        var transform = Fit(document, Bounds.Size);
        var renaming = EditingItem;
        var typeHereHost = TypeHereHost;
        var result = default(Rect);
        foreach (var entry in FormCanvasTransform.Layout(document, SelectedControl))
        {
            if (EditedRectOf(entry, transform.ToCanvas(entry.Bounds), typeHereHost, renaming, transform.Zoom) is { } rect)
            {
                result = rect;
            }
        }

        return result;
    }

    /// <summary>The newest value of <see cref="TypeHereBounds"/>, from whichever path computed it last.</summary>
    private Rect _latestTypeHereBounds;

    /// <summary>True while a deferred <see cref="TypeHereBounds"/> write is queued (at most one).</summary>
    private bool _typeHereBoundsWritePosted;


    /// <summary>
    /// What one caption draw actually did: where, how big the shaped text was, and the font size it
    /// was shaped at. Returned by <see cref="DrawSchematic"/> and <see cref="DrawTypeHereSlot"/>;
    /// discarded by the live canvas and recorded only by the test-only caption log.
    /// </summary>
    public sealed record CaptionDraw(Point Origin, double Width, double Height, double FontSize);

    /// <summary>One caption the LIVE document render drew — see <see cref="RenderDocumentForTest"/>.</summary>
    /// <param name="Control">The control whose caption this is; null for a Type Here slot.</param>
    /// <param name="SlotHost">The slot's host; null for a control.</param>
    /// <param name="Bounds">The canvas rectangle the caption was drawn in.</param>
    /// <param name="Label">The caption text.</param>
    /// <param name="Drawn">What was drawn, or null when this render drew no caption there.</param>
    public sealed record CaptionRecord(
        FormControl? Control, FormControl? SlotHost, Rect Bounds, string Label, CaptionDraw? Drawn);

    /// <summary>The result of <see cref="RenderDocumentForTest"/>.</summary>
    public sealed record DocumentCaptions(double Zoom, IReadOnlyList<CaptionRecord> Captions);

    /// <summary>
    /// Null on every real canvas. Set only by <see cref="RenderDocumentForTest"/>, for the one
    /// render it drives — so the live path pays a null check per control and records nothing.
    /// </summary>
    private List<CaptionRecord>? _captionLog;

    /// <summary>
    /// TEST SEAM: renders a DOCUMENT through the real <see cref="Render"/> — Fit, Layout, DrawControl,
    /// DrawTypeHereSlot — at <paramref name="viewport"/>, and reports every caption it drew, as drawn.
    ///
    /// <para>⛔ Exists because the clipping tests measure through <see cref="MeasureCaptionForTest"/>,
    /// which is NOT the draw path: a draw that ignored the zoom left them green. This reports the
    /// font size and extent the live render actually shaped, so a fixed-size draw is visible.</para>
    /// </summary>
    public static DocumentCaptions RenderDocumentForTest(
        FormDocument document, FormControl? selected, FormControl? typeHereHost, Size viewport)
    {
        var canvas = new FormCanvasControl
        {
            Document = document, SelectedControl = selected, TypeHereHost = typeHereHost
        };
        canvas._captionLog = new List<CaptionRecord>();
        canvas.Measure(viewport);
        canvas.Arrange(new Rect(viewport));

        using var bitmap = new RenderTargetBitmap(
            new PixelSize((int)Math.Ceiling(viewport.Width), (int)Math.Ceiling(viewport.Height)), new Vector(96, 96));
        bitmap.Render(canvas);

        return new DocumentCaptions(canvas._transform.Zoom, canvas._captionLog);
    }

    /// <summary>The one shape a probing canvas draws — see <see cref="RenderSchematicForTest"/>.</summary>
    private sealed record SchematicProbe(FormSchematic Schematic, Rect Bounds, string Label);

    /// <summary>
    /// What one probe render reported back.
    ///
    /// <para>⛔ A REFERENCE wrapper around the nullable origin, and that is the whole point: it makes
    /// "the probe never ran" (this object is null) distinguishable from "the probe ran and drew no
    /// caption" (this object holds a null <c>CaptionOrigin</c>). Collapse the two into a bare
    /// <c>Point?</c> field and a probe branch that stopped executing — an early return added above it
    /// in <see cref="Render"/>, say — reads as null, which is exactly what a BAND is asserted to
    /// report. Every band pin would then pass by absence, and the bands are the arms this gate was
    /// built for.</para>
    /// </summary>
    private sealed record SchematicProbeResult(Point? CaptionOrigin);

    /// <summary>
    /// Set by <see cref="RenderSchematicForTest"/> alone. Honoured only when non-null: a canvas that
    /// was never handed one renders a document exactly as it always did.
    /// </summary>
    private SchematicProbe? _schematicOverride;

    /// <summary>
    /// Written by <see cref="Render"/>'s probe branch only, read by <see cref="RenderSchematicForTest"/>
    /// only. Stays null on any canvas that was never handed a probe.
    /// </summary>
    private SchematicProbeResult? _probeResult;

    /// <summary>
    /// One probe render's observable result: the pixels, hashed, and where the caption landed.
    /// </summary>
    /// <param name="Hash">SHA-256 of the rendered frame — the DISTINCTNESS gate.</param>
    /// <param name="CaptionOrigin">
    /// The exact point the caption was drawn at, or null when the render drew none (a band, an empty
    /// label, or a rectangle too small for text) — the POSITION gate a hash cannot provide.
    /// </param>
    public sealed record SchematicFrame(string Hash, Point? CaptionOrigin);

    /// <summary>
    /// Renders ONE <see cref="FormSchematic"/> at one rectangle with one label, through the real
    /// control and the real <see cref="DrawSchematic"/> seam, and returns both a hash of the pixels
    /// and the origin the caption was drawn at.
    ///
    /// <para>⛔ Two facts, because a hash alone cannot pin caption POSITION: frames are compared for
    /// DISTINCTNESS, so a caption that moves still hashes uniquely and every existing pin stays
    /// green. <see cref="SchematicFrame.CaptionOrigin"/> is the coordinate the arms actually used —
    /// null for the three bands, which draw no caption at all.</para>
    ///
    /// <para>⛔ PUBLIC, not internal: the Shell grants no <c>InternalsVisibleTo</c> to the test
    /// project, by convention (public seams, never internal + IVT — see
    /// <c>CodeEditorDocumentView.axaml.cs:770</c>). <c>FormSchematicPinTests</c> drives every enum
    /// value through this and requires the frames ALL PAIRWISE DISTINCT, which is the only gate an
    /// item schematic can have: it has no catalog row and no document to be rendered from.</para>
    ///
    /// <para>⚠ A <see cref="RenderTargetBitmap"/> rather than a headless <c>Window</c> and
    /// <c>CaptureRenderedFrame</c>: that extension lives in <c>Avalonia.Headless</c>, which this
    /// project does not reference and MUST NOT — it is a test platform, and referencing it here
    /// would ship it inside the IDE. <c>RenderTargetBitmap</c> is base Avalonia and renders the same
    /// visual through the same Skia backend. Caller must be on the dispatcher thread with a
    /// rendering platform up, i.e. under <c>[AvaloniaTest]</c> with Skia — which is also true of
    /// every other pixel test here.</para>
    /// </summary>
    public static SchematicFrame RenderSchematicForTest(FormSchematic schematic, Rect bounds, string label)
    {
        // Big enough to hold the requested rectangle whatever it is, with a margin, so a shape that
        // draws slightly outside its bounds still lands in the hash instead of being cropped away.
        var size = new Size(
            Math.Max(1, Math.Ceiling(bounds.Right) + 20),
            Math.Max(1, Math.Ceiling(bounds.Bottom) + 20));

        var canvas = new FormCanvasControl();
        canvas._schematicOverride = new SchematicProbe(schematic, bounds, label);
        canvas.Measure(size);
        canvas.Arrange(new Rect(size));

        using var bitmap = new RenderTargetBitmap(
            new PixelSize((int)size.Width, (int)size.Height), new Vector(96, 96));
        bitmap.Render(canvas);

        // ⛔ Refuse rather than report null. `bitmap.Render` is what drives Render, and if the probe
        // branch there ever stops running, a null origin is indistinguishable from the null a BAND
        // legitimately reports — so every band assertion would pass by absence while measuring
        // nothing. That is the failure this whole seam was added to remove, so it must not be the
        // thing the seam quietly does.
        if (canvas._probeResult is not { } result)
        {
            throw new InvalidOperationException(
                $"The probe branch of {nameof(Render)} never ran for {schematic}, so no caption " +
                "origin was recorded. The frame hash would still be returned and every band's " +
                "expected-null assertion would pass while measuring nothing — refusing instead.");
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream);
        return new SchematicFrame(
            Convert.ToHexString(SHA256.HashData(stream.ToArray())), result.CaptionOrigin);
    }

    /// <summary>
    /// A three-line arrowhead, the Win95 way of drawing one.
    ///
    /// <para>⚠ Three stacked lines rather than a filled triangle: a <c>StreamGeometry</c> per
    /// chevron allocates on every render, and at this size the two are indistinguishable.</para>
    /// </summary>
    private static void Chevron(
        DrawingContext context, Point centre, bool pointingDown, bool sideways = false)
    {
        for (var i = 0; i < 3; i++)
        {
            var spread = 3 - i;
            if (sideways)
            {
                var x = centre.X - 1 + i;
                context.DrawLine(DarkShadowPen,
                    new Point(x, centre.Y - spread), new Point(x, centre.Y + spread));
            }
            else
            {
                var y = pointingDown ? centre.Y - 1 + i : centre.Y + 1 - i;
                context.DrawLine(DarkShadowPen,
                    new Point(centre.X - spread, y), new Point(centre.X + spread, y));
            }
        }
    }

    private static FormattedText Text(string text, IBrush brush) =>
        Text(text, brush, FormCanvasTransform.CaptionFontSize);

    private static FormattedText Text(string text, IBrush brush, double size) => new(
        text,
        CultureInfo.CurrentCulture,
        FlowDirection.LeftToRight,
        new Typeface(FontFamily.Default),
        size,
        brush);

    /// <summary>
    /// The Type Here caption — the ONE piece of text on this canvas that is not a control's own, so
    /// the one that is allowed a face of its own. Italic and grey: a slot is a prompt, not a thing
    /// the document contains, and drawing it in the same ink as a real menu item would claim the
    /// form has an item called "Type Here".
    /// </summary>
    private static FormattedText SlotText(double size) => new(
        FormCanvasTransform.TypeHereCaption,
        CultureInfo.CurrentCulture,
        FlowDirection.LeftToRight,
        new Typeface(FontFamily.Default, FontStyle.Italic),
        size,
        SlotInkBrush);

    // ── The classic Win95/98 system palette, which is what a VB6 form designer IS ────────────
    //
    // ⚠ Deliberately NOT theme-aware, and that matches VB6: the thing being designed is a Windows
    // window, so it keeps window colours whatever colour the IDE around it is. The canvas MARGIN
    // follows the IDE theme; the form does not.
    //
    // ⛔ Still a schematic (D-WYSIWYG). Classic chrome makes the kinds recognisable at a glance — a
    // raised Button, a sunken TextBox — but nothing here consults the user's real theme, fonts, DPI
    // or control styles, and none of it runs. F5 to the real target is still the only renderer.
    private static readonly IBrush SurfaceBrush = new SolidColorBrush(Color.FromRgb(0xD4, 0xD0, 0xC8));
    private static readonly IBrush WindowBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
    private static readonly IBrush TitleBarBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0x80));
    private static readonly IBrush LabelBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0x00));
    private static readonly IBrush CaptionBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));

    // The four edge tones every piece of Win95 chrome is built from: white and face on the lit
    // edges, shadow and dark shadow on the unlit ones. Raised and sunken are the same four pens in
    // the opposite order, which is why Bevel takes a bool rather than having two copies.
    private static readonly IPen HighlightPen = new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)));
    private static readonly IPen FacePen = new Pen(new SolidColorBrush(Color.FromRgb(0xD4, 0xD0, 0xC8)));
    private static readonly IPen ShadowPen = new Pen(new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80)));
    private static readonly IPen DarkShadowPen = new Pen(new SolidColorBrush(Color.FromRgb(0x40, 0x40, 0x40)));

    /// <summary>Black, for the glyphs inside title-bar buttons. Chrome tones are too pale to read at 14px.</summary>
    private static readonly IPen GlyphPen = new Pen(new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0x00)));

    /// <summary>
    /// A control's own <c>BackColor</c>/<c>ForeColor</c> when it sets one, else null.
    ///
    /// <para>⛔ Without this the canvas drew classic chrome and IGNORED the colours the property
    /// grid had just written: setting BackColor changed the document, the generated code and the
    /// running program, and nothing at all on screen — which reads as "setting BackColor does not
    /// work". The value is the document's own text, so it parses the same "#rrggbb" / "#rgb" /
    /// bare-name vocabulary the catalog accepts.</para>
    ///
    /// <para>⚠ An unparseable value returns null and the control keeps its system colour, rather
    /// than falling back to black or throwing. D9 already FREEZES such a value in the grid with its
    /// reason; the canvas's job is to not make it worse.</para>
    /// </summary>
    private static IBrush? ControlColour(FormControl control, string property) =>
        control.Properties.TryGetValue(property, out var text)
        && !string.IsNullOrWhiteSpace(text)
        && Color.TryParse(text, out var colour)
            ? new SolidColorBrush(colour)
            : null;

    /// <summary>The alignment grid's dots — VB6's single most recognisable detail.</summary>
    private static readonly IBrush GridDotBrush = new SolidColorBrush(Color.FromRgb(0x70, 0x70, 0x70));

    /// <summary>Web cell guides. Not a VB6 idea, and deliberately still diagrammatic.</summary>
    private static readonly IPen GridPen = new Pen(
        new SolidColorBrush(Color.FromRgb(0x90, 0x90, 0x90)), dashStyle: DashStyle.Dash);

    /// <summary>
    /// The item rules inside a ListBox and the cross inside a PictureBox.
    ///
    /// <para>⚠ Mid grey, not light grey. These sit on WHITE, and at #C0C0C0 they were technically
    /// drawn and effectively invisible — a short ListBox read as a blank box indistinguishable from
    /// a TextBox, which is the thing the rules exist to prevent.</para>
    /// </summary>
    private static readonly IPen RowPen = new Pen(new SolidColorBrush(Color.FromRgb(0xA0, 0xA0, 0xA0)));

    // ⚠ VB6 marks a selection with HANDLES ALONE — no outline. Solid navy squares, which read
    // against the form face and a white control interior alike. These are the FORM's own grips;
    // a selected control's handles are white with a black border (PrimaryHandleBrush), as VS draws
    // the primary of a multi-selection.
    private static readonly IBrush HandleBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0x80));

    /// <summary>The primary's grab handles: white fill, black border (VS), distinct from the dashed secondary outline.</summary>
    private static readonly IBrush PrimaryHandleBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));

    /// <summary>A GridPanel's track labels and resize grips.</summary>
    private static readonly IBrush GridChromeBrush = new SolidColorBrush(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF));
    private static readonly IPen GridChromePen = new Pen(new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80)));
    private static readonly IBrush GridChromeInk = new SolidColorBrush(Color.FromRgb(0x30, 0x30, 0x30));

    /// <summary>
    /// The outline on a secondary member of a multi-selection: the primary's navy, dashed so the two
    /// are distinguishable at a glance without a second colour to learn.
    /// </summary>
    private static readonly IPen SecondarySelectionPen = new Pen(
        new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0x80)), 1,
        new DashStyle(new double[] { 3, 3 }, 0));

    /// <summary>The rubber band: a faint wash so controls stay readable underneath it.</summary>
    private static readonly IBrush MarqueeBrush =
        new SolidColorBrush(Color.FromArgb(0x30, 0x00, 0x00, 0x80));

    private static readonly IPen MarqueePen = new Pen(
        new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0x80)), 1,
        new DashStyle(new double[] { 2, 2 }, 0));
    private static readonly IPen HandlePen = new Pen(new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0x00)));

    /// <summary>The Type Here caption's ink — grey, so the prompt never reads as a real item.</summary>
    private static readonly IBrush SlotInkBrush = new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80));

    /// <summary>
    /// An idle Type Here slot's border: dashed and grey, the same "this is not a thing yet"
    /// vocabulary the rubber band and a secondary selection are drawn in.
    /// </summary>
    private static readonly IPen SlotPen = new Pen(
        new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80)), 1,
        new DashStyle(new double[] { 2, 2 }, 0));

    /// <summary>
    /// The slot being edited: a SOLID selection-coloured border, so the one slot a keystroke will
    /// land in is distinguishable at a glance from the other slot that can be visible at the same
    /// time (a strip's own and an open item's dropdown are both on screen).
    /// </summary>
    private static readonly IPen ActiveSlotPen = new Pen(
        new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0x80)));

    /// <summary>Side of a CheckBox tick or RadioButton bullet, before it is clamped to the bounds.</summary>
    private const double GlyphSide = 13;

    /// <summary>Form units between alignment dots — VB6's default grid.</summary>
    private const double GridStep = 8;

    /// <summary>
    /// Rounds a form-space coordinate to the alignment grid.
    ///
    /// <para>⛔ The canvas DREW the grid and snapped to nothing, so the dots were decoration and two
    /// controls dropped side by side were one or two pixels out of line with no way to tell. A grid
    /// you can see and cannot feel is worse than no grid: it implies an alignment the document does
    /// not have.</para>
    ///
    /// <para>⚠ <b>Alt bypasses it</b>, which is the convention in both VB6 and VS. Without an
    /// escape the designer cannot express a deliberate odd offset at all, and "snap" becomes
    /// "you may not".</para>
    /// </summary>
    private static int Snap(double value, KeyModifiers modifiers) =>
        modifiers.HasFlag(KeyModifiers.Alt)
            ? (int)Math.Round(value)
            : (int)(Math.Round(value / GridStep) * GridStep);

    /// <summary>
    /// Canvas height of the drawn title bar. FIXED, not scaled with the form: it is window chrome
    /// rather than part of the form's own coordinate space, and a scaled one becomes an illegible
    /// smear at low zoom.
    /// </summary>
    private const double TitleBarHeight = 18;

    // One each, for the life of the type — see UpdateCursor.
    private static readonly Cursor ArrowCursor = new(StandardCursorType.Arrow);
    private static readonly Cursor SizeAllCursor = new(StandardCursorType.SizeAll);
    private static readonly Cursor WestEastCursor = new(StandardCursorType.SizeWestEast);
    private static readonly Cursor NorthSouthCursor = new(StandardCursorType.SizeNorthSouth);
}

/// <summary>
/// A toolbox control dropped on the canvas, in FORM coordinates.
///
/// <para>⚠ Form space, not canvas pixels — the canvas has already applied its transform. A request
/// carrying canvas pixels would place controls correctly at 100% zoom and wrongly at every other,
/// which is the class of bug that only shows up on someone else's monitor.</para>
/// </summary>
/// <param name="NewComClsid">For a NewCOM toolbox entry, WHICH installed control — every one is kind <c>NewComControl</c>.</param>
public sealed record FormControlDropRequest(string Kind, int X, int Y, string? NewComClsid = null);
