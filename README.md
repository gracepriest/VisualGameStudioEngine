# Visual Game Studio Engine

A Raylib-based 2D game engine with C++ core, VB.NET bindings, and a full-featured IDE with IntelliSense support.

Visual Game Studio is a modern game development environment designed to make creating 2D games fast, flexible, and fun. It combines a lightweight yet powerful framework built on top of the proven RayLib library with a complete IDE featuring code completion, syntax highlighting, debugging, and more.

> 🚀 **[Getting started](docs/GETTING_STARTED.md)** — prerequisites, your first project,
> and a game built up in five steps.
>
> 📖 **[Project wiki](docs/wiki/)** — 30 cross-linked pages covering the language, the
> compiler pipeline and its backends, the IDE, the engine API, and the conventions and
> traps worth knowing before you change anything. Open `docs/wiki/index.html` in a
> browser; it needs no build step and no network.

## Components

### Game Engine (C++ DLL)
- **Framework v1.0**: Direct Raylib wrapper for immediate-mode 2D game development (2,400+ exported functions)
- **Engine v0.5**: Unity-like runtime with ECS, scene management, prefabs, and serialization
- **2D Features**: Bezier curves & splines, gradient drawing, parallax scrolling, trail renderer, tilemap collisions, nine-slice sprites, sprite animation player
- **Input**: Keyboard, mouse, gamepad/controller, multi-touch & gestures
- **Utilities**: Random number generator (MT19937), color HSV/lerp, text measurement, screenshot/recording, window management

### BasicLang Compiler
A custom programming language compiler with a VB-like syntax.

**Pipeline:** preprocess → lex → parse → semantic analysis → IR → optimize → backend.

**Language features**
- Classes, interfaces, and modules with inheritance
- Generics / templates, compiled to real C++ templates on the native backend
- **Pattern matching** — `When` guards, `Or` patterns, `Nothing` patterns, range, comparison, and type patterns
- LINQ query expressions
- Async/Await
- Multi-file projects (`Import`/`Using`) and .NET interop
- Conditional compilation (`#If`, `#IfDef`, `#IfNDef`, `#Else`, `#EndIf`)
- Inline foreign code blocks, plus `#CppInclude` / `::` passthrough to native C++
- Bitwise operators (`And`, `Or`, `Xor`, `Shl`, `Shr`) and compound assignment (`+=`, `-=`, `*=`, `/=`, `&=`, …)
- Number literal prefixes — hex (`&H`), octal (`&O`), binary (`&B`), char (`"A"c`)
- `Protected` / `Protected Friend` access, line continuation (`_`), `Rem` comments

**Backend targets**
| Target | Status | Notes |
|---|---|---|
| **C#** | Supported | Primary managed target; full .NET interop |
| **C++** | Supported | Native executables via clang/gcc/MSVC, `-std=c++20`, links the engine DLL |
| LLVM | Experimental | Present in-tree, not actively maintained |
| MSIL | Experimental | Present in-tree, not actively maintained |

> C# and C++ are the two maintained backends. LLVM and MSIL still build but are
> unmaintained — please don't file issues against them.

**Tooling** — the same binary also runs as a language server (`--lsp`) and a debug
adapter (`--debug-adapter`). Diagnostics use structured error codes (BL1xxx–BL6xxx,
with BL6xxx covering native C++ build and toolchain failures).

### Visual Game Studio IDE
A full-featured, cross-platform Avalonia IDE offering a VS Code-class editing
experience for BasicLang and C++:
- **IntelliSense**: Code completion, parameter hints, quick info, signature help, inlay hints
- **LSP Integration**: Language Server Protocol for 13+ features
- **Syntax Highlighting**: Semantic token-based highlighting
- **Code Folding**: Collapsible regions for code organization
- **Bracket Matching**: Automatic bracket highlighting with auto-closing pairs
- **Multi-Cursor Editing**: Multiple cursor support
- **Code Lens**: Clickable annotations above functions/classes
- **Inline Find/Replace**: Ctrl+F/H with incremental search and match highlighting
- **Command Palette**: Ctrl+Shift+P with ~50 commands and fuzzy search
- **Code Snippets**: 30+ snippets matching VS Code (func, sub, if, for, class, try, etc.)
- **Smart Indentation**: Regex-based indent/outdent matching VS Code behavior
- **Surrounding Pairs**: Select text + type bracket/quote to wrap selection
- **Indentation Guides**: Vertical lines at tab stops with active guide highlighted
- **Bookmarks**: Navigate code with bookmarks
- **Breakpoints**: Persistent breakpoints with visual distinction, data breakpoints, exception settings
- **Diagnostics**: Real-time error and warning display with diagnostic tags
- **Go to Definition**: Navigate to symbol definitions and type definitions
- **Find References**: Find all usages of symbols
- **Document Symbols**: Outline view of code structure
- **Hover Documentation**: Rich hover information
- **Rename Symbol**: LSP-powered rename with input dialog
- **Format Document**: With undo preservation
- **Call/Type Hierarchy**: Navigate function call chains and type relationships
- **Debugging**: Set Next Statement, restart debugging, exception breakpoint filters, inline debug values
- **Session Persistence**: Per-project window layout, restored on reopen (View → Reset Layout)

### C++ as a Peer Language

C++ is a first-class language in the IDE, not just a compiler output format. You can
open, edit, build, and debug `.cpp` / `.cc` / `.cxx` / `.h` / `.hpp` / `.hh` / `.hxx` /
`.inl` files alongside BasicLang sources in the same project.

- **clangd IntelliSense**: Completion, hover, diagnostics, and semantic highlighting for
  C++ files, driven by a generated `compile_commands.json`. clangd is downloaded on
  demand — no manual setup.
- **Native debugging**: F5 debugging of native executables through `lldb-dap`, including
  breakpoints set directly in `.bas` files (mapped via emitted `#line` directives).
- **Mixed projects**: BasicLang and hand-written C++ in one project, sharing a build.
- **Toolchain control**: Choose the C++ standard and toolchain (`llvm` / `gcc` / `msvc`)
  per project. Settings → C++ lets you pin an explicit compiler and debugger path per
  backend when your toolchain isn't on `PATH`; when set, the pinned path is
  authoritative and a bad path fails the build loudly instead of silently falling back.

## Architecture

**Editing & tooling** — the IDE speaks LSP and DAP to swappable servers, so BasicLang
and C++ get equal treatment:

```
              VisualGameStudio IDE (Avalonia shell)
                             |
       +---------------+-----+-----+----------------+
       v               v           v                v
 BasicLang.exe      clangd    BasicLang.exe      lldb-dap
     --lsp         (C++ LSP)  --debug-adapter  (native debug)
 (BasicLang LSP)              (managed debug)
```

**Build & runtime** — both backends converge on the same native engine:

```
BasicLang source (.bas / .cls / .mod)  +  hand-written C++
        |
        +-- C# backend  --> .NET assembly --> RaylibWrapper.vb (P/Invoke) --+
        |                                                                  |
        +-- C++ backend --> clang/gcc/msvc --> native .exe (links .lib) ---+
                                                                           |
                                                                           v
                                                    VisualGameStudioEngine.dll
                                                       (Raylib, stable C ABI)
```

### Visual Studio 2022 Extension
- **BasicLang.VisualStudio** (v2.4.0): CPS-based VSIX with full project system, LSP client, TextMate grammar
- 4 project templates + 3 item templates with custom "BasicLang" language tag
- Build, Run, Change Backend, Restart Server commands
- General + Compiler options pages

### AI Agent SDK Applications
4 Claude Agent SDK applications for automated maintenance:
- **BasicLangAgent**: Compiler testing and review (6 profiles, 4 MCP tools)
- **IDEAgent**: IDE feature development and testing (7 profiles, 6 MCP tools)
- **EngineAgent**: C++/VB.NET engine sync maintenance (8 profiles, 7 MCP tools)
- **VSExtensionAgent**: VSIX build and validation (7 profiles, 6 MCP tools)

## Project Structure

