# IDE styles: VS Code behaviour, Visual Studio 6.0 feel

**Status:** directions approved in brainstorming 2026-12-15, pending written-spec review.
**Base:** master `fbce3f3c`. Every line number below is against that commit.
**Plan:** `docs/superpowers/plans/2026-12-15-ide-styles-vs6.md`
**Mockups:** the three directions, clickable, light and dark:
`docs/superpowers/plans/assets/2026-12-15-ide-styles-vs6/mockup/index.html`.
The three New Project dialogs: `…/new-project/index.html` in the same folder.

The owner's words: *"i want it to work like vs code, but i want more of a vs 6.0 feel"*, then, shown three
directions: *"Can we have a option in setting or view that allow to change between the three styles?"* Then, with
pictures of Code::Blocks and Visual Basic 6: *"i also want to update the new project and solutation menu"*.

## 1. What the two halves mean

- **Works like VS Code** is behaviour: command palette, quick open, side bar views, editor groups, a
  bottom panel that toggles, back/forward, and VS Code's shortcuts. It is the same in every style.
- **VS 6.0 feel** is look and arrangement: grey bevelled chrome, gradient captions, dense icon
  toolbars, small type, docked tool windows with tabs at the bottom. It is what a style changes.

A style therefore never removes a behaviour. Anything reachable in one style is reachable in all of them.

## 2. Owner decisions (do not relitigate)

- **D1. All styles, switchable.** A picker in Settings **and** the View menu: Workbench 6, Visual
  Basic 6, Classic finish, and today's look ("Modern").
- **D2. Switchable first, default later.** Modern stays the default while this is built. Workbench 6
  becomes the default when finished. The IDE is usable at every step, and Modern is never removed.
- **D3. Light and dark.** The 6.0 chrome exists in classic grey and in charcoal with the same bevels.
- **D4. Workbench 6 is built first** and becomes the default.
- **D5. VS Code's shortcuts become the default**; a setting brings today's set back. F5, F9, F10 and
  F11 mean the same thing in both.
- **D6. A drawn 6.0 title bar**, in Workbench 6 and Visual Basic 6 only, and **last**.
- **D7. The New Project dialog matches the style.** Workbench 6 gets the Visual C++ 6 one, Visual Basic 6
  its own, Classic finish the Code::Blocks one. Modern keeps today's windows.
- **D8. Opening that dialog at startup is a setting**, off by default. The Start Page stays the default.

## 3. The styles

| Setting value | Name | Chrome | Arrangement | Title bar | New Project |
|---|---|---|---|---|---|
| `modern` | Modern | today's | today's, with the activity bar | Windows | today's windows |
| `workbench6` | Workbench 6 | bevelled, compact | One docked **Workspace** window at the left with icon tabs along its bottom (Files, Search, Git, Debug, Add-ins); output windows at the bottom. No activity bar. Toolbox and Properties appear while a form is open. | 6.0 (Phase 9) | Visual C++ 6 |
| `vb6` | Visual Basic 6 | bevelled, compact | Toolbox as an icon grid at the left; Project above Properties at the right; output at the bottom. No activity bar, no side bar: Search, Git and Extensions are ordinary tool windows. | 6.0 (Phase 9) | Visual Basic 6 |
| `classic` | Classic finish | flat, compact | today's, with the activity bar | Windows | Code::Blocks |

A style is **two independent choices**, a *skin* (how things are drawn) and a *layout preset* (where they
start), plus a compact flag. The **colour theme stays a separate setting**. "Workbench 6 + Light" is
classic grey, "Workbench 6 + Dark" is charcoal, "Workbench 6 + Dracula" is Dracula's colours with bevels.

## 4. What exists today

**Reused as it is**

- `ThemeManager.cs`: applies a `ThemeVariant` (:137) and stamps a style class on *every* window, dialogs
  and floating docks included (`EnsureGlobalWindowClassHook` :399, `Register` :414, sweep :534). This is
  exactly the mechanism a skin needs.
