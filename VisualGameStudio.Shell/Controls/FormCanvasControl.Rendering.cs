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

public partial class FormCanvasControl : Control
{
    /// <summary>
    /// The EAGER path: recomputes and writes <see cref="TypeHereBounds"/> the moment an input to it
    /// changes, OUTSIDE any render pass — so by the time Render runs, the value it computes is the
    /// value already published and its own publish is a no-op. See
    /// <see cref="PublishTypeHereBoundsFromRender"/> for why this must exist.
    /// </summary>
    private void RefreshTypeHereBounds()
    {
        if (ComputeTypeHereBounds() is { } bounds)
        {
            _latestTypeHereBounds = bounds;
            TypeHereBounds = bounds;
        }
    }

    /// <summary>
    /// Render's publish of <see cref="TypeHereBounds"/>.
    ///
    /// <para>⛔⛔ OWNER'S REPORT (2026-09-24): "the text was typed NOT in the Type Here". The overlay
    /// TextBox sat at its default spot (editor-local 0,0, auto size) in the running IDE while
    /// <c>TypeHereBounds</c> held the right rectangle. MEASURED cause: <c>TypeHereBounds</c> used to
    /// be WRITTEN here, inside Render; the <c>SlotBounds</c> binding delivers it synchronously, so
    /// <see cref="FormTypeHereEditor"/> set the box's Padding/FontSize/Canvas.Left/Width — every one
    /// of them AffectsMeasure/Arrange — DURING THE RENDER PASS, and Avalonia throws
    /// <c>InvalidOperationException: Visual was invalidated during the render pass</c>
    /// (<c>CompositingRenderer.AddDirty</c>). The binding pipeline SWALLOWS it: no crash, no log a
    /// user sees, and the positioning never runs. Keeping <c>TypeHereBounds</c> out of
    /// <c>AffectsRender</c> only stopped THIS control re-entering; it never protected the subscriber.</para>
    ///
    /// <para>So no change is ever raised from inside Render. The eager path
    /// (<see cref="RefreshTypeHereBounds"/>, driven from <see cref="OnPropertyChanged"/> for every
    /// input — including <c>Bounds</c>) normally has the value right already, and then this is a
    /// no-op. When it is not (a render invalidated without a property change, e.g. a drag moving
    /// the strip in place), the write is POSTED to run after the render pass instead — one frame
    /// late, never dropped, never inside the render.</para>
    /// </summary>
    private void PublishTypeHereBoundsFromRender(Rect bounds)
    {
        _latestTypeHereBounds = bounds;
        if (bounds == TypeHereBounds || _typeHereBoundsWritePosted)
        {
            return;
        }

        _typeHereBoundsWritePosted = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _typeHereBoundsWritePosted = false;
            TypeHereBounds = _latestTypeHereBounds;
        });
    }

    /// <summary>
    /// The eight grab points, drawn at <see cref="FormCanvasTransform.HandleReach"/> so what the
    /// user aims at is what <c>HandleAt</c> tests. A handle drawn larger than its hit area is a
    /// control that ignores clicks near its own corner; drawn smaller, it grabs when the user meant
    /// to select.
    /// </summary>
    private static void DrawHandles(DrawingContext context, Rect bounds)
    {
        var reach = FormCanvasTransform.HandleReach;

        foreach (var centre in new[]
        {
            bounds.TopLeft, new Point(bounds.Center.X, bounds.Y), bounds.TopRight,
            new Point(bounds.Right, bounds.Center.Y), bounds.BottomRight,
            new Point(bounds.Center.X, bounds.Bottom), bounds.BottomLeft,
            new Point(bounds.X, bounds.Center.Y)
        })
        {
            context.DrawRectangle(
                PrimaryHandleBrush,
                HandlePen,
                new Rect(centre.X - reach, centre.Y - reach, reach * 2, reach * 2));
        }
    }

    /// <summary>
    /// Centres the form in the viewport at a zoom that fits, never enlarging past 1:1.
    ///
    /// <para>⚠ Recomputed per render rather than stored, because it depends on
    /// <see cref="Visual.Bounds"/>, which changes on every resize and dock move. A stored fit goes
    /// stale on the first tab drag and the form drifts off the edge of the canvas.</para>
    ///
    /// <para>⛔ <b>Public because it is the single authority, not because a test wanted in.</b> The
    /// form is CENTRED at a fitted zoom, so canvas coordinates are not form coordinates and anything
    /// that needs to know where a control is on screen must ask this. The alternative — each caller
    /// re-deriving the margin and the centring — is exactly how <c>MinimapControl</c> ended up with
    /// three copies that drifted, where the picture looks right and the clicks land somewhere else.</para>
    /// </summary>
    public static FormCanvasTransform Fit(FormDocument document, Size viewport)
    {
        var surface = FormCanvasTransform.SurfaceSize(document);
        var width = surface.Width;
        var height = surface.Height;

        if (viewport.Width <= 0 || viewport.Height <= 0)
        {
            return new FormCanvasTransform();
        }

        const double margin = 24;
        var zoom = Math.Min(
            Math.Max(1, viewport.Width - (margin * 2)) / width,
            Math.Max(1, viewport.Height - (margin * 2)) / height);
        zoom = Math.Min(1.0, zoom);

        var pan = new Vector(
            (viewport.Width - (width * zoom)) / 2,
            (viewport.Height - (height * zoom)) / 2);

        return new FormCanvasTransform(zoom, pan);
    }

    /// <summary>
    /// The form itself: a WINDOW is drawn the way VB6 draws it (title bar, raised frame, alignment grid); a Canvas
    /// PAGE gets the alignment grid and an outline, and no frame (spec 2026-09-27 §2.4).
    ///
    /// <para>⚠ The title bar sits ABOVE the surface rectangle because the form's coordinate space is
    /// its CLIENT area — <c>Width</c>/<c>Height</c> are the client size, exactly as WinForms'
    /// <c>ClientSize</c> is. Drawing it inside would make every control's Y look 18px wrong.</para>
    /// </summary>
    /// <summary>
    /// The GridPanel whose chrome should be active: the panel itself, or the panel that owns the
    /// selected child. Null for every other selection.
    /// </summary>
    private static FormControl? GridPanelFor(FormDocument document, FormControl? selected)
    {
        if (selected == null)
        {
            return null;
        }

        if (FormGridPanel.Is(selected))
        {
            return selected;
        }

        var parent = document.ParentOf(selected);
        return FormGridPanel.Is(parent) ? parent : null;
    }

    private static Rect? GridPanelBounds(FormDocument document, FormControl panel)
    {
        var entry = FormCanvasTransform.Layout(document)
            .FirstOrDefault(e => ReferenceEquals(e.Control, panel));
        return entry.Control == null ? null : entry.Bounds;
    }

    private (FormControl Panel, Rect Bounds, IReadOnlyList<Rect> Cols, IReadOnlyList<Rect> Rows)? GridChromeData(
        FormDocument document)
    {
        var panel = GridPanelFor(document, SelectedControl);
        if (panel == null || GridPanelBounds(document, panel) is not { } bounds)
        {
            return null;
        }

        var layout = FormGridPanel.LayoutOf(panel);
        return (panel, bounds,
            FormGridLayout.TrackRects(layout, bounds.Size, columns: true),
            FormGridLayout.TrackRects(layout, bounds.Size, columns: false));
    }

    private void DrawGridChrome(DrawingContext context, FormDocument document)
    {
        if (GridChromeData(document) is not { } chrome)
        {
            return;
        }

        var panelCanvas = _transform.ToCanvas(chrome.Bounds);
        context.DrawRectangle(null, GridChromePen, panelCanvas);

        var selectedColumn = _gridSelectedTrackPanel == chrome.Panel && _gridSelectedTrackColumns;
        var selectedRow = _gridSelectedTrackPanel == chrome.Panel && !_gridSelectedTrackColumns;

        if (selectedColumn && _gridSelectedTrackIndex >= 0 && _gridSelectedTrackIndex < chrome.Cols.Count)
        {
            var track = chrome.Cols[_gridSelectedTrackIndex];
            context.DrawRectangle(MarqueeBrush, GridChromePen, _transform.ToCanvas(new Rect(
                chrome.Bounds.X + track.X, chrome.Bounds.Y, track.Width, chrome.Bounds.Height)));
        }

        if (selectedRow && _gridSelectedTrackIndex >= 0 && _gridSelectedTrackIndex < chrome.Rows.Count)
        {
            var track = chrome.Rows[_gridSelectedTrackIndex];
            context.DrawRectangle(MarqueeBrush, GridChromePen, _transform.ToCanvas(new Rect(
                chrome.Bounds.X, chrome.Bounds.Y + track.Y, chrome.Bounds.Width, track.Height)));
        }

        if (_gridHeaderDragPanel == chrome.Panel && _gridHeaderDragFrom != _gridHeaderDragTo)
        {
            var tracks = _gridHeaderDragColumns ? chrome.Cols : chrome.Rows;
            if (_gridHeaderDragTo >= 0 && _gridHeaderDragTo < tracks.Count)
            {
                var track = tracks[_gridHeaderDragTo];
                context.DrawRectangle(GridChromeBrush, GridChromePen, _transform.ToCanvas(_gridHeaderDragColumns
                    ? new Rect(chrome.Bounds.X + track.X, chrome.Bounds.Y, track.Width, chrome.Bounds.Height)
                    : new Rect(chrome.Bounds.X, chrome.Bounds.Y + track.Y, chrome.Bounds.Width, track.Height)));
            }
        }

        for (var i = 0; i < chrome.Cols.Count; i++)
        {
            var (label, plus, minus) = ChromeHeaderRects(chrome.Bounds, chrome.Cols[i], columns: true);
            DrawChromeBadge(context, label, ColumnLabel(i));
            if (selectedColumn && i == _gridSelectedTrackIndex)
            {
                DrawChromeBadge(context, plus, "+");
                DrawChromeBadge(context, minus, "\u2212");
            }
        }

        for (var i = 0; i < chrome.Rows.Count; i++)
        {
            var (label, plus, minus) = ChromeHeaderRects(chrome.Bounds, chrome.Rows[i], columns: false);
            DrawChromeBadge(context, label, (i + 1).ToString(CultureInfo.InvariantCulture));
            if (selectedRow && i == _gridSelectedTrackIndex)
            {
                DrawChromeBadge(context, plus, "+");
                DrawChromeBadge(context, minus, "\u2212");
            }
        }

        // Internal boundaries only: the outer edge moves the panel, not a track.
        for (var i = 0; i + 1 < chrome.Cols.Count; i++)
        {
            var formX = chrome.Bounds.X + ((chrome.Cols[i].Right + chrome.Cols[i + 1].X) / 2);
            var top = _transform.ToCanvas(new Point(formX, chrome.Bounds.Y));
            var bottom = _transform.ToCanvas(new Point(formX, chrome.Bounds.Bottom));
            context.DrawLine(GridChromePen, top, bottom);
            context.DrawRectangle(GridChromeBrush, GridChromePen,
                new Rect(top.X - 2, top.Y + 14, 4, 16));
        }

        for (var i = 0; i + 1 < chrome.Rows.Count; i++)
        {
            var formY = chrome.Bounds.Y + ((chrome.Rows[i].Bottom + chrome.Rows[i + 1].Y) / 2);
            var left = _transform.ToCanvas(new Point(chrome.Bounds.X, formY));
            var right = _transform.ToCanvas(new Point(chrome.Bounds.Right, formY));
            context.DrawLine(GridChromePen, left, right);
            context.DrawRectangle(GridChromeBrush, GridChromePen,
                new Rect(left.X + 14, left.Y - 2, 16, 4));
        }
    }

    private (Rect Label, Rect Plus, Rect Minus) ChromeHeaderRects(Rect panelBounds, Rect track, bool columns)
    {
        var cell = _transform.ToCanvas(columns
            ? new Rect(panelBounds.X + track.X, panelBounds.Y, track.Width, panelBounds.Height)
            : new Rect(panelBounds.X, panelBounds.Y + track.Y, panelBounds.Width, track.Height));
        var label = columns
            ? new Rect(cell.X + 2, cell.Y + 2, 14, 11)
            : new Rect(cell.X + 2, cell.Y + 15, 14, 11);
        return (label, new Rect(label.Right + 2, label.Y, 14, 11),
            new Rect(label.Right + 18, label.Y, 14, 11));
    }

    private static void DrawChromeBadge(DrawingContext context, Rect rect, string text)
    {
        context.DrawRectangle(GridChromeBrush, GridChromePen, rect);
        context.DrawText(Text(text, GridChromeInk, 8), new Point(rect.X + 3, rect.Y - 1));
    }

    private bool TryGridChromeAction(FormDocument document, Point canvasPoint, PointerPressedEventArgs e)
    {
        if (GridChromeData(document) is not { } chrome)
        {
            return false;
        }

        for (var i = 0; i < chrome.Cols.Count; i++)
        {
            var (label, plus, minus) = ChromeHeaderRects(chrome.Bounds, chrome.Cols[i], columns: true);
            if (label.Contains(canvasPoint))
            {
                _gridSelectedTrackPanel = chrome.Panel;
                _gridSelectedTrackColumns = true;
                _gridSelectedTrackIndex = i;
                BeginGridHeaderDrag(chrome.Panel, columns: true, i, canvasPoint, e);
                InvalidateVisual();
                return true;
            }

            var isSelected = _gridSelectedTrackPanel == chrome.Panel &&
                             _gridSelectedTrackColumns &&
                             _gridSelectedTrackIndex == i;
            if (isSelected && plus.Contains(canvasPoint))
            {
                if (FormGridPanel.InsertTrack(chrome.Panel, columns: true, i + 1))
                {
                    CommitChromeEdit();
                }

                return true;
            }

            if (isSelected && minus.Contains(canvasPoint))
            {
                if (FormGridPanel.RemoveTrack(chrome.Panel, columns: true, i, out _))
                {
                    _gridSelectedTrackIndex = -1;
                    CommitChromeEdit();
                }

                return true;
            }
        }

        for (var i = 0; i < chrome.Rows.Count; i++)
        {
            var (label, plus, minus) = ChromeHeaderRects(chrome.Bounds, chrome.Rows[i], columns: false);
            if (label.Contains(canvasPoint))
            {
                _gridSelectedTrackPanel = chrome.Panel;
                _gridSelectedTrackColumns = false;
                _gridSelectedTrackIndex = i;
                BeginGridHeaderDrag(chrome.Panel, columns: false, i, canvasPoint, e);
                InvalidateVisual();
                return true;
            }

            var isSelected = _gridSelectedTrackPanel == chrome.Panel &&
                             !_gridSelectedTrackColumns &&
                             _gridSelectedTrackIndex == i;
            if (isSelected && plus.Contains(canvasPoint))
            {
                if (FormGridPanel.InsertTrack(chrome.Panel, columns: false, i + 1))
                {
                    CommitChromeEdit();
                }

                return true;
            }

            if (isSelected && minus.Contains(canvasPoint))
            {
                if (FormGridPanel.RemoveTrack(chrome.Panel, columns: false, i, out _))
                {
                    _gridSelectedTrackIndex = -1;
                    CommitChromeEdit();
                }

                return true;
            }
        }

        return false;
    }

    private void BeginGridHeaderDrag(
        FormControl panel, bool columns, int index, Point canvasPoint, PointerPressedEventArgs e)
    {
        _gridHeaderDragPanel = panel;
        _gridHeaderDragColumns = columns;
        _gridHeaderDragFrom = index;
        _gridHeaderDragTo = index;
        e.Pointer.Capture(this);
    }

    private bool UpdateGridHeaderDrag(FormDocument document, PointerEventArgs e)
    {
        if (_gridHeaderDragPanel is not { } panel || GridChromeData(document) is not { } chrome ||
            !ReferenceEquals(chrome.Panel, panel))
        {
            return false;
        }

        var formPoint = _transform.ToForm(e.GetPosition(this));
        var tracks = _gridHeaderDragColumns ? chrome.Cols : chrome.Rows;
        var position = _gridHeaderDragColumns ? formPoint.X - chrome.Bounds.X : formPoint.Y - chrome.Bounds.Y;
        var target = 0;
        var best = double.MaxValue;
        for (var i = 0; i < tracks.Count; i++)
        {
            var centre = _gridHeaderDragColumns
                ? tracks[i].X + (tracks[i].Width / 2)
                : tracks[i].Y + (tracks[i].Height / 2);
            var distance = Math.Abs(position - centre);
            if (distance < best)
            {
                best = distance;
                target = i;
            }
        }

        if (target != _gridHeaderDragTo)
        {
            _gridHeaderDragTo = target;
            InvalidateVisual();
        }

        e.Handled = true;
        return true;
    }

    private void FinishGridHeaderDrag()
    {
        var panel = _gridHeaderDragPanel;
        var columns = _gridHeaderDragColumns;
        var from = _gridHeaderDragFrom;
        var to = _gridHeaderDragTo;
        _gridHeaderDragPanel = null;
        _gridHeaderDragFrom = -1;
        _gridHeaderDragTo = -1;

        if (panel != null && from >= 0 && to >= 0 && from != to &&
            FormGridPanel.MoveTrack(panel, columns, from, to))
        {
            _gridSelectedTrackColumns = columns;
            _gridSelectedTrackIndex = to;
            CommitChromeEdit();
        }
    }

    private void CommitChromeEdit()
    {
        var command = CommitGeometryCommand;
        if (command?.CanExecute(null) == true)
        {
            command.Execute(null);
        }

        InvalidateVisual();
    }

    private static string ColumnLabel(int index)
    {
        var text = "";
        var value = index;
        do
        {
            text = (char)('A' + (value % 26)) + text;
            value = (value / 26) - 1;
        }
        while (value >= 0);
        return text;
    }

    private bool TryBeginGridTrackResize(FormDocument document, Point canvasPoint, PointerPressedEventArgs e)
    {
        if (GridChromeData(document) is not { } chrome)
        {
            return false;
        }

        var formPoint = _transform.ToForm(canvasPoint);
        var reach = FormCanvasTransform.HandleReach / Math.Max(0.01, _transform.Zoom);

        for (var i = 0; i + 1 < chrome.Cols.Count; i++)
        {
            var boundary = chrome.Bounds.X + ((chrome.Cols[i].Right + chrome.Cols[i + 1].X) / 2);
            if (Math.Abs(formPoint.X - boundary) <= reach &&
                formPoint.Y >= chrome.Bounds.Y && formPoint.Y <= chrome.Bounds.Bottom)
            {
                _gridTrackPanel = chrome.Panel;
                _gridTrackColumns = true;
                _gridTrackIndex = i;
                _dragOrigin = canvasPoint;
                _dragChanged = false;
                e.Pointer.Capture(this);
                return true;
            }
        }

        for (var i = 0; i + 1 < chrome.Rows.Count; i++)
        {
            var boundary = chrome.Bounds.Y + ((chrome.Rows[i].Bottom + chrome.Rows[i + 1].Y) / 2);
            if (Math.Abs(formPoint.Y - boundary) <= reach &&
                formPoint.X >= chrome.Bounds.X && formPoint.X <= chrome.Bounds.Right)
            {
                _gridTrackPanel = chrome.Panel;
                _gridTrackColumns = false;
                _gridTrackIndex = i;
                _dragOrigin = canvasPoint;
                _dragChanged = false;
                e.Pointer.Capture(this);
                return true;
            }
        }

        return false;
    }

    private bool UpdateGridTrackDrag(FormDocument document, PointerEventArgs e)
    {
        if (_gridTrackPanel is not { } panel || _gridTrackIndex < 0 ||
            GridChromeData(document) is not { } chrome)
        {
            return false;
        }

        var formPoint = _transform.ToForm(e.GetPosition(this));
        var tracks = _gridTrackColumns ? chrome.Cols : chrome.Rows;
        if (_gridTrackIndex >= tracks.Count)
        {
            return false;
        }

        var start = _gridTrackColumns
            ? chrome.Bounds.X + tracks[_gridTrackIndex].X
            : chrome.Bounds.Y + tracks[_gridTrackIndex].Y;
        var size = (int)Math.Round(_gridTrackColumns ? formPoint.X - start : formPoint.Y - start);
        if (size < 8)
        {
            size = 8;
        }

        if (FormGridPanel.ResizeTrack(panel, _gridTrackColumns, _gridTrackIndex, size))
        {
            _dragChanged = true;
            InvalidateVisual();
        }

        e.Handled = true;
        return true;
    }

    private void DrawSurface(DrawingContext context, FormDocument document)
    {
        var size = FormCanvasTransform.SurfaceSize(document);
        var surface = _transform.ToCanvas(new Rect(0, 0, size.Width, size.Height));

        // ⛔ TARGET-only, deliberately (plan Traps): the title bar and frame say "this is a WINDOW", which a page never
        // is, however it is laid out — dressing one up as a window would claim a shape the browser will never give it.
        // Every other decision below is about the VOCABULARY.
        var isWindow = document.Target == FormTarget.WinForms;

        // A document that speaks PIXELS (a .blform, or a Canvas page — FormVocabulary) is designed on the alignment
        // grid (spec 2026-09-27 §2.4).
        var isPixel = FormVocabulary.IsPixel(document);

        // Cells are a Grid-only idea. ⚠ DELIBERATELY `Layout?.Kind`, not FormVocabulary.LayoutOf: LayoutOf reads a
        // missing <Layout> as Grid for VOCABULARY purposes, but drawing cells needs the page's actual Cols/Rows, and a
        // layout-less page has none — so it draws no cells (and PlaceOnWeb refuses drops on it). Such a page is
        // legacy; piece 4 retires .blwebform.
        var isGrid = !isWindow && document.Layout?.Kind == FormLayoutKind.Grid;

        // A PAGE is outlined and captioned ABOVE its surface — never given a title bar. ⚠ A Flow page keeps what it had
        // (neither): unchanged by this task.
        var isOutlinedPage = !isWindow && (isGrid || isPixel);

        if (isWindow)
        {
            var title = new Rect(
                surface.X, Math.Max(0, surface.Y - TitleBarHeight), surface.Width, TitleBarHeight);

            context.FillRectangle(TitleBarBrush, title);
            Bevel(context, new Rect(
                title.X - 2, title.Y - 2, title.Width + 4, surface.Height + title.Height + 4), raised: true);

            var captionRight = DrawTitleBarButtons(context, title);

            var caption = document.Text ?? document.Name;
            if (!string.IsNullOrEmpty(caption) && captionRight > title.X + 8)
            {
                // ⚠ Clipped to where the BUTTONS start, not to the title bar. A long caption
                // running under the close box is the one detail that instantly reads as "not a
                // real window".
                using (context.PushClip(new Rect(
                    title.X, title.Y, captionRight - title.X, title.Height)))
                {
                    context.DrawText(Text(caption, CaptionBrush), new Point(title.X + 4, title.Y + 2));
                }
            }
        }

        // D1: the Form's own BackColor, when it sets one — the running window's client area is that colour.
        context.FillRectangle(FormSurfaceColour(document) ?? SurfaceBrush, surface);

        if (isPixel)
        {
            DrawAlignmentGrid(context, size, surface);
        }

        if (isOutlinedPage)
        {
            context.DrawRectangle(null, ShadowPen, surface);
        }

        // ⛔ The web cell guides, UNDER the controls. Without them a Grid page is a blank rectangle with no clue where
        // a drop will land — the cells are the only thing on screen that says what its geometry even means.
        if (isGrid)
        {
            foreach (var (_, _, cell) in FormGridLayout.Cells(document.Layout!, size))
            {
                context.DrawRectangle(null, GridPen, _transform.ToCanvas(cell));
            }
        }

        if (isOutlinedPage)
        {
            var pageCaption = document.Text ?? document.Name;
            if (!string.IsNullOrEmpty(pageCaption))
            {
                context.DrawText(
                    Text(pageCaption, LabelBrush),
                    new Point(surface.X + 4, Math.Max(0, surface.Y - 16)));
            }
        }
    }

    /// <summary>
    /// Minimise, maximise and close — three raised boxes at the right of the title bar.
    ///
    /// <para>⚠ Decoration, and the ONLY decoration on this canvas that depicts something the user
    /// cannot change. They are not hit-tested and do nothing: a close box that closed the designer
    /// would be a trap, and one that closed the form being designed means nothing at design time.
    /// They are here because a title bar without them does not read as a window.</para>
    ///
    /// <para>Returns the x where the buttons begin, so the caption can be clipped short of them.</para>
    /// </summary>
    private static double DrawTitleBarButtons(DrawingContext context, Rect title)
    {
        const double side = 14;
        const double gap = 2;

        // Nothing at all rather than a smear: a narrow form gets its caption and no buttons.
        if (title.Width < (side * 3) + (gap * 2) + 24)
        {
            return title.Right;
        }

        var top = title.Y + ((title.Height - side) / 2);
        var close = new Rect(title.Right - 2 - side, top, side, side);
        var maximise = new Rect(close.X - gap - side, top, side, side);
        var minimise = new Rect(maximise.X - gap - side, top, side, side);

        foreach (var box in new[] { minimise, maximise, close })
        {
            context.FillRectangle(SurfaceBrush, box);
            Bevel(context, box, raised: true);
        }

        // Minimise: a bar sitting on the floor of the box.
        context.DrawLine(GlyphPen,
            new Point(minimise.X + 3, minimise.Bottom - 4),
            new Point(minimise.Right - 4, minimise.Bottom - 4));

        // Maximise: a rectangle with a doubled top edge, which is how Win95 drew a title bar.
        var pane = new Rect(maximise.X + 3, maximise.Y + 3, side - 7, side - 7);
        context.DrawRectangle(null, GlyphPen, pane);
        context.DrawLine(GlyphPen, new Point(pane.X, pane.Y + 1), new Point(pane.Right, pane.Y + 1));

        // Close: an X, inset so it does not touch the bevel.
        context.DrawLine(GlyphPen,
            new Point(close.X + 4, close.Y + 4), new Point(close.Right - 4, close.Bottom - 4));
        context.DrawLine(GlyphPen,
            new Point(close.Right - 4, close.Y + 4), new Point(close.X + 4, close.Bottom - 4));

        return minimise.X - 4;
    }

    /// <summary>
    /// VB6's alignment dots: one pixel every <see cref="GridStep"/> form units.
    ///
    /// <para>⚠ Skipped once the spacing falls below about 4 canvas pixels. Zoomed out, dots that
    /// close stop reading as a grid and turn the form face into grey noise — and there are
    /// thousands of them, so it is the one thing here that could cost a frame.</para>
    /// </summary>
    private void DrawAlignmentGrid(DrawingContext context, Size size, Rect surface)
    {
        var step = GridStep * _transform.Zoom;
        if (step < 4)
        {
            return;
        }

        using (context.PushClip(surface))
        {
            for (var x = GridStep; x < size.Width; x += GridStep)
            {
                for (var y = GridStep; y < size.Height; y += GridStep)
                {
                    var dot = _transform.ToCanvas(new Rect(x, y, 1, 1)).TopLeft;
                    context.FillRectangle(GridDotBrush, new Rect(dot.X, dot.Y, 1, 1));
                }
            }
        }
    }

    /// <summary>
    /// A Win95 bevel: two lit edges top-left, two unlit bottom-right, swapped for sunken.
    ///
    /// <para>This one helper is every piece of chrome on the canvas — a raised Button, a sunken
    /// TextBox, a form frame. Drawn as lines rather than nested rectangles so the corners meet the
    /// way the real thing does.</para>
    /// </summary>
    private static void Bevel(DrawingContext context, Rect r, bool raised)
    {
        if (r.Width < 4 || r.Height < 4)
        {
            return;
        }

        var outerTopLeft = raised ? HighlightPen : ShadowPen;
        var innerTopLeft = raised ? FacePen : DarkShadowPen;
        var outerBottomRight = raised ? DarkShadowPen : HighlightPen;
        var innerBottomRight = raised ? ShadowPen : FacePen;

        // Outer ring.
        context.DrawLine(outerTopLeft, r.TopLeft, new Point(r.Right - 1, r.Y));
        context.DrawLine(outerTopLeft, r.TopLeft, new Point(r.X, r.Bottom - 1));
        context.DrawLine(outerBottomRight, new Point(r.X, r.Bottom - 1), new Point(r.Right - 1, r.Bottom - 1));
        context.DrawLine(outerBottomRight, new Point(r.Right - 1, r.Y), new Point(r.Right - 1, r.Bottom - 1));

        // Inner ring.
        var i = new Rect(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
        context.DrawLine(innerTopLeft, i.TopLeft, new Point(i.Right - 1, i.Y));
        context.DrawLine(innerTopLeft, i.TopLeft, new Point(i.X, i.Bottom - 1));
        context.DrawLine(innerBottomRight, new Point(i.X, i.Bottom - 1), new Point(i.Right - 1, i.Bottom - 1));
        context.DrawLine(innerBottomRight, new Point(i.Right - 1, i.Y), new Point(i.Right - 1, i.Bottom - 1));
    }

    /// <summary>
    /// Draws one control as the shape its CATALOG ROW asks for.
    ///
    /// <para>⛔ Still a schematic (D-WYSIWYG) — flat, obviously diagrammatic, and not a claim about
    /// what the running program looks like. The point is only that the kinds are TELLABLE APART: one
    /// rectangle for all ten made a populated form unreadable, because a Button, a CheckBox and a
    /// TextBox were pixel-identical and only the label text differed.</para>
    ///
    /// <para>⛔ The shape comes from <see cref="FormSchematic"/> on the catalog row, never from a
    /// switch over <c>control.Kind</c> here. A switch keyed on kind is a SECOND list of controls,
    /// and this repo has been bitten by exactly that: it falls to its default the day a row is
    /// added, and the symptom is a new control that silently draws as a plain box.</para>
    /// </summary>
    private CaptionDraw? DrawControl(DrawingContext context, FormControl control, Rect bounds)
    {
        // ⚠ No selected/unselected variant here, deliberately. VB6 marks a selection with its eight
        // handles and NOTHING else — a control does not change colour or gain an outline when you
        // click it. DrawHandles, called after every control is painted, is the whole indication.
        var definition = FormControlCatalog.Find(control.Kind);
        var schematic = definition?.Schematic ?? FormSchematic.Input;

        // The control's own colours win over the system ones. `face` is what a chrome-coloured
        // control fills with, `client` what a white-interior one does — a BackColor overrides
        // whichever of the two this schematic uses.
        var back = ControlColour(control, "BackColor");
        var face = back ?? SurfaceBrush;
        var client = back ?? WindowBrush;

        // ⛔ Owner click-through D1 (2026-09-30): an AMBIENT ForeColor the control does not set is its container's /
        // the Form's — the running form inks a Label on a red-text Form red, and the canvas drew it black.
        var ink = ControlColour(control, "ForeColor") ?? InheritedColour(control, definition, "ForeColor") ?? LabelBrush;

        // ⛔ D1: the caption's EFFECTIVE font (own, else the nearest container's, else the Form's — FormAmbient, the one
        // rule the grid's Font parts use). Null when no Font is set anywhere up the chain: the schematic's own caption.
        var font = CaptionFontOf(control, definition);

        // The control's own Text if it has one, else its id — a box with no label is unidentifiable
        // on a schematic, which is the one thing the canvas has to get right. ⛔ The SAME answer the
        // layout sized this control's cell from (FormCanvasTransform.Caption): an item's accelerator
        // is resolved, so "&Open" draws as "Open" with the O underlined, as the running form does.
        var (label, underline) = FormCanvasTransform.Caption(control);

        // ⚠ What was drawn is RETURNED, never stored here: the live canvas discards it, and only
        // Render's test-only caption log (null on every real canvas) records it — see
        // RenderDocumentForTest.
        return DrawSchematic(context, schematic, bounds, label, face, client, ink, underline, font);
    }

    /// <summary>
    /// A caption's own font (D1): the family, the size in form pixels at 1:1 (points × 96/72), and the styles. The draw
    /// multiplies the size by the canvas zoom, as the control's rectangle is.
    /// </summary>
    public sealed record CaptionFont(string Family, double SizeAtOne, bool Bold, bool Italic, bool Underline, bool Strikeout)
    {
        public Typeface Typeface => new(
            new FontFamily(Family), Italic ? FontStyle.Italic : FontStyle.Normal, Bold ? FontWeight.Bold : FontWeight.Normal);
    }

    /// <summary>
    /// The font <paramref name="control"/>'s caption is drawn in: its own usable Font, else what it INHERITS
    /// (<see cref="FormAmbient.Inherited"/> — nearest container, then the Form). ⚠ Null — the schematic's fixed caption —
    /// when the kind has no Font row, or when nothing up the chain sets one (the inherited answer is then only the Form
    /// row's catalog default): an untouched form draws exactly as it always has, and its pinned caption arithmetic holds.
    /// </summary>
    private CaptionFont? CaptionFontOf(FormControl control, FormControlDef? definition)
    {
        var row = definition?.Property("Font");
        var document = Document;
        if (row == null || document == null)
        {
            return null;
        }

        var text = control.Properties.TryGetValue("Font", out var own) && row.Accepts(own, document.Target) ? own
            : FontSetAbove(document, control) ? FormAmbient.Inherited(document, control, "Font")
            : null;

        return text != null && FormFontValue.TryParse(text, out var font)
            ? new CaptionFont(font.Family, (double)font.Size * 96 / 72, font.Bold, font.Italic, font.Underline, font.Strikeout)
            : null;
    }

    /// <summary>Whether a container of <paramref name="control"/>, or the Form, carries a USABLE Font of its own.</summary>
    private static bool FontSetAbove(FormDocument document, FormControl control)
    {
        for (var parent = document.ParentOf(control); parent != null; parent = document.ParentOf(parent))
        {
            if (parent.Properties.TryGetValue("Font", out var value) &&
                parent.Definition?.Property("Font") is { } row && row.Accepts(value, document.Target))
            {
                return true;
            }
        }

        return document.Properties.TryGetValue("Font", out var own) &&
               FormControlCatalog.FormRoot.Property("Font") is { } rootRow && rootRow.Accepts(own, document.Target);
    }

    /// <summary>
    /// What an AMBIENT colour row inherits (D1) — only where the kind's row has no static default of its own (a TextBox's
    /// ForeColor is WindowText, not its parent's), and only a colour the canvas can parse; otherwise null.
    /// </summary>
    private IBrush? InheritedColour(FormControl control, FormControlDef? definition, string property)
    {
        var document = Document;
        if (document == null || definition?.Property(property) is not { } row || row.DefaultFor(document.Target) != null)
        {
            return null;
        }

        return FormAmbient.Inherited(document, control, property) is { } text && Color.TryParse(text, out var colour)
            ? new SolidColorBrush(colour)
            : null;
    }

    /// <summary>The Form's own BackColor on its surface (D1), when it sets one the canvas can parse; else null.</summary>
    private static IBrush? FormSurfaceColour(FormDocument document) =>
        document.Properties.TryGetValue("BackColor", out var text) && Color.TryParse(text, out var colour)
            ? new SolidColorBrush(colour)
            : null;

    /// <summary>
    /// TEST SEAM (form-designer menu-editor defects): the exact string <see cref="DrawControl"/>
    /// hands to <c>DrawSchematic</c> — i.e. the caption that actually reaches <c>DrawText</c>. It is
    /// <see cref="FormCanvasTransform.Caption"/>, the one rule DrawControl and the layout both call,
    /// so the seam cannot drift from the draw path. Public only because the Shell grants no
    /// <c>InternalsVisibleTo</c> to the test project.
    /// </summary>
    public static string CaptionForTest(FormControl control) => FormCanvasTransform.Caption(control).Display;

    /// <summary>
    /// TEST SEAM (menu-editor defects, zoom-scaling correction): measures a caption the way the
    /// canvas is meant to draw one under the DECIDED design — same typeface, same
    /// <see cref="FormCanvasTransform.CaptionFontSize"/>, scaled by <paramref name="zoom"/>. Exposed
    /// so a clipping test can compare a real Avalonia-measured width against a cell's (zoom-scaled)
    /// layout width without duplicating the font settings.
    ///
    /// <para>⚠ <paramref name="zoom"/> defaults to 1.0, so every existing caller is
    /// behaviour-identical to the old, zoom-less overload — this is purely additive.</para>
    ///
    /// <para>⛔ This seam does NOT itself fix the live drawing bug: <see cref="Text(string, IBrush)"/>
    /// — the helper <see cref="DrawSchematic"/> and <see cref="DrawTypeHereSlot"/> actually call — is
    /// still FIXED at <see cref="FormCanvasTransform.CaptionFontSize"/> regardless of zoom. A test
    /// using this seam therefore checks whether the DESIGN is self-consistent (a caption that fits at
    /// zoom 1:1 keeps fitting once both the font and the cell are scaled by the same zoom), not
    /// whether the live render path has been updated to apply that scaling yet — that update is a
    /// production change out of this pass's scope.</para>
    /// </summary>
    public static FormattedText MeasureCaptionForTest(string text, double zoom = 1.0) => new(
        text,
        CultureInfo.CurrentCulture,
        FlowDirection.LeftToRight,
        new Typeface(FontFamily.Default),
        FormCanvasTransform.CaptionFontSize * zoom,
        Brushes.Black);

    /// <summary>
    /// The empty cell at the end of a strip's or a dropdown's items — VS's "Type Here".
    ///
    /// <para>⛔ Drawn HERE rather than through <see cref="DrawSchematic"/>, and that is not an
    /// oversight. Every schematic is a shape a CATALOG ROW selects; a slot has no control, so no
    /// row can ever select it, and adding a <c>FormSchematic.TypeHere</c> value for it would put a
    /// shape into the per-value pin that nothing in the catalog can reach. It is the one thing this
    /// canvas draws that is not a control.</para>
    ///
    /// <para>⛔ The caption is <see cref="FormCanvasTransform.TypeHereCaption"/>, never a literal
    /// "Type Here" here. The slot's WIDTH is derived from that same constant
    /// (<c>CellWidth(TypeHereCaption)</c>), so a second spelling would draw a caption the box was
    /// not sized for — and the drift would show up only as text creeping past the slot's edge.</para>
    ///
    /// <para>⚠ Grey and italic, which is what says "not a control yet". The ACTIVE slot — the one
    /// <see cref="TypeHereHost"/> names — additionally takes the window colour and a solid
    /// selection-coloured border, because the overlay TextBox is positioned exactly on it and the
    /// user needs to see WHERE the thing they are typing into is before it appears.</para>
    /// </summary>
    private static CaptionDraw? DrawTypeHereSlot(
        DrawingContext context, Rect bounds, bool active, FormControl? host, double zoom)
    {
        context.FillRectangle(active ? WindowBrush : SurfaceBrush, bounds);
        context.DrawRectangle(null, active ? ActiveSlotPen : SlotPen, bounds);

        // The same floor DrawSchematic uses: below it a caption is a smear rather than a word.
        if (bounds.Width < 12 || bounds.Height < 10)
        {
            return null;
        }

        // ⛔ At the inset and size of the item this slot will COMMIT to (FormCanvasTransform.
        // SlotCaption — the host's default item kind's caption inset, scaled by the zoom like the
        // cell is). The overlay editor asks the same function, so the placeholder, the typed text
        // and the committed caption all start at one x. Clipped to the slot, like every caption.
        var (inset, fontSize) = FormCanvasTransform.SlotCaption(host, zoom);
        var caption = SlotText(fontSize);
        var origin = new Point(
            bounds.X + inset,
            bounds.Y + Math.Max(2 * zoom, (bounds.Height - caption.Height) / 2));

        using (context.PushClip(bounds))
        {
            context.DrawText(caption, origin);
        }

        return new CaptionDraw(origin, caption.Width, caption.Height, fontSize);
    }

    /// <summary>
    /// Draws ONE schematic at ONE rectangle — the whole of what a shape is, and the only place a
    /// shape is decided. <see cref="DrawControl"/> resolves a control to its row's schematic, its
    /// colours and its label, and hands them here.
    ///
    /// <para>⛔ The seam exists so a schematic can be pinned per VALUE rather than per catalog ROW:
    /// <c>FormSchematicPinTests</c> hashes a frame for every <see cref="FormSchematic"/> at one
    /// bounds with one label and requires them ALL PAIRWISE DISTINCT. The row-driven gate cannot see
    /// a schematic no row uses — and from Task 24 the item schematics are exactly that, because an
    /// item has no document of its own to render.</para>
    ///
    /// <para>⛔ The post-switch LABEL DRAW is part of this method, deliberately.
    /// <c>labelOrigin</c> is declared before the switch and MUTATED by arms — Button centres it,
    /// Check and Radio move it past the glyph, Tabs drops it below the tab strip — and the draw
    /// after the switch consumes the mutated value. Split the two and every Button caption paints
    /// at the top left and every CheckBox caption paints over its own tick, from a green suite.</para>
    ///
    /// <para>⚠ The three BAND arms <c>return</c> rather than <c>break</c>: a strip is chrome and
    /// draws no caption at all (spec §6). Painting a band's id across it would be the only pixel a
    /// render gate ever sees, which is how a band would come to look "verified".</para>
    /// </summary>
    /// <returns>
    /// The origin the caption was actually drawn at, or <c>null</c> when this render drew no caption
    /// at all — a band, an empty label, or a rectangle too small for text.
    ///
    /// <para>⛔ This return value is the ONLY pin caption POSITION can have, and it exists because
    /// a hash gate cannot see one. A frame is compared for DISTINCTNESS, so deleting an arm's
    /// centring arithmetic still yields a unique frame that is still different from every other —
    /// both the pairwise pin and the caption-presence pin stay green while the caption sits in the
    /// wrong place. Mutation testing proved exactly that. Golden pixel hashes would catch it and are
    /// refused here: they break on every Avalonia or Skia bump. So the seam reports the ARITHMETIC
    /// instead, and <c>FormSchematicPinTests</c> asserts on coordinates rather than glyphs. The
    /// offsets this protects are load-bearing and say so in their own arms: <c>MenuItem</c>'s 8px
    /// inset, <c>ToolButton</c>'s inset box, <c>StatusLabel</c>'s vertical centring, <c>Button</c>'s
    /// centring, and the glyph clearance <c>Check</c>/<c>Radio</c>/<c>Tabs</c> apply.</para>
    ///
    /// <para>⚠ Returned, NOT written to a field from beside the <c>DrawText</c> call. A write there
    /// would put test-only bookkeeping in the live draw path, which runs for every control on every
    /// render, and would record only the LAST control drawn — meaningless for a real document. A
    /// return value costs the live path nothing: <see cref="DrawControl"/> discards it.</para>
    ///
    /// <para>⛔ Do NOT "simplify" this by extracting a pure <c>CaptionOriginFor(...)</c> that both
    /// the draw and the test call. That is a SECOND copy of every offset, and a mirrored pair that
    /// drifts is the exact defect this pin exists to catch — the copy would keep agreeing with the
    /// test while the drawn caption moved. The arms also interleave the arithmetic with drawing and
    /// with measured text (<c>Button</c> and <c>StatusLabel</c> centre against <c>caption.Width</c>
    /// and <c>caption.Height</c>), so there is no separable pure function here anyway.</para>
    /// </returns>
    private CaptionDraw? DrawSchematic(
        DrawingContext context,
        FormSchematic schematic,
        Rect bounds,
        string label,
        IBrush face,
        IBrush client,
        IBrush ink,
        int underline = -1,
        CaptionFont? font = null)
    {
        // Where the label goes once the shape has had its say: indented past a tick or a bullet,
        // centred in a button, at the top-left of everything else.
        var labelOrigin = new Point(bounds.X + 4, bounds.Y + 2);
        var tooSmallForText = bounds.Width < 12 || bounds.Height < 10;

        // ⛔⛔ An ITEM's caption scales with the zoom — font size AND inset — because its cell does:
        // the cell is laid out in form units from the caption and scaled by the zoom, so a caption
        // drawn at a fixed 12px outgrew it below 1:1 (the owner's "&Ope"). Scaling both sides by the
        // same zoom means a caption that fits at 1:1 fits at every zoom. The three item arms set
        // captionSize; every other arm keeps the fixed size (a positioned control's caption is not
        // part of this fix — see the report). The probe renders with the default transform, zoom 1.
        var zoom = _transform.Zoom;
        var captionSize = FormCanvasTransform.CaptionFontSize;

        // ⛔ D1 (2026-09-30): EVERY caption this method shapes — the ones an arm measures to centre or clear, and the final
        // draw — goes through here, so a control's own font sizes the caption it is centred by. With a font the size is
        // its point size at the canvas zoom; without one, the arm's schematic size, exactly as before.
        FormattedText CaptionText(string text, IBrush brush, double schematicSize) => font == null
            ? Text(text, brush, schematicSize)
            : new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, font.Typeface,
                font.SizeAtOne * zoom, brush);

        switch (schematic)
        {
            case FormSchematic.Text:
                // No box and no fill: a Label is words ON the form face, which is why it is the one
                // control whose background is whatever it sits on.
                break;

            case FormSchematic.Button:
                context.FillRectangle(face, bounds);
                Bevel(context, bounds, raised: true);
                if (!tooSmallForText && !string.IsNullOrEmpty(label))
                {
                    var caption = CaptionText(label, ink, captionSize);
                    labelOrigin = new Point(
                        bounds.X + Math.Max(3, (bounds.Width - caption.Width) / 2),
                        bounds.Y + Math.Max(2, (bounds.Height - caption.Height) / 2));
                }

                break;

            case FormSchematic.Check:
            case FormSchematic.Radio:
            {
                // The glyph is vertically centred and clamped to the box, so a tall CheckBox does
                // not get its tick floating at the top edge.
                var side = Math.Min(GlyphSide, Math.Min(bounds.Width, bounds.Height) - 2);
                if (side > 3)
                {
                    var glyph = new Rect(
                        bounds.X + 1, bounds.Y + ((bounds.Height - side) / 2), side, side);

                    if (schematic == FormSchematic.Radio)
                    {
                        // A radio is round, so it gets a drawn ring rather than a bevel — two arcs
                        // would be the faithful thing and are not worth the geometry here.
                        context.DrawEllipse(WindowBrush, ShadowPen, glyph.Center,
                            glyph.Width / 2, glyph.Height / 2);
                    }
                    else
                    {
                        context.FillRectangle(WindowBrush, glyph);
                        Bevel(context, glyph, raised: false);
                    }

                    labelOrigin = new Point(glyph.Right + 4, bounds.Y + 2);
                }

                break;
            }

            case FormSchematic.Dropdown:
            {
                context.FillRectangle(client, bounds);
                Bevel(context, bounds, raised: false);

                // The drop button: a raised square on the right with a filled triangle, the way
                // every Win95 combo has one.
                var buttonSide = Math.Min(bounds.Height - 4, 16);
                if (buttonSide > 6 && bounds.Width > buttonSide + 8)
                {
                    var button = new Rect(
                        bounds.Right - buttonSide - 2, bounds.Y + 2, buttonSide, buttonSide);
                    context.FillRectangle(SurfaceBrush, button);
                    Bevel(context, button, raised: true);

                    var cx = button.Center.X;
                    var cy = button.Center.Y;
                    context.DrawLine(DarkShadowPen, new Point(cx - 3, cy - 1), new Point(cx + 3, cy - 1));
                    context.DrawLine(DarkShadowPen, new Point(cx - 2, cy), new Point(cx + 2, cy));
                    context.DrawLine(DarkShadowPen, new Point(cx - 1, cy + 1), new Point(cx + 1, cy + 1));
                }

                break;
            }

            case FormSchematic.List:
            {
                context.FillRectangle(client, bounds);
                Bevel(context, bounds, raised: false);

                // ⚠ Rows start ONE row down from the top edge, not 18px down. The old offset was
                // taller than a short ListBox, so the rules vanished entirely on exactly the
                // controls that most needed the hint — a 26px-high list drew as a blank white box
                // indistinguishable from a TextBox.
                const double rowHeight = 13;
                for (var y = bounds.Y + 2 + rowHeight; y < bounds.Bottom - 2; y += rowHeight)
                {
                    context.DrawLine(RowPen, new Point(bounds.X + 3, y), new Point(bounds.Right - 3, y));
                }

                break;
            }

            case FormSchematic.Container:
                // Face-coloured with a sunken edge, like a Win95 Panel. It holds other controls, so
                // the fill matches the form rather than hiding them under a different tone.
                context.FillRectangle(face, bounds);
                Bevel(context, bounds, raised: false);
                break;

            case FormSchematic.Group:
            {
                // An etched frame starting below the caption, with the caption sitting IN the gap —
                // the GroupBox shape everyone recognises.
                var frame = new Rect(
                    bounds.X, bounds.Y + 6, bounds.Width, Math.Max(4, bounds.Height - 6));
                context.DrawRectangle(null, ShadowPen, frame);
                context.DrawRectangle(null, HighlightPen,
                    new Rect(frame.X + 1, frame.Y + 1, Math.Max(1, frame.Width - 1), Math.Max(1, frame.Height - 1)));

                if (!tooSmallForText && !string.IsNullOrEmpty(label))
                {
                    var caption = CaptionText(label, LabelBrush, captionSize);
                    context.FillRectangle(SurfaceBrush,
                        new Rect(bounds.X + 6, bounds.Y, caption.Width + 4, Math.Max(12, caption.Height)));
                }

                break;
            }

            case FormSchematic.Image:
                context.FillRectangle(client, bounds);
                Bevel(context, bounds, raised: false);
                context.DrawLine(RowPen, new Point(bounds.X + 2, bounds.Y + 2),
                    new Point(bounds.Right - 2, bounds.Bottom - 2));
                context.DrawLine(RowPen, new Point(bounds.Right - 2, bounds.Y + 2),
                    new Point(bounds.X + 2, bounds.Bottom - 2));
                break;

            // ==================================================================
            // Task 23's widening. ⛔ Every one of these must paint DIFFERENTLY from every other
            // shape, not merely differently in intent: EveryControlKindRendersDistinctly hashes a
            // frame per kind over identical geometry and an identical id, so two schematics that
            // happen to produce the same pixels collide and fail. That guard is the whole reason a
            // new kind cannot quietly become another plain box.
            // ==================================================================

            case FormSchematic.Link:
                // No box, like a Label — the underline is the entire difference, which is exactly
                // what a LinkLabel is.
                if (!tooSmallForText && !string.IsNullOrEmpty(label))
                {
                    var linkText = CaptionText(label, ink, captionSize);
                    var baseline = bounds.Y + 2 + linkText.Height - 1;
                    context.DrawLine(
                        new Pen(ink, 1),
                        new Point(bounds.X + 4, baseline),
                        new Point(Math.Min(bounds.Right - 2, bounds.X + 4 + linkText.Width), baseline));
                }

                break;

            case FormSchematic.CheckList:
            {
                context.FillRectangle(client, bounds);
                Bevel(context, bounds, raised: false);

                // Rows with a tick box at the left of each — a ListBox that can be ticked.
                const double rowHeight = 13;
                for (var y = bounds.Y + 3; y < bounds.Bottom - 6; y += rowHeight)
                {
                    var box = new Rect(bounds.X + 3, y + 2, 7, 7);
                    if (box.Bottom < bounds.Bottom - 2)
                    {
                        context.DrawRectangle(WindowBrush, ShadowPen, box);
                    }
                }

                break;
            }

            case FormSchematic.Spinner:
            {
                context.FillRectangle(client, bounds);
                Bevel(context, bounds, raised: false);

                // The stacked up/down pair a NumericUpDown carries at its right edge.
                var w = Math.Min(14.0, bounds.Width / 3);
                if (w > 5 && bounds.Height > 8)
                {
                    var half = (bounds.Height - 4) / 2;
                    var up = new Rect(bounds.Right - w - 2, bounds.Y + 2, w, half);
                    var down = new Rect(bounds.Right - w - 2, up.Bottom, w, half);
                    context.FillRectangle(SurfaceBrush, up);
                    Bevel(context, up, raised: true);
                    context.FillRectangle(SurfaceBrush, down);
                    Bevel(context, down, raised: true);
                    Chevron(context, up.Center, pointingDown: false);
                    Chevron(context, down.Center, pointingDown: true);
                }

                break;
            }

            case FormSchematic.DatePicker:
            {
                context.FillRectangle(client, bounds);
                Bevel(context, bounds, raised: false);

                // A small calendar block at the right — the glyph that tells it from a plain box.
                var side = Math.Min(bounds.Height - 4, 16);
                if (side > 7 && bounds.Width > side + 10)
                {
                    var pad = new Rect(bounds.Right - side - 2, bounds.Y + 2, side, side);
                    context.FillRectangle(SurfaceBrush, pad);
                    Bevel(context, pad, raised: true);

                    // A header band plus two rules: unmistakably a calendar at this size.
                    context.FillRectangle(TitleBarBrush, new Rect(pad.X + 2, pad.Y + 2, pad.Width - 4, 3));
                    for (var i = 1; i <= 2; i++)
                    {
                        var y = pad.Y + 5 + (i * 3);
                        if (y < pad.Bottom - 1)
                        {
                            context.DrawLine(RowPen, new Point(pad.X + 2, y), new Point(pad.Right - 2, y));
                        }
                    }
                }

                break;
            }

            case FormSchematic.Slider:
            {
                // No client box at all: a TrackBar sits ON the form face.
                var midY = bounds.Y + (bounds.Height / 3);
                var groove = new Rect(bounds.X + 2, midY - 2, Math.Max(4, bounds.Width - 4), 4);
                context.FillRectangle(WindowBrush, groove);
                Bevel(context, groove, raised: false);

                // The thumb, at the left because Value defaults to Minimum.
                var thumb = new Rect(bounds.X + 3, midY - 7, 8, 14);
                if (thumb.Right < bounds.Right)
                {
                    context.FillRectangle(SurfaceBrush, thumb);
                    Bevel(context, thumb, raised: true);
                }

                // Ticks below, which is what makes it a TrackBar rather than a scrollbar.
                for (var x = bounds.X + 4; x < bounds.Right - 2; x += 10)
                {
                    context.DrawLine(ShadowPen,
                        new Point(x, bounds.Bottom - 6), new Point(x, bounds.Bottom - 2));
                }

                break;
            }

            case FormSchematic.Progress:
            {
                context.FillRectangle(client, bounds);
                Bevel(context, bounds, raised: false);

                // Segmented blocks filling about a third — the classic Blocks style. Drawn at a
                // fixed fraction rather than from Value, because the canvas is a schematic and a
                // half-accurate bar would invite the user to read it as a preview.
                var inner = new Rect(bounds.X + 2, bounds.Y + 2,
                    Math.Max(0, bounds.Width - 4), Math.Max(0, bounds.Height - 4));
                var filled = inner.Width / 3;
                for (var x = inner.X; x < inner.X + filled; x += 8)
                {
                    var block = new Rect(x, inner.Y, Math.Min(6, inner.X + filled - x), inner.Height);
                    if (block.Width > 0)
                    {
                        context.FillRectangle(TitleBarBrush, block);
                    }
                }

                break;
            }

            case FormSchematic.ListDetail:
            {
                context.FillRectangle(client, bounds);
                Bevel(context, bounds, raised: false);

                // A raised header band with column dividers, then rows.
                var header = new Rect(bounds.X + 2, bounds.Y + 2, Math.Max(0, bounds.Width - 4), 12);
                if (header.Bottom < bounds.Bottom)
                {
                    context.FillRectangle(SurfaceBrush, header);
                    Bevel(context, header, raised: true);
                    for (var x = header.X + (header.Width / 3); x < header.Right; x += header.Width / 3)
                    {
                        context.DrawLine(ShadowPen, new Point(x, header.Y), new Point(x, header.Bottom));
                    }
                }

                for (var y = header.Bottom + 12; y < bounds.Bottom - 2; y += 12)
                {
                    context.DrawLine(RowPen, new Point(bounds.X + 3, y), new Point(bounds.Right - 3, y));
                }

                break;
            }

            case FormSchematic.Tree:
            {
                context.FillRectangle(client, bounds);
                Bevel(context, bounds, raised: false);

                // Indented rows with expander boxes — a hierarchy, not a flat list.
                var row = 0;
                for (var y = bounds.Y + 4; y < bounds.Bottom - 8; y += 13, row++)
                {
                    var indent = (row % 3) * 10;
                    var box = new Rect(bounds.X + 4 + indent, y, 7, 7);
                    if (box.Right < bounds.Right - 2 && box.Bottom < bounds.Bottom - 2)
                    {
                        context.DrawRectangle(WindowBrush, ShadowPen, box);
                        context.DrawLine(DarkShadowPen,
                            new Point(box.X + 2, box.Center.Y), new Point(box.Right - 2, box.Center.Y));
                        context.DrawLine(RowPen,
                            new Point(box.Right + 3, box.Center.Y),
                            new Point(Math.Min(bounds.Right - 3, box.Right + 40), box.Center.Y));
                    }
                }

                break;
            }

            case FormSchematic.DataGrid:
            {
                context.FillRectangle(client, bounds);
                Bevel(context, bounds, raised: false);

                var header = new Rect(bounds.X + 2, bounds.Y + 2, Math.Max(0, bounds.Width - 4), 12);
                if (header.Bottom < bounds.Bottom)
                {
                    context.FillRectangle(SurfaceBrush, header);
                    Bevel(context, header, raised: true);
                }

                // A FULL lattice — both rules — which is what separates a grid from a list.
                for (var y = header.Bottom + 12; y < bounds.Bottom - 2; y += 12)
                {
                    context.DrawLine(RowPen, new Point(bounds.X + 3, y), new Point(bounds.Right - 3, y));
                }

                for (var x = bounds.X + 18; x < bounds.Right - 3; x += 34)
                {
                    context.DrawLine(RowPen, new Point(x, bounds.Y + 3), new Point(x, bounds.Bottom - 3));
                }

                break;
            }

            case FormSchematic.Tabs:
            {
                // The body, starting below the strip.
                var body = new Rect(bounds.X, bounds.Y + 16, bounds.Width, Math.Max(4, bounds.Height - 16));
                context.FillRectangle(face, body);
                Bevel(context, body, raised: true);

                // Two tabs, the first raised and joined to the body.
                var tabWidth = Math.Min(48.0, Math.Max(16, bounds.Width / 3));
                for (var i = 0; i < 2; i++)
                {
                    var tab = new Rect(
                        bounds.X + 2 + (i * (tabWidth + 2)),
                        bounds.Y + (i == 0 ? 2 : 4),
                        tabWidth,
                        i == 0 ? 15 : 13);

                    if (tab.Right < bounds.Right)
                    {
                        context.FillRectangle(SurfaceBrush, tab);
                        Bevel(context, tab, raised: true);
                    }
                }

                labelOrigin = new Point(bounds.X + 6, bounds.Y + 18);
                break;
            }

            case FormSchematic.Split:
            {
                context.FillRectangle(face, bounds);
                Bevel(context, bounds, raised: false);

                // A splitter bar a third of the way across, with a pane either side.
                var x = bounds.X + (bounds.Width / 3);
                var bar = new Rect(x - 2, bounds.Y + 2, 4, Math.Max(0, bounds.Height - 4));
                context.FillRectangle(SurfaceBrush, bar);
                Bevel(context, bar, raised: true);

                context.DrawRectangle(null, ShadowPen,
                    new Rect(bounds.X + 2, bounds.Y + 2, Math.Max(0, x - bounds.X - 5), Math.Max(0, bounds.Height - 4)));
                context.DrawRectangle(null, ShadowPen,
                    new Rect(x + 3, bounds.Y + 2, Math.Max(0, bounds.Right - x - 5), Math.Max(0, bounds.Height - 4)));
                break;
            }

            case FormSchematic.FlowContainer:
            {
                context.FillRectangle(face, bounds);
                Bevel(context, bounds, raised: false);

                // Chevrons along the top edge: this container ORDERS what is dropped in it, which
                // is the one thing a user needs to know before dropping anything.
                for (var x = bounds.X + 8; x < bounds.Right - 6; x += 12)
                {
                    Chevron(context, new Point(x, bounds.Y + 7), pointingDown: false, sideways: true);
                }

                break;
            }

            case FormSchematic.TableContainer:
            {
                context.FillRectangle(face, bounds);
                Bevel(context, bounds, raised: false);

                // Ruled into cells so the layout is visible while it is still empty — the state a
                // TableLayoutPanel spends most of its design life in.
                for (var x = bounds.X + (bounds.Width / 2); x < bounds.Right - 2; x += bounds.Width / 2)
                {
                    context.DrawLine(ShadowPen, new Point(x, bounds.Y + 2), new Point(x, bounds.Bottom - 2));
                }

                for (var y = bounds.Y + (bounds.Height / 2); y < bounds.Bottom - 2; y += bounds.Height / 2)
                {
                    context.DrawLine(ShadowPen, new Point(bounds.X + 2, y), new Point(bounds.Right - 2, y));
                }

                break;
            }

            // ==================================================================
            // Task 25's tray. ⚠ UNREACHABLE from the canvas and deliberately present: a component
            // has no geometry, so Layout never yields bounds for one and DrawControl is never
            // called with these. They are here because the per-VALUE pin hashes every schematic
            // through this seam, and without an arm each of the four falls to `default` and paints
            // EXACTLY what Input paints — five values, one frame. The arms are also the honest
            // answer to "what if a positioned row ever picks one": its own mark, never a TextBox.
            // ==================================================================

            case FormSchematic.Clock:
            {
                // A clock face with two hands — a Timer.
                var radius = Math.Max(3, Math.Min(bounds.Width, bounds.Height) / 2 - 3);
                var centre = bounds.Center;
                context.DrawEllipse(client, ShadowPen, centre, radius, radius);
                context.DrawLine(DarkShadowPen, centre, new Point(centre.X, centre.Y - radius + 3));
                context.DrawLine(DarkShadowPen, centre, new Point(centre.X + radius - 4, centre.Y));
                break;
            }

            case FormSchematic.Hint:
            {
                // A hint bubble with a tail — what a ToolTip puts on screen.
                var bubble = new Rect(
                    bounds.X + 4, bounds.Y + 4,
                    Math.Max(6, bounds.Width - 12), Math.Max(6, bounds.Height - 14));
                context.DrawRectangle(client, ShadowPen, bubble);
                context.DrawLine(ShadowPen,
                    new Point(bubble.X + 8, bubble.Bottom), new Point(bubble.X + 8, bubble.Bottom + 6));
                context.DrawLine(ShadowPen,
                    new Point(bubble.X + 8, bubble.Bottom + 6), new Point(bubble.X + 16, bubble.Bottom));
                break;
            }

            case FormSchematic.Alert:
            {
                // The badge an ErrorProvider puts BESIDE a control, so it sits at the right edge.
                var radius = Math.Max(3, Math.Min(bounds.Width, bounds.Height) / 2 - 3);
                var centre = new Point(bounds.Right - radius - 3, bounds.Center.Y);
                context.DrawEllipse(client, DarkShadowPen, centre, radius, radius);
                context.DrawLine(DarkShadowPen,
                    new Point(centre.X, centre.Y - radius + 4), new Point(centre.X, centre.Y + radius - 8));
                context.DrawLine(DarkShadowPen,
                    new Point(centre.X, centre.Y + radius - 5), new Point(centre.X, centre.Y + radius - 4));
                break;
            }

            case FormSchematic.Worker:
            {
                // Two offset boxes: the same work, running somewhere other than the UI thread.
                var w = Math.Max(4, bounds.Width / 3);
                var h = Math.Max(4, bounds.Height / 2);
                var behind = new Rect(bounds.X + 4, bounds.Y + 4, w, h);
                var front = new Rect(behind.X + 6, behind.Y + 6, w, h);
                context.DrawRectangle(client, ShadowPen, behind);
                context.DrawRectangle(client, DarkShadowPen, front);
                break;
            }

            // ==================================================================
            // Task 24 — menus, toolbars and status bars. Landed in commit 24b, BEFORE any catalog
            // row uses one, so the pairwise pin is in force from the moment the shapes exist.
            //
            // ⛔ The three BANDS return, they do not break: a strip draws NO caption (spec §6). Its
            //   id painted across the band would be the only pixel a render gate ever sees, and the
            //   band would look verified while being a grey rectangle.
            // ==================================================================

            case FormSchematic.MenuBar:
                // A flat band with a rule along its BOTTOM edge — where the menu ends and the client
                // area begins. Flat, not bevelled: a menu strip is not a raised panel.
                context.FillRectangle(face, bounds);
                context.DrawLine(ShadowPen,
                    new Point(bounds.X, bounds.Bottom - 1), new Point(bounds.Right, bounds.Bottom - 1));
                return null;

            case FormSchematic.ToolBar:
            {
                // A band wearing its drag grip at the left edge — the one detail that tells a tool
                // strip from a menu bar at a glance, and the same two-tone pair Win95 draws.
                context.FillRectangle(face, bounds);

                var gripTop = bounds.Y + 3;
                var gripBottom = Math.Max(gripTop + 1, bounds.Bottom - 3);
                context.DrawLine(HighlightPen,
                    new Point(bounds.X + 3, gripTop), new Point(bounds.X + 3, gripBottom));
                context.DrawLine(ShadowPen,
                    new Point(bounds.X + 5, gripTop), new Point(bounds.X + 5, gripBottom));
                return null;
            }

            case FormSchematic.StatusBar:
            {
                // A band with the rule along its TOP edge — the mirror of the menu bar, because the
                // client area ends ABOVE a status strip — and the sizing grip at the bottom right.
                context.FillRectangle(face, bounds);
                context.DrawLine(ShadowPen, new Point(bounds.X, bounds.Y), new Point(bounds.Right, bounds.Y));

                for (var i = 1; i <= 3; i++)
                {
                    var offset = i * 4;
                    context.DrawLine(ShadowPen,
                        new Point(bounds.Right - 2, bounds.Bottom - offset),
                        new Point(bounds.Right - offset, bounds.Bottom - 2));
                }

                return null;
            }

            case FormSchematic.MenuItem:
                // A client-coloured cell behind the caption and NO border: a menu item is not a
                // widget, it is a highlightable strip of a menu.
                // ⚠ NOT "the caption with a 2px pad and no box" — that is the Label arm shifted two
                // pixels, and the pairwise pin refuses it. The filled cell is the difference.
                context.FillRectangle(client, bounds);
                captionSize = FormCanvasTransform.CaptionFontSize * zoom;
                labelOrigin = new Point(
                    bounds.X + (FormCanvasTransform.ItemCaptionInset(FormSchematic.MenuItem) * zoom),
                    bounds.Y + (2 * zoom));
                break;

            case FormSchematic.Separator:
            {
                // ONE rule, running whichever way its cell does: across a tool strip, down a
                // dropdown. Nothing else — a separator has no face of its own.
                if (bounds.Width > bounds.Height)
                {
                    var y = bounds.Y + (bounds.Height / 2);
                    context.DrawLine(ShadowPen, new Point(bounds.X + 2, y), new Point(bounds.Right - 2, y));
                }
                else
                {
                    var x = bounds.X + (bounds.Width / 2);
                    context.DrawLine(ShadowPen, new Point(x, bounds.Y + 2), new Point(x, bounds.Bottom - 2));
                }

                break;
            }

            case FormSchematic.ToolButton:
            {
                // A small raised box INSET in its cell, caption at its left. ⚠ Inset and left, both
                // load-bearing: a full-bounds raised box with a centred caption IS the Button arm.
                var boxInset = FormCanvasTransform.ToolButtonBoxInset * zoom;
                var box = new Rect(
                    bounds.X + boxInset, bounds.Y + boxInset,
                    Math.Max(4, bounds.Width - (2 * boxInset)), Math.Max(4, bounds.Height - (2 * boxInset)));
                context.FillRectangle(face, box);
                Bevel(context, box, raised: true);
                captionSize = FormCanvasTransform.CaptionFontSize * zoom;
                labelOrigin = new Point(
                    bounds.X + (FormCanvasTransform.ItemCaptionInset(FormSchematic.ToolButton) * zoom),
                    box.Y + (3 * zoom));
                break;
            }

            case FormSchematic.StatusLabel:
            {
                // The panel divider — a rule down the LEFT edge, where one status panel ends and the
                // next begins — with the caption centred in the band's height.
                // ⚠ "The caption at the left" ALONE is pixel-identical to the Label arm, which draws
                // no box and puts its caption at (X+4, Y+2). The rule and the centring are the shape.
                context.DrawLine(new Pen(ink, 1),
                    new Point(bounds.X, bounds.Y + 2), new Point(bounds.X, bounds.Bottom - 2));

                captionSize = FormCanvasTransform.CaptionFontSize * zoom;
                if (!tooSmallForText && !string.IsNullOrEmpty(label))
                {
                    var caption = CaptionText(label, ink, captionSize);
                    labelOrigin = new Point(
                        bounds.X + (FormCanvasTransform.ItemCaptionInset(FormSchematic.StatusLabel) * zoom),
                        bounds.Y + Math.Max(2 * zoom, (bounds.Height - caption.Height) / 2));
                }

                break;
            }

            case FormSchematic.NewComControl:
            {
                // A dashed outline with a plug glyph — the face is defined by the native component,
                // so at design time we only show a placeholder. Distinct from every other schematic.
                var pen = new Pen(ink, 1) { DashStyle = DashStyle.Dash };
                context.DrawRectangle(null, pen, bounds);
                // Draw a small plug mark in the centre.
                var cx = bounds.X + bounds.Width / 2;
                var cy = bounds.Y + bounds.Height / 2;
                context.DrawLine(new Pen(ink, 1), new Point(cx - 4, cy), new Point(cx + 4, cy));
                context.DrawLine(new Pen(ink, 1), new Point(cx, cy - 4), new Point(cx, cy + 4));
                break;
            }

            default:
                // A TextBox and anything text-entry shaped: white client, sunken edge.
                context.FillRectangle(client, bounds);
                Bevel(context, bounds, raised: false);
                break;
        }

        if (string.IsNullOrEmpty(label) || tooSmallForText)
        {
            return null;
        }

        // ⛔ The mnemonic underline is a decoration ON the formatted text, not a line drawn at a
        // computed x: the shaper decides where that glyph starts, so this lands under the right
        // character in any font, and moves with it wherever an arm put the caption.
        var formatted = CaptionText(label, ink, captionSize);
        // ⚠ The em size the text was SHAPED at — the same expression CaptionText used, never re-derived elsewhere.
        var fontSize = font == null ? captionSize : font.SizeAtOne * zoom;

        // D1: the font's own Underline / Strikeout across the whole caption; the mnemonic's single-character underline
        // on top (a whole-caption underline already covers it).
        if (font is { Underline: true } or { Strikeout: true })
        {
            var decorations = new TextDecorationCollection();
            if (font.Underline) decorations.AddRange(TextDecorations.Underline);
            if (font.Strikeout) decorations.AddRange(TextDecorations.Strikethrough);
            formatted.SetTextDecorations(decorations);
        }

        if (underline >= 0 && underline < label.Length && font is not { Underline: true })
        {
            formatted.SetTextDecorations(TextDecorations.Underline, underline, 1);
        }

        using (context.PushClip(bounds))
        {
            context.DrawText(formatted, labelOrigin);
        }

        // ⚠ Reported AFTER the draw, and every field is the very value the draw above consumed —
        // not a recomputation. Anything else could agree with the test while disagreeing with the
        // pixels, which is the whole failure this return value exists to make impossible.
        return new CaptionDraw(labelOrigin, formatted.Width, formatted.Height, fontSize);
    }
}