```
VisualGameStudioEngine/
├── BasicLang/                      # Compiler, LSP server, debug adapter (C#, ~83K lines)
│   ├── Compiler/                   # Lexer, parser, semantic analysis
│   ├── LSP/                        # Language Server Protocol handlers
│   └── ProjectSystem/              # Project build, C++ toolchain, compile_commands
├── VisualGameStudio.Core/          # Core models and service abstractions
├── VisualGameStudio.Editor/        # Avalonia code editor (library, not the app)
├── VisualGameStudio.ProjectSystem/ # Projects, build service, LSP client, debugging
├── VisualGameStudio.Shell/         # Main IDE application shell — the run target
├── VisualGameStudio.Tests/         # NUnit test suite
├── VisualGameStudioEngine/         # C++ game engine DLL (Raylib-based)
├── RaylibWrapper/                  # VB.NET P/Invoke bindings to the engine
├── CPPengineTest/                  # Native C++ engine smoke test
├── TestVbDLL/                      # VB.NET sample game exercising engine + wrapper
├── BasicLang.VisualStudio/         # VS 2022 VSIX extension (CPS + LSP)
├── vscode-basiclang/               # VS Code extension (not in the .sln)
├── BasicLangAgent/                 # AI agent for compiler
├── IDEAgent/                       # AI agent for IDE
├── EngineAgent/                    # AI agent for engine
├── VSExtensionAgent/               # AI agent for VS extension
├── SampleGames/                    # Sample games (Pong, SpaceShooter)
├── Samples/                        # Additional BasicLang samples
├── IDE/                            # Prebuilt IDE + CLI binaries
└── docs/                           # Documentation, specs, and design plans
```

## Quick Start

### Framework-Only (Simple Games)

```vb
' Initialize
Framework_Initialize(800, 600, "My Game")
Framework_SetTargetFPS(60)
Framework_InitAudio()

' Game loop
While Not Framework_ShouldClose()
    Framework_Update()
    Framework_Camera_Update()
    Framework_Ecs_UpdateVelocities()

    Framework_BeginDrawing()
    Framework_ClearBackground(30, 30, 50, 255)
    Framework_Camera_BeginMode()
        Framework_DrawText("Hello World!", 100, 100, 24, 255, 255, 255, 255)
        Framework_Ecs_DrawSprites()
    Framework_Camera_EndMode()
    Framework_EndDrawing()

    Framework_UpdateAllMusic()
    Framework_Audio_Update()
End While

' Cleanup
Framework_CloseAudio()
Framework_Shutdown()
```

### Engine-Style (ECS + Sprites)

```vb
' Create a player entity with components
Dim player As Integer = Framework_Ecs_CreateEntity()
Framework_Ecs_SetName(player, "Player")
Framework_Ecs_SetTag(player, "player")
Framework_Ecs_AddTransform2D(player, 400, 300, 0, 1, 1)
Framework_Ecs_AddVelocity2D(player, 0, 0)
Framework_Ecs_AddBoxCollider2D(player, -20, -20, 40, 40)
Framework_Ecs_AddSprite2D(player)
Framework_Ecs_SetSpriteTexture(player, texHandle)
Framework_Ecs_SetEnabled(player, True)

' Create hierarchy (weapon attached to player)
Dim weapon As Integer = Framework_Ecs_CreateEntity()
Framework_Ecs_SetParent(weapon, player)

' Check collisions
If Framework_Physics_CheckEntityOverlap(player, enemy) Then
    ' Handle collision
End If
```

## BasicLang Language Features

### Variable Declaration
```vb
Dim x As Integer = 10
Dim name As String = "Hello"
Auto y = 3.14  ' Type inference
Const PI = 3.14159
```

### Control Flow
```vb
If condition Then
    ' statements
ElseIf otherCondition Then
    ' statements
Else
    ' statements
End If

For i = 0 To 10 Step 2
    ' statements
Next

While condition
    ' statements
Wend

Do
    ' statements
Loop Until condition
```

### Functions and Subroutines
```vb
Sub MySub(x As Integer, Optional y As Integer = 0)
    ' statements
End Sub

Function Add(a As Integer, b As Integer) As Integer
    Return a + b
End Function
```

### Object-Oriented Programming
```vb
Class Player
    Private _health As Integer

    Public Property Health As Integer
        Get
            Return _health
        End Get
        Set
            _health = value
        End Set
    End Property

    Public Sub TakeDamage(amount As Integer)
        _health -= amount
    End Sub
End Class
```

### LINQ Support
```vb
Dim numbers = {1, 2, 3, 4, 5}
Dim evens = From n In numbers
            Where n Mod 2 = 0
            Select n
```

### Async/Await
```vb
Async Function LoadDataAsync() As Task(Of String)
    Dim result = Await FetchFromServer()
    Return result
End Function
```

### Pattern Matching
Advanced pattern matching in Select Case statements:

```vb
' When guards - conditional pattern matching
Dim x As Integer = 5
Select Case x
    Case n When n > 10
        Console.WriteLine("Greater than 10")
    Case n When n > 0
        Console.WriteLine("Positive")
    Case 0
        Console.WriteLine("Zero")
    Case Else
        Console.WriteLine("Negative")
End Select

' Or patterns - match multiple alternatives
Dim day As Integer = 6
Select Case day
    Case 1 Or 7
        Console.WriteLine("Weekend")
    Case 2 Or 3 Or 4 Or 5 Or 6
        Console.WriteLine("Weekday")
End Select

' Nothing pattern - null checking
Dim obj As Object = Nothing
Select Case obj
    Case Nothing
        Console.WriteLine("Object is null")
    Case Else
        Console.WriteLine("Object has value")
End Select

' Range patterns
Dim score As Integer = 85
Select Case score
    Case 90 To 100
        Console.WriteLine("A")
    Case 80 To 89
        Console.WriteLine("B")
    Case 70 To 79
        Console.WriteLine("C")
    Case Else
        Console.WriteLine("F")
End Select

' Comparison patterns
Dim value As Integer = 15
Select Case value
    Case Is > 10
        Console.WriteLine("Greater than 10")
    Case Is < 0
        Console.WriteLine("Negative")
    Case Else
        Console.WriteLine("Between 0 and 10")
End Select

' Type patterns
Dim item As Object = "Hello"
Select Case item
    Case s As String
        Console.WriteLine("String: " & s)
    Case i As Integer
        Console.WriteLine("Integer: " & i)
    Case Else
        Console.WriteLine("Unknown type")
End Select
```

## IDE Features

### IntelliSense
The IDE provides intelligent code completion with:
- Keywords and language constructs
- Local variables and parameters
- Type members (properties, methods, fields)
- Built-in functions and types
- Context-aware suggestions

### Diagnostics
Real-time error checking with:
- Syntax errors
- Semantic errors (type mismatches, undefined symbols)
- Warnings (unused variables, deprecated features)
- Information messages (suggestions)

### Navigation
- **Go to Definition**: Jump to where a symbol is defined
- **Find All References**: Find all usages of a symbol
- **Document Outline**: View all symbols in the current file
- **Bookmarks**: Mark important locations in code

### Debugging
- Set breakpoints by clicking the gutter
- Step through code execution
- View variable values
- Debug output window

## Testing

The project includes a comprehensive NUnit suite of 3,400+ tests covering:

- **Core Models**: Project, solution, build configuration
- **Editor Features**: Folding, bracket highlighting, completion, multi-cursor
- **Services**: Bookmark, build, debug, language services
- **LSP/IntelliSense**: Completion, document management, diagnostics, symbols
- **Compiler**: Lexer, parser, semantic analysis, IR optimization, backends
- **C++ Toolchain**: Native build, `compile_commands.json` emission, toolchain resolution

### Running Tests

```bash
dotnet test VisualGameStudio.Tests/VisualGameStudio.Tests.csproj -c Release
```

## Documentation

The `docs/` folder contains detailed documentation:

| File | Contents |
|------|----------|
| **`docs/wiki/`** | **The project wiki — 30 pages covering everything below and more, cross-linked and searchable. Open `index.html`.** |
| `docs/GETTING_STARTED.md` | Quick-start guide with step-by-step examples |
| `docs/API_REFERENCE.md` | Full game engine API with code examples (35+ systems) |
| `docs/BasicLang-Reference.md` | Full language syntax reference |
| `docs/UserGuide.md` | End-user guide |
| `docs/articles/engine-guide.md` | Engine architecture overview |
| `docs/articles/basiclang-guide.md` | BasicLang language reference |
| `docs/articles/debugging-guide.md` | Debugging instructions |
| `docs/articles/ide-guide.md` | IDE user guide |
| `docs/IDE-Extensions.md` | VS 2022 and VS Code extension documentation |
| `docs/vs2022-language-support-research.md` | VS 2022 custom language support research |
| `docs/superpowers/specs/` | Design specs and rationale for major features |
| `docs/superpowers/plans/` | Implementation plans |

---

## API Reference

All functions are exported from `VisualGameStudioEngine.dll` and wrapped in `RaylibWrapper/RaylibWrapper.vb` via P/Invoke.

### Core Framework

| Function | Description |
|----------|-------------|
| `Framework_Initialize(width, height, title)` | Initialize window and engine |
| `Framework_Update()` | Process one frame (input, physics, systems) |
| `Framework_ShouldClose()` | Returns True when window close is requested |
| `Framework_Shutdown()` | Cleanup all resources and close window |
| `Framework_Pause()` | Pause engine updates |
| `Framework_Resume()` | Resume engine updates |
| `Framework_Quit()` | Request graceful shutdown |
| `Framework_IsPaused()` | Returns True if engine is paused |
| `Framework_GetState()` | Returns EngineState enum value |