- `Resources/Styles/AppStyles.axaml`: 42 `Ide*` brushes per theme (Dark :12, Light :58, High Contrast :109).
- `Dock/DockFactory.cs`: `CreateLayout` :160, plus helpers that rebuild a closed region.
- `KeyboardShortcutRegistry.cs`: already the one list behind the F1 dialog and the Settings grid.
- `NavigationHistoryService.cs`: complete Back/Forward logic. It is constructed
  (`MainWindowViewModel.cs:123`) and never called.
- The form designer's toolbox, property grid and selection store.
- `NewProjectWizardViewModel`: names, folders, toolchain probe, creation. It knows nothing about windows.
- Headless rendering (Avalonia.Headless + Skia) for tests that look at real pixels.

**In the way**

- 888 literal colours in 77 Shell AXAML files. The main window has 27, including white status text.
- No icons at all: toolbars are text and the activity bar is emoji.
- 17 tool views draw their own title under the caption Dock already draws.
- `ToggleSideBar`, `TogglePanel`, `SplitEditorRight/Down`, the layout commands and `NavigateBack/Forward`
  only write a status message (`MainWindowViewModel.Commands.cs:830–986`). Tests pin them as dead.
- `DockFactory` knows a single `_documentDock`. A tab dragged into a second group is missed by
  `GetActiveDocument` (:612), `GetAllDocuments` (:626) and `ActivateDocument` (:544), and so by save,
  session restore and everything else that asks "which file is active".
- The window's key bindings are fixed AXAML, and an Avalonia `KeyBinding` cannot express a chord.
- New Project is two windows and New Solution is three, and each asks for the compiler **before** the template.

## 5. Design

### 5.1 `IdeStyle` and `StyleManager`

`IdeStyle` (new) is an immutable record: id, display name, skin, compact flag and, from Phase 4, layout
preset. `IdeStyle.All` is the only list of styles; the palette, Settings and the tests read
it, and a test pins the View menu and the settings schema to it. A style is listed only once it is built, so no build offers a style that does not work.

`StyleManager` (new, static, beside `ThemeManager`) holds the current style, reads and registers
`workbench.style`, stamps the window classes `compact`, `bevel` and `flat`, and raises `StyleChanged`. An
unknown value falls back to Modern.

`ThemeManager` stays the only code that sets `RequestedThemeVariant`. It asks `StyleManager` for the skin:

| Colour theme | Modern / flat | Bevelled |
|---|---|---|
| Light | `Light` | `ClassicLight` (new, inherits Light) |
| Dark | `Dark` | `ClassicDark` (new, inherits Dark) |
| High Contrast | `HighContrast` | `HighContrast`, **no bevels** |
| Imported VS Code theme | `Dark`/`Light` + overrides | `ClassicDark`/`ClassicLight` + overrides + bevels **derived** from the theme's own menu colour |

⛔ `ApplyVsCodeTheme` sets plain Dark or Light today (`ThemeManager.cs:454`). Left alone, choosing Dracula
would silently drop the bevel colours. Both routes must go through one function.

**High Contrast always wins.** It is an accessibility choice: compact type and arrangement stay, bevels go.

### 5.2 Where the styles live

- **Colours** go in `AppStyles.axaml`'s existing `ThemeDictionaries` as two more dictionaries.
  ⛔ *Measured:* the same dictionary in a nested style file resolves to Light's `#EEEEEE`, not `#D4D0C8`.
  The outer dictionary walks to the parent variant before the nested file is asked. Nothing fails; the
  style is just quietly the wrong colour.
- **Selectors** go in a new `Resources/Styles/SkinStyles.axaml`, included immediately above the High
  Contrast banner (`AppStyles.axaml:511`). ⛔ High Contrast must stay last: Avalonia has no specificity.
- New brushes are named `Skin*` (`SkinFace`, `SkinRaised`, `SkinSunken`, `SkinCaption`, `SkinCaptionFg`).
  A bevel is a `BoxShadow` of two inset lines, so no control template is replaced.

This was rendered in a scratch project against a copy of `AppStyles.axaml`; see `render-*.png` in the assets
folder. `Window.bevel …` rules were also measured to reach menus and context menus.

⛔ *Found by rendering it:* a tool window's **content** is a descendant of `ToolChromeControl`. A rule for
the caption's buttons must say `ToolChromeControl /template/ Button`, or it restyles every button in every
panel. And a global button padding crushes Dock's 13px pin and close glyphs to nothing.

