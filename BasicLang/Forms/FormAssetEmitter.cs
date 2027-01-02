using System.Globalization;
using System.Text;

namespace BasicLang.Forms;

/// <summary>
/// Emits a form document's page and stylesheet at <b>build</b> time (D6).
///
/// <para>G�� Build time, not designer-save time. Generated-on-save artifacts go stale:
/// <c>basiclang build</c> on a clean checkout, or any build with the designer closed, would produce
/// a page with no markup and no styling.</para>
///
/// <para>G�� It writes into <b>the directory it is handed</b> and never computes one. The two entry
/// points disagree G�� the IDE uses <c>bin\Debug</c> and the CLI <c>bin\Debug\&lt;tfm&gt;</c> G�� so
/// reusing the JavaScript emitter's own output directory makes them agree automatically instead of
/// adding a third path computation to keep in step.</para>
/// </summary>
public static class FormAssetEmitter
{
    /// <summary>
    /// The one generated top-level name in the whole project (D7). Fixed spelling so
    /// <c>design --check</c> can collision-check it once with <c>BL8031</c>; per-control fields are
    /// class members and cannot collide across forms.
    ///
    /// <para>G��G�� <b>It is a SHARED METHOD ON A CLASS</b>, and the two shapes that look more
    /// natural were each measured and each rejected G�� with a real <c>BasicLang build</c>, and then
    /// by RUNNING what came out:</para>
    /// <list type="number">
    ///   <item><b>A bare top-level Sub</b> (what D7 describes) does not COMPILE across files. A
    ///   <c>Sub Helper()</c> in one .bas called as <c>Helper()</c> from another fails with <i>"no
    ///   lowering for 'Helper.Helper'"</i>, and nothing in that message names the cause. Not
    ///   specific to generated code G�� two hand-written files do it too.</item>
    ///   <item><b><c>Public Module</c> compiles and then throws at RUN TIME.</b> The JavaScript
    ///   backend FLATTENS a module's members to bare globals (<c>function VgsDispatchForm()</c>)
    ///   while emitting the call site qualified (<c>VgsForms.VgsDispatchForm()</c>), so the emitted
    ///   script references a <c>VgsForms</c> that appears nowhere in the file and every page died
    ///   on load with <i>ReferenceError: VgsForms is not defined</i>. The build was green, every
    ///   expected string was present, and the feature did not work. That is a COMPILER bug, not a
    ///   designer one G�� see docs/form-designer-followups.md.</item>
    /// </list>
    /// <para>A class with a <c>Shared</c> method emits a real <c>class VgsForms</c> with a
    /// <c>static</c> member, which is what the qualified call resolves against.
    /// <c>FormBuildEmissionTests</c> now RUNS the emitted script under node instead of reading it,
    /// because reading it is exactly what missed this.</para>
    /// </summary>
    public const string DispatchSubName = "VgsDispatchForm";

    /// <summary>The class the dispatch lives on G�� see <see cref="DispatchSubName"/> for why.</summary>
    public const string DispatchModuleName = "VgsForms";

    /// <summary>
    /// Exactly what a user MAY write to start the form at a point of their choosing G�� after an Await, from a button.
    /// Never required: with no such call anywhere, the JavaScript backend dispatches after <c>Main</c> by itself
    /// (<see cref="IsStartupDispatch"/>). With one, it does NOT G�� the user decides when G�� and the dispatch runs once.
    /// </summary>
    public const string DispatchCall = DispatchModuleName + "." + DispatchSubName + "()";

    /// <summary>The dispatch's once-per-page flag (see <see cref="DispatchSource"/>).</summary>
    private const string DispatchedFieldName = "vgsDispatched";

    /// <summary>
    /// G��G�� THE startup rule (owner decision 2026-09-28: <b>Sub Main in a web project with forms is STARTUP, like
    /// WinForms</b>): the program's entry point runs <c>Main</c> first G�� so anything it adds to the page is there G�� and
    /// then starts the page's form, as <c>Application.Run(New Form1)</c> shows the form after the startup code. With no
    /// Main, the form starts on load.
    ///
    /// <para>G�� Only when NO user code calls <see cref="DispatchCall"/> (review of 27af2e46): a user who writes that
    /// call chose when the form starts, and the automatic start used to pre-empt them (an Async Main returns at its
    /// first Await). G�� A Main that THROWS stops the script and the form never starts G�� the WinForms behaviour of a Main
    /// that throws before <c>Application.Run</c>.</para>
    ///
    /// <para>The JavaScript backend asks THIS, once, when it writes the entry point: is <paramref name="className"/> /
    /// <paramref name="methodName"/> the generated dispatch (a shared method on the generated class)? The class exists
    /// only when <see cref="FormDispatch.Write"/> put it in the build G�� a project with forms that have code-behind G�� so
    /// a program without forms is untouched. One rule, in the backend's entry point, reached identically by the CLI
    /// and the IDE because both compile the same generated file; never a second copy per build route.</para>
    ///
    /// <para>G�� By name. A user's own <c>VgsForms</c> class in a project with forms is already a second declaration of
    /// the generated one; the reserved BL8031 (<c>design --check</c>) is the number set aside to name that
    /// collision.</para>
    /// </summary>
    public static bool IsStartupDispatch(string? className, string? methodName, bool isShared) =>
        isShared &&
        string.Equals(className, DispatchModuleName, StringComparison.Ordinal) &&
        string.Equals(methodName, DispatchSubName, StringComparison.Ordinal);

    /// <summary>
    /// Writes <c>&lt;Name&gt;.html</c> and <c>&lt;Name&gt;.css</c> for each form.
    ///
    /// <para>Form pages <b>always overwrite</b>: every form needs a starting point on every build,
    /// and they are generated files rather than a harness. <c>index.html</c> and
    /// <c>package.json</c> remain the only never-overwrite outputs and are not touched here.</para>
    /// </summary>
    public static IReadOnlyList<string> Emit(
        string outputDirectory, string scriptFileName, IEnumerable<FormDocument> forms)
    {
        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            throw new ArgumentException("An output directory is required.", nameof(outputDirectory));
        }

        Directory.CreateDirectory(outputDirectory);
        var written = new List<string>();

        foreach (var form in forms)
        {
            if (form.Target != FormTarget.Web)
            {
                // A .blform is a desktop window; it has no page. Skipping silently is correct G��
                // a mixed project is normal.
                continue;
            }

            var htmlPath = Path.Combine(outputDirectory, form.Name + ".html");
            var style = PageStyle(form);
            File.WriteAllText(htmlPath, Html(form, scriptFileName, style), new UTF8Encoding(false));
            written.Add(htmlPath);

            var cssPath = Path.Combine(outputDirectory, form.Name + ".css");
            File.WriteAllText(cssPath, Css(form, style), new UTF8Encoding(false));
            written.Add(cssPath);
        }