### Timing & Time Control

| Function | Description |
|----------|-------------|
| `Framework_SetTargetFPS(fps)` | Set target frames per second |
| `Framework_GetFPS()` | Get current frames per second |
| `Framework_GetFrameTime()` | Get last frame duration in seconds |
| `Framework_GetDeltaTime()` | Alias for GetFrameTime |
| `Framework_GetTime()` | Get total elapsed time in seconds |
| `Framework_GetFrameCount()` | Get total frames rendered |
| `Framework_SetTimeScale(scale)` | Set time scale (0.5 = half speed, 2.0 = double) |
| `Framework_GetTimeScale()` | Get current time scale |
| `Framework_SetFixedStep(dt)` | Set fixed timestep (e.g., 1.0/60.0) |
| `Framework_GetFixedStep()` | Get fixed timestep value |
| `Framework_StepFixed()` | Advance one fixed timestep manually |

### Drawing

| Function | Description |
|----------|-------------|
| `Framework_BeginDrawing()` | Begin frame — must be called before drawing |
| `Framework_EndDrawing()` | End frame and swap buffers |
| `Framework_ClearBackground(r, g, b, a)` | Clear screen to RGBA color |
| `Framework_DrawText(text, x, y, size, r, g, b, a)` | Draw text with built-in font |
| `Framework_DrawFPS(x, y)` | Draw FPS counter at position |
| `Framework_DrawGrid(slices, spacing)` | Draw a reference grid |
| `Framework_DrawPixel(x, y, r, g, b, a)` | Draw single pixel |
| `Framework_DrawLine(x1, y1, x2, y2, r, g, b, a)` | Draw line |
| `Framework_DrawRectangle(x, y, w, h, r, g, b, a)` | Draw filled rectangle |
| `Framework_DrawCircle(cx, cy, radius, r, g, b, a)` | Draw filled circle |
| `Framework_DrawCircleLines(cx, cy, radius, r, g, b, a)` | Draw circle outline |
| `Framework_DrawTriangle(x1,y1, x2,y2, x3,y3, r,g,b,a)` | Draw filled triangle |
| `Framework_DrawTriangleLines(x1,y1, x2,y2, x3,y3, r,g,b,a)` | Draw triangle outline |

### Input — Keyboard

| Function | Description |
|----------|-------------|
| `Framework_IsKeyPressed(key)` | True if key was pressed this frame |
| `Framework_IsKeyPressedRepeat(key)` | True if key pressed (with OS repeat) |
| `Framework_IsKeyDown(key)` | True if key is held |
| `Framework_IsKeyReleased(key)` | True if key was released this frame |
| `Framework_IsKeyUp(key)` | True if key is not held |
| `Framework_GetKeyPressed()` | Returns key code of last pressed key |
| `Framework_GetCharPressed()` | Returns character code of last pressed char |
| `Framework_SetExitKey(key)` | Set which key triggers window close |

### Input — Mouse

| Function | Description |
|----------|-------------|
| `Framework_GetMouseX()` | Mouse X position |
| `Framework_GetMouseY()` | Mouse Y position |
| `Framework_GetMousePosition()` | Mouse position as Vector2 |
| `Framework_GetMouseDelta()` | Mouse movement delta since last frame |
| `Framework_SetMousePosition(x, y)` | Warp mouse to position |
| `Framework_SetMouseOffset(offsetX, offsetY)` | Apply offset to mouse readings |
| `Framework_SetMouseScale(scaleX, scaleY)` | Apply scale to mouse readings |
| `Framework_GetMouseWheelMove()` | Mouse wheel delta (float) |
| `Framework_GetMouseWheelMoveV()` | Mouse wheel as Vector2 |
| `Framework_SetMouseCursor(cursor)` | Set system cursor type |
| `Framework_IsMouseButtonPressed(button)` | True if button pressed this frame |
| `Framework_IsMouseButtonDown(button)` | True if button held |
| `Framework_IsMouseButtonReleased(button)` | True if button released this frame |
| `Framework_IsMouseButtonUp(button)` | True if button not held |
| `Framework_ShowCursor()` | Show the system cursor |
| `Framework_HideCursor()` | Hide the system cursor |
| `Framework_IsCursorHidden()` | True if cursor is hidden |
| `Framework_EnableCursor()` | Enable cursor (unlock from window) |
| `Framework_DisableCursor()` | Disable cursor (lock to window) |
| `Framework_IsCursorOnScreen()` | True if cursor is within window |

### Collision Checks

| Function | Description |
|----------|-------------|
| `Framework_CheckCollisionRecs(rec1, rec2)` | Rectangle vs rectangle |
| `Framework_CheckCollisionCircles(c1, r1, c2, r2)` | Circle vs circle |
| `Framework_CheckCollisionCircleRec(center, radius, rec)` | Circle vs rectangle |
| `Framework_CheckCollisionCircleLine(center, radius, p1, p2)` | Circle vs line segment |
| `Framework_CheckCollisionPointRec(point, rec)` | Point inside rectangle |
| `Framework_CheckCollisionPointCircle(point, center, radius)` | Point inside circle |
| `Framework_CheckCollisionPointTriangle(point, p1, p2, p3)` | Point inside triangle |
| `Framework_CheckCollisionPointLine(point, p1, p2, threshold)` | Point on line |
| `Framework_CheckCollisionPointPoly(point, points, count)` | Point inside polygon |
| `Framework_CheckCollisionLines(p1, p2, p3, p4, out collision)` | Line vs line |
| `Framework_GetCollisionRec(rec1, rec2)` | Get overlap rectangle |

### Textures & Images

| Function | Description |
|----------|-------------|
| `Framework_LoadTexture(fileName)` | Load texture from file |
| `Framework_UnloadTexture(texture)` | Unload texture from GPU |
| `Framework_IsTextureValid(texture)` | True if texture is ready |
| `Framework_UpdateTexture(texture, pixels)` | Update texture pixel data |
| `Framework_UpdateTextureRec(texture, rec, pixels)` | Update texture region |
| `Framework_GenTextureMipmaps(texture)` | Generate texture mipmaps |
| `Framework_SetTextureFilter(texture, filter)` | Set texture filter mode |
| `Framework_SetTextureWrap(texture, wrap)` | Set texture wrap mode |
| `Framework_DrawTexture(texture, x, y, r,g,b,a)` | Draw texture at position |
| `Framework_DrawTextureV(texture, pos, r,g,b,a)` | Draw texture at Vector2 |
| `Framework_DrawTextureEx(texture, pos, rotation, scale, tint)` | Draw with rotation/scale |
| `Framework_DrawTextureRec(texture, src, pos, tint)` | Draw source rectangle |
| `Framework_DrawTexturePro(texture, src, dst, origin, rot, tint)` | Full transform draw |
| `Framework_DrawTextureNPatch(texture, nPatch, dst, origin, rot, tint)` | Draw 9-patch |
| `Framework_LoadImage(fileName)` | Load image from file (CPU-side) |
| `Framework_UnloadImage(image)` | Unload image from memory |
| `Framework_ImageColorInvert(image)` | Invert image colors |
| `Framework_ImageResize(image, w, h)` | Resize image |
| `Framework_ImageFlipVertical(image)` | Flip image vertically |
| `Framework_SpriteFrame(frameW, frameH, frameIndex)` | Get source rect for sprite sheet frame |

### Handle-Based Texture API

A ref-counted handle system for safe, disposable texture management.

| Function | Description |
|----------|-------------|
| `Framework_AcquireTextureH(fileName)` | Load or retrieve cached texture, returns handle |
| `Framework_ReleaseTextureH(handle)` | Release handle (unloads when ref count = 0) |
| `Framework_IsTextureValidH(handle)` | True if handle is valid |
| `Framework_DrawTextureH(handle, x, y, r,g,b,a)` | Draw texture by handle |
| `Framework_DrawTextureVH(handle, pos, tint)` | Draw by handle at Vector2 |
| `Framework_DrawTextureExH(handle, pos, rot, scale, tint)` | Draw by handle with transform |
| `Framework_GetTextureWidth(handle)` | Get texture width |
| `Framework_GetTextureHeight(handle)` | Get texture height |

### Render Textures & Off-Screen Rendering