### 5.3 Icons, toolbar, status bar

- A new icon set, **drawn for this project** as vector `DrawingImage`s in `Resources/Icons/IdeIcons.axaml`,
  16×16, starting from the ones in the mockup. ⛔ Not copied from Visual Studio: those belong to Microsoft.
- Toolbars become icon buttons with tooltips, a grip and separators. In the 6.0 styles the toolbar carries a
  "Go to file or command" box, which opens the real Quick Open rather than a second search.
- Debug buttons stay in place and are disabled when there is nothing to debug, so the toolbar never jumps.
- The status bar uses theme brushes; in the 6.0 styles its cells are sunken.
- Modern keeps its text toolbar. The toolbar becomes its own control so that each version is small.

### 5.4 Arrangements

`DockFactory.CreateLayout` takes a `LayoutPreset`. Ids that code relies on (`LeftTools`, `BottomLeftTools`,
`BottomRightTools`, `DocumentDock`, `MainArea`) keep their meaning in every preset, and the "home" of a
closed tool (`_toolHomeDockId` :641) becomes per preset. Without that, reopening Properties in Visual
Basic 6 would put it on the wrong side.

Two tool windows are new: **Toolbox** and **Properties**. They show the *active document's* existing view
models. ⛔ They are never a second selection store: CLAUDE.md records what happened when two stores
disagreed (Delete removed the wrong control). While a docked one is on screen, the form designer hides its
own column. Workbench 6 shows them when a form becomes active; Visual Basic 6 always has them.

**Each style remembers its own arrangement per project.** `WorkspaceStateModel` gains `LayoutsByStyle`;
the existing `DockLayout` keeps holding Modern's, so saved projects are unaffected. ⛔ The schema version
is **not** raised: a mismatch makes the store discard everything (`WorkspaceState.cs:12`).

### 5.5 Switching style must not touch the user's files

Switching moves the **live** document tabs into the new arrangement: text, undo history, caret and unsaved
edits all survive, and no language server is told that a file closed.

⛔ It must **not** use `ApplyLayoutAndDocumentsAsync` (`MainWindowViewModel.cs:1805`). That method drops
every open document and reads the files again from disk. Reset Layout calls it today (:1873) with no
unsaved-changes check in that path, so **Reset Layout appears to discard unsaved edits now**. That is from
reading the code, not from a reproduction. Reset Layout moves to the new route.

### 5.6 VS Code behaviour, in every style

- **Side bar and panel toggles** hide a region and bring the same windows back at the same size.
- **Editor groups.** `DockFactory` stops caching one document dock and answers from the tree: all groups,
  floating windows included, with the last focused group as the active one. New files open there. An emptied
  extra group closes; one group always remains and carries the id `DocumentDock`.
- **Split Editor** (Ctrl+\\) shows the *same file* twice, through the split the editor already has. **Move to
  Right/Down Group** makes a new group with the file. ⚠ This differs from VS Code, where Ctrl+\\ makes a
  group: here a file is one document with one tab, and one tab cannot be in two places.
- **Back/Forward** record on file switches, go-to-definition and jumps of more than five lines.
  ⚠ `NavigationHistoryService` never raises `StateChanged` itself (its `RaiseStateChanged` is `internal` and
  uncalled), so the buttons would stay disabled unless the caller raises it.

### 5.7 Shortcuts

The registry becomes the source rather than a copy of it. Each command has a gesture per keymap, and the
window builds its bindings, menu hints, F1 dialog and Settings grid from the active one. Setting:
`workbench.keymap` = `vscode` (default from Phase 6) or `original`.

Commands VS Code displaces move to **Ctrl+R chords**, the prefix Visual Studio uses for refactoring. Nothing
loses its shortcut.