        return written;
    }

    private static FormStyle PageStyle(FormDocument form)
    {
        if (string.IsNullOrEmpty(form.SourcePath)) return FormStyle.Dom;
        var code = FormCodeBehind.PathFor(form.SourcePath);
        if (!File.Exists(code)) return FormStyle.Dom;
        var read = FormStyleReader.Of(File.ReadAllText(code), form.SourcePath, form.Target);
        if (read.Problem != null) throw new InvalidOperationException($"{DesignCodes.RegionMalformed}: {read.Problem}");
        return read.Style;
    }

    // ==================================================================
    // Markup
    // ==================================================================

    /// <summary>
    /// The page. Ids are stable G�� they are the control ids from the document, which is what lets the
    /// generated <c>InitializeComponent</c> find each element with <c>getElementById</c>.
    /// </summary>
    public static string Html(FormDocument form, string scriptFileName, FormStyle style = FormStyle.Dom)
    {
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n");
        sb.Append("<meta charset=\"utf-8\">\n");
        sb.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n");
        // Text ?? Name (spec -�2.3): the page title follows the caption the user set, or the form's name.
        sb.Append($"<title>{Text(form.Text ?? form.Name)}</title>\n");

        // Slice 4 D-5f: the Form's Icon is the page's icon G�� through the catalog's web tier, percent-encoded.
        if (form.Properties.TryGetValue("Icon", out var icon) &&
            FormControlCatalog.FormRoot.Property("Icon") is { } iconRow && iconRow.Accepts(icon, FormTarget.Web) &&
            FormAssetPaths.PageUrl(icon) is { } href)
        {
            sb.Append($"<link rel=\"icon\" href=\"{Attr(href)}\">\n");
        }

        sb.Append($"<link rel=\"stylesheet\" href=\"{Attr(form.Name)}.css\">\n");
        sb.Append("</head>\n");

        // data-form is how Main() knows which form to initialise (D7). One page per form, each
        // naming itself, with a single shared script.
        sb.Append($"<body data-form=\"{Attr(form.Name)}\">\n");

        // G�� ONE vocabulary test (spec 2026-09-27 -�2.1): a Canvas page speaks pixels, Grid/Flow speak cells.
        if (FormVocabulary.IsPixel(form))
        {
            AppendCanvasBody(sb, form, style == FormStyle.Portable);
        }
        else
        {
            AppendGridOrFlowBody(sb, form, style == FormStyle.Portable);
        }

        sb.Append($"<script type=\"module\" src=\"{Attr(scriptFileName)}\"></script>\n");
        sb.Append("</body>\n</html>\n");
        return sb.ToString();
    }

    /// <summary>
    /// A Grid/Flow page's body. G�� A Docked strip is PAGE CHROME, not form content (spec -�4) G�� on a Grid/Flow page.
    /// It sits OUTSIDE <c>&lt;div class="vgs-form"&gt;</c> because that div is the layout container G�� a Grid or Flow
    /// box whose tracks the user authored for their own controls. A <c>&lt;nav&gt;</c> placed inside it would consume
    /// a cell nobody declared and push every control one place along, from a green build. (A Canvas page puts strips
    /// INSIDE: <see cref="AppendCanvasBody"/>.)
    /// </summary>
    private static void AppendGridOrFlowBody(StringBuilder sb, FormDocument form, bool portable)
    {
        var top = new List<FormControl>();
        var bottom = new List<FormControl>();
        var rest = new List<FormControl>();

        foreach (var control in form.Controls)
        {
            if (control.Definition?.Place != FormPlace.Docked)
            {
                rest.Add(control);
            }
            else if (control.IsDockedToBottom)
            {
                bottom.Add(control);
            }
            else
            {
                top.Add(control);
            }
        }

        // Top chrome in DOCUMENT order: the first-documented strip is nearest the top edge, which on
        // the page means first.
        foreach (var control in top)
        {
            AppendControl(sb, control, indent: "", portable, FormAreaId(form));
        }

        AppendFormArea(sb, form, portable);

        foreach (var control in rest)
        {
            AppendControl(sb, control, indent: "  ", portable, FormAreaId(form));
        }

        AppendLiteral(sb, form);

        sb.Append("</div>\n");

        // G�� Bottom chrome in REVERSE document order. Same algebra as the canvas bands: the
        // FIRST-documented Bottom strip stacks nearest the true bottom edge, so on the page it is
        // emitted LAST, closest to the end of <body>. Forward order here would put the status bar
        // below a bottom toolbar on the page and above it in the designer G�� the same document
        // rendering two ways.
        for (var i = bottom.Count - 1; i >= 0; i--)
        {
            AppendControl(sb, bottom[i], indent: "", portable, FormAreaId(form));
        }

        // Portable pages always carry the hook, even when nothing docks at design time:
        // the library asks it to reflow after Dock/Visible/size writes (spec 5.10).
        if (portable && FormDockScript.PageScript(form, clientAreas: true) is { } dock)
        {
            sb.Append(dock);
        }
    }

    /// <summary>
    /// A Canvas page's body (spec 2026-09-27 -�3). G�� The coordinate space is the WinForms CLIENT AREA, strips
    /// included: every strip is an absolutely positioned band INSIDE <c>.vgs-form</c> at
    /// <see cref="FormDockLayout"/>'s rectangle (written by <see cref="CanvasCss"/>), so a control at Y=30 sits 6px
    /// below a 24px menu exactly as in WinForms. Everything G�� strips too G�� in DOCUMENT order: absolutely positioned
    /// siblings paint later-on-top, which is WinForms' "last in the list is in front" (scope call S12).
    /// </summary>
    private static void AppendCanvasBody(StringBuilder sb, FormDocument form, bool portable)
    {
        AppendFormArea(sb, form, portable);
        var designer = portable ? FormDockLayout.Resolve(form) : null;

        foreach (var control in form.Controls)
        {
            AppendControl(sb, control, indent: "  ", portable, FormAreaId(form), designer: designer);
        }

        // <Literal> flows at the form area's top-left, under the positioned controls (spec -�3). G�� Wrapped (Task 10
        // review M-4): below the breakpoint the form area is a flex column, and the literal's markup would be an
        // unordered flex item (order 0) landing BETWEEN the stacked controls. The wrapper is what the phone query
        // orders last (AppendStackedQuery). On the desktop an unpositioned div flows exactly where its content did.
        if (!string.IsNullOrEmpty(form.Literal))
        {
            sb.Append("<div class=\"vgs-literal\">\n");
            AppendLiteral(sb, form);
            sb.Append("</div>\n");
        }

        sb.Append("</div>\n");

        // G�� Owner decision 2026-09-27: the page re-docks when user code shows or hides a docked control. A CLASSIC
        // script after the form area (the elements exist) and before the module (it observes InitializeComponent).
        if (FormDockScript.PageScript(form, clientAreas: portable) is { } dock)
        {
            sb.Append(dock);
        }
    }

    private static void AppendLiteral(StringBuilder sb, FormDocument form)
    {
        if (!string.IsNullOrEmpty(form.Literal))
        {
            // G�� Passes through UNTOUCHED G�� the runat="server" inversion (D9). Not escaped, because
            // it is markup the user wrote to be markup; the canvas shows it read-only for the same
            // reason.
            sb.Append(form.Literal);
            if (!form.Literal.EndsWith("\n", StringComparison.Ordinal))
            {
                sb.Append('\n');
            }
        }
    }

    private static string FormAreaId(FormDocument form) => "vgs-form-" + form.Name;

    private static void AppendFormArea(StringBuilder sb, FormDocument form, bool portable)
    {
        if (!portable) { sb.Append("<div class=\"vgs-form\">\n"); return; }
        var (width, height) = form.DesignSize;
        var breakpoint = form.Layout?.EffectiveMobileBreakpoint ?? FormLayout.DefaultMobileBreakpoint;
        sb.Append($"<div class=\"vgs-form\" id=\"{Attr(FormAreaId(form))}\" data-vgs-enabled=\"true\" data-vgs-bp=\"{Number(breakpoint)}\" data-vgs-cw=\"{Number(width)}\" data-vgs-ch=\"{Number(height)}\">\n");
    }

    private static void AppendControl(StringBuilder sb, FormControl control, string indent,
        bool portable = false, string parentId = "", bool ancestorDisabled = false, FormDockLayoutResult? designer = null)
    {
        if (portable && control.Definition?.HtmlTag != null)
        {
            AppendPortableControl(sb, control, indent, parentId, ancestorDisabled, designer);
            return;
        }
        var definition = control.Definition;
        var tag = definition?.HtmlTag;
        if (tag == null)
        {
            // No catalog row for this target G�� the document round-trips it, but there is no markup
            // we can honestly emit for it. Left as a comment so the gap is visible in the output
            // rather than silently absent from the page.
            sb.Append($"{indent}<!-- {Text(control.Id)}: '{Text(control.Kind)}' has no web catalog row -->\n");
            return;
        }

        sb.Append($"{indent}<{tag} id=\"{Attr(control.Id)}\"");

        // D2's web-only CssClass JOINS the element's own class (a second class= attribute is invalid HTML) G�� only a value
        // the row accepts (class-name tokens): anything else is Degraded and the element keeps its own class alone.
        sb.Append($" class=\"vgs-{Attr(control.Kind)}{Attr(ExtraClasses(control))}\"");

        // Chrome is the one part of a form whose meaning the DOM cannot infer from its tag G�� a
        // <menu> is not a toolbar and an <li> is not a separator to a screen reader. Stated on the
        // ROW, so a kind that needs a role declares one rather than the emitter carrying a list.
        if (definition!.HtmlRole != null)
        {
            sb.Append($" role=\"{Attr(definition.HtmlRole)}\"");
        }

        // G�� Only a POSITIONED control takes a tab stop. A strip and an item have no TabIndex in the
        // document at all (Task 14 stopped writing one), so an unconditional tabindex="0" here put
        // every menu item into the page's tab order at the same rank G�� Tab walking a dozen dead
        // <li>s before reaching the first real control, from a document that says nothing of the
        // sort.
        if (definition.Place == FormPlace.Positioned)
        {
            sb.Append($" tabindex=\"{Number(control.TabIndex)}\"");
        }

        if (definition.HtmlInputType != null)
        {
            sb.Append($" type=\"{Attr(definition.HtmlInputType)}\"");
        }

        var text = control.Properties.TryGetValue("Text", out var t) ? t : null;

        // G�� An item's caption carries a WinForms ACCELERATOR mark: "&File" means File with F
        // underlined, and "&&" is a literal ampersand. The generic escaper turns both into
        // "&amp;" G�� "&amp;File" reaches the page as the visible text "&File". G�� FormAccelerator is
        // the ONE rule G�� the designer canvas draws the same display text, and FormPlacement.ItemId
        // derives an item's id from it. A private copy here is how the page and the designer came
        // to disagree about what "&Open" looks like.
        if (text != null && definition.Place == FormPlace.Item)
        {
            text = FormAccelerator.Display(text).Display;
        }

        // G�� A <select> takes <option> children and NOTHING else. Its Text was being written as a
        // bare text node inside the element, which browsers drop or render as stray text above the
        // list. A ComboBox's Text is its label, not its content, so it becomes a title attribute.
        var isSelect = string.Equals(tag, "select", StringComparison.Ordinal);

        // An <input> has no children, so its Text is a value; everything else carries it as content.
        var textIsValue = string.Equals(tag, "input", StringComparison.Ordinal);
        if (textIsValue && text != null)
        {
            sb.Append($" value=\"{Attr(text)}\"");
        }

        // A select's Text labels the control; it cannot be its content.
        if (isSelect && text != null)
        {
            sb.Append($" title=\"{Attr(text)}\"");
        }

        if (Flag(control, "Enabled") == false) sb.Append(" disabled");
        if (Flag(control, "Checked") == true) sb.Append(" checked");
        if (Flag(control, "ReadOnly") == true) sb.Append(" readonly");
        if (Flag(control, "MultiSelect") == true) sb.Append(" multiple");

        // G�� Driven from the CATALOG, not from a list here. WinForms `Minimum` is HTML `min`, and an
        // `if` per property would be a second list beside FormControlCatalog that goes stale the day
        // a row is added G�� the exact failure the catalog exists to prevent. A row declares its
        // HtmlAttribute or it does not reach the page at all.
        //
        // G�� Skipped where the property does not apply to the web (Targets), so a WinForms-only row
        // like DecimalPlaces cannot leak an attribute <input type="number"> has never heard of.
        foreach (var property in definition.Properties)
        {
            if (property.HtmlAttributeName is not { } attribute ||
                !property.AppliesTo(FormTarget.Web) ||
                !control.Properties.TryGetValue(property.Name, out var raw) ||
                string.IsNullOrEmpty(raw))
            {
                continue;
            }

            // G�� An Int row (min/max/value/step/maxlength) is re-emitted from the PARSED number, as
            // WinForms emits it G�� and a value the catalog refuses is not emitted at all, because
            // WinForms emits nothing for a Degraded value and the two targets must agree on what the
            // document says. Verbatim text let "5\r\n" or "G��5" reach the page as an attribute.
            if (property.Type == FormPropertyType.Int)
            {
                if (!FormPropertyDef.TryParseInt(raw, out var number))
                {
                    continue;
                }

                raw = Number(number);
            }

            sb.Append($" {attribute}=\"{Attr(raw)}\"");
        }

        if (control.Properties.TryGetValue("GroupName", out var group))
        {
            // The DOM groups radios by name=; WinForms groups them by container. Modeled explicitly
            // so the two targets can be made to agree rather than diverging silently.
            sb.Append($" name=\"{Attr(group)}\"");
        }

        // G�� Slice 4 D-5f: the src goes through the catalog's web tier (a rooted path G�� the author's disk G�� is refused and
        // never emitted) and is percent-encoded per segment (FormAssetPaths.PageUrl); Attr alone let a space or # break it.
        if (string.Equals(tag, "img", StringComparison.Ordinal) &&
            control.Properties.TryGetValue("Image", out var image))
        {
            var row = control.Definition?.Property("Image");
            var src = row != null && row.Accepts(image, FormTarget.Web) ? FormAssetPaths.PageUrl(image) : null;
            sb.Append(src != null ? $" src=\"{Attr(src)}\" alt=\"{Attr(control.Id)}\"" : $" alt=\"{Attr(control.Id)}\"");
        }

        // Void elements take no closing tag and no children.
        if (string.Equals(tag, "input", StringComparison.Ordinal) ||
            string.Equals(tag, "img", StringComparison.Ordinal))
        {
            sb.Append(">\n");
            return;
        }

        sb.Append('>');

        // G��G�� Items reach the page as <option>s or they do not reach it at all. The WinForms side
        // emits Items.Add(...) per entry, so without this a ComboBox rendered as an EMPTY dropdown
        // on the web and a populated one on the desktop G�� from the same document. That is the
        // designer/runtime divergence D9 exists to prevent, across targets instead of within one.
        if (isSelect && control.Properties.TryGetValue("Items", out var items))
        {
            // G�� SelectedIndex is the SAME divergence one property over. WinForms emits
            // `cmb.SelectedIndex = 2`; the page has no such property, and without marking the
            // option the desktop opened on the user's chosen entry while the web opened on the
            // first one. It is an INDEX into this list, so it can only be resolved here, where the
            // list is being written.
            //
            // G�� Read with the catalog's TryParseInt, never int.TryParse: a "1\r\n" the desktop judges
            // Degraded (and emits nothing for) must not mark an option on the page either.
            var selected = control.Properties.TryGetValue("SelectedIndex", out var raw) &&
                           FormPropertyDef.TryParseInt(raw, out var parsed)
                ? parsed
                : -1;

            sb.Append('\n');
            var position = 0;
            foreach (var item in FormPropertyDef.SplitItems(items))
            {
                var mark = position == selected ? " selected" : "";
                sb.Append($"{indent}  <option{mark}>{Text(item)}</option>\n");
                position++;
            }

            sb.Append(indent);
        }
        else if (text != null && !isSelect)
        {
            sb.Append(Text(text));
        }

        if (control.Children.Count > 0)
        {
            sb.Append('\n');

            // A menu's children are LIST ITEMS, and an <li> outside a list is not a list item G��
            // the wrapper is the row's, not the control's own tag, because the same <li> nests
            // inside another <li>'s <ul> to make a submenu. Declared on the row (spec -�4) so the
            // emitter never asks what kind this is.
            var wrapper = definition.HtmlChildrenWrapper;
            var childIndent = indent + "  ";

            if (wrapper != null)
            {
                sb.Append($"{childIndent}<{wrapper}>\n");
                childIndent += "  ";
            }

            foreach (var child in control.Children)
            {
                AppendControl(sb, child, childIndent);
            }

            if (wrapper != null)
            {
                sb.Append($"{indent}  </{wrapper}>\n");
            }

            sb.Append(indent);
        }

        sb.Append($"</{tag}>\n");
    }

    private static void AppendPortableControl(
        StringBuilder sb, FormControl control, string indent, string parentId, bool ancestorDisabled,
        FormDockLayoutResult? designer)
    {
        var row = control.Definition!;
        var multiline = row.MultilineTag != null && Flag(control, "Multiline") == true;
        var tag = row.CaptionWrapper ?? (multiline ? row.MultilineTag! : row.HtmlTag!);
        var ownEnabled = Flag(control, "Enabled") != false;
        var disabled = ancestorDisabled || !ownEnabled;
        var enableTarget = row.EnableTarget ?? FormEnableTarget.Aria;
        var ariaDisabled = disabled && enableTarget == FormEnableTarget.Aria;
        var disabledClass = disabled && enableTarget != FormEnableTarget.Native;
        var text = control.Properties.GetValueOrDefault("Text");
        if (text != null && row.Place == FormPlace.Item) text = FormAccelerator.Display(text).Display;
        var password = row.PasswordProperty is { } pw && control.Properties.TryGetValue(pw, out var pc) && pc.Length == 1
            ? pc : null;

        sb.Append($"{indent}<{tag} id=\"{Attr(control.Id)}\" class=\"vgs-{Attr(control.Kind)}{Attr(ExtraClasses(control))}{(disabledClass ? " vgs-disabled" : "")}\"");
        if (row.HtmlRole != null) sb.Append($" role=\"{Attr(row.HtmlRole)}\"");
        if (row.Place == FormPlace.Positioned && row.CaptionWrapper == null) sb.Append($" tabindex=\"{Number(control.TabIndex)}\"");
        sb.Append($" data-vgs-control=\"{row.Place}\" data-vgs-enabled=\"{(ownEnabled ? "true" : "false")}\" data-vgs-enable-target=\"{(enableTarget == FormEnableTarget.InnerInput ? "input" : enableTarget == FormEnableTarget.Native ? "native" : "aria")}\"");
        if (Flag(control, "Visible") == false) sb.Append(" hidden");
        if (ariaDisabled) sb.Append(" aria-disabled=\"true\"");
        if (disabled && enableTarget == FormEnableTarget.Native) sb.Append(" disabled");
        if (password != null) sb.Append($" data-vgs-passwordchar=\"{Attr(password)}\"");
        AppendPortableMetrics(sb, control, designer);

        foreach (var property in row.Properties)
        {
            if (property.HtmlAttributeName is not { } attribute || !property.AppliesTo(FormTarget.Web) ||
                !control.Properties.TryGetValue(property.Name, out var raw) || string.IsNullOrEmpty(raw)) continue;
            if (property.Type == FormPropertyType.Int)
            {
                if (!FormPropertyDef.TryParseInt(raw, out var number)) continue;
                raw = Number(number);
            }
            sb.Append($" {attribute}=\"{Attr(raw)}\"");
        }

        // The library's SizeMode getter reads this attribute. The catalog's allowed-value order is
        // the WinForms enum order (Normal=0, StretchImage=1, AutoSize=2, CenterImage=3, Zoom=4), so
        // a design-time mode survives into the portable page's live property, not just its CSS.
        if (row.Kind == "PictureBox" &&
            control.Properties.TryGetValue("SizeMode", out var sizeMode) &&
            row.Property("SizeMode") is { AllowedValues: { } modes })
        {
            var canonical = row.Property("SizeMode")!.Canonical(sizeMode);
            var modeIndex = Array.IndexOf(modes.ToArray(), canonical);
            if (modeIndex >= 0) sb.Append($" data-vgs-sizemode=\"{modeIndex}\"");
        }

        if (row.CaptionWrapper != null)
        {
            sb.Append($"><input type=\"{Attr(row.HtmlInputType!)}\" tabindex=\"{Number(control.TabIndex)}\"");
            if (disabled) sb.Append(" disabled");
            if (Flag(control, "Checked") == true) sb.Append(" checked");
            AppendGroupName(sb, control, row, parentId);
            sb.Append($"><{row.CaptionTag}>{Text(text ?? "")}</{row.CaptionTag}></{tag}>\n");
            return;
        }

        if (tag == "input")
        {
            if (row.HtmlInputType != null) sb.Append($" type=\"{Attr(password != null ? "password" : row.HtmlInputType)}\"");
            if (text != null) sb.Append($" value=\"{Attr(text)}\"");
            if (Flag(control, "Checked") == true) sb.Append(" checked");
            AppendGroupName(sb, control, row, parentId);
        }
        if (Flag(control, "ReadOnly") == true) sb.Append(" readonly");
        if (Flag(control, "MultiSelect") == true) sb.Append(" multiple");
        if (tag == "img" && control.Properties.TryGetValue("Image", out var image))
            sb.Append($" src=\"{Attr(image)}\" alt=\"{Attr(control.Id)}\"");
        sb.Append('>');
        if (tag is "input" or "img") { sb.Append('\n'); return; }

        if (row.CaptionTag is { } caption) sb.Append($"<{caption}>{Text(text ?? "")}</{caption}>");
        else if (tag == "select" && control.Properties.TryGetValue("Items", out var items))
        {
            var index = control.Properties.TryGetValue("SelectedIndex", out var selected) && FormPropertyDef.TryParseInt(selected, out var parsed) ? parsed : -1;
            // Task 37: Text is the selected option's caption, not a title. An explicit
            // non-negative SelectedIndex wins; otherwise the first exact Text match.
            if (index < 0 && text != null)
            {
                var match = 0;
                foreach (var item in FormPropertyDef.SplitItems(items))
                {
                    if (string.Equals(item, text, StringComparison.Ordinal))
                    {
                        index = match;
                        break;
                    }
                    match++;
                }
            }
            var at = 0;
            foreach (var item in FormPropertyDef.SplitItems(items))
                sb.Append($"<option{(at++ == index ? " selected" : "")}>{Text(item)}</option>");
        }
        else if (text != null && tag != "select") sb.Append(Text(text));

        if (control.Children.Count > 0)
        {
            sb.Append('\n');
            var childIndent = indent + "  ";
            if (row.HtmlChildrenWrapper is { } wrapper)
            {
                sb.Append($"{childIndent}<{wrapper}>\n");
                childIndent += "  ";
            }
            foreach (var child in control.Children)
                AppendControl(sb, child, childIndent, true, control.Id, disabled, designer);
            if (row.HtmlChildrenWrapper != null) sb.Append($"{indent}  </{row.HtmlChildrenWrapper}>\n");
            sb.Append(indent);
        }
        sb.Append($"</{tag}>\n");
    }

    private static void AppendGroupName(StringBuilder sb, FormControl control, FormControlDef row, string parentId)
    {
        // The GroupName row, not the control kind, declares radio grouping.
        if (row.Property("GroupName") is not { } group || !group.AppliesTo(FormTarget.Web)) return;
        var name = control.Properties.GetValueOrDefault("GroupName");
        sb.Append($" name=\"{Attr(string.IsNullOrEmpty(name) ? parentId : name)}\"");
    }

    private static void AppendPortableMetrics(StringBuilder sb, FormControl control, FormDockLayoutResult? designer)
    {
        var area = FormClientArea.Of(control);
        var pad = area.DockPadding;
        sb.Append($" data-vgs-inset=\"{Number(area.OriginInset)}\" data-vgs-pad=\"{Number(pad.Left)},{Number(pad.Top)},{Number(pad.Right)},{Number(pad.Bottom)}\"");
        sb.Append($" data-vgs-pl=\"{Number(pad.Left)}\" data-vgs-pt=\"{Number(pad.Top)}\" data-vgs-pr=\"{Number(pad.Right)}\" data-vgs-pb=\"{Number(pad.Bottom)}\"");
        sb.Append($" data-vgs-dock=\"{FormDockLayout.EdgeOf(control)?.ToString() ?? "None"}\"");
        if (control.Geometry is PixelGeometry pixel)
        {
            var anchor = FormAnchor.Parse(pixel.Anchor, out _);
            sb.Append($" data-vgs-anchor=\"{Number((int)anchor)}\" data-vgs-x=\"{Number(pixel.X)}\" data-vgs-y=\"{Number(pixel.Y)}\" data-vgs-w=\"{Number(pixel.Width)}\" data-vgs-h=\"{Number(pixel.Height)}\"");
        }
        if (designer != null && designer.TryGetClientSize(control, out var client))
            sb.Append($" data-vgs-cw=\"{Number(client.Width)}\" data-vgs-ch=\"{Number(client.Height)}\"");
    }

    // ==================================================================
    // Stylesheet
    // ==================================================================

    /// <summary>
    /// The layout, as CSS. Grid and Flow are the CELL vocabularies (D3); a <c>Canvas</c> page speaks PIXELS (spec
    /// 2026-09-27) and takes <see cref="CanvasCss"/>. G�� The one vocabulary test is
    /// <see cref="FormVocabulary.IsPixel(FormDocument)"/>, asked first G�� never the target, never the switch below.
    /// </summary>
    public static string Css(FormDocument form, FormStyle style = FormStyle.Dom)
    {
        var portable = style == FormStyle.Portable;
        if (FormVocabulary.IsPixel(form))
        {
            return CanvasCss(form, portable);
        }

        var sb = new StringBuilder();
        var layout = form.Layout ?? new FormLayout();

        sb.Append($"/* Generated from {form.Name}{form.FileExtension}. Edits here are overwritten on build. */\n");
        sb.Append(".vgs-form {\n");

        switch (layout.Kind)
        {
            case FormLayoutKind.Grid:
                sb.Append("  display: grid;\n");
                // G�� The document stores a CSS track list comma-separated ("120px,1fr") because it is
                // one XML attribute; CSS wants it space-separated. Converting here rather than
                // storing it CSS-ready keeps the attribute readable and un-ambiguous to split.
                if (!string.IsNullOrEmpty(layout.Cols) && FormTracks.IsCssValue(layout.Cols))
                {
                    sb.Append($"  grid-template-columns: {Tracks(layout.Cols)};\n");
                }
                if (!string.IsNullOrEmpty(layout.Rows) && FormTracks.IsCssValue(layout.Rows))
                {
                    sb.Append($"  grid-template-rows: {Tracks(layout.Rows)};\n");
                }
                break;

            case FormLayoutKind.Flow:
                sb.Append("  display: flex;\n");
                sb.Append($"  flex-direction: {(string.Equals(layout.Dir, "Vertical", StringComparison.OrdinalIgnoreCase) ? "column" : "row")};\n");
                sb.Append("  flex-wrap: wrap;\n");
                break;
        }

        if (!string.IsNullOrEmpty(layout.Gap) && FormTracks.IsCssValue(layout.Gap))
        {
            sb.Append($"  gap: {layout.Gap};\n");
        }

        sb.Append("}\n");

        AppendRootCss(sb, form);

        foreach (var control in form.AllControls())
        {
            AppendControlCss(sb, control, layout, portable, form.ParentOf(control)?.Kind);
        }

        AppendKindCss(sb, form, portable);
        if (portable) AppendPortableCss(sb);

        return sb.ToString();
    }

    /// <summary>
    /// The FORM's own web rows (spec -�2.3, slice 3): BackColor, ForeColor and Font become ONE <c>body { GǪ }</c> rule G�� the
    /// whole page is the client area, so every control and every Docked strip inherits them exactly as WinForms' ambient
    /// properties inherit from the Form. Walked from <see cref="FormControlCatalog.FormRoot"/> through <see cref="FormCss"/>,
    /// the same converters a control's rows use G�� never a list here.
    ///
    /// <para>G�� A SEPARATE rule (pre-flight B3): the Canvas stylesheet already owns a <c>body { margin: 0; display: flex; GǪ }</c>
    /// layout rule, and CSS merges the two; nothing rewrites it. Nothing is written when the form carries none of these.</para>
    /// </summary>
    private static void AppendRootCss(StringBuilder sb, FormDocument form)
    {
        var declarations = FormControlCatalog.FormRoot.Properties
            .Where(p => FormRootValues.IsStoredInProperties(p) && FormRootValues.Applies(p, form))
            .SelectMany(p => FormRootValues.Get(form, p) is { } value
                ? FormCss.Declarations(p, value)
                : Array.Empty<(string Property, string Value)>())
            .Select(d => $"{d.Property}: {d.Value}")
            .ToList();

        if (declarations.Count > 0)
        {
            sb.Append($"body {{ {string.Join("; ", declarations)}; }}\n");
        }

        // G�� Measured (slice 3 task 7, Edge's computed style): a browser does NOT inherit the body's font into its FORM
        // controls G�� the user-agent sheet gives <button>/<input>/<select>/<textarea> their own G�� so a Form Font on body
        // left every button regular while the WinForms window made it bold (Font is ambient on every control). G�� Code
        // review I2: a CONTAINER's Font is ambient too (a Button in a bold GroupBox is bold), so the rule is written when a
        // Font is present ANYWHERE on the page G�� the Form or any control G�� and a page with none keeps the user agent's look
        // (the measured pixel pages stay byte-identical). ForeColor likewise reaches a <button> (Button.ForeColor is
        // ambient); a TextBox's is WindowText in WinForms, not its parent's, so inputs keep their own colour.
        if (HasValueAnywhere(form, "Font"))
        {
            sb.Append("button, input, select, textarea { font: inherit; }\n");
        }

        if (HasValueAnywhere(form, "ForeColor"))
        {
            sb.Append("button { color: inherit; }\n");
        }
    }

    /// <summary>
    /// Whether the page carries a USABLE web value for <paramref name="name"/> anywhere G�� on the Form (its FormRoot row) or
    /// on any control. G�� Usable: a Degraded value is never emitted, so nothing on the page could inherit it.
    /// </summary>
    private static bool HasValueAnywhere(FormDocument form, string name) =>
        (FormControlCatalog.FormRoot.Property(name) is { } row && FormRootValues.Applies(row, form) &&
         FormRootValues.Get(form, row) is { } value && row.Accepts(value, FormTarget.Web)) ||
        form.AllControls().Any(c =>
            c.Properties.TryGetValue(name, out var own) &&
            c.Definition?.Property(name) is { } controlRow && controlRow.AppliesTo(FormTarget.Web) &&
            controlRow.Accepts(own, FormTarget.Web));

    /// <summary>
    /// Per-KIND chrome styling, appended ONCE however many controls of that kind the page has (spec -�4). A menu is the
    /// one control whose appearance is not optional G�� an unstyled <c>&lt;ul&gt;</c> of <c>&lt;li&gt;</c>s is a
    /// bulleted vertical list, not a menu bar, and its submenus are all open at once. Distinct() on the block itself,
    /// because the rule is "one block per kind present" and two ToolStrips are one kind.
    /// </summary>
    private static void AppendKindCss(StringBuilder sb, FormDocument form, bool portable = false)
    {
        foreach (var css in form.AllControls()
                     .Select(c => c.Definition?.WebCss)
                     .Where(s => s != null)
                     .Distinct())
        {
            sb.Append(css).Append('\n');
        }
        if (portable)
            foreach (var css in form.AllControls().Select(c => c.Definition?.PortableCss).OfType<string>().Distinct())
                sb.Append(css).Append('\n');
    }

    private static void AppendPortableCss(StringBuilder sb)
    {
        sb.Append(".vgs-form [hidden] { display: none !important; }\n");
        sb.Append(".vgs-form[hidden] { display: none !important; }\n");
        sb.Append("[data-vgs-control] { box-sizing: border-box; }\n.vgs-disabled { opacity: 0.65; }\n");
    }

    private static void AppendControlCss(
        StringBuilder sb, FormControl control, FormLayout layout, bool portable = false, string? parentKind = null)
    {
        var rules = new List<string>();

        var isGridPanel = FormGridPanel.Is(control);
        if (isGridPanel)
        {
            AddGridPanelRules(rules, control);
        }
        if (string.Equals(parentKind, "GridPanel", StringComparison.Ordinal) && control.GridCell is { } cell)
        {
            // A child of a GridPanel is positioned by the PANEL's grid, not by the page's.
            AddGridCellRules(rules, cell);
        }

        if (!string.Equals(parentKind, "GridPanel", StringComparison.Ordinal) &&
            control.Geometry is GridGeometry grid && layout.Kind == FormLayoutKind.Grid)
        {
            // ⛔ ONLY direct children of the page's .vgs-form take page coordinates. A nested
            // GridPanel child has a cell in its PANEL; writing page lines too would place it twice.
            // CSS grid lines are 1-based; the document's Col/Row are 0-based.
            //
            // ⛔ Invariant, like every number this emitter writes: a U+2212 minus is not CSS.
            rules.Add("grid-column: " + Number(grid.Col + 1) + (grid.ColSpan > 1 ? " / span " + Number(grid.ColSpan) : ""));
            rules.Add("grid-row: " + Number(grid.Row + 1) + (grid.RowSpan > 1 ? " / span " + Number(grid.RowSpan) : ""));
        }

        // ⛔⛔ Driven from the CATALOG (spec -�2.1). The four rules that used to be hard-coded here G��
        // ForeColor, BackColor, TextAlign, Visible G�� MOVED onto each row's CssProperty in the same
        // commit: two sources would emit duplicate or conflicting declarations. A row declares its CSS
        // meaning or it does not reach the stylesheet, exactly as HtmlAttribute works for markup.
        // (Visible=false stays CSS, not a missing element: getElementById must still find it.)
        //
        // G�� Order is CATALOG order now (it was fore/back/align/display). No test depends on the order G��
        // FormAssetEmitterTests asserts the exact text only for grid-only rules.
        rules.AddRange(CatalogDeclarations(control, portable));

        if (rules.Count == 0)
        {
            return;
        }

        sb.Append($"#{control.Id} {{ {string.Join("; ", rules)}; }}\n");
    }

    /// <summary>The property's explicit value, else the catalog row's default.</summary>
    private static string? PropertyOr(FormControl control, FormControlDef definition, string name) =>
        control.Properties.TryGetValue(name, out var value) ? value : definition.Property(name)?.Default;

    /// <summary>The panel's own grid declarations, shared by the page-Grid and Canvas stylesheets.</summary>
    private static void AddGridPanelRules(List<string> rules, FormControl panel)
    {
        rules.Add("display: grid");
        var definition = panel.Definition!;
        var columns = PropertyOr(panel, definition, "Columns");
        var rows = PropertyOr(panel, definition, "Rows");
        var gap = PropertyOr(panel, definition, "Gap");

        if (!string.IsNullOrWhiteSpace(columns) && FormTracks.IsCssValue(columns))
        {
            rules.Add("grid-template-columns: " + Tracks(columns));
        }

        if (!string.IsNullOrWhiteSpace(rows) && FormTracks.IsCssValue(rows))
        {
            rules.Add("grid-template-rows: " + Tracks(rows));
        }

        if (!string.IsNullOrWhiteSpace(gap) && FormTracks.IsCssValue(gap))
        {
            rules.Add("gap: " + gap);
        }
    }

    /// <summary>A GridPanel child's cell, in the 1-based CSS grid lines.</summary>
    private static void AddGridCellRules(List<string> rules, GridCell cell)
    {
        rules.Add("grid-column: " + Number(cell.Col + 1) + (cell.ColSpan > 1 ? " / span " + Number(cell.ColSpan) : ""));
        rules.Add("grid-row: " + Number(cell.Row + 1) + (cell.RowSpan > 1 ? " / span " + Number(cell.RowSpan) : ""));
    }


    /// <summary>
    /// The row-driven declarations for <paramref name="control"/> (spec -�2.1), as <c>property: value</c>, in CATALOG
    /// order G�� the one walk both vocabularies use. <see cref="FormCss"/> converts each value.
    /// </summary>
    private static List<string> CatalogDeclarations(FormControl control, bool portable = false)
    {
        var declarations = new List<string>();
        if (control.Definition is not { } definition)
        {
            return declarations;
        }

        foreach (var property in definition.Properties)
        {
            if ((!portable && property.PortableCssOnly) || (portable && property.Name == "Visible") ||
                !property.AppliesTo(FormTarget.Web) ||
                !control.Properties.TryGetValue(property.Name, out var raw))
            {
                continue;
            }

            // G�� Every declaration the row produces G�� a Font is five (slice 3 pre-flight B2).
            foreach (var (css, value) in FormCss.Declarations(property, raw))
            {
                declarations.Add($"{css}: {value}");
            }
        }

        return declarations;
    }

    // ==================================================================
    // A Canvas page (spec 2026-09-27 -�3, -�4, -�5)
    // ==================================================================

    /// <summary>
    /// A Canvas page's stylesheet. The form area fills the window with the DESIGN SIZE as its minimum (larger G��
    /// controls follow their anchors; smaller G�� the page scrolls, never squashes). Every positioned control and strip
    /// is absolutely placed by the pure deciders G�� <see cref="FormAnchorCss"/> for anchors,
    /// <see cref="FormDockLayout"/> for everything docked G�� and nothing here re-derives either.
    ///
    /// <para>G�� The page's FIRST state is <see cref="FormDockMode.Runtime"/> (owner decision 2026-09-27): a hidden
    /// control takes no space, so the next docked control closes the gap. Where Runtime has no answer G�� a hidden docked
    /// control, a child of a hidden container G�� the Designer answer is written instead, and the page's reflow script
    /// (<see cref="FormDockScript"/>) overwrites it the moment that control is shown.</para>
    ///
    /// <para>G�� A non-positive Width/Height writes no size (spec -�3), so such a control is CONTENT-sized here and
    /// invisible on WinForms G�� an accepted divergence. G�� Children are positioned against their container's PADDING
    /// box, i.e. inside any CSS border (a GroupBox's fieldset), as WinForms positions them inside its
    /// DisplayRectangle; the amounts differ and the Task 12/13 harness measures them.</para>
    /// </summary>
    private static string CanvasCss(FormDocument form, bool portable)
    {
        var sb = new StringBuilder();
        var runtime = FormDockLayout.Resolve(form, FormDockMode.Runtime, clientAreas: portable);
        var designer = FormDockLayout.Resolve(form, FormDockMode.Designer, clientAreas: portable);
        var (width, height) = runtime.RootClientSize;

        sb.Append($"/* Generated from {form.Name}{form.FileExtension}. Edits here are overwritten on build. */\n");

        // G��G�� The page body is a COLUMN and the form area takes the space LEFT OVER (owner decision 2026-09-28: Sub
        // Main is startup, like WinForms, and what it adds to the page stays visible). The form area used to be
        // `height: 100vh`, so a heading Main appended to the body sat exactly one viewport down G�� the owner's blank page
        // with a scrollbar. Now content Main puts before or after the form area is on screen when there is room, the
        // form area still fills the window when there is none (with nothing else on the page it is exactly the
        // viewport, as before G�� the Edge/WinForms harness numbers do not move), and anchors and docks follow its REAL
        // size because every inset is against .vgs-form, never the viewport.
        //
        // G�� "When there is room": the form area never goes below its design height, so on a window no taller than the
        // design (plus Main's content) that content is below the fold and the page scrolls to it G�� the scroll-not-squash
        // rule wins. G�� align-items: flex-start (review of 27af2e46, measured in Edge): a column STRETCHES every child
        // across its width by default, so the template's "Click me" button rendered 1024px wide. Main's elements keep
        // their own width; only the form area stretches (align-self below).
        // G�� KNOWN LIMIT, measured: in a column EVERY direct child of <body> is its own row, so two inline elements Main
        // appends straight to the body (two <span>s) stack instead of sharing a line. Wrap inline content in one element
        // (a <div> or <p>) to keep it on one line. No pure-CSS layout gives both "the form area takes the remaining
        // height" and "loose inline body children share a line".
        sb.Append("body { margin: 0; display: flex; flex-direction: column; align-items: flex-start; min-height: 100vh; }\n");
        AppendRootCss(sb, form);
        sb.Append(".vgs-form {\n");
        sb.Append("  position: relative;\n");

        // G�� Its own block formatting context (Task 10 review N-1, measured in Chromium): otherwise a <Literal> whose
        // first element has a top margin (<p>, <h1>, <ul>) collapses that margin through .vgs-literal and .vgs-form,
        // and the WHOLE form area G�� every positioned control with it G�� moves down. The phone query's display:flex
        // overrides this below the breakpoint. (It is the form area's INSIDE; the body's flex column is its outside.)
        sb.Append("  display: flow-root;\n");

        // Grows into the column's free space; never shrinks below its content or its design size G�� below the design
        // size the page scrolls, it never squashes.
        sb.Append("  flex: 1 0 auto;\n");
        sb.Append("  align-self: stretch;\n");
        sb.Append("  width: 100%;\n");
        sb.Append($"  min-width: {Number(width)}px;\n");
        sb.Append($"  min-height: {Number(height)}px;\n");
        sb.Append("  box-sizing: border-box;\n");
        sb.Append("}\n");

        // G�� The UA's [hidden]{display:none} loses to the phone query's display:flex on a container, so a control
        // user code hid with `el.hidden = True` would reappear below the breakpoint.
        if (portable) AppendPortableCss(sb);
        else sb.Append(".vgs-form [hidden] { display: none !important; }\n");

        AppendCanvasControls(sb, form.Controls, parent: null, runtime, designer, portable);
        AppendKindCss(sb, form, portable);
        AppendStackedQuery(sb, form, designer, portable);
        return sb.ToString();
    }

    /// <summary>
    /// Below the phone breakpoint (spec -�5) the form area is ONE flex column. Every control goes
    /// <c>position: static</c> (otherwise <c>order</c> does nothing), in <see cref="FormReadingOrder"/>'s order per
    /// sibling list; top strips first and bottom strips last; a docked control is an ordinary row. HTML order is
    /// unchanged. G�� The breakpoint is <see cref="FormLayout.EffectiveMobileBreakpoint"/> G�� the one rule; 0 never
    /// stacks, a Degraded value gives the default.
    /// </summary>
    private static void AppendStackedQuery(StringBuilder sb, FormDocument form, FormDockLayoutResult designer, bool portable)
    {
        var breakpoint = form.Layout?.EffectiveMobileBreakpoint ?? FormLayout.DefaultMobileBreakpoint;
        if (breakpoint == 0)
        {
            return;
        }

        sb.Append($"@media (width < {Number(breakpoint)}px) {{\n");
        // flex: none G�� the stacked form area is its content's height; it does not grow into the body column's free
        // space below the breakpoint.
        sb.Append("  .vgs-form { display: flex; flex-direction: column; gap: 8px; flex: none; min-width: 0; min-height: 0; }\n");
        var ordered = AppendStacked(sb, form.Controls, designer, portable);

        // The <Literal>'s wrapper (AppendCanvasBody) comes after every top-level control, bottom strips included.
        if (!string.IsNullOrEmpty(form.Literal))
        {
            sb.Append($"  .vgs-literal {{ order: {Number(ordered)}; }}\n");
        }

        sb.Append("}\n");
    }

    /// <summary>
    /// One sibling list's stacked rules, then each container's children inside it.
    ///
    /// <para>G�� Every rectangle here is the DESIGNER picture (a docked control's resolved rect; an undocked control's
    /// stored one). CSS <c>order</c> is static, so ordering by the design keeps it the same whichever controls user
    /// code has hidden; a hidden control stays <c>display:none</c> and its order only matters once shown.</para>
    ///
    /// <para>Returns how many of <paramref name="siblings"/> were given an order (0..nG��1).</para>
    /// </summary>
    private static int AppendStacked(
        StringBuilder sb, IReadOnlyList<FormControl> siblings, FormDockLayoutResult designer, bool portable)
    {
        FormRect? RectOf(FormControl control) =>
            designer.TryGet(control, out var docked) ? docked.Bounds
            : control.Geometry is PixelGeometry pixel ? new FormRect(pixel.X, pixel.Y, pixel.Width, pixel.Height)
            : null;

        // A strip is always Top or Bottom here (FormDockLayout.EdgeOf); ordered by where it DOCKS, so the first
        // Top strip comes first and the first-documented Bottom strip (nearest the true bottom edge) comes last.
        var strips = siblings
            .Where(c => c.Definition?.Place == FormPlace.Docked && designer.TryGet(c, out _))
            .ToList();
        var top = strips.Where(c => FormDockLayout.EdgeOf(c) == FormDockEdge.Top).OrderBy(c => RectOf(c)!.Value.Y);
        var bottom = strips.Where(c => FormDockLayout.EdgeOf(c) == FormDockEdge.Bottom).OrderBy(c => RectOf(c)!.Value.Y);
        var positioned = siblings
            .Where(c => (c.Definition?.Place ?? FormPlace.Positioned) == FormPlace.Positioned && RectOf(c) != null)
            .ToList();

        var ordered = top
            .Concat(FormReadingOrder.Order(positioned, c => RectOf(c)!.Value))
            .Concat(bottom)
            .ToList();

        for (var i = 0; i < ordered.Count; i++)
        {
            AppendStackedRule(sb, ordered[i], i, RectOf(ordered[i])!.Value, portable);
        }

        foreach (var container in positioned.Where(c => c.Children.Count > 0))
        {
            AppendStacked(sb, container.Children, designer, portable);
        }

        return ordered.Count;
    }

    private static void AppendStackedRule(StringBuilder sb, FormControl control, int order, FormRect rect, bool portable)
    {
        var definition = control.Definition;
        var isContainer = definition?.IsContainer == true;
        var rules = new List<string> { "position: static", $"order: {Number(order)}" };

        if (definition?.Place == FormPlace.Docked)
        {
            // A strip spans the column, as it spans the form.
            rules.Add("align-self: stretch");
        }
        else if (definition?.StretchesWhenStacked == true)
        {
            // G�� The catalog's facet (spec -�5), never a Kind switch.
            rules.Add("align-self: stretch");
            rules.Add("width: auto");
            if (rect.Height > 0 && !isContainer)
            {
                rules.Add($"height: {Number(rect.Height)}px");
            }
        }
        else
        {
            // Small controls keep their designed size, left-aligned.
            rules.Add("align-self: flex-start");
            if (rect.Width > 0)
            {
                rules.Add($"width: {Number(rect.Width)}px");
            }

            if (rect.Height > 0 && !isContainer)
            {
                rules.Add($"height: {Number(rect.Height)}px");
            }
        }

        // A control wider than the phone never makes it scroll sideways.
        rules.Add("max-width: 100%");

        if (isContainer)
        {
            rules.Add("height: auto");

            // ⛔ Never write display for a control whose own catalog CSS writes it (Visible=false G�� display:none):
            // this later declaration would un-hide it on phones.
            // A GridPanel keeps its own grid on a phone (D6); a flex column here would silently replace
            // the tracks the user authored.
            if (!FormGridPanel.Is(control) &&
                !CatalogDeclarations(control, portable).Any(d => d.StartsWith("display:", StringComparison.Ordinal)))
            {
                rules.Add("display: flex");
                rules.Add("flex-direction: column");
                rules.Add("gap: 8px");
            }
        }

        sb.Append($"  #{control.Id} {{ {string.Join("; ", rules)}; }}\n");
    }

    private static void AppendCanvasControls(
        StringBuilder sb, IReadOnlyList<FormControl> siblings, FormControl? parent,
        FormDockLayoutResult runtime, FormDockLayoutResult designer, bool portable)
    {
        foreach (var control in siblings)
        {
            var rules = new List<string>();

            if (FormGridPanel.Is(control))
            {
                // A GridPanel on a Canvas page is an absolutely positioned box whose INSIDE is the
                // panel's own grid. Its children are grid items, never pixel-positioned.
                if (CanvasPlacement(control, parent, runtime, designer) is { } panelPlacement)
                {
                    rules.Add("position: absolute");
                    rules.Add("box-sizing: border-box");
                    rules.Add("margin: 0");
                    rules.AddRange(panelPlacement.Select(d => $"{d.Property}: {d.Value}"));
                }

                AddGridPanelRules(rules, control);
                rules.AddRange(CatalogDeclarations(control, portable));
                sb.Append($"#{control.Id} {{ {string.Join("; ", rules)}; }}\n");
                foreach (var child in control.Children)
                {
                    AppendGridChildCss(sb, child, portable);
                }

                continue;
            }

            if (CanvasPlacement(control, parent, runtime, designer) is { } placement)
            {
                // G�� margin: 0 G�� an absolutely positioned box is placed by its MARGIN edge, and the UA gives a
                // checkbox/radio `margin: 3px 3px 0 5px` and a fieldset `0 2px`: the control would land off its X/Y.
                // box-sizing: the outer box IS the design Width x Height, WinForms' Size.
                rules.Add("position: absolute");
                rules.Add("box-sizing: border-box");
                rules.Add("margin: 0");
                rules.AddRange(placement.Select(d => $"{d.Property}: {d.Value}"));
            }

            rules.AddRange(CatalogDeclarations(control, portable));

            if (rules.Count > 0)
            {
                sb.Append($"#{control.Id} {{ {string.Join("; ", rules)}; }}\n");
            }

            // G�� A strip's OPEN dropdown must not open under the controls after it (strips are in document order,
            // S12): WinForms opens it as its own window. Its row's children-wrapper lists are lifted G�� the bar's own
            // list is static, where z-index does nothing; every nested one is absolutely positioned.
            if (control.Definition is { Place: FormPlace.Docked, HtmlChildrenWrapper: { } wrapper })
            {
                sb.Append($"#{control.Id} {wrapper} {{ z-index: 1; }}\n");
            }

            AppendCanvasControls(sb, control.Children, control, runtime, designer, portable);
        }
    }

    /// <summary>
    /// A GridPanel child in a Canvas page: its cell rules, its own catalog declarations, and — when
    /// the child is itself a GridPanel — that nested panel's grid and children.
    /// </summary>
    private static void AppendGridChildCss(StringBuilder sb, FormControl child, bool portable)
    {
        var rules = new List<string>();
        AddGridCellRules(rules, child.GridCell ?? new GridCell());
        if (FormGridPanel.Is(child))
        {
            AddGridPanelRules(rules, child);
        }

        rules.AddRange(CatalogDeclarations(child, portable));
        sb.Append($"#{child.Id} {{ {string.Join("; ", rules)}; }}\n");

        if (FormGridPanel.Is(child))
        {
            foreach (var grandchild in child.Children)
            {
                AppendGridChildCss(sb, grandchild, portable);
            }
        }
    }

    /// <summary>
    /// Where <paramref name="control"/> sits, or null when it has no pixel place (an item, a tray component, a
    /// positioned control with no pixel geometry, or a control inside something with no client area).
    /// </summary>
    private static IReadOnlyList<(string Property, string Value)>? CanvasPlacement(
        FormControl control, FormControl? parent, FormDockLayoutResult runtime, FormDockLayoutResult designer)
    {
        var place = control.Definition?.Place ?? FormPlace.Positioned;
        if (place is not (FormPlace.Positioned or FormPlace.Docked))
        {
            return null;
        }

        // Runtime first: the page opens as the running form. Designer only where Runtime has no answer.
        if (runtime.TryGet(control, out var docked) || designer.TryGet(control, out docked))
        {
            return FormAnchorCss.Docked(docked);
        }

        if (place == FormPlace.Docked || control.Geometry is not PixelGeometry pixel)
        {
            return null;
        }

        // G�� The container's size is FormDockLayoutResult's G�� ClientSizeOf's one answer (a docked Panel's RESOLVED
        // bounds), never re-derived here and never the stored size of a docked container.
        // G��G�� The DESIGNER answer (every sibling visible), never the Runtime one. The insets written below are
        // DISTANCES, and WinForms captures its anchor distances when a child is added, at the size the region writer
        // gives a docked container: its Designer size. The two differ only when a hidden docked sibling changes the
        // container's run-time size, and then the child must MOVE with the container's far edge, as it does in
        // WinForms (measured, Task 12 harness HiddenSiblingAnchor). The docked controls' OWN bounds stay
        // Runtime-first (above). The reflow script rewrites only docked insets, and these distances are constant
        // in WinForms too, so a run-time re-dock needs nothing here.
        (int Width, int Height) client;
        if (parent == null)
        {
            client = designer.RootClientSize;
        }
        else if (!designer.TryGetClientSize(parent, out client))
        {
            return null;
        }

        return FormAnchorCss.Positioned(pixel, client.Width, client.Height);
    }

    // ==================================================================
    // The Main() dispatch (D7)
    // ==================================================================

    /// <summary>
    /// The generated dispatch helper: one per project, fixed spelling.
    ///
    /// <para>G��G�� The body attribute is read in <b>TWO STEPS</b>. Measured:
    /// <c>Dim s As String = doc.body.getAttribute("data-form")</c> fails with <i>"Cannot assign value
    /// of type 'Object' to variable of type 'String'"</i> G�� chained access through a declared
    /// Property loses the declared type, even though both <c>Document.body As Element</c> and
    /// <c>Element.getAttribute(GǪ) As String</c> are declared. The two-step form compiles and
    /// runs.</para>
    /// </summary>
    /// <remarks>
    /// G��G�� <b>Once per page</b> (owner decision 2026-09-28). The JavaScript backend calls this itself after
    /// <c>Main</c> returns when no user code does (<see cref="IsStartupDispatch"/>); a user's own
    /// <c>VgsForms.VgsDispatchForm()</c> G�� which BL8018 used to demand G�� runs where they put it instead. The guard
    /// keeps a second call (two buttons, a double click, a call from Main and a handler) from constructing a second
    /// form, wiring every handler twice. A page runs its script once, so a <c>Shared</c> flag is exactly "once per
    /// page".
    /// </remarks>
    public static string DispatchSource(IEnumerable<string> formNames)
    {
        var sb = new StringBuilder();
        sb.Append($"Public Class {DispatchModuleName}\n");
        sb.Append($"    Private Shared {DispatchedFieldName} As Boolean = False\n");
        sb.Append('\n');
        sb.Append($"    Public Shared Sub {DispatchSubName}()\n");
        sb.Append($"        If {DispatchedFieldName} Then\n");
        sb.Append("            Return\n");
        sb.Append("        End If\n");
        sb.Append($"        {DispatchedFieldName} = True\n");
        sb.Append("        Dim doc As Document = ::document\n");
        sb.Append("        Dim b As Element = doc.body\n");
        sb.Append("        Dim formName As String = b.getAttribute(\"data-form\")\n");

        var first = true;
        foreach (var name in formNames)
        {
            // Through the one escape, not `\"{name}\"`: a form name is an identifier today, but this is a
            // BasicLang string literal and every one of those goes through StringLiteral.
            sb.Append($"        {(first ? "If" : "ElseIf")} formName = {FormPropertyDef.StringLiteral(name)} Then\n");
            // G�� Constructing the form is ENOUGH G�� the scaffolded `Public Sub New()` already calls
            // InitializeComponent (FormScaffolder.CodeBehind). Calling it again here ran the whole
            // init body TWICE, so every addEventListener registered its handler twice and one
            // click fired it twice. It is also generated Private, so the second call was reaching
            // for a member this module has no business touching.
            sb.Append($"            Dim f As New {name}()\n");
            first = false;
        }

        if (!first)
        {
            sb.Append("        End If\n");
        }

        sb.Append("    End Sub\n");
        sb.Append("End Class\n");
        return sb.ToString();
    }

    // ==================================================================
    // Escaping
    // ==================================================================

    private static string Tracks(string commaSeparated) => FormTracks.ToCss(commaSeparated);

    /// <summary>
    /// True/false for a boolean-ish property, or null when it is unset, unparseable G�� or not a WEB row of this control.
    ///
    /// <para>G�� Through the catalog row (slice 3, found by the D2 sweep): a flag read by NAME alone put <c>disabled</c> on a
    /// MenuStrip's &lt;nav&gt; for its WinForms-only Enabled, and <c>checked</c> on a menu item's &lt;li&gt; for its
    /// WinForms-only Checked G�� rows D2 says never reach a page.</para>
    /// </summary>
    private static bool? Flag(FormControl control, string name) =>
        control.Definition?.Property(name) is { } row && row.AppliesTo(FormTarget.Web) &&
        control.Properties.TryGetValue(name, out var value) && bool.TryParse(value, out var parsed)
            ? parsed
            : null;

    /// <summary>The web-only CssClass tokens, space-led and single-spaced, or "" G�� asked of the catalog row.</summary>
    private static string ExtraClasses(FormControl control) =>
        control.Definition?.Property("CssClass") is { } row && row.AppliesTo(FormTarget.Web) &&
        control.Properties.TryGetValue(row.Name, out var value) && row.Accepts(value, FormTarget.Web)
            ? " " + string.Join(" ", value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            : "";

    private static string Text(string value) => value
        .Replace("&", "&amp;")
        .Replace("<", "&lt;")
        .Replace(">", "&gt;");

    /// <summary>
    /// Attribute escaping. Escapes <c>"</c> as well as the three <see cref="Text"/> handles G�� an
    /// unescaped quote closes the attribute early and makes the page unparseable, and control ids
    /// and property values are user text.
    /// </summary>
    private static string Attr(string value) => Text(value).Replace("\"", "&quot;");

    /// <summary>
    /// A number as markup/CSS text. G�� Invariant: sv-SE/fi-FI/nb-NO spell a negative with U+2212, which
    /// neither HTML nor CSS reads as a minus.
    /// </summary>
    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