| Function | Description |
|----------|-------------|
| `Framework_LoadRenderTexture(width, height)` | Create render target |
| `Framework_UnloadRenderTexture(target)` | Unload render target |
| `Framework_IsRenderTextureValid(target)` | True if render target is ready |
| `Framework_BeginTextureMode(target)` | Redirect drawing to render texture |
| `Framework_EndTextureMode()` | Stop rendering to texture |
| `Framework_BeginMode2D(camera)` | Begin 2D camera mode |
| `Framework_EndMode2D()` | End 2D camera mode |

### Camera 2D — Basic

| Function | Description |
|----------|-------------|
| `Framework_Camera_SetPosition(x, y)` | Set camera position |
| `Framework_Camera_SetTarget(x, y)` | Set camera look-at target |
| `Framework_Camera_SetRotation(rotation)` | Set camera rotation (degrees) |
| `Framework_Camera_SetZoom(zoom)` | Set camera zoom level |
| `Framework_Camera_SetOffset(x, y)` | Set screen-space offset |
| `Framework_Camera_GetPosition()` | Get camera position as Vector2 |
| `Framework_Camera_GetZoom()` | Get current zoom |
| `Framework_Camera_GetRotation()` | Get current rotation |
| `Framework_Camera_BeginMode()` | Begin camera mode |
| `Framework_Camera_EndMode()` | End camera mode |
| `Framework_Camera_ScreenToWorld(x, y)` | Convert screen coords to world coords |
| `Framework_Camera_WorldToScreen(x, y)` | Convert world coords to screen coords |
| `Framework_Camera_Reset()` | Reset camera to defaults |

### Camera 2D — Enhanced