| Key | Today | VS Code keymap | Displaced command goes to |
|---|---|---|---|
| Ctrl+B / Ctrl+J / Ctrl+\\ | – | Side bar / panel / split editor | – |
| Ctrl+Shift+E | Encapsulate Field | Files | Ctrl+R Ctrl+E |
| Ctrl+Shift+G | Generate Constructor | Source control | Ctrl+R Ctrl+C |
| Ctrl+Shift+X | Extract Interface | Extensions | Ctrl+R Ctrl+I |
| Ctrl+Shift+M | Extract Method | Problems | Ctrl+R Ctrl+M |
| Ctrl+Shift+D / Ctrl+Shift+U | – | Debug windows / Output | – |
| Ctrl+Shift+I | Inline Method | unassigned | Ctrl+R Ctrl+N |
| Ctrl+Shift+V | Introduce Variable | unassigned | Ctrl+R Ctrl+V |
| Ctrl+Shift+T | Move Type to File | unassigned | Ctrl+R Ctrl+T |
| Ctrl+Shift+− | Change Signature | unassigned | Ctrl+R Ctrl+O |
| F2 | Next Bookmark | Rename Symbol | Ctrl+Alt+L |
| Shift+F2 | Previous Bookmark | unassigned | Ctrl+Alt+J |
| Ctrl+R | Rename | chord prefix | F2, and Ctrl+R Ctrl+R |
| Ctrl+K | Toggle Bookmark | chord prefix | Ctrl+Alt+K |
| Ctrl+1 … Ctrl+5 | Focus a panel | Ctrl+1…3 = editor group | Files = Ctrl+0; the rest by their own "show" keys |
| Ctrl+0 | Focus Variables | Focus the side bar | Ctrl+Alt+V |
| Ctrl+Shift+Z | Zen Mode | unassigned (redo, in the editor) | Ctrl+K Z |
| Ctrl+Shift+W | Show whitespace | unassigned | Ctrl+K Ctrl+W |
| F1 | Keyboard Shortcuts | Command Palette | Ctrl+K Ctrl+S |
| Alt+Left / Alt+Right | – | Back / Forward | – |
| Ctrl+N / Ctrl+O / Ctrl+W | – | New / Open / Close file | – |

`KeybindingService` is **not** used. Its command names match nothing in the window, and it never looks at
`SecondKey`, so its chords cannot fire. Editing individual shortcuts is out of scope.

### 5.8 Title bar (last)

The main window draws its own bar in Workbench 6 and Visual Basic 6: gradient, small icon, three bevelled
buttons, grey when inactive. Windows 11's snap menu over Maximise needs the window to answer `WM_NCHITTEST`
with `HTMAXBUTTON`. ⛔ If that, double-click, dragging or maximised margins cannot be made right, the phase
ships with the Windows title bar instead. Dialogs and floating windows keep theirs, so the blue strip on the
dialog mockups is drawn by Windows in the real ones.

### 5.9 New Project, New Solution, Add to Solution

One dialog view model, three windows over it. `NewProjectDialogViewModel` (new) holds what the three share
and **drives the existing wizard view model** for everything that creates a project. Today's windows keep
using the wizard view model directly, so Modern does not change.

- **Template first.** The list shows all templates. Choosing one fills **Compile to** from its
  `SupportedSolutionTypes`: BasicLang targets by name, and for `cpp` one entry per toolchain, greyed when the
  probe did not find it. ⛔ MSIL and LLVM stay selectable: the owner asked for that, and a test pins it.
- **Where it goes** is one choice with three values: its own solution, a new named solution, or the open
  solution. The File menu items only choose the starting value. "Open solution" is disabled when none is open.
- **The result carries that choice.** Each of the three needs a different step afterwards (open the project,
  load the solution, reload the solution), and the choice can change while the dialog is open. ⛔ Adding to the
  open solution first saves it to disk, because the template service reads the file, not memory.
- **Fields follow the target:** Framework for .NET targets, C++ standard for C++ ones, and an optional
  namespace. The mockups leave these out to stay readable; the dialogs have them. Warnings and errors (special
  characters in the name, folder not empty, no C++ compiler) show in the dialog, which stays open.
- **Existing and Recent tabs.** Recent is `IRecentProjectsService`. Existing lists the projects and solutions
  in the chosen folder, with Browse. Both only *pick a path*; opening goes through the normal commands.

| | Visual C++ 6 | Visual Basic 6 | Code::Blocks |
|---|---|---|---|
| Templates | small icons | large icons under a banner | large icons or a list, by kind and category |
| Settings | beside the templates | below the templates | second page after **Go**, with Back |
| Windows | one | one | one, with two pages |

**Icons** are drawn for this project, one per template icon key plus a C++ badge. ⛔ The banner is ours too:
no Microsoft or Code::Blocks artwork.

**At startup.** `workbench.startupEditor` gains `newProjectDialog`. The Start Page is still created behind the
dialog, so Cancel never leaves an empty window. It opens once the main window is on screen, and only when
nothing else has been opened. The checkbox "Don't show this dialog when the IDE starts" writes the same
setting: ticked means `welcomePage`. It is shown in Visual Basic 6, and in the other dialogs only when they
opened by themselves at startup. In Modern the setting opens today's first window.

## 6. Out of scope

- Editing individual shortcuts; more styles; per-project styles; a file icon theme.
- Any change to the engine, the compiler or what the form designer emits.
- `IDE/` drop changes beyond the usual refresh.

## 7. Phases

Each ends with a usable IDE and its own test gate. Until Phase 8, Modern is what everyone sees unless they choose otherwise.

1. **Style switch and the 6.0 skin.** Setting, picker, palettes, bevels, density. Workbench 6 selectable (look only).
2. **Icons, toolbars, menus, status bar.**
3. **New Project dialog:** the shared view model, template icons, the Visual C++ 6 window, the startup setting.
4. **Workbench 6 arrangement**, docked Toolbox/Properties, safe live switching.
5. **VS Code behaviour:** toggles, editor groups, back/forward.
6. **Shortcuts:** two keymaps, chords.
7. **Visual Basic 6 and Classic finish**, each with its own New Project window.
8. **Dialog and panel sweep, then Workbench 6 becomes the default.**
9. **6.0 title bar.**

## 8. Testing

Per task, only the fixtures it touches; once per phase, the fast subset. No full-suite runs for this work.

- **Look:** render the real control headlessly and check pixels (a button's top-left edge is white and its
  bottom-right edge is dark in Workbench 6; neither in High Contrast).
- **Palettes:** every `Ide*` key in Dark exists in both classic palettes, and text on its own background has
  a contrast of at least 4.5:1.
- **Reachability:** every new command is bound in a menu or palette (`RelayCommandWiringTests`), and every
  setting has a named consumer (`SettingsConsumerContractTests`).
- **Safety:** switch style with an unsaved edit; the text, undo history and dirty mark are still there.
- **New Project:** every template with every target it supports reaches the creation service with the right
  options, through the dialog's view model; one real window per style is opened and clicked headlessly.
- **Eyes:** at the end of each phase, run the Release build and look at every style, light and dark.

Pinned tests that change on purpose: `NewProjectWizardSwapGuardTests` (Phase 3), `MainMenuWiringTests`' stub list
and `RelayCommandWiringTests`' dead list (Phase 5), `KeyboardShortcutRegistryTests` (Phase 6).

## 9. Risks

| Risk | What contains it |
|---|---|
| High Contrast overridden by a skin | Include order is tested; bevels are not stamped in High Contrast. |
| Style switch loses unsaved work | §5.5: live tabs are moved, never reopened. Tested with a dirty file. |
| Saved layouts from older builds | No schema bump; `DockLayout` stays Modern's. |
| White-on-grey text from literal colours | Status bar stays navy until its text uses brushes (Phase 2). Workbench 6 cannot become the default before the sweep (Phase 8). |
| A project created in the wrong place | The result carries the chosen destination; each is tested end to end on a temp folder. |
| Two New Project code paths drift apart | Both create through the one wizard view model; the new one adds no creation code. |
| Editor groups touch ~100 uses of "active document" | They all go through `DockFactory`; its API does not change. |
| A new keymap surprises existing users | One setting restores the old one; the first run after the change says so once. |
| Chord prefixes swallow typing | A chord starts only on Ctrl+K or Ctrl+R, shows "waiting" in the status bar, and any other key or Esc cancels it. |
| Tahoma missing off Windows | Font list falls back to Segoe UI, DejaVu Sans, then sans-serif. |
| Another AI coder pushes to master | Every plan line number is re-found by its quoted text before editing. |