| Function | Description |
|----------|-------------|
| `Framework_Camera_SetFollowTarget(entityId)` | Set entity for camera to follow |
| `Framework_Camera_SetFollowLerp(lerp)` | Set follow smoothing (0.0–1.0) |
| `Framework_Camera_SetFollowEnabled(enabled)` | Enable/disable auto-follow |
| `Framework_Camera_IsFollowEnabled()` | True if follow is active |
| `Framework_Camera_SetDeadzone(w, h)` | Set follow deadzone size |
| `Framework_Camera_SetDeadzoneEnabled(enabled)` | Enable/disable deadzone |
| `Framework_Camera_SetLookahead(distance)` | Look-ahead distance in direction of travel |
| `Framework_Camera_SetLookaheadVelocity(vx, vy)` | Set velocity used for lookahead |
| `Framework_Camera_Shake(intensity, duration)` | Trigger screen shake |
| `Framework_Camera_ShakeEx(intensityX, intensityY, duration, falloff)` | Directional shake |
| `Framework_Camera_StopShake()` | Stop any active shake |
| `Framework_Camera_IsShaking()` | True if shake is active |
| `Framework_Camera_SetBounds(x, y, w, h)` | Set world bounds (camera won't go outside) |
| `Framework_Camera_GetBounds()` | Get current world bounds |
| `Framework_Camera_SetZoomLimits(minZoom, maxZoom)` | Clamp zoom range |
| `Framework_Camera_ZoomTo(zoom, duration)` | Smooth zoom over time |
| `Framework_Camera_ZoomAt(zoom, worldX, worldY, duration)` | Zoom towards world point |
| `Framework_Camera_RotateTo(rotation, duration)` | Smooth rotation over time |
| `Framework_Camera_PanTo(x, y, duration)` | Smooth pan to world position |
| `Framework_Camera_PanBy(dx, dy, duration)` | Smooth pan by offset |
| `Framework_Camera_Flash(r, g, b, a, duration)` | Screen flash effect |
| `Framework_Camera_Update()` | Update camera (call each frame) |

### Fonts & Text

| Function | Description |
|----------|-------------|
| `Framework_LoadFontEx(fileName, size, codepoints, count)` | Load custom font at given size |
| `Framework_UnloadFont(font)` | Unload font from memory |
| `Framework_DrawTextEx(font, text, pos, size, spacing, r,g,b,a)` | Draw text with custom font |
| `Framework_AcquireFontH(fileName, size)` | Load or retrieve cached font, returns handle |
| `Framework_ReleaseFontH(handle)` | Release font handle |
| `Framework_IsFontValidH(handle)` | True if font handle is valid |
| `Framework_DrawTextExH(handle, text, pos, size, spacing, tint)` | Draw text by font handle |

### Audio — Basic

| Function | Description |
|----------|-------------|
| `Framework_InitAudio()` | Initialize audio subsystem |
| `Framework_CloseAudio()` | Close audio subsystem |
| `Framework_SetMasterVolume(volume)` | Set master volume (0.0–1.0) |
| `Framework_GetMasterVolume()` | Get master volume |
| `Framework_PauseAllAudio()` | Pause all sounds and music |
| `Framework_ResumeAllAudio()` | Resume all paused audio |
| `Framework_LoadSoundH(fileName)` | Load sound, returns handle |
| `Framework_UnloadSoundH(handle)` | Unload sound |
| `Framework_PlaySoundH(handle)` | Play sound |
| `Framework_StopSoundH(handle)` | Stop sound |
| `Framework_PauseSoundH(handle)` | Pause sound |
| `Framework_ResumeSoundH(handle)` | Resume paused sound |
| `Framework_SetSoundVolumeH(handle, volume)` | Set sound volume (0.0–1.0) |
| `Framework_SetSoundPitchH(handle, pitch)` | Set sound pitch (1.0 = normal) |
| `Framework_SetSoundPanH(handle, pan)` | Set stereo pan (1.0 left, 0.5 centre, 0.0 right) |
| `Framework_AcquireMusicH(fileName)` | Load streaming music, returns handle |
| `Framework_ReleaseMusicH(handle)` | Unload music stream |
| `Framework_IsMusicValidH(handle)` | True if music handle is valid |
| `Framework_PlayMusicH(handle)` | Play music stream |
| `Framework_StopMusicH(handle)` | Stop music stream |
| `Framework_PauseMusicH(handle)` | Pause music stream |
| `Framework_ResumeMusicH(handle)` | Resume music stream |
| `Framework_SetMusicVolumeH(handle, volume)` | Set music volume |
| `Framework_SetMusicPitchH(handle, pitch)` | Set music pitch |
| `Framework_UpdateMusicH(handle)` | Update music stream buffers |
| `Framework_UpdateAllMusic()` | Update all active music streams |

### Audio Manager — Advanced

| Function | Description |
|----------|-------------|
| `Framework_Audio_SetGroupVolume(group, volume)` | Set volume for audio group |
| `Framework_Audio_GetGroupVolume(group)` | Get audio group volume |
| `Framework_Audio_SetGroupMuted(group, muted)` | Mute/unmute audio group |
| `Framework_Audio_IsGroupMuted(group)` | True if group is muted |
| `Framework_Audio_FadeGroupVolume(group, target, duration)` | Fade group to target volume |
| `Framework_Audio_LoadSound(fileName, group)` | Load sound into group, returns id |
| `Framework_Audio_UnloadSound(soundId)` | Unload managed sound |
| `Framework_Audio_PlaySound(soundId)` | Play managed sound |
| `Framework_Audio_PlaySoundEx(soundId, volume, pitch, pan)` | Play with custom parameters |
| `Framework_Audio_StopSound(soundId)` | Stop managed sound |
| `Framework_Audio_SetSoundGroup(soundId, group)` | Move sound to different group |
| `Framework_Audio_GetSoundGroup(soundId)` | Get sound's current group |
| `Framework_Audio_SetListenerPosition(x, y)` | Set spatial audio listener position |
| `Framework_Audio_PlaySoundAt(soundId, x, y)` | Play sound at world position |
| `Framework_Audio_PlaySoundAtEx(soundId, x, y, volume, pitch)` | Play spatial sound with params |
| `Framework_Audio_SetSpatialFalloff(minDist, maxDist)` | Set spatial attenuation distances |
| `Framework_Audio_SetSpatialEnabled(enabled)` | Enable/disable spatial audio |
| `Framework_Audio_CreatePool(soundId, count)` | Create sound pool, returns poolId |
| `Framework_Audio_DestroyPool(poolId)` | Destroy sound pool |
| `Framework_Audio_PlayFromPool(poolId)` | Play next available instance from pool |
| `Framework_Audio_PlayFromPoolEx(poolId, volume, pitch, pan)` | Play from pool with params |
| `Framework_Audio_LoadMusic(fileName)` | Load music into manager, returns id |
| `Framework_Audio_UnloadMusic(musicId)` | Unload managed music |
| `Framework_Audio_PlayMusic(musicId)` | Play managed music |
| `Framework_Audio_StopMusic(musicId)` | Stop managed music |
| `Framework_Audio_PauseMusic(musicId)` | Pause managed music |
| `Framework_Audio_ResumeMusic(musicId)` | Resume managed music |
| `Framework_Audio_SetMusicVolume(musicId, volume)` | Set music volume |
| `Framework_Audio_SetMusicPitch(musicId, pitch)` | Set music pitch |
| `Framework_Audio_SetMusicLooping(musicId, loop)` | Enable/disable music looping |
| `Framework_Audio_IsMusicPlaying(musicId)` | True if music is playing |
| `Framework_Audio_GetMusicLength(musicId)` | Get music duration in seconds |
| `Framework_Audio_GetMusicPosition(musicId)` | Get playback position in seconds |
| `Framework_Audio_SeekMusic(musicId, position)` | Seek to position in seconds |
| `Framework_Audio_CrossfadeTo(fromId, toId, duration)` | Crossfade between two tracks |
| `Framework_Audio_FadeOutMusic(musicId, duration)` | Fade out music |
| `Framework_Audio_FadeInMusic(musicId, duration)` | Fade in music |
| `Framework_Audio_CreatePlaylist()` | Create playlist, returns playlistId |
| `Framework_Audio_DestroyPlaylist(playlistId)` | Destroy playlist |
| `Framework_Audio_PlaylistAdd(playlistId, musicId)` | Add track to playlist |
| `Framework_Audio_PlaylistRemove(playlistId, index)` | Remove track from playlist |
| `Framework_Audio_PlaylistPlay(playlistId)` | Start playlist playback |
| `Framework_Audio_PlaylistNext(playlistId)` | Skip to next track |
| `Framework_Audio_PlaylistPrev(playlistId)` | Go to previous track |
| `Framework_Audio_PlaylistSetShuffle(playlistId, shuffle)` | Enable/disable shuffle |
| `Framework_Audio_PlaylistSetRepeat(playlistId, repeat)` | Enable/disable repeat |
| `Framework_Audio_Update()` | Update audio manager (call each frame) |

### Audio Effects & Filters

| Function | Description |
|----------|-------------|
| `Framework_Audio_CreateFilter(type)` | Create audio filter, returns filterId |
| `Framework_Audio_DestroyFilter(filterId)` | Destroy filter |
| `Framework_Audio_SetFilterCutoff(filterId, freq)` | Set low/high-pass cutoff frequency |
| `Framework_Audio_SetFilterResonance(filterId, res)` | Set filter resonance |
| `Framework_Audio_SetFilterGain(filterId, gain)` | Set filter gain |
| `Framework_Audio_ApplyFilterToSound(filterId, soundId)` | Apply filter to a sound |
| `Framework_Audio_ApplyFilterToGroup(filterId, group)` | Apply filter to audio group |
| `Framework_Audio_RemoveFilterFromSound(filterId, soundId)` | Remove filter from sound |
| `Framework_Audio_RemoveFilterFromGroup(filterId, group)` | Remove filter from group |
| `Framework_Audio_SetFilterEnabled(filterId, enabled)` | Enable/disable filter |
| `Framework_Audio_IsFilterEnabled(filterId)` | True if filter is active |
| `Framework_Audio_CreateReverb()` | Create reverb effect, returns reverbId |
| `Framework_Audio_DestroyReverb(reverbId)` | Destroy reverb |
| `Framework_Audio_SetReverbDecay(reverbId, time)` | Set reverb decay time |
| `Framework_Audio_SetReverbDensity(reverbId, density)` | Set reverb density |
| `Framework_Audio_SetReverbDiffusion(reverbId, diffusion)` | Set reverb diffusion |
| `Framework_Audio_SetReverbRoomSize(reverbId, size)` | Set reverb room size |
| `Framework_Audio_SetReverbWetDry(reverbId, wet)` | Set wet/dry mix (0.0–1.0) |
| `Framework_Audio_SetReverbPreDelay(reverbId, delay)` | Set pre-delay in seconds |
| `Framework_Audio_ApplyReverbToSound(reverbId, soundId)` | Apply reverb to sound |
| `Framework_Audio_ApplyReverbToGroup(reverbId, group)` | Apply reverb to group |
| `Framework_Audio_RemoveReverbFromSound(reverbId, soundId)` | Remove reverb from sound |
| `Framework_Audio_RemoveReverbFromGroup(reverbId, group)` | Remove reverb from group |
| `Framework_Audio_SetReverbPreset(reverbId, preset)` | Apply reverb preset (room, hall, etc.) |
| `Framework_Audio_CreateEcho(delay, feedback)` | Create echo effect, returns echoId |
| `Framework_Audio_DestroyEcho(echoId)` | Destroy echo |
| `Framework_Audio_CreateDistortion(drive, mix)` | Create distortion effect, returns id |
| `Framework_Audio_DestroyDistortion(distortionId)` | Destroy distortion |
| `Framework_Audio_CreateCompressor(threshold, ratio)` | Create compressor effect, returns id |
| `Framework_Audio_DestroyCompressor(compressorId)` | Destroy compressor |

### Shaders

| Function | Description |
|----------|-------------|
| `Framework_LoadShaderF(vsPath, fsPath)` | Load vertex + fragment shaders from files |
| `Framework_UnloadShader(shader)` | Unload shader program |
| `Framework_BeginShaderMode(shader)` | Apply shader to subsequent draws |
| `Framework_EndShaderMode()` | Stop using custom shader |
| `Framework_GetShaderLocation(shader, uniformName)` | Get uniform location index |
| `Framework_SetShaderValue1f(shader, loc, value)` | Set float uniform |
| `Framework_SetShaderValue2f(shader, loc, x, y)` | Set vec2 uniform |
| `Framework_SetShaderValue3f(shader, loc, x, y, z)` | Set vec3 uniform |
| `Framework_SetShaderValue4f(shader, loc, x, y, z, w)` | Set vec4 uniform |
| `Framework_SetShaderValue1i(shader, loc, value)` | Set int uniform |

### Scene System — Basic

| Function | Description |
|----------|-------------|
| `Framework_CreateScriptScene()` | Create a new scene, returns sceneId |
| `Framework_DestroyScene(sceneId)` | Destroy scene |
| `Framework_SceneChange(sceneId)` | Immediately switch to scene |
| `Framework_ScenePush(sceneId)` | Push scene onto stack |
| `Framework_ScenePop()` | Pop top scene from stack |
| `Framework_SceneHas(sceneId)` | True if scene exists |
| `Framework_SceneTick(sceneId)` | Update the given scene |
| `Framework_SceneGetCurrent()` | Get current active scene id |

### Scene Manager — Transitions & Loading

| Function | Description |
|----------|-------------|
| `Framework_Scene_SetTransition(type, duration)` | Set default transition |
| `Framework_Scene_SetTransitionEx(type, duration, easing)` | Set transition with easing |
| `Framework_Scene_SetTransitionColor(r, g, b, a)` | Set transition overlay color |
| `Framework_Scene_GetTransitionType()` | Get current transition type |
| `Framework_Scene_GetTransitionDuration()` | Get transition duration |
| `Framework_Scene_GetTransitionEasing()` | Get transition easing type |
| `Framework_Scene_ChangeWithTransition(sceneId)` | Change scene with transition |
| `Framework_Scene_ChangeWithTransitionEx(sceneId, type, duration, easing)` | Change with custom transition |
| `Framework_Scene_PushWithTransition(sceneId)` | Push scene with transition |
| `Framework_Scene_PopWithTransition()` | Pop scene with transition |
| `Framework_Scene_IsTransitioning()` | True while transition is playing |
| `Framework_Scene_GetTransitionState()` | Get transition state enum |
| `Framework_Scene_GetTransitionProgress()` | Get progress (0.0–1.0) |
| `Framework_Scene_SkipTransition()` | Skip to end of transition |
| `Framework_Scene_SetLoadingEnabled(enabled)` | Enable loading screen |
| `Framework_Scene_SetLoadingMinDuration(seconds)` | Minimum loading screen time |
| `Framework_Scene_SetLoadingCallback(callback)` | Set progress callback |
| `Framework_Scene_SetLoadingDrawCallback(callback)` | Set custom loading draw callback |
| `Framework_Scene_GetStackSize()` | Get scene stack depth |
| `Framework_Scene_GetSceneAt(index)` | Get scene at stack index |

**Transition Types:** Fade, SlideLeft, SlideRight, SlideUp, SlideDown, Wipe, Pixelate, Dissolve, Iris, Swipe, Zoom, Rotate, Checkerboard, Random

**Easing Types:** Linear, EaseIn, EaseOut, EaseInOut, Bounce, Elastic, Back, Spring (21 total)

### ECS — Entity Management

| Function | Description |
|----------|-------------|
| `Framework_Ecs_CreateEntity()` | Create entity, returns entity ID |
| `Framework_Ecs_DestroyEntity(id)` | Destroy entity and remove all components |
| `Framework_Ecs_IsAlive(id)` | True if entity exists |
| `Framework_Ecs_ClearAll()` | Destroy all entities |
| `Framework_Ecs_GetEntityCount()` | Get number of living entities |

### ECS — Name Component

| Function | Description |
|----------|-------------|
| `Framework_Ecs_SetName(id, name)` | Set entity name (max 64 chars) |
| `Framework_Ecs_GetName(id)` | Get entity name as String |
| `Framework_Ecs_HasName(id)` | True if entity has a name |
| `Framework_Ecs_FindByName(name)` | Find first entity with name, returns id |

### ECS — Tag Component

| Function | Description |
|----------|-------------|
| `Framework_Ecs_SetTag(id, tag)` | Set entity tag (max 32 chars) |
| `Framework_Ecs_GetTag(id)` | Get entity tag as String |
| `Framework_Ecs_HasTag(id)` | True if entity has a tag |
| `Framework_Ecs_FindAllByTag(tag, out ids, maxCount)` | Get all entities with given tag |

### ECS — Enabled Component

| Function | Description |
|----------|-------------|
| `Framework_Ecs_SetEnabled(id, enabled)` | Enable or disable entity |
| `Framework_Ecs_IsEnabled(id)` | True if entity is locally enabled |
| `Framework_Ecs_IsActiveInHierarchy(id)` | True if entity and all parents are enabled |

### ECS — Hierarchy Component

| Function | Description |
|----------|-------------|
| `Framework_Ecs_SetParent(childId, parentId)` | Set parent (-1 = root) |
| `Framework_Ecs_GetParent(id)` | Get parent entity id |
| `Framework_Ecs_GetFirstChild(id)` | Get first child entity id |
| `Framework_Ecs_GetNextSibling(id)` | Get next sibling entity id |
| `Framework_Ecs_GetChildCount(id)` | Get number of direct children |
| `Framework_Ecs_GetChildren(id, out ids, maxCount)` | Fill array with child ids |
| `Framework_Ecs_DetachFromParent(id)` | Remove entity from its parent |

### ECS — Transform2D Component

| Function | Description |
|----------|-------------|
| `Framework_Ecs_AddTransform2D(id, x, y, rot, sx, sy)` | Add transform with initial values |
| `Framework_Ecs_HasTransform2D(id)` | True if entity has transform |
| `Framework_Ecs_SetTransformPosition(id, x, y)` | Set local position |
| `Framework_Ecs_GetTransformPosition(id, out x, out y)` | Get local position |
| `Framework_Ecs_SetTransformRotation(id, rotation)` | Set local rotation (degrees) |
| `Framework_Ecs_GetTransformRotation(id)` | Get local rotation |
| `Framework_Ecs_SetTransformScale(id, sx, sy)` | Set local scale |
| `Framework_Ecs_GetTransformScale(id, out sx, out sy)` | Get local scale |
| `Framework_Ecs_GetWorldPosition(id, out x, out y)` | Get world position (hierarchy applied) |
| `Framework_Ecs_GetWorldRotation(id)` | Get world rotation (hierarchy applied) |
| `Framework_Ecs_GetWorldScale(id, out sx, out sy)` | Get world scale (hierarchy applied) |

### ECS — Velocity2D Component

| Function | Description |
|----------|-------------|
| `Framework_Ecs_AddVelocity2D(id, vx, vy)` | Add velocity component |
| `Framework_Ecs_HasVelocity2D(id)` | True if entity has velocity |
| `Framework_Ecs_SetVelocity(id, vx, vy)` | Set velocity vector |
| `Framework_Ecs_GetVelocity(id, out vx, out vy)` | Get velocity vector |
| `Framework_Ecs_RemoveVelocity2D(id)` | Remove velocity component |

### ECS — BoxCollider2D Component

| Function | Description |
|----------|-------------|
| `Framework_Ecs_AddBoxCollider2D(id, offsetX, offsetY, w, h)` | Add box collider |
| `Framework_Ecs_HasBoxCollider2D(id)` | True if entity has box collider |
| `Framework_Ecs_SetBoxCollider(id, offsetX, offsetY, w, h)` | Update collider bounds |
| `Framework_Ecs_SetBoxColliderTrigger(id, isTrigger)` | Set trigger mode |
| `Framework_Ecs_GetBoxColliderWorldBounds(id)` | Get world-space AABB |
| `Framework_Ecs_RemoveBoxCollider2D(id)` | Remove collider component |

### ECS — Sprite2D Component

| Function | Description |
|----------|-------------|
| `Framework_Ecs_AddSprite2D(id)` | Add sprite component |
| `Framework_Ecs_HasSprite2D(id)` | True if entity has sprite |
| `Framework_Ecs_SetSpriteTexture(id, textureHandle)` | Set sprite texture |
| `Framework_Ecs_SetSpriteTint(id, r, g, b, a)` | Set sprite tint color |
| `Framework_Ecs_SetSpriteVisible(id, visible)` | Show or hide sprite |
| `Framework_Ecs_SetSpriteLayer(id, layer)` | Set render sort layer |
| `Framework_Ecs_SetSpriteSource(id, x, y, w, h)` | Set source rectangle (for sprite sheets) |
| `Framework_Ecs_RemoveSprite2D(id)` | Remove sprite component |

### ECS — Built-in Systems

| Function | Description |
|----------|-------------|
| `Framework_Ecs_UpdateVelocities()` | Apply Velocity2D to Transform2D positions |
| `Framework_Ecs_DrawSprites()` | Render all Sprite2D components |

### Bezier Curves & Splines

| Function | Description |
|----------|-------------|
| `Framework_DrawBezierQuad(x1,y1, cx,cy, x2,y2, thick, r,g,b,a)` | Draw quadratic bezier curve |
| `Framework_DrawBezierCubic(x1,y1, cx1,cy1, cx2,cy2, x2,y2, thick, r,g,b,a)` | Draw cubic bezier curve |
| `Framework_BezierQuadPoint(x1,y1, cx,cy, x2,y2, t, outX,outY)` | Get point on quadratic bezier at t |
| `Framework_BezierCubicPoint(x1,y1, cx1,cy1, cx2,cy2, x2,y2, t, outX,outY)` | Get point on cubic bezier at t |
| `Framework_DrawSpline(points, count, thick, r,g,b,a)` | Draw Catmull-Rom spline through points |
| `Framework_SplinePoint(points, count, t, outX,outY)` | Get point on spline at t |

### Gradient Drawing

| Function | Description |
|----------|-------------|
| `Framework_DrawGradientRectH(x, y, w, h, r1,g1,b1,a1, r2,g2,b2,a2)` | Horizontal gradient rectangle |
| `Framework_DrawGradientRectV(x, y, w, h, r1,g1,b1,a1, r2,g2,b2,a2)` | Vertical gradient rectangle |
| `Framework_DrawGradientRect4(x, y, w, h, tl, tr, bl, br)` | Four-corner gradient rectangle |
| `Framework_DrawGradientCircle(cx, cy, radius, r1,g1,b1,a1, r2,g2,b2,a2)` | Radial gradient circle |
| `Framework_DrawGradientLine(x1,y1, x2,y2, thick, r1,g1,b1,a1, r2,g2,b2,a2)` | Gradient line |

### Parallax Scrolling

| Function | Description |
|----------|-------------|
| `Framework_Parallax_CreateLayer(textureHandle)` | Create parallax layer, returns layerId |
| `Framework_Parallax_DestroyLayer(layerId)` | Destroy parallax layer |
| `Framework_Parallax_SetScrollSpeed(layerId, speedX, speedY)` | Set layer scroll speed |
| `Framework_Parallax_SetOffset(layerId, offsetX, offsetY)` | Set layer offset |
| `Framework_Parallax_SetScale(layerId, scaleX, scaleY)` | Set layer scale |
| `Framework_Parallax_SetTint(layerId, r,g,b,a)` | Set layer tint color |
| `Framework_Parallax_SetZOrder(layerId, zOrder)` | Set layer draw order |
| `Framework_Parallax_SetAutoScroll(layerId, enabled, speedX, speedY)` | Enable auto-scrolling |
| `Framework_Parallax_SetRepeat(layerId, repeatX, repeatY)` | Enable tiling |
| `Framework_Parallax_DrawAll()` | Draw all parallax layers |

### Trail Renderer

| Function | Description |
|----------|-------------|
| `Framework_Trail_Create()` | Create trail, returns trailId |
| `Framework_Trail_Destroy(trailId)` | Destroy trail |
| `Framework_Trail_SetWidth(trailId, startWidth, endWidth)` | Set width tapering |
| `Framework_Trail_SetColor(trailId, r1,g1,b1,a1, r2,g2,b2,a2)` | Set color fade (start to end) |
| `Framework_Trail_SetLifetime(trailId, seconds)` | Set point lifetime |
| `Framework_Trail_AttachToEntity(trailId, entityId)` | Attach trail to entity |
| `Framework_Trail_AddPoint(trailId, x, y)` | Manually add trail point |
| `Framework_Trail_DrawAll()` | Draw all active trails |

### Random Number Generator

| Function | Description |
|----------|-------------|
| `Framework_Random_Seed(seed)` | Seed the MT19937 random engine |
| `Framework_Random_SeedAuto()` | Auto-seed from system clock |
| `Framework_Random_Int(min, max)` | Random integer in [min, max] |
| `Framework_Random_Float(min, max)` | Random float in [min, max] |
| `Framework_Random_Bool()` | Random true/false (50/50) |
| `Framework_Random_Chance(probability)` | True with given probability (0.0-1.0) |
| `Framework_Random_Direction(outX, outY)` | Random unit vector direction |
| `Framework_Random_PointInCircle(cx, cy, radius, outX, outY)` | Random point inside circle |
| `Framework_Random_PointInRect(x, y, w, h, outX, outY)` | Random point inside rectangle |
| `Framework_Random_Weighted(weights, count)` | Weighted random index selection |
| `Framework_Random_Dice(sides)` | Roll a die (1 to sides) |
| `Framework_Random_Shuffle(array, count)` | Fisher-Yates shuffle |

### Additional Shape Drawing

| Function | Description |
|----------|-------------|
| `Framework_DrawEllipse(cx, cy, radiusH, radiusV, r,g,b,a)` | Draw filled ellipse |
| `Framework_DrawEllipseLines(cx, cy, radiusH, radiusV, r,g,b,a)` | Draw ellipse outline |
| `Framework_DrawRing(cx, cy, innerRadius, outerRadius, startAngle, endAngle, segments, r,g,b,a)` | Draw ring (annulus) |
| `Framework_DrawRingLines(cx, cy, innerRadius, outerRadius, startAngle, endAngle, segments, r,g,b,a)` | Draw ring outline |
| `Framework_DrawRectangleRounded(x, y, w, h, roundness, segments, r,g,b,a)` | Draw rounded rectangle |
| `Framework_DrawRectangleRoundedLines(x, y, w, h, roundness, segments, thick, r,g,b,a)` | Draw rounded rect outline |
| `Framework_DrawPoly(cx, cy, sides, radius, rotation, r,g,b,a)` | Draw filled regular polygon |
| `Framework_DrawPolyLines(cx, cy, sides, radius, rotation, r,g,b,a)` | Draw polygon outline |
| `Framework_DrawCircleSector(cx, cy, radius, startAngle, endAngle, segments, r,g,b,a)` | Draw filled circle sector |
| `Framework_DrawCircleSectorLines(cx, cy, radius, startAngle, endAngle, segments, r,g,b,a)` | Draw circle sector outline |

### Text Measurement

| Function | Description |
|----------|-------------|
| `Framework_MeasureText(text, fontSize)` | Measure text width in pixels |
| `Framework_MeasureTextEx(font, text, fontSize, spacing, outW, outH)` | Measure text with custom font |
| `Framework_DrawTextCentered(text, x, y, fontSize, r,g,b,a)` | Draw text centered at position |
| `Framework_DrawTextRight(text, x, y, fontSize, r,g,b,a)` | Draw text right-aligned at position |

### Gamepad/Controller Input

| Function | Description |
|----------|-------------|
| `Framework_IsGamepadAvailable(gamepad)` | True if gamepad is connected |
| `Framework_GetGamepadName(gamepad)` | Get gamepad name string |
| `Framework_IsGamepadButtonPressed(gamepad, button)` | True if button pressed this frame |
| `Framework_IsGamepadButtonDown(gamepad, button)` | True if button is held |
| `Framework_IsGamepadButtonReleased(gamepad, button)` | True if button released this frame |
| `Framework_IsGamepadButtonUp(gamepad, button)` | True if button is not held |
| `Framework_GetGamepadAxisCount(gamepad)` | Get number of axes |
| `Framework_GetGamepadAxisMovement(gamepad, axis)` | Get axis value (-1.0 to 1.0) |
| `Framework_SetGamepadMappings(mappings)` | Set gamepad mappings string |
| `Framework_GetGamepadButtonPressed()` | Get last pressed gamepad button |

### Color Utilities

| Function | Description |
|----------|-------------|
| `Framework_ColorFromHSV(hue, saturation, value)` | Create color from HSV values |
| `Framework_ColorToHSV(r, g, b, outH, outS, outV)` | Convert RGB to HSV |
| `Framework_ColorLerp(r1,g1,b1,a1, r2,g2,b2,a2, t, outR,outG,outB,outA)` | Interpolate between colors |
| `Framework_ColorAlphaMultiply(r, g, b, a, alpha)` | Multiply alpha channel |
| `Framework_ColorBrighten(r, g, b, factor)` | Brighten/darken color by factor |
| `Framework_ColorInvert(r, g, b)` | Invert color channels |

### Window/Display Utilities

| Function | Description |
|----------|-------------|
| `Framework_ToggleFullscreen()` | Toggle fullscreen mode |
| `Framework_ToggleBorderlessWindowed()` | Toggle borderless windowed mode |
| `Framework_SetWindowSize(width, height)` | Resize window |
| `Framework_SetWindowTitle(title)` | Change window title |
| `Framework_GetScreenWidth()` | Get current screen width |
| `Framework_GetScreenHeight()` | Get current screen height |
| `Framework_GetRenderWidth()` | Get render width (may differ from screen) |
| `Framework_GetRenderHeight()` | Get render height |
| `Framework_GetMonitorCount()` | Get number of monitors |
| `Framework_GetMonitorWidth(monitor)` | Get monitor width |
| `Framework_GetMonitorHeight(monitor)` | Get monitor height |
| `Framework_GetMonitorRefreshRate(monitor)` | Get monitor refresh rate |

### Standalone Sprite Animation Player

| Function | Description |
|----------|-------------|
| `Framework_AnimPlayer_Create()` | Create animation player, returns playerId |
| `Framework_AnimPlayer_Destroy(playerId)` | Destroy animation player |
| `Framework_AnimPlayer_AddAnimation(playerId, name, startFrame, endFrame, fps)` | Add named animation |
| `Framework_AnimPlayer_Play(playerId, name)` | Play animation by name |
| `Framework_AnimPlayer_Stop(playerId)` | Stop animation |
| `Framework_AnimPlayer_Pause(playerId)` | Pause animation |
| `Framework_AnimPlayer_Resume(playerId)` | Resume animation |
| `Framework_AnimPlayer_SetLooping(playerId, loop)` | Enable/disable looping |
| `Framework_AnimPlayer_SetSpeed(playerId, speed)` | Set playback speed multiplier |
| `Framework_AnimPlayer_GetCurrentFrame(playerId)` | Get current frame index |
| `Framework_AnimPlayer_IsPlaying(playerId)` | True if animation is playing |
| `Framework_AnimPlayer_GetCurrentAnimation(playerId)` | Get current animation name |
| `Framework_AnimPlayer_Update(playerId, deltaTime)` | Update animation state |
| `Framework_AnimPlayer_Draw(playerId, texture, x, y, frameW, frameH, r,g,b,a)` | Draw current frame |

### Tilemap Collision Integration

| Function | Description |
|----------|-------------|
| `Framework_Tilemap_Create(width, height, tileW, tileH)` | Create tilemap, returns tilemapId |
| `Framework_Tilemap_Destroy(tilemapId)` | Destroy tilemap |
| `Framework_Tilemap_SetTile(tilemapId, x, y, tileId)` | Set tile at grid position |
| `Framework_Tilemap_GetTile(tilemapId, x, y)` | Get tile at grid position |
| `Framework_Tilemap_SetCollision(tilemapId, tileId, solid)` | Set tile collision flag |
| `Framework_Tilemap_CheckCollision(tilemapId, x, y, w, h)` | Check AABB against solid tiles |
| `Framework_Tilemap_WorldToTile(tilemapId, worldX, worldY, outTileX, outTileY)` | Convert world to tile coords |
| `Framework_Tilemap_TileToWorld(tilemapId, tileX, tileY, outWorldX, outWorldY)` | Convert tile to world coords |
| `Framework_Tilemap_Draw(tilemapId, texture, tilesPerRow)` | Draw tilemap with texture atlas |
| `Framework_Tilemap_DrawLayer(tilemapId, texture, tilesPerRow, layer)` | Draw specific layer |
| `Framework_Tilemap_SetTileLayer(tilemapId, x, y, layer, tileId)` | Set tile on specific layer |
| `Framework_Tilemap_GetTileLayer(tilemapId, x, y, layer)` | Get tile from specific layer |

### Nine-Slice Drawing

| Function | Description |
|----------|-------------|
| `Framework_NineSlice_Create(texture, left, right, top, bottom)` | Create nine-slice config, returns id |
| `Framework_NineSlice_Destroy(id)` | Destroy nine-slice config |
| `Framework_NineSlice_Draw(id, x, y, w, h, r,g,b,a)` | Draw nine-slice sprite |
| `Framework_NineSlice_DrawTinted(id, x, y, w, h, r,g,b,a)` | Draw with tint color |
| `Framework_NineSlice_SetBorders(id, left, right, top, bottom)` | Update border sizes |
| `Framework_NineSlice_GetBorders(id, outLeft, outRight, outTop, outBottom)` | Get border sizes |

### Touch Input

| Function | Description |
|----------|-------------|
| `Framework_GetTouchPointCount()` | Get number of active touch points |
| `Framework_GetTouchPointId(index)` | Get touch point ID at index |
| `Framework_GetTouchX()` | Get primary touch X position |
| `Framework_GetTouchY()` | Get primary touch Y position |
| `Framework_GetTouchPosition(index)` | Get touch position at index |
| `Framework_SetGesturesEnabled(flags)` | Enable gesture detection flags |
| `Framework_IsGestureDetected(gesture)` | True if gesture detected this frame |
| `Framework_GetGestureDetected()` | Get detected gesture type |
| `Framework_GetGestureDragVector()` | Get drag gesture vector |
| `Framework_GetGesturePinchAngle()` | Get pinch gesture angle |

### Screenshot/Recording

| Function | Description |
|----------|-------------|
| `Framework_TakeScreenshot(fileName)` | Save screenshot to file |
| `Framework_BeginRecording(fileName)` | Begin recording frames |
| `Framework_EndRecording()` | End recording |
| `Framework_IsRecording()` | True if recording is active |

### Physics Overlap Queries

| Function | Description |
|----------|-------------|
| `Framework_Physics_OverlapBox(x, y, w, h, out ids, maxCount)` | Get entities overlapping box |
| `Framework_Physics_OverlapCircle(cx, cy, radius, out ids, maxCount)` | Get entities overlapping circle |
| `Framework_Physics_CheckEntityOverlap(idA, idB)` | True if two entities' colliders overlap |
| `Framework_Physics_GetOverlappingEntities(id, out ids, maxCount)` | Get all entities overlapping with id |

### Component Introspection

| Function | Description |
|----------|-------------|
| `Framework_Entity_GetComponentCount(id)` | Get number of components on entity |
| `Framework_Entity_GetComponentTypeAt(id, index)` | Get ComponentType enum at index |
| `Framework_Entity_HasComponent(id, componentType)` | True if entity has component type |
| `Framework_Component_GetFieldCount(id, componentType)` | Get number of fields in component |
| `Framework_Component_GetFieldName(componentType, index)` | Get field name by index (`IntPtr`, read with `Marshal.PtrToStringAnsi`) |
| `Framework_Component_GetFieldType(id, componentType, index)` | Get field type name |
| `Framework_Component_GetFieldFloat(id, componentType, fieldName)` | Read float field |
| `Framework_Component_GetFieldInt(id, componentType, fieldName)` | Read int field |
| `Framework_Component_GetFieldBool(id, componentType, fieldName)` | Read bool field |
| `Framework_Component_GetFieldString(id, componentType, index)` | Read string field (`IntPtr`, read with `Marshal.PtrToStringAnsi`) |
| `Framework_Component_SetFieldFloat(id, componentType, fieldName, value)` | Write float field |
| `Framework_Component_SetFieldInt(id, componentType, fieldName, value)` | Write int field |
| `Framework_Component_SetFieldBool(id, componentType, fieldName, value)` | Write bool field |
| `Framework_Component_SetFieldString(id, componentType, fieldName, value)` | Write string field |

### Debug Overlay

| Function | Description |
|----------|-------------|
| `Framework_Debug_SetEnabled(enabled)` | Enable/disable debug overlay |
| `Framework_Debug_IsEnabled()` | True if debug overlay is active |
| `Framework_Debug_DrawEntityBounds(enabled)` | Show entity collider AABB |
| `Framework_Debug_DrawHierarchy(enabled)` | Show parent-child hierarchy lines |
| `Framework_Debug_DrawStats(enabled)` | Show entity/component statistics |
| `Framework_Debug_Render()` | Draw debug overlay (call after EndDrawing) |

### Asset Cache

| Function | Description |
|----------|-------------|
| `Framework_SetAssetRoot(path)` | Set root directory for asset loading |
| `Framework_GetAssetRoot()` | Get current asset root path |

## Samples

### BasicLang Projects

Buildable `.blproj` projects, each with its own README:

| Sample | Location |
|---|---|
| Pong | `SampleGames/Pong/` |
| Space Shooter | `SampleGames/SpaceShooter/` |

Single-file BasicLang sources also live in `Samples/` (Pong, Space Shooter, Platformer).

### VB.NET Framework Sample

`TestVbDLL/SampleA_FrameworkOnly.vb` — a "Catch the Falling Blocks" game
demonstrating the framework layer directly from VB.NET:
- Window initialization and game loop
- Input handling (keyboard)
- Basic 2D rendering
- Pause/Resume functionality

`TestVbDLL/` also contains a larger VB.NET game exercising the engine and wrapper
end to end, plus `FrameworkTests.vb` for smoke-testing exports.

## Building

### Prerequisites
- .NET 8.0 SDK
- Visual Studio 2022 (required to build the native engine DLL via MSBuild)
- A C++ toolchain for compiling BasicLang to native code — clang/LLVM, gcc, or MSVC.
  If yours isn't on `PATH`, pin it in the IDE under Settings → C++.

### Build Steps

The native engine builds through VS 2022 MSBuild on `VisualGameStudioEngine.vcxproj`
(x64/Release), auto-discovered via `vswhere`. Everything else is `dotnet build`.

```bash
# The IDE (this is the build/run target — .Editor is a library)
dotnet build VisualGameStudio.Shell/VisualGameStudio.Shell.csproj -c Release

# The compiler alone
dotnet build BasicLang/BasicLang.csproj -c Release

# Run tests
dotnet test VisualGameStudio.Tests/VisualGameStudio.Tests.csproj -c Release
```

### Running

Prebuilt binaries live in `IDE/`:

```bash
IDE/VisualGameStudio.exe                       # run the IDE
IDE/BasicLang.exe MyFile.bas --target=csharp   # compile a single file
IDE/BasicLang.exe build MyProject.blproj       # build a project
IDE/BasicLang.exe --lsp                        # run as a language server
IDE/BasicLang.exe --debug-adapter              # run as a debug adapter
```

## Key Constants

```cpp
FW_NAME_MAX = 64    // Max entity name length
FW_PATH_MAX = 128   // Max file path length
FW_TAG_MAX  = 32    // Max tag length
```

## Engine States

```vb
Enum EngineState
    ENGINE_STOPPED = 0
    ENGINE_RUNNING = 1
    ENGINE_PAUSED = 2
    ENGINE_QUITTING = 3
End Enum
```

## Component Types

```vb
Enum ComponentType
    COMP_TRANSFORM2D = 0
    COMP_SPRITE2D = 1
    COMP_NAME = 2
    COMP_TAG = 3
    COMP_HIERARCHY = 4
    COMP_VELOCITY2D = 5
    COMP_BOXCOLLIDER2D = 6
    COMP_ENABLED = 7
End Enum
```

## Highlights

- **Raylib Powered**: Built on one of the most beginner-friendly and performance-focused game libraries available.
- **2,400+ API Functions**: Comprehensive 2D game engine with ECS, audio, camera, scenes, tilemaps, and more.
- **Multi-Language Support**: Call the same framework from Visual Basic, C++, or C#, giving you freedom of choice.
- **Full IDE**: Complete cross-platform Avalonia development environment with a VS Code-class editing experience.
- **C++ Is a Peer Language**: Edit, build, and debug C++ next to BasicLang, with clangd IntelliSense and `lldb-dap` native debugging.
- **VS 2022 Extension**: CPS-based VSIX with LSP, templates, and full project system integration.
- **Managed and Native**: Compile BasicLang to C# or to native executables via C++.
- **Comprehensive Testing**: 3,400+ tests ensuring code quality and reliability.
- **LSP Integration**: Modern editor features through Language Server Protocol.
- **AI Agent Maintenance**: 4 Claude Agent SDK applications for automated compiler, IDE, engine, and extension maintenance.

## License

MIT — see [LICENSE.txt](LICENSE.txt).
