#pragma once
#include "pch.h"

// ============================================================================
// VISUAL GAME STUDIO ENGINE - Framework v1.0 / Engine v0.5
// Stable C ABI for VB.NET consumption via P/Invoke
// ============================================================================

// ============================================================================
// CONSTANTS
// ============================================================================
#define FW_NAME_MAX 64
#define FW_PATH_MAX 128
#define FW_TAG_MAX 32
#define FW_MAX_ENTITIES_QUERY 4096

// ============================================================================
// ENGINE STATE
// ============================================================================
enum EngineState {
    ENGINE_STOPPED = 0,
    ENGINE_RUNNING = 1,
    ENGINE_PAUSED = 2,
    ENGINE_QUITTING = 3
};

// ============================================================================
// COMPONENT TYPES (stable IDs for introspection)
// ============================================================================
enum ComponentType {
    COMP_NONE = 0,
    COMP_TRANSFORM2D = 1,
    COMP_SPRITE2D = 2,
    COMP_NAME = 3,
    COMP_TAG = 4,
    COMP_HIERARCHY = 5,
    COMP_VELOCITY2D = 6,
    COMP_BOXCOLLIDER2D = 7,
    COMP_ENABLED = 8,
    COMP_TILEMAP = 9,
    COMP_ANIMATOR = 10,
    COMP_PARTICLE_EMITTER = 11,
    COMP_COUNT // Keep last
};

// ============================================================================
// ANIMATION LOOP MODES
// ============================================================================
enum AnimLoopMode {
    ANIM_LOOP_NONE = 0,      // Play once and stop
    ANIM_LOOP_REPEAT = 1,    // Loop continuously
    ANIM_LOOP_PINGPONG = 2   // Play forward then backward
};

// ============================================================================
// PHYSICS BODY TYPES
// ============================================================================
enum PhysicsBodyType {
    BODY_STATIC = 0,     // Never moves (walls, platforms)
    BODY_DYNAMIC = 1,    // Fully simulated (players, objects)
    BODY_KINEMATIC = 2   // Moved by code, affects dynamics (moving platforms)
};

// ============================================================================
// COLLISION SHAPE TYPES
// ============================================================================
enum CollisionShapeType {
    SHAPE_CIRCLE = 0,
    SHAPE_BOX = 1,       // AABB
    SHAPE_POLYGON = 2
};

// ============================================================================
// AUDIO GROUPS
// ============================================================================
enum AudioGroup {
    AUDIO_GROUP_MASTER = 0,
    AUDIO_GROUP_MUSIC = 1,
    AUDIO_GROUP_SFX = 2,
    AUDIO_GROUP_VOICE = 3,
    AUDIO_GROUP_AMBIENT = 4,
    AUDIO_GROUP_COUNT
};

// ============================================================================
// UI ELEMENT TYPES
// ============================================================================
enum UIElementType {
    UI_LABEL = 0,
    UI_BUTTON = 1,
    UI_PANEL = 2,
    UI_SLIDER = 3,
    UI_CHECKBOX = 4,
    UI_TEXTINPUT = 5,
    UI_PROGRESSBAR = 6,
    UI_IMAGE = 7
};

// ============================================================================
// UI ANCHOR TYPES
// ============================================================================
enum UIAnchor {
    UI_ANCHOR_TOP_LEFT = 0,
    UI_ANCHOR_TOP_CENTER = 1,
    UI_ANCHOR_TOP_RIGHT = 2,
    UI_ANCHOR_CENTER_LEFT = 3,
    UI_ANCHOR_CENTER = 4,
    UI_ANCHOR_CENTER_RIGHT = 5,
    UI_ANCHOR_BOTTOM_LEFT = 6,
    UI_ANCHOR_BOTTOM_CENTER = 7,
    UI_ANCHOR_BOTTOM_RIGHT = 8
};

// ============================================================================
// UI ELEMENT STATE
// ============================================================================
enum UIState {
    UI_STATE_NORMAL = 0,
    UI_STATE_HOVERED = 1,
    UI_STATE_PRESSED = 2,
    UI_STATE_DISABLED = 3,
    UI_STATE_FOCUSED = 4
};

// ============================================================================
// SCENE TRANSITION TYPES
// ============================================================================
enum SceneTransitionType {
    TRANSITION_NONE = 0,
    TRANSITION_FADE = 1,           // Fade to black then fade in
    TRANSITION_FADE_WHITE = 2,     // Fade to white then fade in
    TRANSITION_SLIDE_LEFT = 3,     // New scene slides in from right
    TRANSITION_SLIDE_RIGHT = 4,    // New scene slides in from left
    TRANSITION_SLIDE_UP = 5,       // New scene slides in from bottom
    TRANSITION_SLIDE_DOWN = 6,     // New scene slides in from top
    TRANSITION_WIPE_LEFT = 7,      // Wipe effect from right to left
    TRANSITION_WIPE_RIGHT = 8,     // Wipe effect from left to right
    TRANSITION_WIPE_UP = 9,        // Wipe effect from bottom to top
    TRANSITION_WIPE_DOWN = 10,     // Wipe effect from top to bottom
    TRANSITION_CIRCLE_IN = 11,     // Circular iris close
    TRANSITION_CIRCLE_OUT = 12,    // Circular iris open
    TRANSITION_PIXELATE = 13,      // Pixelation effect
    TRANSITION_DISSOLVE = 14       // Random dissolve
};

// ============================================================================
// SCENE TRANSITION EASING
// ============================================================================
enum TransitionEasing {
    EASE_LINEAR = 0,
    EASE_IN_QUAD = 1,
    EASE_OUT_QUAD = 2,
    EASE_IN_OUT_QUAD = 3,
    EASE_IN_CUBIC = 4,
    EASE_OUT_CUBIC = 5,
    EASE_IN_OUT_CUBIC = 6,
    EASE_IN_EXPO = 7,
    EASE_OUT_EXPO = 8,
    EASE_IN_OUT_EXPO = 9
};

// ============================================================================
// SCENE TRANSITION STATE
// ============================================================================
enum TransitionState {
    TRANS_STATE_NONE = 0,
    TRANS_STATE_OUT = 1,      // Transitioning out of current scene
    TRANS_STATE_LOADING = 2,  // Loading screen active
    TRANS_STATE_IN = 3        // Transitioning into new scene
};

// ============================================================================
// TWEEN EASING (extends TransitionEasing with more options)
// ============================================================================
enum TweenEasing {
    TWEEN_LINEAR = 0,
    TWEEN_IN_QUAD = 1,
    TWEEN_OUT_QUAD = 2,
    TWEEN_IN_OUT_QUAD = 3,
    TWEEN_IN_CUBIC = 4,
    TWEEN_OUT_CUBIC = 5,
    TWEEN_IN_OUT_CUBIC = 6,
    TWEEN_IN_EXPO = 7,
    TWEEN_OUT_EXPO = 8,
    TWEEN_IN_OUT_EXPO = 9,
    TWEEN_IN_SINE = 10,
    TWEEN_OUT_SINE = 11,
    TWEEN_IN_OUT_SINE = 12,
    TWEEN_IN_BACK = 13,
    TWEEN_OUT_BACK = 14,
    TWEEN_IN_OUT_BACK = 15,
    TWEEN_IN_ELASTIC = 16,
    TWEEN_OUT_ELASTIC = 17,
    TWEEN_IN_OUT_ELASTIC = 18,
    TWEEN_IN_BOUNCE = 19,
    TWEEN_OUT_BOUNCE = 20,
    TWEEN_IN_OUT_BOUNCE = 21
};

// ============================================================================
// TWEEN LOOP MODE
// ============================================================================
enum TweenLoopMode {
    TWEEN_LOOP_NONE = 0,      // Play once
    TWEEN_LOOP_RESTART = 1,   // Loop from start
    TWEEN_LOOP_YOYO = 2,      // Ping-pong back and forth
    TWEEN_LOOP_INCREMENT = 3  // Loop and increment values each time
};

// ============================================================================
// TWEEN STATE
// ============================================================================
enum TweenState {
    TWEEN_STATE_IDLE = 0,
    TWEEN_STATE_PLAYING = 1,
    TWEEN_STATE_PAUSED = 2,
    TWEEN_STATE_COMPLETED = 3
};

// ============================================================================
// CALLBACK TYPES
// ============================================================================
typedef void (*DrawCallback)();
typedef void (*SceneVoidFn)();
typedef void (*SceneUpdateFixedFn)(double dt);
typedef void (*SceneUpdateFrameFn)(float dt);

// UI Callbacks
typedef void (*UICallback)(int elementId);
typedef void (*UIValueCallback)(int elementId, float value);
typedef void (*UITextCallback)(int elementId, const char* text);

// Physics Callbacks
typedef void (*PhysicsCollisionCallback)(int bodyA, int bodyB, float normalX, float normalY, float depth);

// Scene Manager Callbacks
typedef void (*LoadingCallback)(float progress);  // Called during loading with 0-1 progress
typedef void (*LoadingDrawCallback)();            // Custom loading screen draw function

// Tween Callbacks
typedef void (*TweenCallback)(int tweenId);                    // Called on complete/start/stop
typedef void (*TweenUpdateCallback)(int tweenId, float value); // Called each update with current value

struct SceneCallbacks {
    SceneVoidFn         onEnter;
    SceneVoidFn         onExit;
    SceneVoidFn         onResume;
    SceneUpdateFixedFn  onUpdateFixed;
    SceneUpdateFrameFn  onUpdateFrame;
    SceneVoidFn         onDraw;
};

// ============================================================================
// ABI-SAFE STRUCTS FOR INTROSPECTION
// ============================================================================
struct Transform2DData {
    float posX, posY;
    float rotation;
    float scaleX, scaleY;
};

struct Velocity2DData {
    float vx, vy;
};

struct BoxCollider2DData {
    float offsetX, offsetY;
    float width, height;
    bool isTrigger;
};

// ============================================================================
// EXPORTED API
// ============================================================================
extern "C" {

    // ========================================================================
    // ENGINE STATE & LIFECYCLE
    // ========================================================================
    __declspec(dllexport) bool  Framework_Initialize(int width, int height, const char* title);
    __declspec(dllexport) void  Framework_Update();
    __declspec(dllexport) bool  Framework_ShouldClose();
    __declspec(dllexport) void  Framework_Shutdown();

    // State control
    __declspec(dllexport) int   Framework_GetState();          // Returns EngineState
    __declspec(dllexport) void  Framework_Pause();
    __declspec(dllexport) void  Framework_Resume();
    __declspec(dllexport) void  Framework_Quit();              // Request graceful shutdown
    __declspec(dllexport) bool  Framework_IsPaused();

    // ========================================================================
    // DRAW CONTROL
    // ========================================================================
    __declspec(dllexport) void  Framework_SetDrawCallback(DrawCallback callback);
    __declspec(dllexport) void  Framework_BeginDrawing();
    __declspec(dllexport) void  Framework_EndDrawing();
    __declspec(dllexport) void  Framework_ClearBackground(unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawText(const char* text, int x, int y, int fontSize, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawRectangle(int x, int y, int width, int height, unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // ========================================================================
    // TIMING
    // ========================================================================
    __declspec(dllexport) void    Framework_SetTargetFPS(int fps);
    __declspec(dllexport) float   Framework_GetFrameTime();        // Raw frame time
    __declspec(dllexport) float   Framework_GetDeltaTime();        // Scaled frame time
    __declspec(dllexport) double  Framework_GetTime();
    __declspec(dllexport) int     Framework_GetFPS();
    __declspec(dllexport) unsigned long long Framework_GetFrameCount();

    // Time scale
    __declspec(dllexport) void    Framework_SetTimeScale(float scale);
    __declspec(dllexport) float   Framework_GetTimeScale();

    // Fixed timestep
    __declspec(dllexport) void    Framework_SetFixedStep(double seconds);
    __declspec(dllexport) void    Framework_ResetFixedClock();
    __declspec(dllexport) bool    Framework_StepFixed();
    __declspec(dllexport) double  Framework_GetFixedStep();
    __declspec(dllexport) double  Framework_GetAccumulator();

    // ========================================================================
    // INPUT - KEYBOARD
    // ========================================================================
    __declspec(dllexport) bool  Framework_IsKeyPressed(int key);
    __declspec(dllexport) bool  Framework_IsKeyPressedRepeat(int key);
    __declspec(dllexport) bool  Framework_IsKeyDown(int key);
    __declspec(dllexport) bool  Framework_IsKeyReleased(int key);
    __declspec(dllexport) bool  Framework_IsKeyUp(int key);
    __declspec(dllexport) int   Framework_GetKeyPressed();
    __declspec(dllexport) int   Framework_GetCharPressed();
    __declspec(dllexport) void  Framework_SetExitKey(int key);

    // ========================================================================
    // INPUT - MOUSE
    // ========================================================================
    __declspec(dllexport) int     Framework_GetMouseX();
    __declspec(dllexport) int     Framework_GetMouseY();
    __declspec(dllexport) bool    Framework_IsMouseButtonPressed(int button);
    __declspec(dllexport) bool    Framework_IsMouseButtonDown(int button);
    __declspec(dllexport) bool    Framework_IsMouseButtonReleased(int button);
    __declspec(dllexport) bool    Framework_IsMouseButtonUp(int button);
    __declspec(dllexport) Vector2 Framework_GetMousePosition();
    __declspec(dllexport) Vector2 Framework_GetMouseDelta();
    __declspec(dllexport) void    Framework_SetMousePosition(int x, int y);
    __declspec(dllexport) void    Framework_SetMouseOffset(int offsetX, int offsetY);
    __declspec(dllexport) void    Framework_SetMouseScale(float scaleX, float scaleY);
    __declspec(dllexport) float   Framework_GetMouseWheelMove();
    __declspec(dllexport) Vector2 Framework_GetMouseWheelMoveV();
    __declspec(dllexport) void    Framework_SetMouseCursor(int cursor);

    // Cursor control
    __declspec(dllexport) void  Framework_ShowCursor();
    __declspec(dllexport) void  Framework_HideCursor();
    __declspec(dllexport) bool  Framework_IsCursorHidden();
    __declspec(dllexport) void  Framework_EnableCursor();
    __declspec(dllexport) void  Framework_DisableCursor();
    __declspec(dllexport) bool  Framework_IsCursorOnScreen();

    // ========================================================================
    // SHAPES
    // ========================================================================
    __declspec(dllexport) void  Framework_DrawPixel(int posX, int posY, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawLine(int startPosX, int startPosY, int endPosX, int endPosY, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawCircle(int centerX, int centerY, float radius, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawCircleLines(int centerX, int centerY, float radius, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawRectangleLines(int x, int y, int width, int height, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawTriangle(int x1, int y1, int x2, int y2, int x3, int y3, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawTriangleLines(int x1, int y1, int x2, int y2, int x3, int y3, unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // ========================================================================
    // COLLISIONS
    // ========================================================================
    __declspec(dllexport) bool      Framework_CheckCollisionRecs(Rectangle rec1, Rectangle rec2);
    __declspec(dllexport) bool      Framework_CheckCollisionCircles(Vector2 center1, float radius1, Vector2 center2, float radius2);
    __declspec(dllexport) bool      Framework_CheckCollisionCircleRec(Vector2 center, float radius, Rectangle rec);
    __declspec(dllexport) bool      Framework_CheckCollisionCircleLine(Vector2 center, float radius, Vector2 p1, Vector2 p2);
    __declspec(dllexport) bool      Framework_CheckCollisionPointRec(Vector2 point, Rectangle rec);
    __declspec(dllexport) bool      Framework_CheckCollisionPointCircle(Vector2 point, Vector2 center, float radius);
    __declspec(dllexport) bool      Framework_CheckCollisionPointTriangle(Vector2 point, Vector2 p1, Vector2 p2, Vector2 p3);
    __declspec(dllexport) bool      Framework_CheckCollisionPointLine(Vector2 point, Vector2 p1, Vector2 p2, int threshold);
    __declspec(dllexport) bool      Framework_CheckCollisionPointPoly(Vector2 point, const Vector2* points, int pointCount);
    __declspec(dllexport) bool      Framework_CheckCollisionLines(Vector2 startPos1, Vector2 endPos1, Vector2 startPos2, Vector2 endPos2, Vector2* collisionPoint);
    __declspec(dllexport) Rectangle Framework_GetCollisionRec(Rectangle rec1, Rectangle rec2);

    // ========================================================================
    // TEXTURES / IMAGES / RENDERING
    // ========================================================================
    __declspec(dllexport) Texture2D Framework_LoadTexture(const char* fileName);
    __declspec(dllexport) void      Framework_UnloadTexture(Texture2D texture);
    __declspec(dllexport) bool      Framework_IsTextureValid(Texture2D texture);
    __declspec(dllexport) void      Framework_UpdateTexture(Texture2D texture, const void* pixels);
    __declspec(dllexport) void      Framework_UpdateTextureRec(Texture2D texture, Rectangle rec, const void* pixels);
    __declspec(dllexport) void      Framework_GenTextureMipmaps(Texture2D* tex);
    __declspec(dllexport) void      Framework_SetTextureFilter(Texture2D tex, int filter);
    __declspec(dllexport) void      Framework_SetTextureWrap(Texture2D tex, int wrap);

    // Texture drawing
    __declspec(dllexport) void      Framework_DrawTexture(Texture2D texture, int posX, int posY, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void      Framework_DrawTextureV(Texture2D texture, Vector2 position, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void      Framework_DrawTextureEx(Texture2D texture, Vector2 position, float rotation, float scale, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void      Framework_DrawTextureRec(Texture2D texture, Rectangle source, Vector2 position, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void      Framework_DrawTexturePro(Texture2D texture, Rectangle source, Rectangle dest, Vector2 origin, float rotation, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void      Framework_DrawTextureNPatch(Texture2D texture, NPatchInfo nPatchInfo, Rectangle dest, Vector2 origin, float rotation, unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // Render textures & 2D camera
    __declspec(dllexport) RenderTexture2D Framework_LoadRenderTexture(int w, int h);
    __declspec(dllexport) void            Framework_UnloadRenderTexture(RenderTexture2D rt);
    __declspec(dllexport) bool            Framework_IsRenderTextureValid(RenderTexture2D rt);
    __declspec(dllexport) void            Framework_BeginTextureMode(RenderTexture2D rt);
    __declspec(dllexport) void            Framework_EndTextureMode();
    __declspec(dllexport) void            Framework_BeginMode2D(Camera2D cam);
    __declspec(dllexport) void            Framework_EndMode2D();

    // Images
    __declspec(dllexport) Image     Framework_LoadImage(const char* fileName);
    __declspec(dllexport) void      Framework_UnloadImage(Image img);
    __declspec(dllexport) void      Framework_ImageColorInvert(Image* img);
    __declspec(dllexport) void      Framework_ImageResize(Image* img, int w, int h);
    __declspec(dllexport) void      Framework_ImageFlipVertical(Image* img);

    // ==== IMAGE LOAD/GEN/QUERY (raylib 5.5 passthrough — Batch 3b) ====
    __declspec(dllexport) Image     Framework_LoadImageRaw(const char* fileName, int width, int height, int format, int headerSize);
    __declspec(dllexport) Image     Framework_LoadImageAnim(const char* fileName, int* frames);
    __declspec(dllexport) Image     Framework_LoadImageAnimFromMemory(const char* fileType, const unsigned char* fileData, int dataSize, int* frames);
    __declspec(dllexport) Image     Framework_LoadImageFromMemory(const char* fileType, const unsigned char* fileData, int dataSize);
    __declspec(dllexport) bool      Framework_IsImageValid(Image image);
    __declspec(dllexport) bool      Framework_ExportImage(Image image, const char* fileName);
    __declspec(dllexport) bool      Framework_ExportImageAsCode(Image image, const char* fileName);
    __declspec(dllexport) Image     Framework_GenImageColor(int width, int height, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) Image     Framework_GenImageGradientLinear(int width, int height, int direction, unsigned char startR, unsigned char startG, unsigned char startB, unsigned char startA, unsigned char endR, unsigned char endG, unsigned char endB, unsigned char endA);
    __declspec(dllexport) Image     Framework_GenImageGradientRadial(int width, int height, float density, unsigned char innerR, unsigned char innerG, unsigned char innerB, unsigned char innerA, unsigned char outerR, unsigned char outerG, unsigned char outerB, unsigned char outerA);
    __declspec(dllexport) Image     Framework_GenImageGradientSquare(int width, int height, float density, unsigned char innerR, unsigned char innerG, unsigned char innerB, unsigned char innerA, unsigned char outerR, unsigned char outerG, unsigned char outerB, unsigned char outerA);
    __declspec(dllexport) Image     Framework_GenImageChecked(int width, int height, int checksX, int checksY, unsigned char col1R, unsigned char col1G, unsigned char col1B, unsigned char col1A, unsigned char col2R, unsigned char col2G, unsigned char col2B, unsigned char col2A);
    __declspec(dllexport) Image     Framework_GenImageWhiteNoise(int width, int height, float factor);
    __declspec(dllexport) Image     Framework_GenImagePerlinNoise(int width, int height, int offsetX, int offsetY, float scale);
    __declspec(dllexport) Image     Framework_GenImageCellular(int width, int height, int tileSize);
    __declspec(dllexport) Image     Framework_ImageCopy(Image image);
    __declspec(dllexport) Image     Framework_ImageFromImage(Image image, Rectangle rec);
    __declspec(dllexport) Image     Framework_ImageFromChannel(Image image, int selectedChannel);
    __declspec(dllexport) Rectangle Framework_GetImageAlphaBorder(Image image, float threshold);
    __declspec(dllexport) Color     Framework_GetImageColor(Image image, int x, int y);
    __declspec(dllexport) int       Framework_LoadImageColors(Image image, Color* outColors);
    __declspec(dllexport) int       Framework_LoadImagePalette(Image image, int maxPaletteSize, Color* outColors);

    // ==== FILE-I/O / MEMORY (raylib passthrough) — encode an in-RAM Image to bytes + release the buffer ====
    // ExportImageToMemory returns raylib's malloc'd encoded stream (*fileSize bytes); the caller marshals it
    // (Marshal.Copy) then releases it with Framework_MemFree. MemFree is raylib's real rmem export.
    __declspec(dllexport) unsigned char* Framework_ExportImageToMemory(Image image, const char* fileType, int* fileSize);
    __declspec(dllexport) void           Framework_MemFree(void* ptr);

    // ==== IMAGE MUTATORS (raylib 5.5 passthrough — Batch 3c-i) ====
    __declspec(dllexport) void Framework_ImageFormat(Image* img, int newFormat);
    __declspec(dllexport) void Framework_ImageToPOT(Image* img, unsigned char fillR, unsigned char fillG, unsigned char fillB, unsigned char fillA);
    __declspec(dllexport) void Framework_ImageCrop(Image* img, Rectangle crop);
    __declspec(dllexport) void Framework_ImageAlphaCrop(Image* img, float threshold);
    __declspec(dllexport) void Framework_ImageAlphaClear(Image* img, unsigned char r, unsigned char g, unsigned char b, unsigned char a, float threshold);
    __declspec(dllexport) void Framework_ImageAlphaMask(Image* img, Image alphaMask);
    __declspec(dllexport) void Framework_ImageAlphaPremultiply(Image* img);
    __declspec(dllexport) void Framework_ImageBlurGaussian(Image* img, int blurSize);
    __declspec(dllexport) void Framework_ImageKernelConvolution(Image* img, const float* kernel, int kernelSize);
    __declspec(dllexport) void Framework_ImageResizeNN(Image* img, int newWidth, int newHeight);
    __declspec(dllexport) void Framework_ImageResizeCanvas(Image* img, int newWidth, int newHeight, int offsetX, int offsetY, unsigned char fillR, unsigned char fillG, unsigned char fillB, unsigned char fillA);
    __declspec(dllexport) void Framework_ImageMipmaps(Image* img);
    __declspec(dllexport) void Framework_ImageDither(Image* img, int rBpp, int gBpp, int bBpp, int aBpp);
    __declspec(dllexport) void Framework_ImageFlipHorizontal(Image* img);
    __declspec(dllexport) void Framework_ImageRotate(Image* img, int degrees);
    __declspec(dllexport) void Framework_ImageRotateCW(Image* img);
    __declspec(dllexport) void Framework_ImageRotateCCW(Image* img);
    __declspec(dllexport) void Framework_ImageColorTint(Image* img, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageColorGrayscale(Image* img);
    __declspec(dllexport) void Framework_ImageColorContrast(Image* img, float contrast);
    __declspec(dllexport) void Framework_ImageColorBrightness(Image* img, int brightness);
    __declspec(dllexport) void Framework_ImageColorReplace(Image* img, unsigned char colorR, unsigned char colorG, unsigned char colorB, unsigned char colorA, unsigned char replaceR, unsigned char replaceG, unsigned char replaceB, unsigned char replaceA);

    // ==== IMAGE SOFTWARE DRAWING (raylib 5.5 passthrough — Batch 3c-ii) ====
    __declspec(dllexport) void Framework_ImageClearBackground(Image* dst, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawPixel(Image* dst, int posX, int posY, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawPixelV(Image* dst, Vector2 position, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawLine(Image* dst, int startPosX, int startPosY, int endPosX, int endPosY, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawLineV(Image* dst, Vector2 start, Vector2 end, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawLineEx(Image* dst, Vector2 start, Vector2 end, int thick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawCircle(Image* dst, int centerX, int centerY, int radius, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawCircleV(Image* dst, Vector2 center, int radius, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawCircleLines(Image* dst, int centerX, int centerY, int radius, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawCircleLinesV(Image* dst, Vector2 center, int radius, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawRectangle(Image* dst, int posX, int posY, int width, int height, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawRectangleV(Image* dst, Vector2 position, Vector2 size, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawRectangleRec(Image* dst, Rectangle rec, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawRectangleLines(Image* dst, Rectangle rec, int thick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawTriangle(Image* dst, Vector2 v1, Vector2 v2, Vector2 v3, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawTriangleEx(Image* dst, Vector2 v1, Vector2 v2, Vector2 v3, unsigned char c1R, unsigned char c1G, unsigned char c1B, unsigned char c1A, unsigned char c2R, unsigned char c2G, unsigned char c2B, unsigned char c2A, unsigned char c3R, unsigned char c3G, unsigned char c3B, unsigned char c3A);
    __declspec(dllexport) void Framework_ImageDrawTriangleLines(Image* dst, Vector2 v1, Vector2 v2, Vector2 v3, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawTriangleFan(Image* dst, Vector2* points, int pointCount, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawTriangleStrip(Image* dst, Vector2* points, int pointCount, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDraw(Image* dst, Image src, Rectangle srcRec, Rectangle dstRec, unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // ==== TEXTURE GPU ROUND-TRIPS + FONT-IMAGE (raylib 5.5 passthrough — Batch 3d) ====
    __declspec(dllexport) Texture2D Framework_LoadTextureFromImage(Image image);
    __declspec(dllexport) TextureCubemap Framework_LoadTextureCubemap(Image image, int layout);
    __declspec(dllexport) Image Framework_LoadImageFromTexture(Texture2D texture);
    __declspec(dllexport) Image Framework_LoadImageFromScreen(void);
    __declspec(dllexport) Image Framework_ImageText(const char* text, int fontSize, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) Image Framework_ImageTextEx(Font font, const char* text, float fontSize, float spacing, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawText(Image* dst, const char* text, int posX, int posY, int fontSize, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_ImageDrawTextEx(Image* dst, Font font, const char* text, Vector2 position, float fontSize, float spacing, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) Image Framework_GenImageText(int width, int height, const char* text);

    // Fonts / advanced text
    __declspec(dllexport) Font      Framework_LoadFontEx(const char* fileName, int fontSize, int* glyphs, int glyphCount);
    __declspec(dllexport) void      Framework_UnloadFont(Font font);
    __declspec(dllexport) void      Framework_DrawTextEx(Font font, const char* text, Vector2 pos, float fontSize, float spacing, unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // ==== RAW rtext PARITY — low-level font-data construction (raylib 5.5 passthrough, Batch text-fontdata) — raylib.h 100% ====
    // Closes the last 3 bindable raylib.h public fns (TextFormat stays out — variadic, unbindable). GlyphInfo/Image/Rectangle
    // already declared. LoadFontData rasterizes font-file bytes into a raylib-owned GlyphInfo* array (-> IntPtr);
    // GenImageFontAtlas packs those glyphs into a CPU Image and writes the packed Rectangle* array out through glyphRecs
    // (Rectangle** -> out IntPtr, caller-owned -> free via Framework_MemFree); UnloadFontData frees the GlyphInfo array. All CPU
    // (no GL) — the real pipeline needs font-file bytes; the empty/null paths are headless-safe.
    __declspec(dllexport) GlyphInfo* Framework_LoadFontData(const unsigned char* fileData, int dataSize, int fontSize, int* codepoints, int codepointCount, int type);
    __declspec(dllexport) Image      Framework_GenImageFontAtlas(const GlyphInfo* glyphs, Rectangle** glyphRecs, int glyphCount, int fontSize, int padding, int packMethod);
    __declspec(dllexport) void       Framework_UnloadFontData(GlyphInfo* glyphs, int glyphCount);

    // Helpers & debug
    __declspec(dllexport) Rectangle Framework_SpriteFrame(Rectangle sheetArea, int frameW, int frameH, int index, int columns);
    __declspec(dllexport) void      Framework_DrawFPS(int x, int y);
    __declspec(dllexport) void      Framework_DrawGrid(int slices, float spacing);

    // ========================================================================
    // CAMERA 2D (Managed)
    // ========================================================================
    __declspec(dllexport) void    Framework_Camera_SetPosition(float x, float y);
    __declspec(dllexport) void    Framework_Camera_SetTarget(float x, float y);
    __declspec(dllexport) void    Framework_Camera_SetRotation(float rotation);
    __declspec(dllexport) void    Framework_Camera_SetZoom(float zoom);
    __declspec(dllexport) void    Framework_Camera_SetOffset(float x, float y);
    __declspec(dllexport) Vector2 Framework_Camera_GetPosition();
    __declspec(dllexport) float   Framework_Camera_GetZoom();
    __declspec(dllexport) float   Framework_Camera_GetRotation();
    __declspec(dllexport) void    Framework_Camera_FollowEntity(int entity);
    __declspec(dllexport) void    Framework_Camera_BeginMode();
    __declspec(dllexport) void    Framework_Camera_EndMode();
    __declspec(dllexport) Vector2 Framework_Camera_ScreenToWorld(float screenX, float screenY);
    __declspec(dllexport) Vector2 Framework_Camera_WorldToScreen(float worldX, float worldY);

    // ========================================================================
    // CAMERA 2D (Enhanced)
    // ========================================================================
    // Smooth follow
    __declspec(dllexport) void  Framework_Camera_SetFollowTarget(float x, float y);
    __declspec(dllexport) void  Framework_Camera_SetFollowLerp(float lerpSpeed);  // 0-1, higher = faster
    __declspec(dllexport) float Framework_Camera_GetFollowLerp();
    __declspec(dllexport) void  Framework_Camera_SetFollowEnabled(bool enabled);
    __declspec(dllexport) bool  Framework_Camera_IsFollowEnabled();

    // Deadzone (area where target can move without camera moving)
    __declspec(dllexport) void  Framework_Camera_SetDeadzone(float width, float height);
    __declspec(dllexport) void  Framework_Camera_GetDeadzone(float* width, float* height);
    __declspec(dllexport) void  Framework_Camera_SetDeadzoneEnabled(bool enabled);
    __declspec(dllexport) bool  Framework_Camera_IsDeadzoneEnabled();

    // Look-ahead (camera leads target based on velocity)
    __declspec(dllexport) void  Framework_Camera_SetLookahead(float distance, float smoothing);
    __declspec(dllexport) void  Framework_Camera_SetLookaheadEnabled(bool enabled);
    __declspec(dllexport) void  Framework_Camera_SetLookaheadVelocity(float vx, float vy);

    // Screen shake
    __declspec(dllexport) void  Framework_Camera_Shake(float intensity, float duration);
    __declspec(dllexport) void  Framework_Camera_ShakeEx(float intensity, float duration, float frequency, float decay);
    __declspec(dllexport) void  Framework_Camera_StopShake();
    __declspec(dllexport) bool  Framework_Camera_IsShaking();
    __declspec(dllexport) float Framework_Camera_GetShakeIntensity();

    // Bounds/constraints (camera won't show beyond these world coordinates)
    __declspec(dllexport) void  Framework_Camera_SetBounds(float minX, float minY, float maxX, float maxY);
    __declspec(dllexport) void  Framework_Camera_GetBounds(float* minX, float* minY, float* maxX, float* maxY);
    __declspec(dllexport) void  Framework_Camera_SetBoundsEnabled(bool enabled);
    __declspec(dllexport) bool  Framework_Camera_IsBoundsEnabled();
    __declspec(dllexport) void  Framework_Camera_ClearBounds();

    // Zoom controls
    __declspec(dllexport) void  Framework_Camera_SetZoomLimits(float minZoom, float maxZoom);
    __declspec(dllexport) void  Framework_Camera_ZoomTo(float targetZoom, float duration);
    __declspec(dllexport) void  Framework_Camera_ZoomAt(float targetZoom, float worldX, float worldY, float duration);

    // Smooth rotation
    __declspec(dllexport) void  Framework_Camera_RotateTo(float targetRotation, float duration);

    // Pan/move
    __declspec(dllexport) void  Framework_Camera_PanTo(float worldX, float worldY, float duration);
    __declspec(dllexport) void  Framework_Camera_PanBy(float deltaX, float deltaY, float duration);
    __declspec(dllexport) bool  Framework_Camera_IsPanning();
    __declspec(dllexport) void  Framework_Camera_StopPan();

    // Flash effect (screen flash for impacts, etc.)
    __declspec(dllexport) void  Framework_Camera_Flash(unsigned char r, unsigned char g, unsigned char b, unsigned char a, float duration);
    __declspec(dllexport) bool  Framework_Camera_IsFlashing();
    __declspec(dllexport) void  Framework_Camera_DrawFlash();

    // Camera update (call each frame for smooth follow, shake, transitions)
    __declspec(dllexport) void  Framework_Camera_Update(float dt);

    // Reset camera to defaults
    __declspec(dllexport) void  Framework_Camera_Reset();

    // ========================================================================
    // AUDIO
    // ========================================================================
    __declspec(dllexport) bool  Framework_InitAudio();
    __declspec(dllexport) void  Framework_CloseAudio();
    __declspec(dllexport) void  Framework_SetMasterVolume(float volume);
    __declspec(dllexport) float Framework_GetMasterVolume();
    __declspec(dllexport) void  Framework_PauseAllAudio();
    __declspec(dllexport) void  Framework_ResumeAllAudio();

    // ==== RAW RAUDIO PARITY — device + Wave (raylib 5.5 passthrough, Batch audio-A1) ====
    // Coexists with the custom Framework_Audio_*/…H layer above. SetMasterVolume/GetMasterVolume already bound.
    __declspec(dllexport) void   Framework_InitAudioDevice();
    __declspec(dllexport) void   Framework_CloseAudioDevice();
    __declspec(dllexport) bool   Framework_IsAudioDeviceReady();
    __declspec(dllexport) Wave   Framework_LoadWave(const char* fileName);
    __declspec(dllexport) Wave   Framework_LoadWaveFromMemory(const char* fileType, const unsigned char* fileData, int dataSize);
    __declspec(dllexport) bool   Framework_IsWaveValid(Wave wave);
    __declspec(dllexport) void   Framework_UnloadWave(Wave wave);
    __declspec(dllexport) bool   Framework_ExportWave(Wave wave, const char* fileName);
    __declspec(dllexport) bool   Framework_ExportWaveAsCode(Wave wave, const char* fileName);
    __declspec(dllexport) Wave   Framework_WaveCopy(Wave wave);
    __declspec(dllexport) void   Framework_WaveCrop(Wave* wave, int initFrame, int finalFrame);
    __declspec(dllexport) void   Framework_WaveFormat(Wave* wave, int sampleRate, int sampleSize, int channels);
    __declspec(dllexport) float* Framework_LoadWaveSamples(Wave wave);
    __declspec(dllexport) void   Framework_UnloadWaveSamples(float* samples);

    // ==== RAW RAUDIO PARITY — Sound (raylib 5.5 passthrough, Batch audio-A2) ====
    // Raw raylib Sound API (struct BY VALUE); coexists with the handle-based Framework_*SoundH layer below.
    __declspec(dllexport) Sound Framework_LoadSound(const char* fileName);
    __declspec(dllexport) Sound Framework_LoadSoundFromWave(Wave wave);
    __declspec(dllexport) Sound Framework_LoadSoundAlias(Sound source);
    __declspec(dllexport) bool  Framework_IsSoundValid(Sound sound);
    __declspec(dllexport) void  Framework_UpdateSound(Sound sound, const void* data, int sampleCount);
    __declspec(dllexport) void  Framework_UnloadSound(Sound sound);
    __declspec(dllexport) void  Framework_UnloadSoundAlias(Sound alias);
    __declspec(dllexport) void  Framework_PlaySound(Sound sound);
    __declspec(dllexport) void  Framework_StopSound(Sound sound);
    __declspec(dllexport) void  Framework_PauseSound(Sound sound);
    __declspec(dllexport) void  Framework_ResumeSound(Sound sound);
    __declspec(dllexport) bool  Framework_IsSoundPlaying(Sound sound);
    __declspec(dllexport) void  Framework_SetSoundVolume(Sound sound, float volume);
    __declspec(dllexport) void  Framework_SetSoundPitch(Sound sound, float pitch);
    __declspec(dllexport) void  Framework_SetSoundPan(Sound sound, float pan);

    // ==== RAW RAUDIO PARITY — Music (raylib 5.5 passthrough, Batch audio-A3) ====
    // Raw raylib Music streaming API (struct BY VALUE); coexists with the handle-based Framework_*MusicH layer below.
    // raylib's names carry a "Stream" suffix (LoadMusicStream/PlayMusicStream/StopMusicStream), so they do NOT collide
    // with the un-suffixed handle-based convenience helpers — no EntryPoint aliasing is needed on the wrapper side.
    __declspec(dllexport) Music Framework_LoadMusicStream(const char* fileName);
    __declspec(dllexport) Music Framework_LoadMusicStreamFromMemory(const char* fileType, const unsigned char* data, int dataSize);
    __declspec(dllexport) bool  Framework_IsMusicValid(Music music);
    __declspec(dllexport) void  Framework_UnloadMusicStream(Music music);
    __declspec(dllexport) void  Framework_PlayMusicStream(Music music);
    __declspec(dllexport) bool  Framework_IsMusicStreamPlaying(Music music);
    __declspec(dllexport) void  Framework_UpdateMusicStream(Music music);
    __declspec(dllexport) void  Framework_StopMusicStream(Music music);
    __declspec(dllexport) void  Framework_PauseMusicStream(Music music);
    __declspec(dllexport) void  Framework_ResumeMusicStream(Music music);
    __declspec(dllexport) void  Framework_SeekMusicStream(Music music, float position);
    __declspec(dllexport) void  Framework_SetMusicVolume(Music music, float volume);
    __declspec(dllexport) void  Framework_SetMusicPitch(Music music, float pitch);
    __declspec(dllexport) void  Framework_SetMusicPan(Music music, float pan);
    __declspec(dllexport) float Framework_GetMusicTimeLength(Music music);
    __declspec(dllexport) float Framework_GetMusicTimePlayed(Music music);

    // ==== RAW RAUDIO PARITY — AudioStream (raylib 5.5 passthrough, Batch audio-A4) ====
    // Raw raylib low-level AudioStream API (struct BY VALUE); reuses the AudioStream struct defined in A2. None of
    // these names are squatted — all bind plain. The 5 AudioCallback fn-pointer fns (SetAudioStreamCallback,
    // Attach/DetachAudioStreamProcessor, Attach/DetachAudioMixedProcessor) are DEFERRED to a dedicated callbacks batch.
    __declspec(dllexport) AudioStream Framework_LoadAudioStream(unsigned int sampleRate, unsigned int sampleSize, unsigned int channels);
    __declspec(dllexport) bool Framework_IsAudioStreamValid(AudioStream stream);
    __declspec(dllexport) void Framework_UnloadAudioStream(AudioStream stream);
    __declspec(dllexport) void Framework_UpdateAudioStream(AudioStream stream, const void* data, int frameCount);
    __declspec(dllexport) bool Framework_IsAudioStreamProcessed(AudioStream stream);
    __declspec(dllexport) void Framework_PlayAudioStream(AudioStream stream);
    __declspec(dllexport) void Framework_PauseAudioStream(AudioStream stream);
    __declspec(dllexport) void Framework_ResumeAudioStream(AudioStream stream);
    __declspec(dllexport) bool Framework_IsAudioStreamPlaying(AudioStream stream);
    __declspec(dllexport) void Framework_StopAudioStream(AudioStream stream);
    __declspec(dllexport) void Framework_SetAudioStreamVolume(AudioStream stream, float volume);
    __declspec(dllexport) void Framework_SetAudioStreamPitch(AudioStream stream, float pitch);
    __declspec(dllexport) void Framework_SetAudioStreamPan(AudioStream stream, float pan);
    __declspec(dllexport) void Framework_SetAudioStreamBufferSizeDefault(int size);

    // ==== RAW RCORE PARITY — Screen-space / camera math (raylib 5.5 passthrough, Batch core-C5) ====
    // Pure-math ray/projection/view-matrix helpers (structs BY VALUE). The *Ex/*2D/*Matrix* variants need no window or
    // GL context (explicit width/height or camera-only), so they are fully headless; the two non-Ex variants read the
    // current screen size internally. raylib's `Camera` is a typedef of Camera3D; the wrapper marshals it as Camera3D.
    __declspec(dllexport) Ray     Framework_GetScreenToWorldRay(Vector2 position, Camera camera);
    __declspec(dllexport) Ray     Framework_GetScreenToWorldRayEx(Vector2 position, Camera camera, int width, int height);
    __declspec(dllexport) Vector2 Framework_GetWorldToScreen(Vector3 position, Camera camera);
    __declspec(dllexport) Vector2 Framework_GetWorldToScreenEx(Vector3 position, Camera camera, int width, int height);
    __declspec(dllexport) Vector2 Framework_GetWorldToScreen2D(Vector2 position, Camera2D camera);
    __declspec(dllexport) Vector2 Framework_GetScreenToWorld2D(Vector2 position, Camera2D camera);
    __declspec(dllexport) Matrix  Framework_GetCameraMatrix(Camera camera);
    __declspec(dllexport) Matrix  Framework_GetCameraMatrix2D(Camera2D camera);

    // ==== RAW RCORE PARITY — Compression / Encoding (raylib 5.5 passthrough, Batch core-C10) ====
    // DEFLATE + Base64 helpers hand back a raylib-malloc'd buffer plus its length via int*; the caller copies it out
    // (Marshal.Copy) then releases it with Framework_MemFree (raylib's rmem allocator — a mismatched free is UB).
    // ComputeCRC32 returns the hash value directly; ComputeMD5/ComputeSHA1 return a pointer to a STATIC internal
    // buffer (int[4] / int[5]) — read the 16 / 20 bytes out, do NOT free them.
    __declspec(dllexport) unsigned char* Framework_CompressData(const unsigned char* data, int dataSize, int* compDataSize);
    __declspec(dllexport) unsigned char* Framework_DecompressData(const unsigned char* compData, int compDataSize, int* dataSize);
    __declspec(dllexport) char*          Framework_EncodeDataBase64(const unsigned char* data, int dataSize, int* outputSize);
    __declspec(dllexport) unsigned char* Framework_DecodeDataBase64(const unsigned char* data, int* outputSize);
    __declspec(dllexport) unsigned int   Framework_ComputeCRC32(unsigned char* data, int dataSize);
    __declspec(dllexport) unsigned int*  Framework_ComputeMD5(unsigned char* data, int dataSize);
    __declspec(dllexport) unsigned int*  Framework_ComputeSHA1(unsigned char* data, int dataSize);

    // ==== RAW RCORE PARITY — File data I/O (raylib 5.5 passthrough, Batch core-C7) ====
    // LoadFileData/LoadFileText return a raylib-malloc'd buffer; release it with the MATCHING Framework_UnloadFileData/
    // Framework_UnloadFileText (raylib frees via its own rmem allocator — the caller must not free it any other way).
    // SaveFileData/SaveFileText/ExportDataAsCode return bool (success). All headless — plain file I/O, no window or GL.
    __declspec(dllexport) unsigned char* Framework_LoadFileData(const char* fileName, int* dataSize);
    __declspec(dllexport) void           Framework_UnloadFileData(unsigned char* data);
    __declspec(dllexport) bool           Framework_SaveFileData(const char* fileName, void* data, int dataSize);
    __declspec(dllexport) bool           Framework_ExportDataAsCode(const unsigned char* data, int dataSize, const char* fileName);
    __declspec(dllexport) char*          Framework_LoadFileText(const char* fileName);
    __declspec(dllexport) void           Framework_UnloadFileText(char* text);
    __declspec(dllexport) bool           Framework_SaveFileText(const char* fileName, char* text);

    // ==== RAW RCORE PARITY — File-system path queries (raylib 5.5 passthrough, Batch core-C8) ====
    // Pure path/existence helpers — all headless. const char* returns: the caller PtrToStringAnsi's immediately and
    // never frees them. Most point at raylib's OWN static buffer; ⛔ GetFileName/GetFileExtension raylib-return a pointer
    // INTO the input (dangles across P/Invoke input-marshaling), so the .cpp forwarder copies those into an engine
    // static buffer to keep them valid (see framework.cpp). bool returns are I1.
    __declspec(dllexport) bool        Framework_FileExists(const char* fileName);
    __declspec(dllexport) bool        Framework_DirectoryExists(const char* dirPath);
    __declspec(dllexport) bool        Framework_IsFileExtension(const char* fileName, const char* ext);
    __declspec(dllexport) int         Framework_GetFileLength(const char* fileName);
    __declspec(dllexport) const char* Framework_GetFileExtension(const char* fileName);
    __declspec(dllexport) const char* Framework_GetFileName(const char* filePath);
    __declspec(dllexport) const char* Framework_GetFileNameWithoutExt(const char* filePath);
    __declspec(dllexport) const char* Framework_GetDirectoryPath(const char* filePath);
    __declspec(dllexport) const char* Framework_GetPrevDirectoryPath(const char* dirPath);
    __declspec(dllexport) const char* Framework_GetWorkingDirectory(void);
    __declspec(dllexport) const char* Framework_GetApplicationDirectory(void);
    __declspec(dllexport) int         Framework_MakeDirectory(const char* dirPath);
    __declspec(dllexport) bool        Framework_ChangeDirectory(const char* dir);
    __declspec(dllexport) bool        Framework_IsPathFile(const char* path);
    __declspec(dllexport) bool        Framework_IsFileNameValid(const char* fileName);

    // ==== RAW RCORE PARITY — Window state & control (raylib 5.5 passthrough, Batch core-C1) ====
    // Raw raylib window lifecycle + state/flag control, COEXISTING with the engine's own MANAGED lifecycle
    // (Framework_Initialize/Framework_ShouldClose/Framework_Shutdown, which also wire up the camera/timing/ECS). A raw
    // consumer that drives raylib directly uses these; ⛔ do NOT mix the two window paths in one process. Device-dependent
    // (a real GL window must exist for the setters/state to mean anything). Signatures marshal trivially: void/bool/int,
    // unsigned-int flags, a float opacity. SetWindowIcon takes an Image BY VALUE; SetWindowIcons takes a pointer to an
    // Image[] plus a count. GetWindowHandle returns the native OS window handle as void* (IntPtr on the managed side).
    // NOTE: ToggleFullscreen / ToggleBorderlessWindowed / SetWindowSize / SetWindowMinSize / SetWindowTitle are already
    // exported by the engine's window-utilities block — they are intentionally NOT re-declared here.
    __declspec(dllexport) void  Framework_InitWindow(int width, int height, const char* title);
    __declspec(dllexport) void  Framework_CloseWindow(void);
    __declspec(dllexport) bool  Framework_WindowShouldClose(void);
    __declspec(dllexport) bool  Framework_IsWindowReady(void);
    __declspec(dllexport) bool  Framework_IsWindowFullscreen(void);
    __declspec(dllexport) bool  Framework_IsWindowHidden(void);
    __declspec(dllexport) bool  Framework_IsWindowMinimized(void);
    __declspec(dllexport) bool  Framework_IsWindowMaximized(void);
    __declspec(dllexport) bool  Framework_IsWindowFocused(void);
    __declspec(dllexport) bool  Framework_IsWindowResized(void);
    __declspec(dllexport) bool  Framework_IsWindowState(unsigned int flag);
    __declspec(dllexport) void  Framework_SetWindowState(unsigned int flags);
    __declspec(dllexport) void  Framework_ClearWindowState(unsigned int flags);
    __declspec(dllexport) void  Framework_MaximizeWindow(void);
    __declspec(dllexport) void  Framework_MinimizeWindow(void);
    __declspec(dllexport) void  Framework_RestoreWindow(void);
    __declspec(dllexport) void  Framework_SetWindowIcon(Image image);
    __declspec(dllexport) void  Framework_SetWindowIcons(Image* images, int count);
    __declspec(dllexport) void  Framework_SetWindowPosition(int x, int y);
    __declspec(dllexport) void  Framework_SetWindowMonitor(int monitor);
    __declspec(dllexport) void  Framework_SetWindowMaxSize(int width, int height);
    __declspec(dllexport) void  Framework_SetWindowOpacity(float opacity);
    __declspec(dllexport) void  Framework_SetWindowFocused(void);
    __declspec(dllexport) void* Framework_GetWindowHandle(void);

    // ==== RAW RCORE PARITY — Window/monitor query & clipboard (raylib 5.5 passthrough, Batch core-C2) ====
    // Thin 1:1 forwarders for raylib's screen/render/monitor query getters and clipboard access. GetScreenWidth/Height,
    // GetMonitorWidth/Height/Count/RefreshRate and GetCurrentMonitor are already exported (managed monitor section) and
    // are NOT re-declared here. Vector2/Image returns come back by value; const char* returns are raw pointers into
    // raylib-owned memory (the wrapper copies via PtrToStringAnsi); SetClipboardText takes a const char* (Ansi).
    __declspec(dllexport) int         Framework_GetRenderWidth(void);
    __declspec(dllexport) int         Framework_GetRenderHeight(void);
    __declspec(dllexport) Vector2     Framework_GetMonitorPosition(int monitor);
    __declspec(dllexport) int         Framework_GetMonitorPhysicalWidth(int monitor);
    __declspec(dllexport) int         Framework_GetMonitorPhysicalHeight(int monitor);
    __declspec(dllexport) Vector2     Framework_GetWindowPosition(void);
    __declspec(dllexport) Vector2     Framework_GetWindowScaleDPI(void);
    __declspec(dllexport) const char* Framework_GetMonitorName(int monitor);
    __declspec(dllexport) void        Framework_SetClipboardText(const char* text);
    __declspec(dllexport) const char* Framework_GetClipboardText(void);
    __declspec(dllexport) Image       Framework_GetClipboardImage(void);
    __declspec(dllexport) void        Framework_EnableEventWaiting(void);
    __declspec(dllexport) void        Framework_DisableEventWaiting(void);

    // ==== RAW RCORE PARITY — Timing/frame + Random + Misc + input stragglers (raylib 5.5 passthrough, Batch core-C6) ====
    // Thin 1:1 forwarders. SetTargetFPS/GetFrameTime/GetTime/GetFPS/TakeScreenshot/MemFree are already exported elsewhere
    // and are NOT re-declared here. TraceLog is variadic in raylib; it is bound as a FIXED 2-arg forwarder that routes the
    // caller's text through a "%s" format (TraceLog(level,"%s",text)) — dodging cross-P/Invoke varargs AND avoiding
    // format-string injection from user text. LoadRandomSequence returns a raylib-heap int* that MUST be freed with
    // UnloadRandomSequence; MemAlloc/MemRealloc return raylib-heap void* freed with MemFree. The 2 input stragglers
    // (SetGamepadVibration, GetTouchPosition) are the only rcore input-section functions the engine did not already bind.
    __declspec(dllexport) void    Framework_SwapScreenBuffer(void);
    __declspec(dllexport) void    Framework_PollInputEvents(void);
    __declspec(dllexport) void    Framework_WaitTime(double seconds);
    __declspec(dllexport) void    Framework_SetRandomSeed(unsigned int seed);
    __declspec(dllexport) int     Framework_GetRandomValue(int min, int max);
    __declspec(dllexport) int*    Framework_LoadRandomSequence(unsigned int count, int min, int max);
    __declspec(dllexport) void    Framework_UnloadRandomSequence(int* sequence);
    __declspec(dllexport) void    Framework_SetConfigFlags(unsigned int flags);
    __declspec(dllexport) void    Framework_OpenURL(const char* url);
    __declspec(dllexport) void    Framework_TraceLog(int logLevel, const char* text);
    __declspec(dllexport) void    Framework_SetTraceLogLevel(int logLevel);
    __declspec(dllexport) void*   Framework_MemAlloc(unsigned int size);
    __declspec(dllexport) void*   Framework_MemRealloc(void* ptr, unsigned int size);
    __declspec(dllexport) void    Framework_SetGamepadVibration(int gamepad, float leftMotor, float rightMotor, float duration);
    __declspec(dllexport) Vector2 Framework_GetTouchPosition(int index);

    // ==== RAW RCORE PARITY — Directory listing & dropped files (raylib 5.5 passthrough, Batch core-C9) ====
    // FilePathList { unsigned int capacity; unsigned int count; char** paths } is returned BY VALUE and passed BY VALUE to
    // its matching Unload. LoadDirectoryFiles(Ex) allocate a fresh list (free with UnloadDirectoryFiles); LoadDroppedFiles
    // aliases the window's internal drop buffer (free/clear with UnloadDroppedFiles). GetFileModTime returns C `long`
    // (32-bit on Win64) — the wrapper binds it As Integer. Dropped-file queries need a window; directory listing does not.
    __declspec(dllexport) FilePathList Framework_LoadDirectoryFiles(const char* dirPath);
    __declspec(dllexport) FilePathList Framework_LoadDirectoryFilesEx(const char* basePath, const char* filter, bool scanSubdirs);
    __declspec(dllexport) void         Framework_UnloadDirectoryFiles(FilePathList files);
    __declspec(dllexport) bool         Framework_IsFileDropped(void);
    __declspec(dllexport) FilePathList Framework_LoadDroppedFiles(void);
    __declspec(dllexport) void         Framework_UnloadDroppedFiles(FilePathList files);
    __declspec(dllexport) long         Framework_GetFileModTime(const char* fileName);

    // ==== RAW RCORE PARITY — Shader management (raylib 5.5 passthrough, Batch core-C4) ====
    // Raw raylib shader API. Shader { unsigned int id; int* locs } is returned/passed BY VALUE (the wrapper's Utiliy.Shader
    // is {Integer id; IntPtr locs} = 16 bytes on x64). SetShaderValue(V) take a const void* (IntPtr) + a uniformType enum
    // (ShaderUniformDataType); SetShaderValueMatrix takes Matrix by value, SetShaderValueTexture Texture2D by value.
    // NOTE: GetShaderLocation + UnloadShader are already exported above (raw passthroughs) — not repeated here.
    // Loading/using shaders needs an OpenGL context (a window); the wrapper correctness tests run under [Integration].
    __declspec(dllexport) Shader Framework_LoadShader(const char* vsFileName, const char* fsFileName);
    __declspec(dllexport) Shader Framework_LoadShaderFromMemory(const char* vsCode, const char* fsCode);
    __declspec(dllexport) bool   Framework_IsShaderValid(Shader shader);
    __declspec(dllexport) int    Framework_GetShaderLocationAttrib(Shader shader, const char* attribName);
    __declspec(dllexport) void   Framework_SetShaderValue(Shader shader, int locIndex, const void* value, int uniformType);
    __declspec(dllexport) void   Framework_SetShaderValueV(Shader shader, int locIndex, const void* value, int uniformType, int count);
    __declspec(dllexport) void   Framework_SetShaderValueMatrix(Shader shader, int locIndex, Matrix mat);
    __declspec(dllexport) void   Framework_SetShaderValueTexture(Shader shader, int locIndex, Texture2D texture);

    // ==== RAW RCORE PARITY — Drawing modes & VR simulator (raylib 5.5 passthrough, Batch core-C3) ====
    // The remaining raw drawing-mode + VR functions (BeginMode2D/EndMode2D, BeginTextureMode/EndTextureMode,
    // BeginShaderMode/EndShaderMode are already exported above). BeginMode3D takes Camera3D BY VALUE; BeginBlendMode/
    // BeginScissorMode take ints. The VR half uses two structs with NESTED FIXED-SIZE ARRAYS: VrDeviceInfo (2 int + 5 float
    // + float[4] + float[4] = 60 B) is passed BY VALUE to LoadVrStereoConfig, which RETURNS VrStereoConfig BY VALUE
    // (Matrix[2] + Matrix[2] + 6x float[2] = 304 B). BeginVrStereoMode + UnloadVrStereoConfig take VrStereoConfig by value.
    // LoadVrStereoConfig is pure CPU math (raylib zeroes the config when no GL context is active); the Begin*Mode calls
    // need a live context. Structs mirrored in RaylibWrapper/Utiliy.vb with <MarshalAs(ByValArray, SizeConst)>.
    __declspec(dllexport) void            Framework_BeginMode3D(Camera3D camera);
    __declspec(dllexport) void            Framework_EndMode3D();
    __declspec(dllexport) void            Framework_BeginBlendMode(int mode);
    __declspec(dllexport) void            Framework_EndBlendMode();
    __declspec(dllexport) void            Framework_BeginScissorMode(int x, int y, int width, int height);
    __declspec(dllexport) void            Framework_EndScissorMode();
    __declspec(dllexport) void            Framework_BeginVrStereoMode(VrStereoConfig config);
    __declspec(dllexport) void            Framework_EndVrStereoMode();
    __declspec(dllexport) VrStereoConfig  Framework_LoadVrStereoConfig(VrDeviceInfo device);
    __declspec(dllexport) void            Framework_UnloadVrStereoConfig(VrStereoConfig config);

    // ==== RAW RCORE PARITY — Automation events (raylib 5.5 passthrough, Batch core-C11) ====
    // AutomationEvent { uint frame; uint type; int params[4] } = 24 B, passed BY VALUE to PlayAutomationEvent (the int[4] is
    // a nested fixed-size array -> <ByValArray SizeConst:=4> in the wrapper). AutomationEventList { uint capacity; uint
    // count; AutomationEvent* events } = 16 B (blittable), RETURNED BY VALUE by LoadAutomationEventList and passed BY VALUE
    // to Unload/Export. SetAutomationEventList takes a POINTER — raylib RETAINS it while recording, so the wrapper binds it
    // as IntPtr and the caller owns the lifetime. LoadAutomationEventList(NULL) allocates an empty list (capacity =
    // MAX_AUTOMATION_EVENTS), freed by UnloadAutomationEventList. List mgmt + export are CPU-only (headless); the record/
    // replay cycle interacts with the input/frame system.
    __declspec(dllexport) AutomationEventList Framework_LoadAutomationEventList(const char* fileName);
    __declspec(dllexport) void                Framework_UnloadAutomationEventList(AutomationEventList list);
    __declspec(dllexport) bool                Framework_ExportAutomationEventList(AutomationEventList list, const char* fileName);
    __declspec(dllexport) void                Framework_SetAutomationEventList(AutomationEventList* list);
    __declspec(dllexport) void                Framework_SetAutomationEventBaseFrame(int frame);
    __declspec(dllexport) void                Framework_StartAutomationEventRecording();
    __declspec(dllexport) void                Framework_StopAutomationEventRecording();
    __declspec(dllexport) void                Framework_PlayAutomationEvent(AutomationEvent event);

    // ==== RAW rcore/raudio PARITY — Callbacks (deferred fn-pointers, Batch callbacks) ====
    // The 10 raylib function-pointer setters (5 rcore SetXxxCallback + 5 raudio AudioCallback). Each takes a raylib callback
    // typedef (from raylib.h); the wrapper passes a marshaled managed delegate (<UnmanagedFunctionPointer(Cdecl)>). raylib
    // RETAINS the callback pointer, so the managed caller must keep the delegate alive (GC-pinning) for as long as raylib may
    // invoke it — same lifetime discipline as SetAutomationEventList (C11). TraceLogCallback's 3rd arg is a va_list (on Win64
    // an opaque pointer). The 3 audio-stream fns take AudioStream by value.
    __declspec(dllexport) void Framework_SetTraceLogCallback(TraceLogCallback callback);
    __declspec(dllexport) void Framework_SetLoadFileDataCallback(LoadFileDataCallback callback);
    __declspec(dllexport) void Framework_SetSaveFileDataCallback(SaveFileDataCallback callback);
    __declspec(dllexport) void Framework_SetLoadFileTextCallback(LoadFileTextCallback callback);
    __declspec(dllexport) void Framework_SetSaveFileTextCallback(SaveFileTextCallback callback);
    __declspec(dllexport) void Framework_SetAudioStreamCallback(AudioStream stream, AudioCallback callback);
    __declspec(dllexport) void Framework_AttachAudioStreamProcessor(AudioStream stream, AudioCallback processor);
    __declspec(dllexport) void Framework_DetachAudioStreamProcessor(AudioStream stream, AudioCallback processor);
    __declspec(dllexport) void Framework_AttachAudioMixedProcessor(AudioCallback processor);
    __declspec(dllexport) void Framework_DetachAudioMixedProcessor(AudioCallback processor);

    // ==== RAW rgestures PARITY — Gestures & touch handling (raylib 5.5 passthrough, Batch rgestures) ====
    // The 8 rgestures functions. State lives in raylib's static GESTURES struct (updated by PollInputEvents under a window);
    // the getters are pure reads (no GL), so headless they return zero/default. flags/gesture are bit-flag uints;
    // GetGestureDragVector/GetGesturePinchVector return Vector2 BY VALUE.
    __declspec(dllexport) void    Framework_SetGesturesEnabled(unsigned int flags);
    __declspec(dllexport) bool    Framework_IsGestureDetected(unsigned int gesture);
    __declspec(dllexport) int     Framework_GetGestureDetected(void);
    __declspec(dllexport) float   Framework_GetGestureHoldDuration(void);
    __declspec(dllexport) Vector2 Framework_GetGestureDragVector(void);
    __declspec(dllexport) float   Framework_GetGestureDragAngle(void);
    __declspec(dllexport) Vector2 Framework_GetGesturePinchVector(void);
    __declspec(dllexport) float   Framework_GetGesturePinchAngle(void);

    // ==== RAW rcamera PARITY — Camera system update (raylib 5.5 passthrough, Batch rcamera) ====
    // raylib's `Camera` is a typedef of Camera3D; both take a Camera* the function MUTATES IN PLACE (bind ByRef Camera3D
    // on the wrapper side). UpdateCamera reads input for the built-in modes (a no-op headless / in CAMERA_CUSTOM);
    // UpdateCameraPro applies the movement/rotation/zoom args directly via raymath — no input, no GL — so it is fully
    // deterministic headless. movement/rotation are Vector3 BY VALUE, zoom is a float.
    __declspec(dllexport) void Framework_UpdateCamera(Camera3D* camera, int mode);
    __declspec(dllexport) void Framework_UpdateCameraPro(Camera3D* camera, Vector3 movement, Vector3 rotation, float zoom);

    // ==== RAW rmodels PARITY — 3D collision detection (raylib 5.5 passthrough, Batch models-collision) ====
    // The geometric collision half of rmodels: pure raymath (no GL, no device, no static state) so every one is
    // deterministic headless. BoundingBox {Vector3 min, Vector3 max} and RayCollision {bool hit; float distance; Vector3
    // point; Vector3 normal} are new structs, passed/returned BY VALUE. GetRayCollisionMesh is DEFERRED to the mesh
    // sub-batch (it needs the big Mesh struct). Everything here uses only Vector3/Ray/BoundingBox/RayCollision.
    __declspec(dllexport) bool         Framework_CheckCollisionSpheres(Vector3 center1, float radius1, Vector3 center2, float radius2);
    __declspec(dllexport) bool         Framework_CheckCollisionBoxes(BoundingBox box1, BoundingBox box2);
    __declspec(dllexport) bool         Framework_CheckCollisionBoxSphere(BoundingBox box, Vector3 center, float radius);
    __declspec(dllexport) RayCollision Framework_GetRayCollisionSphere(Ray ray, Vector3 center, float radius);
    __declspec(dllexport) RayCollision Framework_GetRayCollisionBox(Ray ray, BoundingBox box);
    __declspec(dllexport) RayCollision Framework_GetRayCollisionTriangle(Ray ray, Vector3 p1, Vector3 p2, Vector3 p3);
    __declspec(dllexport) RayCollision Framework_GetRayCollisionQuad(Ray ray, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 p4);

    // ==== RAW rmodels PARITY — Basic 3D shapes drawing (raylib 5.5 passthrough, Batch models-shapes) ====
    // The basic-3d-shapes half of rmodels: 20 immediate-mode 3D primitive draws (DrawGrid already exported above).
    // Color is expanded to r,g,b,a bytes (the 2D-shapes-batch convention) and reconstructed as Color{r,g,b,a} in the
    // forwarder; Vector3/Vector2/Ray by value; DrawTriangleStrip3D takes a const Vector3* array. These DRAW via rlgl, so
    // they require a live GL context (correctness = Integration; the parity guard is headless).
    __declspec(dllexport) void Framework_DrawLine3D(Vector3 startPos, Vector3 endPos, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawPoint3D(Vector3 position, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawCircle3D(Vector3 center, float radius, Vector3 rotationAxis, float rotationAngle, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawTriangle3D(Vector3 v1, Vector3 v2, Vector3 v3, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawTriangleStrip3D(const Vector3* points, int pointCount, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawCube(Vector3 position, float width, float height, float length, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawCubeV(Vector3 position, Vector3 size, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawCubeWires(Vector3 position, float width, float height, float length, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawCubeWiresV(Vector3 position, Vector3 size, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawSphere(Vector3 centerPos, float radius, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawSphereEx(Vector3 centerPos, float radius, int rings, int slices, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawSphereWires(Vector3 centerPos, float radius, int rings, int slices, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawCylinder(Vector3 position, float radiusTop, float radiusBottom, float height, int slices, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawCylinderEx(Vector3 startPos, Vector3 endPos, float startRadius, float endRadius, int sides, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawCylinderWires(Vector3 position, float radiusTop, float radiusBottom, float height, int slices, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawCylinderWiresEx(Vector3 startPos, Vector3 endPos, float startRadius, float endRadius, int sides, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawCapsule(Vector3 startPos, Vector3 endPos, float radius, int slices, int rings, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawCapsuleWires(Vector3 startPos, Vector3 endPos, float radius, int slices, int rings, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawPlane(Vector3 centerPos, Vector2 size, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawRay(Ray ray, unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // ==== RAW rmodels PARITY — Mesh generation & management (raylib 5.5 passthrough, Batch models-mesh) ====
    // The mesh half of rmodels: 11 GenMesh* generators (return Mesh by value; they call UploadMesh internally, so they need
    // a live GL context), 7 mesh-management fns, and GetRayCollisionMesh (deferred here from the collision batch — it needs
    // the Mesh struct). Mesh is a big blittable struct (2 int counts + array pointers + GL ids); passed/returned BY VALUE,
    // mutated in place via Mesh* for UploadMesh/GenMeshTangents. GetMeshBoundingBox and GetRayCollisionMesh are pure math
    // (headless). DrawMesh/DrawMeshInstanced are DEFERRED to the materials batch (they take a Material by value — the only
    // two mesh fns that need it). All 1:1 raylib passthroughs.
    __declspec(dllexport) Mesh Framework_GenMeshPoly(int sides, float radius);
    __declspec(dllexport) Mesh Framework_GenMeshPlane(float width, float length, int resX, int resZ);
    __declspec(dllexport) Mesh Framework_GenMeshCube(float width, float height, float length);
    __declspec(dllexport) Mesh Framework_GenMeshSphere(float radius, int rings, int slices);
    __declspec(dllexport) Mesh Framework_GenMeshHemiSphere(float radius, int rings, int slices);
    __declspec(dllexport) Mesh Framework_GenMeshCylinder(float radius, float height, int slices);
    __declspec(dllexport) Mesh Framework_GenMeshCone(float radius, float height, int slices);
    __declspec(dllexport) Mesh Framework_GenMeshTorus(float radius, float size, int radSeg, int sides);
    __declspec(dllexport) Mesh Framework_GenMeshKnot(float radius, float size, int radSeg, int sides);
    __declspec(dllexport) Mesh Framework_GenMeshHeightmap(Image heightmap, Vector3 size);
    __declspec(dllexport) Mesh Framework_GenMeshCubicmap(Image cubicmap, Vector3 cubeSize);
    __declspec(dllexport) void Framework_UploadMesh(Mesh* mesh, bool dynamic);
    __declspec(dllexport) void Framework_UpdateMeshBuffer(Mesh mesh, int index, const void* data, int dataSize, int offset);
    __declspec(dllexport) void Framework_UnloadMesh(Mesh mesh);
    __declspec(dllexport) BoundingBox Framework_GetMeshBoundingBox(Mesh mesh);
    __declspec(dllexport) void Framework_GenMeshTangents(Mesh* mesh);
    __declspec(dllexport) bool Framework_ExportMesh(Mesh mesh, const char* fileName);
    __declspec(dllexport) bool Framework_ExportMeshAsCode(Mesh mesh, const char* fileName);
    __declspec(dllexport) RayCollision Framework_GetRayCollisionMesh(Ray ray, Mesh mesh, Matrix transform);

    // ==== RAW rmodels PARITY — Model loading & drawing (raylib 5.5 passthrough, Batch models-model) ====
    // 5 model-management fns + 10 model/billboard draws. New struct Model (embedded Matrix + int counts + raylib-owned
    // pointers as IntPtr); passed/returned BY VALUE (LoadModel/LoadModelFromMesh return it via hidden-sret). Color -> r,g,b,a
    // bytes reconstructed as Color{r,g,b,a} in the forwarder (the models-draw convention); Camera/Texture2D/Rectangle/
    // Vector3/Vector2 by value. ⚠ IsModelValid derefs model.meshes[i] for meshCount iterations with NO null-guard (raylib 5.5)
    // → any meshCount>0 with a null/garbage meshes ptr access-violates, so only an empty/zeroed model validates headlessly; a
    // real check needs a GPU-loaded model. GetModelBoundingBox also walks the meshes; LoadModel/LoadModelFromMesh + the draws
    // need a live GL context (correctness = Integration).
    __declspec(dllexport) Model Framework_LoadModel(const char* fileName);
    __declspec(dllexport) Model Framework_LoadModelFromMesh(Mesh mesh);
    __declspec(dllexport) bool Framework_IsModelValid(Model model);
    __declspec(dllexport) void Framework_UnloadModel(Model model);
    __declspec(dllexport) BoundingBox Framework_GetModelBoundingBox(Model model);
    __declspec(dllexport) void Framework_DrawModel(Model model, Vector3 position, float scale, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawModelEx(Model model, Vector3 position, Vector3 rotationAxis, float rotationAngle, Vector3 scale, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawModelWires(Model model, Vector3 position, float scale, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawModelWiresEx(Model model, Vector3 position, Vector3 rotationAxis, float rotationAngle, Vector3 scale, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawModelPoints(Model model, Vector3 position, float scale, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawModelPointsEx(Model model, Vector3 position, Vector3 rotationAxis, float rotationAngle, Vector3 scale, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawBoundingBox(BoundingBox box, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawBillboard(Camera camera, Texture2D texture, Vector3 position, float scale, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawBillboardRec(Camera camera, Texture2D texture, Rectangle source, Vector3 position, Vector2 size, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawBillboardPro(Camera camera, Texture2D texture, Rectangle source, Vector3 position, Vector3 up, Vector2 size, Vector2 origin, float rotation, unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // ==== RAW rmodels PARITY — Materials + material-drawn meshes (raylib 5.5 passthrough, Batch models-materials) ====
    // 6 material fns + DrawMesh/DrawMeshInstanced (relocated from the mesh sub-batch — they take a Material BY VALUE, and
    // LoadMaterialDefault finally provides a valid one). New structs Material (Shader + MaterialMap* maps + float[4] params,
    // 40 B) and MaterialMap (Texture2D + Color + float, 28 B); both fully blittable, passed/returned BY VALUE where raylib does.
    // LoadMaterials returns a raylib-owned Material* array + writes the count through int* (opaque pointer to the caller — kept
    // as a passthrough, no per-element marshaling here). SetMaterialTexture/SetModelMeshMaterial take Material*/Model* the callee
    // mutates -> pointer params. DrawMeshInstanced takes a const Matrix* transforms array. IsMaterialValid checks the shader id
    // and is headless-safe on a zeroed Material (no deref); LoadMaterialDefault + the two draws need a live GL context
    // (correctness = Integration).
    __declspec(dllexport) Material* Framework_LoadMaterials(const char* fileName, int* materialCount);
    __declspec(dllexport) Material Framework_LoadMaterialDefault(void);
    __declspec(dllexport) bool Framework_IsMaterialValid(Material material);
    __declspec(dllexport) void Framework_UnloadMaterial(Material material);
    __declspec(dllexport) void Framework_SetMaterialTexture(Material* material, int mapType, Texture2D texture);
    __declspec(dllexport) void Framework_SetModelMeshMaterial(Model* model, int meshId, int materialId);
    __declspec(dllexport) void Framework_DrawMesh(Mesh mesh, Material material, Matrix transform);
    __declspec(dllexport) void Framework_DrawMeshInstanced(Mesh mesh, Material material, const Matrix* transforms, int instances);

    // ==== RAW rmodels PARITY — Model animations (raylib 5.5 passthrough, Batch models-animations) — CLOSES rmodels ====
    // 6 fns. New struct ModelAnimation (int boneCount, frameCount; BoneInfo* bones; Transform** framePoses; char name[32]) —
    // 56 B, passed BY VALUE to UpdateModelAnimation/UpdateModelAnimationBones/UnloadModelAnimation/IsModelAnimationValid; its
    // bones/framePoses stay raylib-owned pointers (opaque to the wrapper). LoadModelAnimations returns a raylib-owned
    // ModelAnimation* array + the count through int*; UnloadModelAnimations takes that array pointer back. BoneInfo (char[32]
    // name + int parent, 36 B) and Transform (Vector3 translation; Quaternion rotation; Vector3 scale, 40 B) are declared for
    // consumers but appear here only behind pointers. IsModelAnimationValid short-circuits false on a boneCount mismatch (no
    // deref); UnloadModelAnimation(s) are free()-of-NULL-safe on a zeroed/empty animation. Update* need a real animated model.
    __declspec(dllexport) ModelAnimation* Framework_LoadModelAnimations(const char* fileName, int* animCount);
    __declspec(dllexport) void Framework_UpdateModelAnimation(Model model, ModelAnimation anim, int frame);
    __declspec(dllexport) void Framework_UpdateModelAnimationBones(Model model, ModelAnimation anim, int frame);
    __declspec(dllexport) void Framework_UnloadModelAnimation(ModelAnimation anim);
    __declspec(dllexport) void Framework_UnloadModelAnimations(ModelAnimation* animations, int animCount);
    __declspec(dllexport) bool Framework_IsModelAnimationValid(Model model, ModelAnimation anim);

    // Sounds (handle-based)
    __declspec(dllexport) int   Framework_LoadSoundH(const char* file);
    __declspec(dllexport) void  Framework_UnloadSoundH(int h);
    __declspec(dllexport) void  Framework_PlaySoundH(int h);
    __declspec(dllexport) void  Framework_StopSoundH(int h);
    __declspec(dllexport) void  Framework_PauseSoundH(int h);
    __declspec(dllexport) void  Framework_ResumeSoundH(int h);
    __declspec(dllexport) void  Framework_SetSoundVolumeH(int h, float v);
    __declspec(dllexport) void  Framework_SetSoundPitchH(int h, float p);
    __declspec(dllexport) void  Framework_SetSoundPanH(int h, float pan);

    // Music (handle-based streaming cache)
    __declspec(dllexport) int   Framework_AcquireMusicH(const char* path);
    __declspec(dllexport) void  Framework_ReleaseMusicH(int handle);
    __declspec(dllexport) bool  Framework_IsMusicValidH(int handle);
    __declspec(dllexport) void  Framework_PlayMusicH(int handle);
    __declspec(dllexport) void  Framework_StopMusicH(int handle);
    __declspec(dllexport) void  Framework_PauseMusicH(int handle);
    __declspec(dllexport) void  Framework_ResumeMusicH(int handle);
    __declspec(dllexport) void  Framework_SetMusicVolumeH(int handle, float v);
    __declspec(dllexport) void  Framework_SetMusicPitchH(int handle, float p);
    __declspec(dllexport) void  Framework_UpdateMusicH(int handle);
    __declspec(dllexport) void  Framework_UpdateAllMusic();

    // ========================================================================
    // AUDIO MANAGER - Advanced Audio System
    // ========================================================================
    // Group volume control
    __declspec(dllexport) void  Framework_Audio_SetGroupVolume(int group, float volume);  // AudioGroup enum
    __declspec(dllexport) float Framework_Audio_GetGroupVolume(int group);
    __declspec(dllexport) void  Framework_Audio_SetGroupMuted(int group, bool muted);
    __declspec(dllexport) bool  Framework_Audio_IsGroupMuted(int group);
    __declspec(dllexport) void  Framework_Audio_FadeGroupVolume(int group, float targetVolume, float duration);

    // Sound with group assignment
    __declspec(dllexport) int   Framework_Audio_LoadSound(const char* path, int group);
    __declspec(dllexport) void  Framework_Audio_UnloadSound(int handle);
    __declspec(dllexport) void  Framework_Audio_PlaySound(int handle);
    __declspec(dllexport) void  Framework_Audio_PlaySoundEx(int handle, float volume, float pitch, float pan);
    __declspec(dllexport) void  Framework_Audio_StopSound(int handle);
    __declspec(dllexport) void  Framework_Audio_SetSoundGroup(int handle, int group);
    __declspec(dllexport) int   Framework_Audio_GetSoundGroup(int handle);

    // Spatial audio (2D positioning)
    __declspec(dllexport) void  Framework_Audio_SetListenerPosition(float x, float y);
    __declspec(dllexport) void  Framework_Audio_GetListenerPosition(float* x, float* y);
    __declspec(dllexport) void  Framework_Audio_PlaySoundAt(int handle, float x, float y);
    __declspec(dllexport) void  Framework_Audio_PlaySoundAtEx(int handle, float x, float y, float volume, float pitch);
    __declspec(dllexport) void  Framework_Audio_SetSpatialFalloff(float minDist, float maxDist);  // Distance for volume falloff
    __declspec(dllexport) void  Framework_Audio_SetSpatialEnabled(bool enabled);

    // Sound pooling (for frequent sounds like footsteps, gunshots)
    __declspec(dllexport) int   Framework_Audio_CreatePool(const char* path, int poolSize, int group);
    __declspec(dllexport) void  Framework_Audio_DestroyPool(int poolHandle);
    __declspec(dllexport) void  Framework_Audio_PlayFromPool(int poolHandle);
    __declspec(dllexport) void  Framework_Audio_PlayFromPoolAt(int poolHandle, float x, float y);
    __declspec(dllexport) void  Framework_Audio_PlayFromPoolEx(int poolHandle, float volume, float pitch, float pan);
    __declspec(dllexport) void  Framework_Audio_StopPool(int poolHandle);

    // Music with group (streaming)
    __declspec(dllexport) int   Framework_Audio_LoadMusic(const char* path);
    __declspec(dllexport) void  Framework_Audio_UnloadMusic(int handle);
    __declspec(dllexport) void  Framework_Audio_PlayMusic(int handle);
    __declspec(dllexport) void  Framework_Audio_StopMusic(int handle);
    __declspec(dllexport) void  Framework_Audio_PauseMusic(int handle);
    __declspec(dllexport) void  Framework_Audio_ResumeMusic(int handle);
    __declspec(dllexport) void  Framework_Audio_SetMusicVolume(int handle, float volume);
    __declspec(dllexport) void  Framework_Audio_SetMusicPitch(int handle, float pitch);
    __declspec(dllexport) void  Framework_Audio_SetMusicLooping(int handle, bool looping);
    __declspec(dllexport) bool  Framework_Audio_IsMusicPlaying(int handle);
    __declspec(dllexport) float Framework_Audio_GetMusicLength(int handle);
    __declspec(dllexport) float Framework_Audio_GetMusicPosition(int handle);
    __declspec(dllexport) void  Framework_Audio_SeekMusic(int handle, float position);

    // Music crossfading
    __declspec(dllexport) void  Framework_Audio_CrossfadeTo(int newMusicHandle, float duration);
    __declspec(dllexport) void  Framework_Audio_FadeOutMusic(int handle, float duration);
    __declspec(dllexport) void  Framework_Audio_FadeInMusic(int handle, float duration, float targetVolume);
    __declspec(dllexport) bool  Framework_Audio_IsCrossfading();

    // Playlist system
    __declspec(dllexport) int   Framework_Audio_CreatePlaylist();
    __declspec(dllexport) void  Framework_Audio_DestroyPlaylist(int playlistHandle);
    __declspec(dllexport) void  Framework_Audio_PlaylistAdd(int playlistHandle, int musicHandle);
    __declspec(dllexport) void  Framework_Audio_PlaylistRemove(int playlistHandle, int index);
    __declspec(dllexport) void  Framework_Audio_PlaylistClear(int playlistHandle);
    __declspec(dllexport) void  Framework_Audio_PlaylistPlay(int playlistHandle);
    __declspec(dllexport) void  Framework_Audio_PlaylistStop(int playlistHandle);
    __declspec(dllexport) void  Framework_Audio_PlaylistNext(int playlistHandle);
    __declspec(dllexport) void  Framework_Audio_PlaylistPrev(int playlistHandle);
    __declspec(dllexport) void  Framework_Audio_PlaylistSetShuffle(int playlistHandle, bool shuffle);
    __declspec(dllexport) void  Framework_Audio_PlaylistSetRepeat(int playlistHandle, int mode);  // 0=none, 1=all, 2=one
    __declspec(dllexport) int   Framework_Audio_PlaylistGetCurrent(int playlistHandle);
    __declspec(dllexport) int   Framework_Audio_PlaylistGetCount(int playlistHandle);
    __declspec(dllexport) void  Framework_Audio_PlaylistSetCrossfade(int playlistHandle, float duration);

    // Audio manager update (call each frame)
    __declspec(dllexport) void  Framework_Audio_Update(float dt);

    // ========================================================================
    // ENHANCED AUDIO SYSTEM - Filters, Effects, 3D Audio
    // ========================================================================
    // Filter types
    enum AudioFilterType {
        AUDIO_FILTER_LOWPASS = 0,
        AUDIO_FILTER_HIGHPASS = 1,
        AUDIO_FILTER_BANDPASS = 2,
        AUDIO_FILTER_NOTCH = 3,
        AUDIO_FILTER_PEAKING = 4
    };

    // Effect types
    enum AudioEffectType {
        AUDIO_EFFECT_REVERB = 0,
        AUDIO_EFFECT_ECHO = 1,
        AUDIO_EFFECT_DISTORTION = 2,
        AUDIO_EFFECT_COMPRESSOR = 3,
        AUDIO_EFFECT_CHORUS = 4,
        AUDIO_EFFECT_FLANGER = 5
    };

    // Audio Filters
    __declspec(dllexport) int   Framework_Audio_CreateFilter(int filterType);
    __declspec(dllexport) void  Framework_Audio_DestroyFilter(int filterId);
    __declspec(dllexport) void  Framework_Audio_SetFilterCutoff(int filterId, float frequency);  // Hz
    __declspec(dllexport) void  Framework_Audio_SetFilterResonance(int filterId, float q);       // 0.1 to 10
    __declspec(dllexport) void  Framework_Audio_SetFilterGain(int filterId, float gain);         // dB, for peaking filter
    __declspec(dllexport) void  Framework_Audio_ApplyFilterToSound(int soundHandle, int filterId);
    __declspec(dllexport) void  Framework_Audio_ApplyFilterToGroup(int group, int filterId);
    __declspec(dllexport) void  Framework_Audio_RemoveFilterFromSound(int soundHandle, int filterId);
    __declspec(dllexport) void  Framework_Audio_RemoveFilterFromGroup(int group, int filterId);
    __declspec(dllexport) void  Framework_Audio_SetFilterEnabled(int filterId, bool enabled);
    __declspec(dllexport) bool  Framework_Audio_IsFilterEnabled(int filterId);

    // Reverb Effects
    __declspec(dllexport) int   Framework_Audio_CreateReverb();
    __declspec(dllexport) void  Framework_Audio_DestroyReverb(int reverbId);
    __declspec(dllexport) void  Framework_Audio_SetReverbDecay(int reverbId, float decayTime);    // Seconds
    __declspec(dllexport) void  Framework_Audio_SetReverbDensity(int reverbId, float density);    // 0-1
    __declspec(dllexport) void  Framework_Audio_SetReverbDiffusion(int reverbId, float diffusion); // 0-1
    __declspec(dllexport) void  Framework_Audio_SetReverbRoomSize(int reverbId, float size);      // 0-1
    __declspec(dllexport) void  Framework_Audio_SetReverbWetDry(int reverbId, float wet, float dry);
    __declspec(dllexport) void  Framework_Audio_SetReverbPreDelay(int reverbId, float delayMs);
    __declspec(dllexport) void  Framework_Audio_ApplyReverbToSound(int soundHandle, int reverbId);
    __declspec(dllexport) void  Framework_Audio_ApplyReverbToGroup(int group, int reverbId);
    __declspec(dllexport) void  Framework_Audio_RemoveReverbFromSound(int soundHandle, int reverbId);
    __declspec(dllexport) void  Framework_Audio_RemoveReverbFromGroup(int group, int reverbId);
    __declspec(dllexport) void  Framework_Audio_SetReverbPreset(int reverbId, int preset);  // 0=small, 1=medium, 2=large, 3=hall, 4=cave

    // Echo Effect
    __declspec(dllexport) int   Framework_Audio_CreateEcho();
    __declspec(dllexport) void  Framework_Audio_DestroyEcho(int echoId);
    __declspec(dllexport) void  Framework_Audio_SetEchoDelay(int echoId, float delayMs);
    __declspec(dllexport) void  Framework_Audio_SetEchoFeedback(int echoId, float feedback);  // 0-1
    __declspec(dllexport) void  Framework_Audio_SetEchoWetDry(int echoId, float wet, float dry);
    __declspec(dllexport) void  Framework_Audio_ApplyEchoToSound(int soundHandle, int echoId);
    __declspec(dllexport) void  Framework_Audio_RemoveEchoFromSound(int soundHandle, int echoId);

    // Distortion Effect
    __declspec(dllexport) int   Framework_Audio_CreateDistortion();
    __declspec(dllexport) void  Framework_Audio_DestroyDistortion(int distortionId);
    __declspec(dllexport) void  Framework_Audio_SetDistortionGain(int distortionId, float gain);      // Drive amount
    __declspec(dllexport) void  Framework_Audio_SetDistortionTone(int distortionId, float tone);      // 0-1 (low to high)
    __declspec(dllexport) void  Framework_Audio_SetDistortionOutput(int distortionId, float output);  // Output level
    __declspec(dllexport) void  Framework_Audio_ApplyDistortionToSound(int soundHandle, int distortionId);

    // Compressor Effect
    __declspec(dllexport) int   Framework_Audio_CreateCompressor();
    __declspec(dllexport) void  Framework_Audio_DestroyCompressor(int compressorId);
    __declspec(dllexport) void  Framework_Audio_SetCompressorThreshold(int compressorId, float thresholdDb);
    __declspec(dllexport) void  Framework_Audio_SetCompressorRatio(int compressorId, float ratio);    // e.g., 4.0 = 4:1
    __declspec(dllexport) void  Framework_Audio_SetCompressorAttack(int compressorId, float attackMs);
    __declspec(dllexport) void  Framework_Audio_SetCompressorRelease(int compressorId, float releaseMs);
    __declspec(dllexport) void  Framework_Audio_SetCompressorMakeupGain(int compressorId, float gainDb);
    __declspec(dllexport) void  Framework_Audio_ApplyCompressorToGroup(int group, int compressorId);

    // Enhanced 3D Audio
    __declspec(dllexport) void  Framework_Audio_SetListenerVelocity(float vx, float vy);
    __declspec(dllexport) void  Framework_Audio_SetListenerOrientation(float forwardX, float forwardY);
    __declspec(dllexport) void  Framework_Audio_SetDopplerFactor(float factor);          // 0 = disabled, 1 = normal
    __declspec(dllexport) void  Framework_Audio_SetSpeedOfSound(float speed);            // Default 343 m/s
    __declspec(dllexport) void  Framework_Audio_PlaySoundWithVelocity(int handle, float x, float y, float vx, float vy);
    __declspec(dllexport) void  Framework_Audio_SetSoundVelocity(int handle, float vx, float vy);
    __declspec(dllexport) void  Framework_Audio_SetSoundPosition(int handle, float x, float y);
    __declspec(dllexport) void  Framework_Audio_SetSpatialRolloff(int rolloffMode);      // 0=linear, 1=inverse, 2=exp

    // Sound Ducking (auto-lower other sounds when important sound plays)
    __declspec(dllexport) void  Framework_Audio_SetDuckingTarget(int group, float duckVolume);       // Target volume when ducked
    __declspec(dllexport) void  Framework_Audio_SetDuckingDurations(int group, float attackMs, float releaseMs);
    __declspec(dllexport) void  Framework_Audio_TriggerDucking(int group, float durationMs);         // Duck for duration
    __declspec(dllexport) void  Framework_Audio_PlaySoundWithDucking(int handle, int duckGroup);     // Play and duck group

    // Audio Bus System
    __declspec(dllexport) int   Framework_Audio_CreateBus(const char* name);
    __declspec(dllexport) void  Framework_Audio_DestroyBus(int busId);
    __declspec(dllexport) void  Framework_Audio_RouteSoundToBus(int soundHandle, int busId);
    __declspec(dllexport) void  Framework_Audio_RouteGroupToBus(int group, int busId);
    __declspec(dllexport) void  Framework_Audio_SetBusVolume(int busId, float volume);
    __declspec(dllexport) void  Framework_Audio_SetBusMuted(int busId, bool muted);
    __declspec(dllexport) void  Framework_Audio_ApplyFilterToBus(int busId, int filterId);
    __declspec(dllexport) void  Framework_Audio_ApplyReverbToBus(int busId, int reverbId);
    __declspec(dllexport) void  Framework_Audio_ChainBuses(int sourceBusId, int destBusId);

    // Audio Snapshots (preset configurations)
    __declspec(dllexport) int   Framework_Audio_CreateSnapshot(const char* name);
    __declspec(dllexport) void  Framework_Audio_DestroySnapshot(int snapshotId);
    __declspec(dllexport) void  Framework_Audio_SnapshotSetGroupVolume(int snapshotId, int group, float volume);
    __declspec(dllexport) void  Framework_Audio_SnapshotSetBusVolume(int snapshotId, int busId, float volume);
    __declspec(dllexport) void  Framework_Audio_SnapshotSetFilterEnabled(int snapshotId, int filterId, bool enabled);
    __declspec(dllexport) void  Framework_Audio_TransitionToSnapshot(int snapshotId, float durationMs);
    __declspec(dllexport) int   Framework_Audio_GetActiveSnapshot();

    // Audio Analysis
    __declspec(dllexport) float Framework_Audio_GetMasterLevel();                         // Current output level (RMS)
    __declspec(dllexport) float Framework_Audio_GetGroupLevel(int group);
    __declspec(dllexport) float Framework_Audio_GetSoundLevel(int soundHandle);
    __declspec(dllexport) void  Framework_Audio_GetSpectrum(int bandCount, float* outBands);  // FFT spectrum

    // ========================================================================
    // SHADERS
    // ========================================================================
    __declspec(dllexport) Shader Framework_LoadShaderF(const char* vsPath, const char* fsPath);
    __declspec(dllexport) void   Framework_UnloadShader(Shader sh);
    __declspec(dllexport) void   Framework_BeginShaderMode(Shader sh);
    __declspec(dllexport) void   Framework_EndShaderMode();
    __declspec(dllexport) int    Framework_GetShaderLocation(Shader sh, const char* name);
    __declspec(dllexport) void   Framework_SetShaderValue1f(Shader sh, int loc, float v);
    __declspec(dllexport) void   Framework_SetShaderValue2f(Shader sh, int loc, float x, float y);
    __declspec(dllexport) void   Framework_SetShaderValue3f(Shader sh, int loc, float x, float y, float z);
    __declspec(dllexport) void   Framework_SetShaderValue4f(Shader sh, int loc, float x, float y, float z, float w);
    __declspec(dllexport) void   Framework_SetShaderValue1i(Shader sh, int loc, int v);

    // ========================================================================
    // ASSET CACHE (Handle-based)
    // ========================================================================
    __declspec(dllexport) void  Framework_SetAssetRoot(const char* path);
    __declspec(dllexport) const char* Framework_GetAssetRoot();

    // Textures
    __declspec(dllexport) int   Framework_AcquireTextureH(const char* path);
    __declspec(dllexport) void  Framework_ReleaseTextureH(int handle);
    __declspec(dllexport) bool  Framework_IsTextureValidH(int handle);
    __declspec(dllexport) void  Framework_DrawTextureH(int handle, int x, int y, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawTextureVH(int handle, Vector2 pos, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawTextureExH(int handle, Vector2 pos, float rotation, float scale, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawTextureRecH(int handle, Rectangle src, Vector2 pos, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawTextureProH(int handle, Rectangle src, Rectangle dst, Vector2 origin, float rotation, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) int   Framework_GetTextureWidth(int handle);
    __declspec(dllexport) int   Framework_GetTextureHeight(int handle);

    // Fonts
    __declspec(dllexport) int   Framework_AcquireFontH(const char* path, int fontSize);
    __declspec(dllexport) void  Framework_ReleaseFontH(int handle);
    __declspec(dllexport) bool  Framework_IsFontValidH(int handle);
    __declspec(dllexport) void  Framework_DrawTextExH(int handle, const char* text, Vector2 pos, float fontSize, float spacing, unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // ========================================================================
    // SCENE SYSTEM
    // ========================================================================
    __declspec(dllexport) int   Framework_CreateScriptScene(SceneCallbacks cb);
    __declspec(dllexport) void  Framework_DestroyScene(int sceneHandle);
    __declspec(dllexport) void  Framework_SceneChange(int sceneHandle);
    __declspec(dllexport) void  Framework_ScenePush(int sceneHandle);
    __declspec(dllexport) void  Framework_ScenePop();
    __declspec(dllexport) bool  Framework_SceneHas();
    __declspec(dllexport) void  Framework_SceneTick();
    __declspec(dllexport) int   Framework_SceneGetCurrent();

    // ========================================================================
    // SCENE MANAGER - Transitions & Loading Screens
    // ========================================================================
    // Transition configuration
    __declspec(dllexport) void  Framework_Scene_SetTransition(int transitionType, float duration);  // SceneTransitionType enum
    __declspec(dllexport) void  Framework_Scene_SetTransitionEx(int transitionType, float duration, int easing);  // With easing
    __declspec(dllexport) void  Framework_Scene_SetTransitionColor(unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) int   Framework_Scene_GetTransitionType();
    __declspec(dllexport) float Framework_Scene_GetTransitionDuration();
    __declspec(dllexport) int   Framework_Scene_GetTransitionEasing();

    // Scene change with transition
    __declspec(dllexport) void  Framework_Scene_ChangeWithTransition(int sceneHandle);
    __declspec(dllexport) void  Framework_Scene_ChangeWithTransitionEx(int sceneHandle, int transitionType, float duration);
    __declspec(dllexport) void  Framework_Scene_PushWithTransition(int sceneHandle);
    __declspec(dllexport) void  Framework_Scene_PopWithTransition();

    // Transition state
    __declspec(dllexport) bool  Framework_Scene_IsTransitioning();
    __declspec(dllexport) int   Framework_Scene_GetTransitionState();  // TransitionState enum
    __declspec(dllexport) float Framework_Scene_GetTransitionProgress();  // 0-1 progress
    __declspec(dllexport) void  Framework_Scene_SkipTransition();  // Skip current transition

    // Loading screen
    __declspec(dllexport) void  Framework_Scene_SetLoadingEnabled(bool enabled);
    __declspec(dllexport) bool  Framework_Scene_IsLoadingEnabled();
    __declspec(dllexport) void  Framework_Scene_SetLoadingMinDuration(float seconds);  // Minimum loading screen time
    __declspec(dllexport) float Framework_Scene_GetLoadingMinDuration();
    __declspec(dllexport) void  Framework_Scene_SetLoadingCallback(LoadingCallback callback);
    __declspec(dllexport) void  Framework_Scene_SetLoadingDrawCallback(LoadingDrawCallback callback);
    __declspec(dllexport) void  Framework_Scene_SetLoadingProgress(float progress);  // Set by game code during load
    __declspec(dllexport) float Framework_Scene_GetLoadingProgress();
    __declspec(dllexport) bool  Framework_Scene_IsLoading();

    // Scene stack queries
    __declspec(dllexport) int   Framework_Scene_GetStackSize();
    __declspec(dllexport) int   Framework_Scene_GetSceneAt(int index);  // 0 = bottom of stack
    __declspec(dllexport) int   Framework_Scene_GetPreviousScene();  // Scene below current, or -1

    // Scene update (handles transitions, loading, and scene ticks)
    __declspec(dllexport) void  Framework_Scene_Update(float dt);
    __declspec(dllexport) void  Framework_Scene_Draw();  // Draw transition effects

    // Preloading scenes (for async loading)
    __declspec(dllexport) void  Framework_Scene_PreloadStart(int sceneHandle);
    __declspec(dllexport) bool  Framework_Scene_IsPreloading();
    __declspec(dllexport) void  Framework_Scene_PreloadCancel();

    // ========================================================================
    // ECS - ENTITIES
    // ========================================================================
    __declspec(dllexport) int   Framework_Ecs_CreateEntity();
    __declspec(dllexport) void  Framework_Ecs_DestroyEntity(int entity);
    __declspec(dllexport) bool  Framework_Ecs_IsAlive(int entity);
    __declspec(dllexport) void  Framework_Ecs_ClearAll();
    __declspec(dllexport) int   Framework_Ecs_GetEntityCount();
    __declspec(dllexport) int   Framework_Ecs_GetAllEntities(int* buffer, int bufferSize);

    // ========================================================================
    // ECS - NAME COMPONENT
    // ========================================================================
    __declspec(dllexport) void  Framework_Ecs_SetName(int entity, const char* name);
    __declspec(dllexport) const char* Framework_Ecs_GetName(int entity);
    __declspec(dllexport) bool  Framework_Ecs_HasName(int entity);
    __declspec(dllexport) int   Framework_Ecs_FindByName(const char* name);  // Returns first match or -1

    // ========================================================================
    // ECS - TAG COMPONENT
    // ========================================================================
    __declspec(dllexport) void  Framework_Ecs_SetTag(int entity, const char* tag);
    __declspec(dllexport) const char* Framework_Ecs_GetTag(int entity);
    __declspec(dllexport) bool  Framework_Ecs_HasTag(int entity);
    __declspec(dllexport) int   Framework_Ecs_FindAllByTag(const char* tag, int* buffer, int bufferSize);

    // ========================================================================
    // ECS - ENABLED COMPONENT
    // ========================================================================
    __declspec(dllexport) void  Framework_Ecs_SetEnabled(int entity, bool enabled);
    __declspec(dllexport) bool  Framework_Ecs_IsEnabled(int entity);
    __declspec(dllexport) bool  Framework_Ecs_IsActiveInHierarchy(int entity);  // Checks parent chain

    // ========================================================================
    // ECS - HIERARCHY COMPONENT
    // ========================================================================
    __declspec(dllexport) void  Framework_Ecs_SetParent(int entity, int parent);  // -1 = root
    __declspec(dllexport) int   Framework_Ecs_GetParent(int entity);
    __declspec(dllexport) int   Framework_Ecs_GetFirstChild(int entity);
    __declspec(dllexport) int   Framework_Ecs_GetNextSibling(int entity);
    __declspec(dllexport) int   Framework_Ecs_GetChildCount(int entity);
    __declspec(dllexport) int   Framework_Ecs_GetChildren(int entity, int* buffer, int bufferSize);
    __declspec(dllexport) void  Framework_Ecs_DetachFromParent(int entity);

    // ========================================================================
    // ECS - TRANSFORM2D COMPONENT
    // ========================================================================
    __declspec(dllexport) void    Framework_Ecs_AddTransform2D(int entity, float x, float y, float rotation, float sx, float sy);
    __declspec(dllexport) bool    Framework_Ecs_HasTransform2D(int entity);
    __declspec(dllexport) void    Framework_Ecs_SetTransformPosition(int entity, float x, float y);
    __declspec(dllexport) void    Framework_Ecs_SetTransformRotation(int entity, float rotation);
    __declspec(dllexport) void    Framework_Ecs_SetTransformScale(int entity, float sx, float sy);
    __declspec(dllexport) Vector2 Framework_Ecs_GetTransformPosition(int entity);       // Local
    __declspec(dllexport) Vector2 Framework_Ecs_GetTransformScale(int entity);
    __declspec(dllexport) float   Framework_Ecs_GetTransformRotation(int entity);
    __declspec(dllexport) Vector2 Framework_Ecs_GetWorldPosition(int entity);           // World (hierarchical)
    __declspec(dllexport) float   Framework_Ecs_GetWorldRotation(int entity);
    __declspec(dllexport) Vector2 Framework_Ecs_GetWorldScale(int entity);

    // ========================================================================
    // ECS - VELOCITY2D COMPONENT
    // ========================================================================
    __declspec(dllexport) void    Framework_Ecs_AddVelocity2D(int entity, float vx, float vy);
    __declspec(dllexport) bool    Framework_Ecs_HasVelocity2D(int entity);
    __declspec(dllexport) void    Framework_Ecs_SetVelocity(int entity, float vx, float vy);
    __declspec(dllexport) Vector2 Framework_Ecs_GetVelocity(int entity);
    __declspec(dllexport) void    Framework_Ecs_RemoveVelocity2D(int entity);

    // ========================================================================
    // ECS - BOXCOLLIDER2D COMPONENT
    // ========================================================================
    __declspec(dllexport) void    Framework_Ecs_AddBoxCollider2D(int entity, float offsetX, float offsetY, float width, float height, bool isTrigger);
    __declspec(dllexport) bool    Framework_Ecs_HasBoxCollider2D(int entity);
    __declspec(dllexport) void    Framework_Ecs_SetBoxCollider(int entity, float offsetX, float offsetY, float width, float height);
    __declspec(dllexport) void    Framework_Ecs_SetBoxColliderTrigger(int entity, bool isTrigger);
    __declspec(dllexport) Rectangle Framework_Ecs_GetBoxColliderWorldBounds(int entity);
    __declspec(dllexport) void    Framework_Ecs_RemoveBoxCollider2D(int entity);

    // ========================================================================
    // ECS - SPRITE2D COMPONENT
    // ========================================================================
    __declspec(dllexport) void  Framework_Ecs_AddSprite2D(int entity, int textureHandle,
        float srcX, float srcY, float srcW, float srcH,
        unsigned char r, unsigned char g, unsigned char b, unsigned char a,
        int layer);
    __declspec(dllexport) bool  Framework_Ecs_HasSprite2D(int entity);
    __declspec(dllexport) void  Framework_Ecs_SetSpriteTint(int entity, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_Ecs_SetSpriteVisible(int entity, bool visible);
    __declspec(dllexport) void  Framework_Ecs_SetSpriteLayer(int entity, int layer);
    __declspec(dllexport) void  Framework_Ecs_SetSpriteSource(int entity, float srcX, float srcY, float srcW, float srcH);
    __declspec(dllexport) void  Framework_Ecs_SetSpriteTexture(int entity, int textureHandle);
    __declspec(dllexport) void  Framework_Ecs_RemoveSprite2D(int entity);

    // ========================================================================
    // ECS - SYSTEMS
    // ========================================================================
    __declspec(dllexport) void  Framework_Ecs_UpdateVelocities(float dt);  // Apply velocity to transforms
    __declspec(dllexport) void  Framework_Ecs_DrawSprites();               // Render all sprites

    // ========================================================================
    // PHYSICS - OVERLAP QUERIES
    // ========================================================================
    __declspec(dllexport) int   Framework_Physics_OverlapBox(float x, float y, float w, float h, int* buffer, int bufferSize);
    __declspec(dllexport) int   Framework_Physics_OverlapCircle(float x, float y, float radius, int* buffer, int bufferSize);
    __declspec(dllexport) bool  Framework_Physics_CheckEntityOverlap(int entityA, int entityB);
    __declspec(dllexport) int   Framework_Physics_GetOverlappingEntities(int entity, int* buffer, int bufferSize);

    // ========================================================================
    // INTROSPECTION (Editor-ready)
    // ========================================================================
    __declspec(dllexport) int   Framework_Entity_GetComponentCount(int entity);
    __declspec(dllexport) int   Framework_Entity_GetComponentTypeAt(int entity, int index);
    __declspec(dllexport) bool  Framework_Entity_HasComponent(int entity, int compType);

    // Component field info (static, doesn't need entity)
    __declspec(dllexport) int   Framework_Component_GetFieldCount(int compType);
    __declspec(dllexport) const char* Framework_Component_GetFieldName(int compType, int fieldIndex);
    __declspec(dllexport) int   Framework_Component_GetFieldType(int compType, int fieldIndex);  // 0=float, 1=int, 2=bool, 3=string

    // Field get/set (by entity + component type + field index)
    __declspec(dllexport) float Framework_Component_GetFieldFloat(int entity, int compType, int fieldIndex);
    __declspec(dllexport) int   Framework_Component_GetFieldInt(int entity, int compType, int fieldIndex);
    __declspec(dllexport) bool  Framework_Component_GetFieldBool(int entity, int compType, int fieldIndex);
    __declspec(dllexport) const char* Framework_Component_GetFieldString(int entity, int compType, int fieldIndex);
    __declspec(dllexport) void  Framework_Component_SetFieldFloat(int entity, int compType, int fieldIndex, float value);
    __declspec(dllexport) void  Framework_Component_SetFieldInt(int entity, int compType, int fieldIndex, int value);
    __declspec(dllexport) void  Framework_Component_SetFieldBool(int entity, int compType, int fieldIndex, bool value);
    __declspec(dllexport) void  Framework_Component_SetFieldString(int entity, int compType, int fieldIndex, const char* value);

    // ========================================================================
    // DEBUG OVERLAY
    // ========================================================================
    __declspec(dllexport) void  Framework_Debug_SetEnabled(bool enabled);
    __declspec(dllexport) bool  Framework_Debug_IsEnabled();
    __declspec(dllexport) void  Framework_Debug_DrawEntityBounds(bool enabled);
    __declspec(dllexport) void  Framework_Debug_DrawHierarchy(bool enabled);
    __declspec(dllexport) void  Framework_Debug_DrawStats(bool enabled);
    __declspec(dllexport) void  Framework_Debug_Render();  // Call after scene draw

    // ========================================================================
    // PROFILING & PERFORMANCE - Frame timing, metrics, and profiling scopes
    // ========================================================================

    // Log levels for console output
    enum LogLevel {
        LOG_LEVEL_TRACE = 0,
        LOG_LEVEL_DEBUG = 1,
        LOG_LEVEL_INFO = 2,
        LOG_LEVEL_WARNING = 3,
        LOG_LEVEL_ERROR = 4,
        LOG_LEVEL_FATAL = 5
    };

    // Frame timing
    __declspec(dllexport) float Framework_Perf_GetFPS();
    __declspec(dllexport) float Framework_Perf_GetFrameTime();           // Current frame time in ms
    __declspec(dllexport) float Framework_Perf_GetFrameTimeAvg();        // Average over last N frames
    __declspec(dllexport) float Framework_Perf_GetFrameTimeMin();        // Min over last N frames
    __declspec(dllexport) float Framework_Perf_GetFrameTimeMax();        // Max over last N frames
    __declspec(dllexport) void  Framework_Perf_SetSampleCount(int count);// How many frames to average
    __declspec(dllexport) int   Framework_Perf_GetFrameCount();          // Total frames since start

    // Draw call tracking
    __declspec(dllexport) int   Framework_Perf_GetDrawCalls();
    __declspec(dllexport) int   Framework_Perf_GetTriangleCount();
    __declspec(dllexport) void  Framework_Perf_ResetDrawStats();         // Call at frame start

    // Memory tracking
    __declspec(dllexport) int   Framework_Perf_GetEntityCount();
    __declspec(dllexport) int   Framework_Perf_GetTextureCount();
    __declspec(dllexport) int   Framework_Perf_GetSoundCount();
    __declspec(dllexport) int   Framework_Perf_GetFontCount();
    __declspec(dllexport) long long Framework_Perf_GetTextureMemory();   // Bytes used by textures

    // Profiling scopes (manual markers)
    __declspec(dllexport) void  Framework_Perf_BeginScope(const char* name);
    __declspec(dllexport) void  Framework_Perf_EndScope();
    __declspec(dllexport) float Framework_Perf_GetScopeTime(const char* name);  // Last recorded time in ms
    __declspec(dllexport) float Framework_Perf_GetScopeTimeAvg(const char* name);
    __declspec(dllexport) int   Framework_Perf_GetScopeCallCount(const char* name);
    __declspec(dllexport) void  Framework_Perf_ResetScopes();

    // Performance graphs
    __declspec(dllexport) void  Framework_Perf_SetGraphEnabled(bool enabled);
    __declspec(dllexport) void  Framework_Perf_SetGraphPosition(float x, float y);
    __declspec(dllexport) void  Framework_Perf_SetGraphSize(float width, float height);
    __declspec(dllexport) void  Framework_Perf_DrawGraph();              // Call to render FPS/frame time graph

    // Console/Logging
    __declspec(dllexport) void  Framework_Log(int level, const char* message);
    __declspec(dllexport) void  Framework_Log_SetMinLevel(int level);    // Filter logs below this level
    __declspec(dllexport) int   Framework_Log_GetMinLevel();
    __declspec(dllexport) void  Framework_Log_SetFileOutput(const char* filename);  // Log to file
    __declspec(dllexport) void  Framework_Log_CloseFile();

    // On-screen console
    __declspec(dllexport) void  Framework_Console_SetEnabled(bool enabled);
    __declspec(dllexport) bool  Framework_Console_IsEnabled();
    __declspec(dllexport) void  Framework_Console_SetPosition(float x, float y);
    __declspec(dllexport) void  Framework_Console_SetSize(float width, float height);
    __declspec(dllexport) void  Framework_Console_SetMaxLines(int maxLines);
    __declspec(dllexport) void  Framework_Console_Clear();
    __declspec(dllexport) void  Framework_Console_Print(const char* message);
    __declspec(dllexport) void  Framework_Console_PrintColored(const char* message, unsigned char r, unsigned char g, unsigned char b);
    __declspec(dllexport) void  Framework_Console_Draw();                // Call to render console

    // Debug drawing (world space)
    __declspec(dllexport) void  Framework_DebugDraw_Line(float x1, float y1, float x2, float y2, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DebugDraw_Rect(float x, float y, float w, float h, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DebugDraw_RectFilled(float x, float y, float w, float h, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DebugDraw_Circle(float x, float y, float radius, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DebugDraw_CircleFilled(float x, float y, float radius, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DebugDraw_Point(float x, float y, float size, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DebugDraw_Arrow(float x1, float y1, float x2, float y2, float headSize, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DebugDraw_Text(float x, float y, const char* text, unsigned char r, unsigned char g, unsigned char b);
    __declspec(dllexport) void  Framework_DebugDraw_Grid(float cellSize, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DebugDraw_Cross(float x, float y, float size, unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // Debug draw settings
    __declspec(dllexport) void  Framework_DebugDraw_SetEnabled(bool enabled);
    __declspec(dllexport) bool  Framework_DebugDraw_IsEnabled();
    __declspec(dllexport) void  Framework_DebugDraw_SetPersistent(bool persistent);  // Shapes persist across frames
    __declspec(dllexport) void  Framework_DebugDraw_Clear();             // Clear all debug shapes
    __declspec(dllexport) void  Framework_DebugDraw_Flush();             // Render and clear

    // System overlays
    __declspec(dllexport) void  Framework_Debug_SetShowFPS(bool show);
    __declspec(dllexport) void  Framework_Debug_SetShowFrameTime(bool show);
    __declspec(dllexport) void  Framework_Debug_SetShowDrawCalls(bool show);
    __declspec(dllexport) void  Framework_Debug_SetShowEntityCount(bool show);
    __declspec(dllexport) void  Framework_Debug_SetShowMemory(bool show);
    __declspec(dllexport) void  Framework_Debug_SetShowPhysics(bool show);       // Draw physics shapes
    __declspec(dllexport) void  Framework_Debug_SetShowColliders(bool show);     // Draw collision boxes
    __declspec(dllexport) void  Framework_Debug_SetOverlayPosition(float x, float y);
    __declspec(dllexport) void  Framework_Debug_SetOverlayColor(unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // Update profiling (call each frame)
    __declspec(dllexport) void  Framework_Perf_BeginFrame();
    __declspec(dllexport) void  Framework_Perf_EndFrame();

    // ========================================================================
    // PERFORMANCE OPTIMIZATION SYSTEM
    // ========================================================================
    // Spatial Partitioning (Quadtree for fast spatial queries)
    __declspec(dllexport) int   Framework_Spatial_CreateGrid(float worldWidth, float worldHeight, float cellSize);
    __declspec(dllexport) void  Framework_Spatial_DestroyGrid(int gridId);
    __declspec(dllexport) void  Framework_Spatial_Clear(int gridId);
    __declspec(dllexport) void  Framework_Spatial_InsertEntity(int gridId, int entity);
    __declspec(dllexport) void  Framework_Spatial_RemoveEntity(int gridId, int entity);
    __declspec(dllexport) void  Framework_Spatial_UpdateEntity(int gridId, int entity);  // Call when entity moves
    __declspec(dllexport) void  Framework_Spatial_UpdateAll(int gridId);                 // Rebuild entire grid
    __declspec(dllexport) int   Framework_Spatial_QueryRect(int gridId, float x, float y, float w, float h, int* outEntities, int maxResults);
    __declspec(dllexport) int   Framework_Spatial_QueryCircle(int gridId, float cx, float cy, float radius, int* outEntities, int maxResults);
    __declspec(dllexport) int   Framework_Spatial_QueryPoint(int gridId, float x, float y, int* outEntities, int maxResults);
    __declspec(dllexport) int   Framework_Spatial_GetNearestEntity(int gridId, float x, float y, float maxDist);
    __declspec(dllexport) int   Framework_Spatial_GetCellCount(int gridId);
    __declspec(dllexport) int   Framework_Spatial_GetEntityCount(int gridId);
    __declspec(dllexport) void  Framework_Spatial_SetDebugDraw(int gridId, bool enabled);

    // Viewport Culling (automatic render culling)
    __declspec(dllexport) void  Framework_Culling_SetEnabled(bool enabled);
    __declspec(dllexport) bool  Framework_Culling_IsEnabled();
    __declspec(dllexport) void  Framework_Culling_SetViewport(float x, float y, float width, float height);
    __declspec(dllexport) void  Framework_Culling_SetPadding(float padding);             // Extra margin around viewport
    __declspec(dllexport) bool  Framework_Culling_IsVisible(int entity);
    __declspec(dllexport) bool  Framework_Culling_IsRectVisible(float x, float y, float w, float h);
    __declspec(dllexport) int   Framework_Culling_GetVisibleCount();
    __declspec(dllexport) int   Framework_Culling_GetCulledCount();

    // Memory Tracking
    __declspec(dllexport) void  Framework_Memory_BeginTracking();
    __declspec(dllexport) void  Framework_Memory_EndTracking();
    __declspec(dllexport) long long Framework_Memory_GetTotalAllocated();                // Bytes allocated since tracking started
    __declspec(dllexport) long long Framework_Memory_GetCurrentUsage();                  // Current memory in use
    __declspec(dllexport) long long Framework_Memory_GetPeakUsage();                     // Peak memory usage
    __declspec(dllexport) int   Framework_Memory_GetAllocationCount();                   // Number of allocations
    __declspec(dllexport) int   Framework_Memory_GetActiveAllocations();                 // Allocations not yet freed
    __declspec(dllexport) void  Framework_Memory_ResetPeak();
    __declspec(dllexport) void  Framework_Memory_DumpLeaks();                            // Log suspected memory leaks
    __declspec(dllexport) void  Framework_Memory_SetWarningThreshold(long long bytes);   // Warn when exceeded
    __declspec(dllexport) bool  Framework_Memory_IsOverBudget();

    // Frame Budget System
    __declspec(dllexport) void  Framework_Budget_SetTargetFPS(int fps);                  // e.g., 60 = 16.67ms budget
    __declspec(dllexport) void  Framework_Budget_SetWarningThreshold(float percent);     // Warn at % of budget (e.g., 80%)
    __declspec(dllexport) float Framework_Budget_GetTargetFrameTime();                   // Target ms per frame
    __declspec(dllexport) float Framework_Budget_GetBudgetUsed();                        // Current frame budget used (%)
    __declspec(dllexport) float Framework_Budget_GetBudgetRemaining();                   // Ms remaining in budget
    __declspec(dllexport) bool  Framework_Budget_IsOverBudget();
    __declspec(dllexport) int   Framework_Budget_GetOverBudgetFrames();                  // Consecutive frames over budget
    __declspec(dllexport) void  Framework_Budget_ResetStats();

    // Async Asset Loading
    __declspec(dllexport) int   Framework_Async_LoadTexture(const char* path);           // Returns request ID
    __declspec(dllexport) int   Framework_Async_LoadSound(const char* path);
    __declspec(dllexport) int   Framework_Async_LoadFont(const char* path, int size);
    __declspec(dllexport) bool  Framework_Async_IsComplete(int requestId);
    __declspec(dllexport) bool  Framework_Async_IsFailed(int requestId);
    __declspec(dllexport) float Framework_Async_GetProgress(int requestId);              // 0-1
    __declspec(dllexport) int   Framework_Async_GetResult(int requestId);                // Returns asset handle when complete
    __declspec(dllexport) void  Framework_Async_Cancel(int requestId);
    __declspec(dllexport) void  Framework_Async_CancelAll();
    __declspec(dllexport) int   Framework_Async_GetPendingCount();
    __declspec(dllexport) void  Framework_Async_SetMaxConcurrent(int maxLoads);          // Limit parallel loads
    __declspec(dllexport) void  Framework_Async_Update();                                // Process completed loads

    // Object Pooling Statistics
    __declspec(dllexport) long long Framework_Pool_GetTotalMemory();                     // Memory used by all pools
    __declspec(dllexport) int   Framework_Pool_GetActivePoolCount();
    __declspec(dllexport) int   Framework_Pool_GetTotalObjectCount();                    // Objects across all pools
    __declspec(dllexport) int   Framework_Pool_GetTotalAcquired();                       // Currently acquired objects
    __declspec(dllexport) float Framework_Pool_GetUtilization();                         // % of pool capacity in use
    __declspec(dllexport) void  Framework_Pool_ShrinkAll();                              // Shrink all pools to fit

    // Batch Rendering Statistics
    __declspec(dllexport) int   Framework_Render_GetBatchCount();
    __declspec(dllexport) int   Framework_Render_GetSpritesRendered();
    __declspec(dllexport) int   Framework_Render_GetTextureSwaps();
    __declspec(dllexport) void  Framework_Render_SetAutoBatching(bool enabled);
    __declspec(dllexport) bool  Framework_Render_IsAutoBatching();

    // Performance Warnings/Alerts
    __declspec(dllexport) void  Framework_Perf_SetWarningCallback(void (*callback)(const char* message));
    __declspec(dllexport) void  Framework_Perf_EnableWarnings(bool enabled);
    __declspec(dllexport) void  Framework_Perf_SetEntityWarningThreshold(int count);     // Warn if entity count exceeds
    __declspec(dllexport) void  Framework_Perf_SetDrawCallWarningThreshold(int count);
    __declspec(dllexport) void  Framework_Perf_SetMemoryWarningThreshold(long long bytes);

    // ========================================================================
    // RESOURCE VALIDATION / LEAK DETECTION
    // ========================================================================
    // Resource counts by type
    __declspec(dllexport) int   Framework_Resource_GetEntityCount();
    __declspec(dllexport) int   Framework_Resource_GetTextureCount();
    __declspec(dllexport) int   Framework_Resource_GetSoundCount();
    __declspec(dllexport) int   Framework_Resource_GetFontCount();
    __declspec(dllexport) int   Framework_Resource_GetAnimClipCount();
    __declspec(dllexport) int   Framework_Resource_GetTilesetCount();
    __declspec(dllexport) int   Framework_Resource_GetInventoryCount();
    __declspec(dllexport) int   Framework_Resource_GetUIElementCount();
    __declspec(dllexport) int   Framework_Resource_GetPhysicsBodyCount();
    __declspec(dllexport) int   Framework_Resource_GetTweenCount();
    __declspec(dllexport) int   Framework_Resource_GetTimerCount();
    __declspec(dllexport) int   Framework_Resource_GetPoolCount();
    __declspec(dllexport) int   Framework_Resource_GetFSMCount();
    __declspec(dllexport) int   Framework_Resource_GetEventCount();
    __declspec(dllexport) int   Framework_Resource_GetDialogueCount();
    __declspec(dllexport) int   Framework_Resource_GetQuestCount();
    __declspec(dllexport) int   Framework_Resource_GetLightCount();
    __declspec(dllexport) int   Framework_Resource_GetEmitterCount();
    __declspec(dllexport) int   Framework_Resource_GetBatchCount();
    __declspec(dllexport) int   Framework_Resource_GetAtlasCount();
    __declspec(dllexport) int   Framework_Resource_GetLevelCount();
    __declspec(dllexport) int   Framework_Resource_GetSkeletonCount();
    __declspec(dllexport) int   Framework_Resource_GetBehaviorTreeCount();
    __declspec(dllexport) int   Framework_Resource_GetJointCount();
    __declspec(dllexport) int   Framework_Resource_GetSpatialGridCount();

    // Validation and leak detection
    __declspec(dllexport) bool  Framework_Resource_ValidateAll();                         // Returns true if no leaks detected
    __declspec(dllexport) int   Framework_Resource_GetTotalActiveCount();                 // Total active resources
    __declspec(dllexport) void  Framework_Resource_DumpReport();                          // Log detailed resource report
    __declspec(dllexport) void  Framework_Resource_DumpLeakReport();                      // Log only if leaks detected
    __declspec(dllexport) bool  Framework_Resource_HasLeaks();                            // Quick check for any leaks

    // Snapshot-based leak detection
    __declspec(dllexport) void  Framework_Resource_TakeSnapshot();                        // Capture current resource counts
    __declspec(dllexport) bool  Framework_Resource_CompareSnapshot();                     // Returns true if counts match snapshot
    __declspec(dllexport) void  Framework_Resource_DumpSnapshotDiff();                    // Log difference from snapshot

    // Cleanup helpers
    __declspec(dllexport) void  Framework_Resource_DestroyAllEntities();                  // Destroy all entities
    __declspec(dllexport) void  Framework_Resource_DestroyAllUI();                        // Destroy all UI elements
    __declspec(dllexport) void  Framework_Resource_DestroyAllPhysics();                   // Destroy all physics bodies and joints
    __declspec(dllexport) void  Framework_Resource_DestroyAllTimers();                    // Cancel all timers
    __declspec(dllexport) void  Framework_Resource_DestroyAllTweens();                    // Kill all tweens
    __declspec(dllexport) void  Framework_Resource_DestroyAllPools();                     // Destroy all object pools
    __declspec(dllexport) void  Framework_Resource_DestroyAllFSMs();                      // Destroy all state machines
    __declspec(dllexport) void  Framework_Resource_DestroyAllEvents();                    // Unregister all events
    __declspec(dllexport) void  Framework_Resource_DestroyAllDialogues();                 // Destroy all dialogues
    __declspec(dllexport) void  Framework_Resource_DestroyAllInventories();               // Destroy all inventories
    __declspec(dllexport) void  Framework_Resource_DestroyAllQuests();                    // Undefine all quests
    __declspec(dllexport) void  Framework_Resource_DestroyAllLights();                    // Destroy all lights
    __declspec(dllexport) void  Framework_Resource_DestroyAllEmitters();                  // Destroy all particle emitters
    __declspec(dllexport) void  Framework_Resource_DestroyAllBatches();                   // Destroy all sprite batches
    __declspec(dllexport) void  Framework_Resource_DestroyAllAtlases();                   // Destroy all texture atlases
    __declspec(dllexport) void  Framework_Resource_DestroyAllLevels();                    // Destroy all levels
    __declspec(dllexport) void  Framework_Resource_CleanupAll();                          // Destroy all resources (full cleanup)

    // Resource lifecycle callbacks (for debugging)
    typedef void (*ResourceCreatedCallback)(const char* resourceType, int resourceId);
    typedef void (*ResourceDestroyedCallback)(const char* resourceType, int resourceId);
    __declspec(dllexport) void  Framework_Resource_SetCreatedCallback(ResourceCreatedCallback callback);
    __declspec(dllexport) void  Framework_Resource_SetDestroyedCallback(ResourceDestroyedCallback callback);
    __declspec(dllexport) void  Framework_Resource_EnableTracking(bool enabled);          // Enable/disable lifecycle tracking

    // ========================================================================
    // PREFABS & SERIALIZATION
    // ========================================================================
    __declspec(dllexport) bool  Framework_Scene_Save(const char* path);
    __declspec(dllexport) bool  Framework_Scene_Load(const char* path);
    __declspec(dllexport) int   Framework_Prefab_Load(const char* path);       // Returns prefab handle
    __declspec(dllexport) int   Framework_Prefab_Instantiate(int prefabH, int parentEntity, float x, float y);  // Returns root entity
    __declspec(dllexport) void  Framework_Prefab_Unload(int prefabH);
    __declspec(dllexport) bool  Framework_Prefab_SaveEntity(int entity, const char* path);  // Save entity subtree as prefab

    // ========================================================================
    // TILEMAP SYSTEM
    // ========================================================================
    // Tileset management (shared across tilemaps)
    __declspec(dllexport) int   Framework_Tileset_Create(int textureHandle, int tileWidth, int tileHeight, int columns);
    __declspec(dllexport) void  Framework_Tileset_Destroy(int tilesetHandle);
    __declspec(dllexport) bool  Framework_Tileset_IsValid(int tilesetHandle);
    __declspec(dllexport) int   Framework_Tileset_GetTileWidth(int tilesetHandle);
    __declspec(dllexport) int   Framework_Tileset_GetTileHeight(int tilesetHandle);

    // Tilemap component
    __declspec(dllexport) void  Framework_Ecs_AddTilemap(int entity, int tilesetHandle, int mapWidth, int mapHeight);
    __declspec(dllexport) bool  Framework_Ecs_HasTilemap(int entity);
    __declspec(dllexport) void  Framework_Ecs_RemoveTilemap(int entity);
    __declspec(dllexport) void  Framework_Ecs_SetTile(int entity, int x, int y, int tileIndex);  // -1 = empty
    __declspec(dllexport) int   Framework_Ecs_GetTile(int entity, int x, int y);
    __declspec(dllexport) void  Framework_Ecs_FillTiles(int entity, int tileIndex);  // Fill all with same tile
    __declspec(dllexport) void  Framework_Ecs_SetTileCollision(int entity, int tileIndex, bool solid);
    __declspec(dllexport) bool  Framework_Ecs_GetTileCollision(int entity, int tileIndex);
    __declspec(dllexport) int   Framework_Ecs_GetTilemapWidth(int entity);   // In tiles
    __declspec(dllexport) int   Framework_Ecs_GetTilemapHeight(int entity);  // In tiles
    __declspec(dllexport) void  Framework_Ecs_DrawTilemap(int entity);       // Draw single tilemap
    __declspec(dllexport) void  Framework_Tilemaps_Draw();                   // Draw all tilemaps

    // Tilemap collision queries
    __declspec(dllexport) bool  Framework_Tilemap_PointSolid(int entity, float worldX, float worldY);
    __declspec(dllexport) bool  Framework_Tilemap_BoxSolid(int entity, float worldX, float worldY, float w, float h);

    // ========================================================================
    // ANIMATION SYSTEM
    // ========================================================================
    // Animation clip management (reusable animation data)
    __declspec(dllexport) int   Framework_AnimClip_Create(const char* name, int frameCount);
    __declspec(dllexport) void  Framework_AnimClip_Destroy(int clipHandle);
    __declspec(dllexport) bool  Framework_AnimClip_IsValid(int clipHandle);
    __declspec(dllexport) void  Framework_AnimClip_SetFrame(int clipHandle, int frameIndex,
        float srcX, float srcY, float srcW, float srcH, float duration);
    __declspec(dllexport) void  Framework_AnimClip_SetLoopMode(int clipHandle, int loopMode);  // AnimLoopMode
    __declspec(dllexport) int   Framework_AnimClip_GetFrameCount(int clipHandle);
    __declspec(dllexport) float Framework_AnimClip_GetTotalDuration(int clipHandle);
    __declspec(dllexport) int   Framework_AnimClip_FindByName(const char* name);

    // Animator component
    __declspec(dllexport) void  Framework_Ecs_AddAnimator(int entity);
    __declspec(dllexport) bool  Framework_Ecs_HasAnimator(int entity);
    __declspec(dllexport) void  Framework_Ecs_RemoveAnimator(int entity);
    __declspec(dllexport) void  Framework_Ecs_SetAnimatorClip(int entity, int clipHandle);
    __declspec(dllexport) int   Framework_Ecs_GetAnimatorClip(int entity);
    __declspec(dllexport) void  Framework_Ecs_AnimatorPlay(int entity);
    __declspec(dllexport) void  Framework_Ecs_AnimatorPause(int entity);
    __declspec(dllexport) void  Framework_Ecs_AnimatorStop(int entity);  // Stop and reset to frame 0
    __declspec(dllexport) void  Framework_Ecs_AnimatorSetSpeed(int entity, float speed);  // 1.0 = normal
    __declspec(dllexport) bool  Framework_Ecs_AnimatorIsPlaying(int entity);
    __declspec(dllexport) int   Framework_Ecs_AnimatorGetFrame(int entity);
    __declspec(dllexport) void  Framework_Ecs_AnimatorSetFrame(int entity, int frameIndex);
    __declspec(dllexport) void  Framework_Animators_Update(float dt);  // Update all animators

    // ========================================================================
    // SPRITE SHEET TOOLS
    // ========================================================================
    // Helper functions for working with sprite sheets and creating animations

    // Create a sprite sheet definition (grid-based layout)
    __declspec(dllexport) int   Framework_SpriteSheet_Create(int textureHandle, int frameWidth, int frameHeight, int columns, int rows, int paddingX, int paddingY);
    __declspec(dllexport) void  Framework_SpriteSheet_Destroy(int sheetId);
    __declspec(dllexport) bool  Framework_SpriteSheet_IsValid(int sheetId);

    // Query sprite sheet info
    __declspec(dllexport) int   Framework_SpriteSheet_GetTextureHandle(int sheetId);
    __declspec(dllexport) int   Framework_SpriteSheet_GetFrameCount(int sheetId);
    __declspec(dllexport) int   Framework_SpriteSheet_GetColumns(int sheetId);
    __declspec(dllexport) int   Framework_SpriteSheet_GetRows(int sheetId);
    __declspec(dllexport) void  Framework_SpriteSheet_GetFrameSize(int sheetId, int* width, int* height);

    // Get frame rectangle by index (0-based, row-major order)
    __declspec(dllexport) void  Framework_SpriteSheet_GetFrameRect(int sheetId, int frameIndex, float* x, float* y, float* w, float* h);

    // Get frame rectangle by row and column
    __declspec(dllexport) void  Framework_SpriteSheet_GetFrameRectRC(int sheetId, int row, int col, float* x, float* y, float* w, float* h);

    // Create animation clip from sprite sheet
    __declspec(dllexport) int   Framework_AnimClip_CreateFromSheet(const char* name, int sheetId, int startFrame, int frameCount, float frameDuration, int loopMode);

    // Create animation clip from a row in sprite sheet
    __declspec(dllexport) int   Framework_AnimClip_CreateFromSheetRow(const char* name, int sheetId, int row, int startCol, int colCount, float frameDuration, int loopMode);

    // Quick draw from sprite sheet (doesn't require entity)
    __declspec(dllexport) void  Framework_SpriteSheet_DrawFrame(int sheetId, int frameIndex, float x, float y, float scale, float rotation, unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // Global sprite sheet management
    __declspec(dllexport) int   Framework_SpriteSheet_GetCount();
    __declspec(dllexport) void  Framework_SpriteSheet_DestroyAll();

    // ========================================================================
    // PARTICLE SYSTEM
    // ========================================================================
    // Particle emitter component
    __declspec(dllexport) void  Framework_Ecs_AddParticleEmitter(int entity, int textureHandle);
    __declspec(dllexport) bool  Framework_Ecs_HasParticleEmitter(int entity);
    __declspec(dllexport) void  Framework_Ecs_RemoveParticleEmitter(int entity);

    // Emitter configuration
    __declspec(dllexport) void  Framework_Ecs_SetEmitterRate(int entity, float particlesPerSecond);
    __declspec(dllexport) void  Framework_Ecs_SetEmitterLifetime(int entity, float minLife, float maxLife);
    __declspec(dllexport) void  Framework_Ecs_SetEmitterVelocity(int entity, float minVx, float minVy, float maxVx, float maxVy);
    __declspec(dllexport) void  Framework_Ecs_SetEmitterColorStart(int entity, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_Ecs_SetEmitterColorEnd(int entity, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_Ecs_SetEmitterSize(int entity, float startSize, float endSize);
    __declspec(dllexport) void  Framework_Ecs_SetEmitterGravity(int entity, float gx, float gy);
    __declspec(dllexport) void  Framework_Ecs_SetEmitterSpread(int entity, float angleDegrees);  // Cone angle
    __declspec(dllexport) void  Framework_Ecs_SetEmitterDirection(int entity, float dirX, float dirY);  // Base direction
    __declspec(dllexport) void  Framework_Ecs_SetEmitterMaxParticles(int entity, int maxParticles);
    __declspec(dllexport) void  Framework_Ecs_SetEmitterSourceRect(int entity, float srcX, float srcY, float srcW, float srcH);

    // Emitter control
    __declspec(dllexport) void  Framework_Ecs_EmitterStart(int entity);
    __declspec(dllexport) void  Framework_Ecs_EmitterStop(int entity);
    __declspec(dllexport) void  Framework_Ecs_EmitterBurst(int entity, int count);  // Emit burst of particles
    __declspec(dllexport) bool  Framework_Ecs_EmitterIsActive(int entity);
    __declspec(dllexport) int   Framework_Ecs_EmitterGetParticleCount(int entity);  // Current active particles
    __declspec(dllexport) void  Framework_Ecs_EmitterClear(int entity);  // Kill all particles

    // Particle systems update/draw
    __declspec(dllexport) void  Framework_Particles_Update(float dt);  // Update all emitters
    __declspec(dllexport) void  Framework_Particles_Draw();            // Draw all particles

    // ========================================================================
    // ENHANCED PARTICLE SYSTEM - Advanced Emitter Features
    // ========================================================================
    // Emitter shapes
    enum ParticleEmitterShape {
        EMITTER_SHAPE_POINT = 0,      // Emit from single point
        EMITTER_SHAPE_CIRCLE = 1,     // Emit from circle edge or area
        EMITTER_SHAPE_RECTANGLE = 2,  // Emit from rectangle area
        EMITTER_SHAPE_LINE = 3,       // Emit along a line
        EMITTER_SHAPE_RING = 4        // Emit from ring (hollow circle)
    };

    // Blend modes for particles
    enum ParticleBlendMode {
        PARTICLE_BLEND_ALPHA = 0,     // Normal alpha blending
        PARTICLE_BLEND_ADDITIVE = 1,  // Additive (glow effect)
        PARTICLE_BLEND_MULTIPLY = 2   // Multiply
    };

    // Emitter shape configuration
    __declspec(dllexport) void  Framework_Ecs_SetEmitterShape(int entity, int shape);
    __declspec(dllexport) void  Framework_Ecs_SetEmitterShapeRadius(int entity, float radius);  // For circle/ring
    __declspec(dllexport) void  Framework_Ecs_SetEmitterShapeSize(int entity, float width, float height);  // For rectangle
    __declspec(dllexport) void  Framework_Ecs_SetEmitterShapeInnerRadius(int entity, float innerRadius);  // For ring
    __declspec(dllexport) void  Framework_Ecs_SetEmitterShapeLine(int entity, float x1, float y1, float x2, float y2);
    __declspec(dllexport) void  Framework_Ecs_SetEmitterEdgeEmission(int entity, bool edgeOnly);  // Emit from edge vs fill

    // Particle rotation/spin
    __declspec(dllexport) void  Framework_Ecs_SetEmitterRotation(int entity, float startMin, float startMax);  // Initial rotation
    __declspec(dllexport) void  Framework_Ecs_SetEmitterSpin(int entity, float spinMin, float spinMax);  // Rotation speed

    // Blend mode
    __declspec(dllexport) void  Framework_Ecs_SetEmitterBlendMode(int entity, int blendMode);

    // Color gradient (up to 4 color stops over lifetime)
    __declspec(dllexport) void  Framework_Ecs_SetEmitterColorGradient(int entity, int stopCount);  // 2-4 stops
    __declspec(dllexport) void  Framework_Ecs_SetEmitterColorStop(int entity, int stopIndex, float time,
                                                                   unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // Size over lifetime curve (Bezier-like)
    __declspec(dllexport) void  Framework_Ecs_SetEmitterSizeOverLifetime(int entity, float t0Size, float t1Size, float t2Size, float t3Size);

    // Velocity modifiers over lifetime
    __declspec(dllexport) void  Framework_Ecs_SetEmitterDrag(int entity, float drag);  // Velocity damping
    __declspec(dllexport) void  Framework_Ecs_SetEmitterAcceleration(int entity, float ax, float ay);  // Constant acceleration
    __declspec(dllexport) void  Framework_Ecs_SetEmitterRadialAccel(int entity, float radialAccel);  // Toward/away from emitter
    __declspec(dllexport) void  Framework_Ecs_SetEmitterTangentialAccel(int entity, float tangentAccel);  // Perpendicular to radial

    // Noise/turbulence
    __declspec(dllexport) void  Framework_Ecs_SetEmitterNoise(int entity, float strength, float frequency, float scrollSpeed);

    // Particle attractors
    __declspec(dllexport) int   Framework_Particle_CreateAttractor(float x, float y, float strength, float radius);
    __declspec(dllexport) void  Framework_Particle_DestroyAttractor(int attractorId);
    __declspec(dllexport) void  Framework_Particle_SetAttractorPosition(int attractorId, float x, float y);
    __declspec(dllexport) void  Framework_Particle_SetAttractorStrength(int attractorId, float strength);  // Negative = repulsor
    __declspec(dllexport) void  Framework_Particle_SetAttractorRadius(int attractorId, float radius);
    __declspec(dllexport) void  Framework_Particle_SetAttractorFalloff(int attractorId, float falloffPower);  // 1=linear, 2=quadratic
    __declspec(dllexport) int   Framework_Particle_GetAttractorCount();

    // Sub-emitters (particles that spawn particles)
    __declspec(dllexport) void  Framework_Ecs_SetEmitterSubEmitter(int entity, int subEmitterEntity);  // Spawn on death
    __declspec(dllexport) void  Framework_Ecs_SetEmitterSubEmitterOnBirth(int entity, int subEmitterEntity);
    __declspec(dllexport) void  Framework_Ecs_ClearSubEmitters(int entity);

    // Trail rendering (particles leave trails)
    __declspec(dllexport) void  Framework_Ecs_SetEmitterTrail(int entity, bool enabled, int trailLength, float trailWidth);
    __declspec(dllexport) void  Framework_Ecs_SetEmitterTrailColor(int entity, unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // World collision
    __declspec(dllexport) void  Framework_Ecs_SetEmitterCollision(int entity, bool enabled);
    __declspec(dllexport) void  Framework_Ecs_SetEmitterCollisionBounce(int entity, float bounciness);  // 0-1
    __declspec(dllexport) void  Framework_Ecs_SetEmitterCollisionFriction(int entity, float friction);
    __declspec(dllexport) void  Framework_Ecs_SetEmitterCollisionLifetimeLoss(int entity, float lifetimeLoss);  // Lose life on bounce
    __declspec(dllexport) void  Framework_Ecs_SetEmitterCollisionKillOnCollide(int entity, bool kill);

    // Animation (sprite sheet particles)
    __declspec(dllexport) void  Framework_Ecs_SetEmitterAnimation(int entity, int columns, int rows, float fps, bool randomStart);

    // Texture sheet (multiple particle textures)
    __declspec(dllexport) void  Framework_Ecs_SetEmitterTextureSheet(int entity, int textureHandle, int columns, int rows);
    __declspec(dllexport) void  Framework_Ecs_SetEmitterRandomTexture(int entity, bool randomize);  // Pick random frame

    // Sorting
    __declspec(dllexport) void  Framework_Ecs_SetEmitterSortMode(int entity, int sortMode);  // 0=none, 1=age, 2=distance

    // Pre-warming (simulate particles before game starts)
    __declspec(dllexport) void  Framework_Ecs_EmitterPrewarm(int entity, float simulateTime);

    // Particle pool statistics
    __declspec(dllexport) int   Framework_Particles_GetTotalCount();      // All active particles
    __declspec(dllexport) int   Framework_Particles_GetEmitterCount();    // Number of emitters
    __declspec(dllexport) void  Framework_Particles_SetGlobalTimeScale(float scale);

    // ========================================================================
    // UI SYSTEM
    // ========================================================================
    // UI Element lifecycle
    __declspec(dllexport) int   Framework_UI_CreateLabel(const char* text, float x, float y);
    __declspec(dllexport) int   Framework_UI_CreateButton(const char* text, float x, float y, float width, float height);
    __declspec(dllexport) int   Framework_UI_CreatePanel(float x, float y, float width, float height);
    __declspec(dllexport) int   Framework_UI_CreateSlider(float x, float y, float width, float minVal, float maxVal, float initialVal);
    __declspec(dllexport) int   Framework_UI_CreateCheckbox(const char* text, float x, float y, bool initialState);
    __declspec(dllexport) int   Framework_UI_CreateTextInput(float x, float y, float width, float height, const char* placeholder);
    __declspec(dllexport) int   Framework_UI_CreateProgressBar(float x, float y, float width, float height, float initialValue);
    __declspec(dllexport) int   Framework_UI_CreateImage(int textureHandle, float x, float y, float width, float height);
    __declspec(dllexport) void  Framework_UI_Destroy(int elementId);
    __declspec(dllexport) void  Framework_UI_DestroyAll();
    __declspec(dllexport) bool  Framework_UI_IsValid(int elementId);

    // UI Element properties - Common
    __declspec(dllexport) void  Framework_UI_SetPosition(int elementId, float x, float y);
    __declspec(dllexport) void  Framework_UI_SetSize(int elementId, float width, float height);
    __declspec(dllexport) void  Framework_UI_SetAnchor(int elementId, int anchor);  // UIAnchor enum
    __declspec(dllexport) void  Framework_UI_SetVisible(int elementId, bool visible);
    __declspec(dllexport) void  Framework_UI_SetEnabled(int elementId, bool enabled);
    __declspec(dllexport) void  Framework_UI_SetParent(int elementId, int parentId);  // -1 for no parent
    __declspec(dllexport) void  Framework_UI_SetLayer(int elementId, int layer);  // Higher = drawn on top
    __declspec(dllexport) float Framework_UI_GetX(int elementId);
    __declspec(dllexport) float Framework_UI_GetY(int elementId);
    __declspec(dllexport) float Framework_UI_GetWidth(int elementId);
    __declspec(dllexport) float Framework_UI_GetHeight(int elementId);
    __declspec(dllexport) int   Framework_UI_GetState(int elementId);  // UIState enum
    __declspec(dllexport) int   Framework_UI_GetType(int elementId);   // UIElementType enum
    __declspec(dllexport) bool  Framework_UI_IsVisible(int elementId);
    __declspec(dllexport) bool  Framework_UI_IsEnabled(int elementId);

    // UI Element properties - Text/Font
    __declspec(dllexport) void  Framework_UI_SetText(int elementId, const char* text);
    __declspec(dllexport) const char* Framework_UI_GetText(int elementId);
    __declspec(dllexport) void  Framework_UI_SetFont(int elementId, int fontHandle);
    __declspec(dllexport) void  Framework_UI_SetFontSize(int elementId, float size);
    __declspec(dllexport) void  Framework_UI_SetTextColor(int elementId, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_UI_SetTextAlign(int elementId, int anchor);  // Use UIAnchor for alignment

    // UI Element properties - Colors
    __declspec(dllexport) void  Framework_UI_SetBackgroundColor(int elementId, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_UI_SetBorderColor(int elementId, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_UI_SetHoverColor(int elementId, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_UI_SetPressedColor(int elementId, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_UI_SetDisabledColor(int elementId, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_UI_SetBorderWidth(int elementId, float width);
    __declspec(dllexport) void  Framework_UI_SetCornerRadius(int elementId, float radius);
    __declspec(dllexport) void  Framework_UI_SetPadding(int elementId, float left, float top, float right, float bottom);

    // UI Element properties - Value-based (Slider, ProgressBar, Checkbox)
    __declspec(dllexport) void  Framework_UI_SetValue(int elementId, float value);
    __declspec(dllexport) float Framework_UI_GetValue(int elementId);
    __declspec(dllexport) void  Framework_UI_SetMinMax(int elementId, float minVal, float maxVal);
    __declspec(dllexport) void  Framework_UI_SetChecked(int elementId, bool checked);
    __declspec(dllexport) bool  Framework_UI_IsChecked(int elementId);

    // UI Element properties - TextInput specific
    __declspec(dllexport) void  Framework_UI_SetPlaceholder(int elementId, const char* text);
    __declspec(dllexport) void  Framework_UI_SetMaxLength(int elementId, int maxLength);
    __declspec(dllexport) void  Framework_UI_SetPasswordMode(int elementId, bool isPassword);
    __declspec(dllexport) void  Framework_UI_SetCursorPosition(int elementId, int position);
    __declspec(dllexport) int   Framework_UI_GetCursorPosition(int elementId);

    // UI Element properties - Image specific
    __declspec(dllexport) void  Framework_UI_SetTexture(int elementId, int textureHandle);
    __declspec(dllexport) void  Framework_UI_SetSourceRect(int elementId, float srcX, float srcY, float srcW, float srcH);
    __declspec(dllexport) void  Framework_UI_SetTint(int elementId, unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // UI Callbacks
    __declspec(dllexport) void  Framework_UI_SetClickCallback(int elementId, UICallback callback);
    __declspec(dllexport) void  Framework_UI_SetHoverCallback(int elementId, UICallback callback);
    __declspec(dllexport) void  Framework_UI_SetValueChangedCallback(int elementId, UIValueCallback callback);
    __declspec(dllexport) void  Framework_UI_SetTextChangedCallback(int elementId, UITextCallback callback);

    // UI System update/draw
    __declspec(dllexport) void  Framework_UI_Update();       // Process input, update states
    __declspec(dllexport) void  Framework_UI_Draw();         // Draw all visible UI elements
    __declspec(dllexport) int   Framework_UI_GetHovered();   // Returns element under mouse, -1 if none
    __declspec(dllexport) int   Framework_UI_GetFocused();   // Returns focused element, -1 if none
    __declspec(dllexport) void  Framework_UI_SetFocus(int elementId);  // -1 to clear focus
    __declspec(dllexport) bool  Framework_UI_HasFocus();     // True if any UI element has focus

    // UI Layout helpers
    __declspec(dllexport) void  Framework_UI_LayoutVertical(int parentId, float spacing, float paddingX, float paddingY);
    __declspec(dllexport) void  Framework_UI_LayoutHorizontal(int parentId, float spacing, float paddingX, float paddingY);

    // ========================================================================
    // PHYSICS SYSTEM - 2D Rigid Body Physics
    // ========================================================================
    // World settings
    __declspec(dllexport) void  Framework_Physics_SetGravity(float gx, float gy);
    __declspec(dllexport) void  Framework_Physics_GetGravity(float* gx, float* gy);
    __declspec(dllexport) void  Framework_Physics_SetIterations(int velocityIterations, int positionIterations);
    __declspec(dllexport) void  Framework_Physics_SetEnabled(bool enabled);
    __declspec(dllexport) bool  Framework_Physics_IsEnabled();

    // Physics body creation/destruction
    __declspec(dllexport) int   Framework_Physics_CreateBody(int bodyType, float x, float y);  // Returns body handle
    __declspec(dllexport) void  Framework_Physics_DestroyBody(int bodyHandle);
    __declspec(dllexport) bool  Framework_Physics_IsBodyValid(int bodyHandle);
    __declspec(dllexport) void  Framework_Physics_DestroyAllBodies();

    // Body type
    __declspec(dllexport) void  Framework_Physics_SetBodyType(int bodyHandle, int bodyType);  // PhysicsBodyType enum
    __declspec(dllexport) int   Framework_Physics_GetBodyType(int bodyHandle);

    // Body transform
    __declspec(dllexport) void  Framework_Physics_SetBodyPosition(int bodyHandle, float x, float y);
    __declspec(dllexport) void  Framework_Physics_GetBodyPosition(int bodyHandle, float* x, float* y);
    __declspec(dllexport) void  Framework_Physics_SetBodyRotation(int bodyHandle, float radians);
    __declspec(dllexport) float Framework_Physics_GetBodyRotation(int bodyHandle);

    // Body dynamics
    __declspec(dllexport) void  Framework_Physics_SetBodyVelocity(int bodyHandle, float vx, float vy);
    __declspec(dllexport) void  Framework_Physics_GetBodyVelocity(int bodyHandle, float* vx, float* vy);
    __declspec(dllexport) void  Framework_Physics_SetBodyAngularVelocity(int bodyHandle, float omega);
    __declspec(dllexport) float Framework_Physics_GetBodyAngularVelocity(int bodyHandle);
    __declspec(dllexport) void  Framework_Physics_ApplyForce(int bodyHandle, float fx, float fy);
    __declspec(dllexport) void  Framework_Physics_ApplyForceAtPoint(int bodyHandle, float fx, float fy, float px, float py);
    __declspec(dllexport) void  Framework_Physics_ApplyImpulse(int bodyHandle, float ix, float iy);
    __declspec(dllexport) void  Framework_Physics_ApplyTorque(int bodyHandle, float torque);

    // Body properties
    __declspec(dllexport) void  Framework_Physics_SetBodyMass(int bodyHandle, float mass);
    __declspec(dllexport) float Framework_Physics_GetBodyMass(int bodyHandle);
    __declspec(dllexport) void  Framework_Physics_SetBodyRestitution(int bodyHandle, float restitution);  // Bounciness 0-1
    __declspec(dllexport) float Framework_Physics_GetBodyRestitution(int bodyHandle);
    __declspec(dllexport) void  Framework_Physics_SetBodyFriction(int bodyHandle, float friction);  // 0-1
    __declspec(dllexport) float Framework_Physics_GetBodyFriction(int bodyHandle);
    __declspec(dllexport) void  Framework_Physics_SetBodyGravityScale(int bodyHandle, float scale);  // 0 = no gravity
    __declspec(dllexport) float Framework_Physics_GetBodyGravityScale(int bodyHandle);
    __declspec(dllexport) void  Framework_Physics_SetBodyLinearDamping(int bodyHandle, float damping);
    __declspec(dllexport) void  Framework_Physics_SetBodyAngularDamping(int bodyHandle, float damping);
    __declspec(dllexport) void  Framework_Physics_SetBodyFixedRotation(int bodyHandle, bool fixed);
    __declspec(dllexport) bool  Framework_Physics_IsBodyFixedRotation(int bodyHandle);
    __declspec(dllexport) void  Framework_Physics_SetBodySleepingAllowed(int bodyHandle, bool allowed);
    __declspec(dllexport) void  Framework_Physics_WakeBody(int bodyHandle);
    __declspec(dllexport) bool  Framework_Physics_IsBodyAwake(int bodyHandle);

    // Collision shapes - attach to body
    __declspec(dllexport) void  Framework_Physics_SetBodyCircle(int bodyHandle, float radius);
    __declspec(dllexport) void  Framework_Physics_SetBodyCircleOffset(int bodyHandle, float radius, float offsetX, float offsetY);
    __declspec(dllexport) void  Framework_Physics_SetBodyBox(int bodyHandle, float width, float height);
    __declspec(dllexport) void  Framework_Physics_SetBodyBoxOffset(int bodyHandle, float width, float height, float offsetX, float offsetY);
    __declspec(dllexport) void  Framework_Physics_SetBodyPolygon(int bodyHandle, const float* vertices, int vertexCount);  // pairs of x,y
    __declspec(dllexport) int   Framework_Physics_GetBodyShapeType(int bodyHandle);  // CollisionShapeType enum

    // Collision filtering
    __declspec(dllexport) void  Framework_Physics_SetBodyLayer(int bodyHandle, unsigned int layer);      // Bitmask layer
    __declspec(dllexport) void  Framework_Physics_SetBodyMask(int bodyHandle, unsigned int mask);        // Bitmask of layers to collide with
    __declspec(dllexport) void  Framework_Physics_SetBodyTrigger(int bodyHandle, bool isTrigger);        // Triggers don't resolve collisions
    __declspec(dllexport) bool  Framework_Physics_IsBodyTrigger(int bodyHandle);

    // Entity binding - link physics body to ECS entity
    __declspec(dllexport) void  Framework_Physics_BindToEntity(int bodyHandle, int entityId);
    __declspec(dllexport) int   Framework_Physics_GetBoundEntity(int bodyHandle);  // Returns -1 if not bound
    __declspec(dllexport) int   Framework_Physics_GetEntityBody(int entityId);     // Returns -1 if no body

    // User data
    __declspec(dllexport) void  Framework_Physics_SetBodyUserData(int bodyHandle, int userData);
    __declspec(dllexport) int   Framework_Physics_GetBodyUserData(int bodyHandle);

    // Collision callbacks
    __declspec(dllexport) void  Framework_Physics_SetCollisionEnterCallback(PhysicsCollisionCallback callback);
    __declspec(dllexport) void  Framework_Physics_SetCollisionStayCallback(PhysicsCollisionCallback callback);
    __declspec(dllexport) void  Framework_Physics_SetCollisionExitCallback(PhysicsCollisionCallback callback);
    __declspec(dllexport) void  Framework_Physics_SetTriggerEnterCallback(PhysicsCollisionCallback callback);
    __declspec(dllexport) void  Framework_Physics_SetTriggerExitCallback(PhysicsCollisionCallback callback);

    // Physics queries
    __declspec(dllexport) int   Framework_Physics_RaycastFirst(float startX, float startY, float dirX, float dirY, float maxDist,
                                                                float* hitX, float* hitY, float* hitNormalX, float* hitNormalY);  // Returns body handle or -1
    __declspec(dllexport) int   Framework_Physics_RaycastAll(float startX, float startY, float dirX, float dirY, float maxDist,
                                                              int* bodyBuffer, int bufferSize);  // Returns count
    __declspec(dllexport) int   Framework_Physics_QueryCircle(float x, float y, float radius, int* bodyBuffer, int bufferSize);
    __declspec(dllexport) int   Framework_Physics_QueryBox(float x, float y, float width, float height, int* bodyBuffer, int bufferSize);
    __declspec(dllexport) bool  Framework_Physics_TestOverlap(int bodyA, int bodyB);

    // Simulation
    __declspec(dllexport) void  Framework_Physics_Step(float dt);  // Advance physics simulation
    __declspec(dllexport) void  Framework_Physics_SyncToEntities();  // Copy body positions to bound entities

    // Debug rendering
    __declspec(dllexport) void  Framework_Physics_SetDebugDraw(bool enabled);
    __declspec(dllexport) bool  Framework_Physics_IsDebugDrawEnabled();
    __declspec(dllexport) void  Framework_Physics_DrawDebug();  // Draw all collision shapes

    // ========================================================================
    // PHYSICS JOINTS - Constraints between bodies
    // ========================================================================
    // Joint types
    enum PhysicsJointType {
        JOINT_TYPE_REVOLUTE = 0,    // Rotation around anchor (hinge)
        JOINT_TYPE_DISTANCE = 1,    // Fixed distance between anchors
        JOINT_TYPE_PRISMATIC = 2,   // Slide along axis (piston)
        JOINT_TYPE_PULLEY = 3,      // Two bodies connected via pulley
        JOINT_TYPE_WELD = 4,        // Bodies welded together (rigid)
        JOINT_TYPE_MOTOR = 5,       // Motor joint for driven movement
        JOINT_TYPE_WHEEL = 6,       // Wheel/suspension joint
        JOINT_TYPE_ROPE = 7         // Maximum distance constraint
    };

    // Joint creation (returns joint handle)
    __declspec(dllexport) int   Framework_Joint_CreateRevolute(int bodyA, int bodyB, float anchorX, float anchorY);
    __declspec(dllexport) int   Framework_Joint_CreateDistance(int bodyA, int bodyB, float anchorAX, float anchorAY, float anchorBX, float anchorBY);
    __declspec(dllexport) int   Framework_Joint_CreatePrismatic(int bodyA, int bodyB, float anchorX, float anchorY, float axisX, float axisY);
    __declspec(dllexport) int   Framework_Joint_CreatePulley(int bodyA, int bodyB, float groundAX, float groundAY, float groundBX, float groundBY, float anchorAX, float anchorAY, float anchorBX, float anchorBY, float ratio);
    __declspec(dllexport) int   Framework_Joint_CreateWeld(int bodyA, int bodyB, float anchorX, float anchorY);
    __declspec(dllexport) int   Framework_Joint_CreateMotor(int bodyA, int bodyB);
    __declspec(dllexport) int   Framework_Joint_CreateWheel(int bodyA, int bodyB, float anchorX, float anchorY, float axisX, float axisY);
    __declspec(dllexport) int   Framework_Joint_CreateRope(int bodyA, int bodyB, float anchorAX, float anchorAY, float anchorBX, float anchorBY, float maxLength);

    // Joint destruction
    __declspec(dllexport) void  Framework_Joint_Destroy(int jointHandle);
    __declspec(dllexport) void  Framework_Joint_DestroyAll();
    __declspec(dllexport) bool  Framework_Joint_IsValid(int jointHandle);
    __declspec(dllexport) int   Framework_Joint_GetType(int jointHandle);

    // Joint queries
    __declspec(dllexport) int   Framework_Joint_GetBodyA(int jointHandle);
    __declspec(dllexport) int   Framework_Joint_GetBodyB(int jointHandle);
    __declspec(dllexport) void  Framework_Joint_GetAnchorA(int jointHandle, float* x, float* y);
    __declspec(dllexport) void  Framework_Joint_GetAnchorB(int jointHandle, float* x, float* y);
    __declspec(dllexport) void  Framework_Joint_GetReactionForce(int jointHandle, float* fx, float* fy);
    __declspec(dllexport) float Framework_Joint_GetReactionTorque(int jointHandle);

    // Revolute joint configuration (hinge)
    __declspec(dllexport) void  Framework_Joint_SetRevoluteLimits(int jointHandle, float lowerAngle, float upperAngle);
    __declspec(dllexport) void  Framework_Joint_GetRevoluteLimits(int jointHandle, float* lowerAngle, float* upperAngle);
    __declspec(dllexport) void  Framework_Joint_EnableRevoluteLimits(int jointHandle, bool enable);
    __declspec(dllexport) bool  Framework_Joint_AreRevoluteLimitsEnabled(int jointHandle);
    __declspec(dllexport) void  Framework_Joint_SetRevoluteMotor(int jointHandle, float speed, float maxTorque);
    __declspec(dllexport) void  Framework_Joint_EnableRevoluteMotor(int jointHandle, bool enable);
    __declspec(dllexport) bool  Framework_Joint_IsRevoluteMotorEnabled(int jointHandle);
    __declspec(dllexport) float Framework_Joint_GetRevoluteAngle(int jointHandle);
    __declspec(dllexport) float Framework_Joint_GetRevoluteSpeed(int jointHandle);

    // Distance joint configuration (spring)
    __declspec(dllexport) void  Framework_Joint_SetDistanceLength(int jointHandle, float length);
    __declspec(dllexport) float Framework_Joint_GetDistanceLength(int jointHandle);
    __declspec(dllexport) void  Framework_Joint_SetDistanceMinMax(int jointHandle, float minLength, float maxLength);
    __declspec(dllexport) void  Framework_Joint_SetDistanceStiffness(int jointHandle, float stiffness);  // Spring stiffness
    __declspec(dllexport) float Framework_Joint_GetDistanceStiffness(int jointHandle);
    __declspec(dllexport) void  Framework_Joint_SetDistanceDamping(int jointHandle, float damping);
    __declspec(dllexport) float Framework_Joint_GetDistanceDamping(int jointHandle);

    // Prismatic joint configuration (slider/piston)
    __declspec(dllexport) void  Framework_Joint_SetPrismaticLimits(int jointHandle, float lowerTranslation, float upperTranslation);
    __declspec(dllexport) void  Framework_Joint_GetPrismaticLimits(int jointHandle, float* lower, float* upper);
    __declspec(dllexport) void  Framework_Joint_EnablePrismaticLimits(int jointHandle, bool enable);
    __declspec(dllexport) bool  Framework_Joint_ArePrismaticLimitsEnabled(int jointHandle);
    __declspec(dllexport) void  Framework_Joint_SetPrismaticMotor(int jointHandle, float speed, float maxForce);
    __declspec(dllexport) void  Framework_Joint_EnablePrismaticMotor(int jointHandle, bool enable);
    __declspec(dllexport) bool  Framework_Joint_IsPrismaticMotorEnabled(int jointHandle);
    __declspec(dllexport) float Framework_Joint_GetPrismaticTranslation(int jointHandle);
    __declspec(dllexport) float Framework_Joint_GetPrismaticSpeed(int jointHandle);

    // Motor joint configuration
    __declspec(dllexport) void  Framework_Joint_SetMotorTarget(int jointHandle, float targetX, float targetY, float targetAngle);
    __declspec(dllexport) void  Framework_Joint_SetMotorMaxForce(int jointHandle, float maxForce);
    __declspec(dllexport) void  Framework_Joint_SetMotorMaxTorque(int jointHandle, float maxTorque);
    __declspec(dllexport) void  Framework_Joint_SetMotorCorrectionFactor(int jointHandle, float factor);  // 0-1

    // Wheel joint configuration (suspension)
    __declspec(dllexport) void  Framework_Joint_SetWheelMotor(int jointHandle, float speed, float maxTorque);
    __declspec(dllexport) void  Framework_Joint_EnableWheelMotor(int jointHandle, bool enable);
    __declspec(dllexport) bool  Framework_Joint_IsWheelMotorEnabled(int jointHandle);
    __declspec(dllexport) void  Framework_Joint_SetWheelStiffness(int jointHandle, float stiffness);
    __declspec(dllexport) void  Framework_Joint_SetWheelDamping(int jointHandle, float damping);

    // Rope joint configuration
    __declspec(dllexport) void  Framework_Joint_SetRopeMaxLength(int jointHandle, float maxLength);
    __declspec(dllexport) float Framework_Joint_GetRopeMaxLength(int jointHandle);

    // General joint properties
    __declspec(dllexport) void  Framework_Joint_SetCollideConnected(int jointHandle, bool collide);
    __declspec(dllexport) bool  Framework_Joint_GetCollideConnected(int jointHandle);
    __declspec(dllexport) void  Framework_Joint_SetUserData(int jointHandle, int userData);
    __declspec(dllexport) int   Framework_Joint_GetUserData(int jointHandle);

    // Joint count
    __declspec(dllexport) int   Framework_Joint_GetCount();
    __declspec(dllexport) int   Framework_Joint_GetByIndex(int index);  // Get joint handle by index

    // Joint debug drawing
    __declspec(dllexport) void  Framework_Joint_DrawDebug();

    // ========================================================================
    // BEHAVIOR TREES - AI Decision Making System
    // ========================================================================
    // Node status
    enum BTNodeStatus {
        BT_SUCCESS = 0,
        BT_FAILURE = 1,
        BT_RUNNING = 2
    };

    // Node types
    enum BTNodeType {
        BT_NODE_SELECTOR = 0,      // Runs children until one succeeds (OR)
        BT_NODE_SEQUENCE = 1,      // Runs children until one fails (AND)
        BT_NODE_PARALLEL = 2,      // Runs all children simultaneously
        BT_NODE_DECORATOR = 3,     // Modifies child behavior
        BT_NODE_ACTION = 4,        // Leaf node that performs action
        BT_NODE_CONDITION = 5      // Leaf node that checks condition
    };

    // Decorator types
    enum BTDecoratorType {
        BT_DEC_INVERTER = 0,       // Inverts result
        BT_DEC_SUCCEEDER = 1,      // Always returns success
        BT_DEC_FAILER = 2,         // Always returns failure
        BT_DEC_REPEATER = 3,       // Repeats N times or forever
        BT_DEC_REPEAT_UNTIL_FAIL = 4,
        BT_DEC_REPEAT_UNTIL_SUCCESS = 5,
        BT_DEC_COOLDOWN = 6,       // Time-based cooldown
        BT_DEC_LIMITER = 7         // Limits execution count
    };

    // Parallel policy
    enum BTParallelPolicy {
        BT_PARALLEL_REQUIRE_ONE = 0,   // Succeed if one child succeeds
        BT_PARALLEL_REQUIRE_ALL = 1    // Succeed only if all children succeed
    };

    // Callback types
    typedef int (*BTActionCallback)(int treeId, int nodeId, int entityId, float dt, void* userData);
    typedef bool (*BTConditionCallback)(int treeId, int nodeId, int entityId, void* userData);

    // Tree management
    __declspec(dllexport) int   Framework_BT_CreateTree(const char* name);
    __declspec(dllexport) void  Framework_BT_DestroyTree(int treeId);
    __declspec(dllexport) int   Framework_BT_GetTree(const char* name);
    __declspec(dllexport) bool  Framework_BT_IsTreeValid(int treeId);
    __declspec(dllexport) int   Framework_BT_CloneTree(int treeId, const char* newName);

    // Node creation (returns node ID within tree)
    __declspec(dllexport) int   Framework_BT_CreateSelector(int treeId, int parentId);
    __declspec(dllexport) int   Framework_BT_CreateSequence(int treeId, int parentId);
    __declspec(dllexport) int   Framework_BT_CreateParallel(int treeId, int parentId, int successPolicy, int failurePolicy);
    __declspec(dllexport) int   Framework_BT_CreateAction(int treeId, int parentId, const char* actionName);
    __declspec(dllexport) int   Framework_BT_CreateCondition(int treeId, int parentId, const char* conditionName);

    // Decorator creation
    __declspec(dllexport) int   Framework_BT_CreateInverter(int treeId, int parentId);
    __declspec(dllexport) int   Framework_BT_CreateSucceeder(int treeId, int parentId);
    __declspec(dllexport) int   Framework_BT_CreateFailer(int treeId, int parentId);
    __declspec(dllexport) int   Framework_BT_CreateRepeater(int treeId, int parentId, int repeatCount);  // -1 = forever
    __declspec(dllexport) int   Framework_BT_CreateRepeatUntilFail(int treeId, int parentId);
    __declspec(dllexport) int   Framework_BT_CreateRepeatUntilSuccess(int treeId, int parentId);
    __declspec(dllexport) int   Framework_BT_CreateCooldown(int treeId, int parentId, float cooldownTime);
    __declspec(dllexport) int   Framework_BT_CreateLimiter(int treeId, int parentId, int maxExecutions);

    // Node configuration
    __declspec(dllexport) void  Framework_BT_SetNodeName(int treeId, int nodeId, const char* name);
    __declspec(dllexport) const char* Framework_BT_GetNodeName(int treeId, int nodeId);
    __declspec(dllexport) int   Framework_BT_GetNodeType(int treeId, int nodeId);
    __declspec(dllexport) int   Framework_BT_GetNodeParent(int treeId, int nodeId);
    __declspec(dllexport) int   Framework_BT_GetNodeChildCount(int treeId, int nodeId);
    __declspec(dllexport) int   Framework_BT_GetNodeChild(int treeId, int nodeId, int childIndex);
    __declspec(dllexport) void  Framework_BT_RemoveNode(int treeId, int nodeId);

    // Callback registration
    __declspec(dllexport) void  Framework_BT_RegisterAction(const char* actionName, BTActionCallback callback, void* userData);
    __declspec(dllexport) void  Framework_BT_RegisterCondition(const char* conditionName, BTConditionCallback callback, void* userData);
    __declspec(dllexport) void  Framework_BT_UnregisterAction(const char* actionName);
    __declspec(dllexport) void  Framework_BT_UnregisterCondition(const char* conditionName);

    // Tree execution
    __declspec(dllexport) int   Framework_BT_Execute(int treeId, int entityId, float dt);
    __declspec(dllexport) void  Framework_BT_Reset(int treeId);
    __declspec(dllexport) void  Framework_BT_Abort(int treeId);
    __declspec(dllexport) int   Framework_BT_GetLastStatus(int treeId);
    __declspec(dllexport) int   Framework_BT_GetRunningNode(int treeId);

    // Blackboard (shared data for tree)
    __declspec(dllexport) void  Framework_BT_SetBlackboardInt(int treeId, const char* key, int value);
    __declspec(dllexport) int   Framework_BT_GetBlackboardInt(int treeId, const char* key, int defaultValue);
    __declspec(dllexport) void  Framework_BT_SetBlackboardFloat(int treeId, const char* key, float value);
    __declspec(dllexport) float Framework_BT_GetBlackboardFloat(int treeId, const char* key, float defaultValue);
    __declspec(dllexport) void  Framework_BT_SetBlackboardBool(int treeId, const char* key, bool value);
    __declspec(dllexport) bool  Framework_BT_GetBlackboardBool(int treeId, const char* key, bool defaultValue);
    __declspec(dllexport) void  Framework_BT_SetBlackboardString(int treeId, const char* key, const char* value);
    __declspec(dllexport) const char* Framework_BT_GetBlackboardString(int treeId, const char* key, const char* defaultValue);
    __declspec(dllexport) void  Framework_BT_SetBlackboardVector2(int treeId, const char* key, float x, float y);
    __declspec(dllexport) void  Framework_BT_GetBlackboardVector2(int treeId, const char* key, float* x, float* y);
    __declspec(dllexport) void  Framework_BT_ClearBlackboard(int treeId);
    __declspec(dllexport) bool  Framework_BT_HasBlackboardKey(int treeId, const char* key);
    __declspec(dllexport) void  Framework_BT_RemoveBlackboardKey(int treeId, const char* key);

    // Built-in actions (commonly used)
    __declspec(dllexport) void  Framework_BT_RegisterBuiltinActions();  // Registers: Wait, Log, SetBlackboard, etc.

    // Debug
    __declspec(dllexport) void  Framework_BT_SetDebugEnabled(int treeId, bool enabled);
    __declspec(dllexport) bool  Framework_BT_IsDebugEnabled(int treeId);
    __declspec(dllexport) int   Framework_BT_GetTreeCount();
    __declspec(dllexport) int   Framework_BT_GetNodeCount(int treeId);

    // ========================================================================
    // ANIMATION STATE MACHINE - Blend Trees and State-based Animation
    // ========================================================================
    // State machine types
    enum AnimStateType {
        ANIM_STATE_SINGLE = 0,     // Single animation clip
        ANIM_STATE_BLEND_1D = 1,   // Blend between clips based on 1D parameter
        ANIM_STATE_BLEND_2D = 2    // Blend between clips based on 2D parameter
    };

    // Transition condition types
    enum AnimConditionType {
        ANIM_COND_GREATER = 0,     // param > threshold
        ANIM_COND_LESS = 1,        // param < threshold
        ANIM_COND_EQUALS = 2,      // param == threshold (with epsilon)
        ANIM_COND_NOT_EQUALS = 3,  // param != threshold
        ANIM_COND_TRUE = 4,        // bool param is true
        ANIM_COND_FALSE = 5        // bool param is false
    };

    // Controller management
    __declspec(dllexport) int   Framework_AnimCtrl_Create(const char* name);
    __declspec(dllexport) void  Framework_AnimCtrl_Destroy(int controllerId);
    __declspec(dllexport) int   Framework_AnimCtrl_Get(const char* name);
    __declspec(dllexport) bool  Framework_AnimCtrl_IsValid(int controllerId);
    __declspec(dllexport) int   Framework_AnimCtrl_Clone(int controllerId, const char* newName);

    // State management
    __declspec(dllexport) int   Framework_AnimCtrl_AddState(int controllerId, const char* stateName, int animClipId);
    __declspec(dllexport) int   Framework_AnimCtrl_AddBlendState1D(int controllerId, const char* stateName, const char* paramName);
    __declspec(dllexport) int   Framework_AnimCtrl_AddBlendState2D(int controllerId, const char* stateName, const char* paramX, const char* paramY);
    __declspec(dllexport) void  Framework_AnimCtrl_RemoveState(int controllerId, int stateId);
    __declspec(dllexport) int   Framework_AnimCtrl_GetState(int controllerId, const char* stateName);
    __declspec(dllexport) int   Framework_AnimCtrl_GetStateCount(int controllerId);
    __declspec(dllexport) void  Framework_AnimCtrl_SetDefaultState(int controllerId, int stateId);
    __declspec(dllexport) int   Framework_AnimCtrl_GetDefaultState(int controllerId);

    // Blend state configuration
    __declspec(dllexport) void  Framework_AnimCtrl_AddBlendClip(int controllerId, int stateId, int animClipId, float threshold);  // 1D blend
    __declspec(dllexport) void  Framework_AnimCtrl_AddBlendClip2D(int controllerId, int stateId, int animClipId, float x, float y);  // 2D blend
    __declspec(dllexport) int   Framework_AnimCtrl_GetBlendClipCount(int controllerId, int stateId);

    // State properties
    __declspec(dllexport) void  Framework_AnimCtrl_SetStateSpeed(int controllerId, int stateId, float speed);
    __declspec(dllexport) float Framework_AnimCtrl_GetStateSpeed(int controllerId, int stateId);
    __declspec(dllexport) void  Framework_AnimCtrl_SetStateLoop(int controllerId, int stateId, bool loop);
    __declspec(dllexport) bool  Framework_AnimCtrl_GetStateLoop(int controllerId, int stateId);

    // Transition management
    __declspec(dllexport) int   Framework_AnimCtrl_AddTransition(int controllerId, int fromState, int toState, float duration);
    __declspec(dllexport) void  Framework_AnimCtrl_RemoveTransition(int controllerId, int transitionId);
    __declspec(dllexport) int   Framework_AnimCtrl_GetTransitionCount(int controllerId);
    __declspec(dllexport) void  Framework_AnimCtrl_SetTransitionDuration(int controllerId, int transitionId, float duration);
    __declspec(dllexport) float Framework_AnimCtrl_GetTransitionDuration(int controllerId, int transitionId);

    // Any-state transitions (can trigger from any state)
    __declspec(dllexport) int   Framework_AnimCtrl_AddAnyStateTransition(int controllerId, int toState, float duration);

    // Transition conditions
    __declspec(dllexport) void  Framework_AnimCtrl_AddCondition(int controllerId, int transitionId, const char* paramName, int conditionType, float threshold);
    __declspec(dllexport) void  Framework_AnimCtrl_AddBoolCondition(int controllerId, int transitionId, const char* paramName, bool value);
    __declspec(dllexport) void  Framework_AnimCtrl_AddTriggerCondition(int controllerId, int transitionId, const char* triggerName);
    __declspec(dllexport) void  Framework_AnimCtrl_ClearConditions(int controllerId, int transitionId);
    __declspec(dllexport) int   Framework_AnimCtrl_GetConditionCount(int controllerId, int transitionId);

    // Exit time (auto-transition when animation ends)
    __declspec(dllexport) void  Framework_AnimCtrl_SetExitTime(int controllerId, int transitionId, bool hasExitTime, float exitTimeNormalized);
    __declspec(dllexport) bool  Framework_AnimCtrl_HasExitTime(int controllerId, int transitionId);

    // Parameters (shared state for controller)
    __declspec(dllexport) void  Framework_AnimCtrl_SetFloat(int controllerId, const char* paramName, float value);
    __declspec(dllexport) float Framework_AnimCtrl_GetFloat(int controllerId, const char* paramName, float defaultValue);
    __declspec(dllexport) void  Framework_AnimCtrl_SetInt(int controllerId, const char* paramName, int value);
    __declspec(dllexport) int   Framework_AnimCtrl_GetInt(int controllerId, const char* paramName, int defaultValue);
    __declspec(dllexport) void  Framework_AnimCtrl_SetBool(int controllerId, const char* paramName, bool value);
    __declspec(dllexport) bool  Framework_AnimCtrl_GetBool(int controllerId, const char* paramName, bool defaultValue);
    __declspec(dllexport) void  Framework_AnimCtrl_SetTrigger(int controllerId, const char* triggerName);
    __declspec(dllexport) void  Framework_AnimCtrl_ResetTrigger(int controllerId, const char* triggerName);
    __declspec(dllexport) bool  Framework_AnimCtrl_HasParameter(int controllerId, const char* paramName);

    // Controller instance (bound to entity)
    __declspec(dllexport) int   Framework_AnimCtrl_CreateInstance(int controllerId, int entityId);
    __declspec(dllexport) void  Framework_AnimCtrl_DestroyInstance(int instanceId);
    __declspec(dllexport) bool  Framework_AnimCtrl_IsInstanceValid(int instanceId);

    // Instance state
    __declspec(dllexport) void  Framework_AnimCtrl_UpdateInstance(int instanceId, float dt);
    __declspec(dllexport) int   Framework_AnimCtrl_GetCurrentState(int instanceId);
    __declspec(dllexport) const char* Framework_AnimCtrl_GetCurrentStateName(int instanceId);
    __declspec(dllexport) bool  Framework_AnimCtrl_IsInTransition(int instanceId);
    __declspec(dllexport) float Framework_AnimCtrl_GetTransitionProgress(int instanceId);
    __declspec(dllexport) float Framework_AnimCtrl_GetNormalizedTime(int instanceId);  // 0-1 in current state

    // Instance parameters (override controller defaults)
    __declspec(dllexport) void  Framework_AnimCtrl_InstanceSetFloat(int instanceId, const char* paramName, float value);
    __declspec(dllexport) float Framework_AnimCtrl_InstanceGetFloat(int instanceId, const char* paramName, float defaultValue);
    __declspec(dllexport) void  Framework_AnimCtrl_InstanceSetInt(int instanceId, const char* paramName, int value);
    __declspec(dllexport) int   Framework_AnimCtrl_InstanceGetInt(int instanceId, const char* paramName, int defaultValue);
    __declspec(dllexport) void  Framework_AnimCtrl_InstanceSetBool(int instanceId, const char* paramName, bool value);
    __declspec(dllexport) bool  Framework_AnimCtrl_InstanceGetBool(int instanceId, const char* paramName, bool defaultValue);
    __declspec(dllexport) void  Framework_AnimCtrl_InstanceSetTrigger(int instanceId, const char* triggerName);
    __declspec(dllexport) void  Framework_AnimCtrl_InstanceResetTrigger(int instanceId, const char* triggerName);

    // Force state change
    __declspec(dllexport) void  Framework_AnimCtrl_ForceState(int instanceId, int stateId);
    __declspec(dllexport) void  Framework_AnimCtrl_CrossFade(int instanceId, int stateId, float duration);

    // Playback control
    __declspec(dllexport) void  Framework_AnimCtrl_Pause(int instanceId);
    __declspec(dllexport) void  Framework_AnimCtrl_Resume(int instanceId);
    __declspec(dllexport) bool  Framework_AnimCtrl_IsPaused(int instanceId);
    __declspec(dllexport) void  Framework_AnimCtrl_SetSpeed(int instanceId, float speed);
    __declspec(dllexport) float Framework_AnimCtrl_GetSpeed(int instanceId);

    // Callbacks
    typedef void (*AnimStateCallback)(int instanceId, int stateId, void* userData);
    __declspec(dllexport) void  Framework_AnimCtrl_SetOnStateEnter(int controllerId, AnimStateCallback callback, void* userData);
    __declspec(dllexport) void  Framework_AnimCtrl_SetOnStateExit(int controllerId, AnimStateCallback callback, void* userData);

    // Debug
    __declspec(dllexport) int   Framework_AnimCtrl_GetControllerCount();
    __declspec(dllexport) int   Framework_AnimCtrl_GetInstanceCount();

    // ========================================================================
    // INPUT MANAGER - Action-based Input System
    // ========================================================================
    // Input source types for binding
    enum InputSourceType {
        INPUT_SOURCE_KEYBOARD = 0,
        INPUT_SOURCE_MOUSE_BUTTON = 1,
        INPUT_SOURCE_MOUSE_AXIS = 2,
        INPUT_SOURCE_GAMEPAD_BUTTON = 3,
        INPUT_SOURCE_GAMEPAD_AXIS = 4,
        INPUT_SOURCE_GAMEPAD_TRIGGER = 5
    };

    // Mouse axes
    enum MouseAxis {
        MOUSE_AXIS_X = 0,
        MOUSE_AXIS_Y = 1,
        MOUSE_AXIS_WHEEL = 2,
        MOUSE_AXIS_WHEEL_H = 3
    };

    // Gamepad axes (FW_ prefix to avoid conflict with raylib)
    enum FW_GamepadAxis {
        FW_GAMEPAD_AXIS_LEFT_X = 0,
        FW_GAMEPAD_AXIS_LEFT_Y = 1,
        FW_GAMEPAD_AXIS_RIGHT_X = 2,
        FW_GAMEPAD_AXIS_RIGHT_Y = 3,
        FW_GAMEPAD_AXIS_LEFT_TRIGGER = 4,
        FW_GAMEPAD_AXIS_RIGHT_TRIGGER = 5
    };

    // Action management
    __declspec(dllexport) int   Framework_Input_CreateAction(const char* name);  // Returns action handle
    __declspec(dllexport) void  Framework_Input_DestroyAction(int actionHandle);
    __declspec(dllexport) int   Framework_Input_GetAction(const char* name);  // Returns -1 if not found
    __declspec(dllexport) bool  Framework_Input_IsActionValid(int actionHandle);
    __declspec(dllexport) void  Framework_Input_ClearAllActions();

    // Keyboard bindings
    __declspec(dllexport) void  Framework_Input_BindKey(int actionHandle, int keyCode);
    __declspec(dllexport) void  Framework_Input_UnbindKey(int actionHandle, int keyCode);
    __declspec(dllexport) void  Framework_Input_ClearKeyBindings(int actionHandle);

    // Mouse button bindings
    __declspec(dllexport) void  Framework_Input_BindMouseButton(int actionHandle, int button);  // 0=left, 1=right, 2=middle
    __declspec(dllexport) void  Framework_Input_UnbindMouseButton(int actionHandle, int button);

    // Gamepad button bindings
    __declspec(dllexport) void  Framework_Input_BindGamepadButton(int actionHandle, int button);
    __declspec(dllexport) void  Framework_Input_UnbindGamepadButton(int actionHandle, int button);

    // Axis bindings (for analog input actions)
    __declspec(dllexport) void  Framework_Input_BindMouseAxis(int actionHandle, int axis, float scale);  // MouseAxis enum
    __declspec(dllexport) void  Framework_Input_BindGamepadAxis(int actionHandle, int axis, float scale);  // GamepadAxis enum
    __declspec(dllexport) void  Framework_Input_ClearAxisBindings(int actionHandle);

    // Action state queries
    __declspec(dllexport) bool  Framework_Input_IsActionPressed(int actionHandle);   // Just pressed this frame
    __declspec(dllexport) bool  Framework_Input_IsActionDown(int actionHandle);      // Currently held
    __declspec(dllexport) bool  Framework_Input_IsActionReleased(int actionHandle);  // Just released this frame
    __declspec(dllexport) float Framework_Input_GetActionValue(int actionHandle);    // Analog value (-1 to 1)
    __declspec(dllexport) float Framework_Input_GetActionRawValue(int actionHandle); // Raw unprocessed value

    // Action configuration
    __declspec(dllexport) void  Framework_Input_SetActionDeadzone(int actionHandle, float deadzone);  // For analog
    __declspec(dllexport) float Framework_Input_GetActionDeadzone(int actionHandle);
    __declspec(dllexport) void  Framework_Input_SetActionSensitivity(int actionHandle, float sensitivity);
    __declspec(dllexport) float Framework_Input_GetActionSensitivity(int actionHandle);

    // Gamepad management
    __declspec(dllexport) bool  Framework_Input_IsGamepadAvailable(int gamepadId);  // 0-3
    __declspec(dllexport) const char* Framework_Input_GetGamepadName(int gamepadId);
    __declspec(dllexport) int   Framework_Input_GetGamepadCount();
    __declspec(dllexport) void  Framework_Input_SetActiveGamepad(int gamepadId);
    __declspec(dllexport) int   Framework_Input_GetActiveGamepad();

    // Direct gamepad queries (bypass action system)
    __declspec(dllexport) bool  Framework_Input_IsGamepadButtonPressed(int gamepadId, int button);
    __declspec(dllexport) bool  Framework_Input_IsGamepadButtonDown(int gamepadId, int button);
    __declspec(dllexport) bool  Framework_Input_IsGamepadButtonReleased(int gamepadId, int button);
    __declspec(dllexport) float Framework_Input_GetGamepadAxisValue(int gamepadId, int axis);

    // Rebinding support
    __declspec(dllexport) void  Framework_Input_StartListening(int actionHandle);  // Start listening for next input
    __declspec(dllexport) bool  Framework_Input_IsListening();
    __declspec(dllexport) void  Framework_Input_StopListening();
    __declspec(dllexport) bool  Framework_Input_WasBindingCaptured();  // True if new binding was captured
    __declspec(dllexport) int   Framework_Input_GetCapturedSourceType();  // InputSourceType
    __declspec(dllexport) int   Framework_Input_GetCapturedCode();  // Key/button code that was captured

    // Rumble/vibration (gamepad) - XInput-based for Windows
    __declspec(dllexport) void  Framework_Input_SetGamepadVibration(int gamepadId, float leftMotor, float rightMotor, float duration);
    __declspec(dllexport) void  Framework_Input_StopGamepadVibration(int gamepadId);
    __declspec(dllexport) void  Framework_Input_PulseGamepad(int gamepadId, float intensity, float duration);  // Quick pulse both motors
    __declspec(dllexport) void  Framework_Input_ImpactRumble(int gamepadId, float intensity);  // Heavy impact (left motor)
    __declspec(dllexport) void  Framework_Input_EngineRumble(int gamepadId, float intensity);  // Constant engine (right motor)
    __declspec(dllexport) bool  Framework_Input_IsGamepadVibrating(int gamepadId);  // Check if vibrating
    __declspec(dllexport) float Framework_Input_GetVibrationTimeRemaining(int gamepadId);  // Get remaining duration

    // Input system update
    __declspec(dllexport) void  Framework_Input_Update();  // Call each frame to update action states

    // Serialization (save/load bindings)
    __declspec(dllexport) bool  Framework_Input_SaveBindings(const char* filename);
    __declspec(dllexport) bool  Framework_Input_LoadBindings(const char* filename);

    // ========================================================================
    // SAVE/LOAD SYSTEM - Game State Persistence
    // ========================================================================
    // Save slot management
    __declspec(dllexport) void  Framework_Save_SetDirectory(const char* directory);  // Set save directory
    __declspec(dllexport) const char* Framework_Save_GetDirectory();
    __declspec(dllexport) int   Framework_Save_GetSlotCount();  // Number of existing saves
    __declspec(dllexport) bool  Framework_Save_SlotExists(int slot);
    __declspec(dllexport) bool  Framework_Save_DeleteSlot(int slot);
    __declspec(dllexport) bool  Framework_Save_CopySlot(int fromSlot, int toSlot);
    __declspec(dllexport) const char* Framework_Save_GetSlotInfo(int slot);  // Returns metadata string

    // Save/Load current game state
    __declspec(dllexport) bool  Framework_Save_BeginSave(int slot);  // Start building save data
    __declspec(dllexport) bool  Framework_Save_EndSave();            // Write to disk
    __declspec(dllexport) bool  Framework_Save_BeginLoad(int slot);  // Start reading save data
    __declspec(dllexport) bool  Framework_Save_EndLoad();            // Finish loading

    // Data serialization - Write
    __declspec(dllexport) void  Framework_Save_WriteInt(const char* key, int value);
    __declspec(dllexport) void  Framework_Save_WriteFloat(const char* key, float value);
    __declspec(dllexport) void  Framework_Save_WriteBool(const char* key, bool value);
    __declspec(dllexport) void  Framework_Save_WriteString(const char* key, const char* value);
    __declspec(dllexport) void  Framework_Save_WriteVector2(const char* key, float x, float y);
    __declspec(dllexport) void  Framework_Save_WriteIntArray(const char* key, const int* values, int count);
    __declspec(dllexport) void  Framework_Save_WriteFloatArray(const char* key, const float* values, int count);

    // Data serialization - Read
    __declspec(dllexport) int   Framework_Save_ReadInt(const char* key, int defaultValue);
    __declspec(dllexport) float Framework_Save_ReadFloat(const char* key, float defaultValue);
    __declspec(dllexport) bool  Framework_Save_ReadBool(const char* key, bool defaultValue);
    __declspec(dllexport) const char* Framework_Save_ReadString(const char* key, const char* defaultValue);
    __declspec(dllexport) void  Framework_Save_ReadVector2(const char* key, float* x, float* y, float defX, float defY);
    __declspec(dllexport) int   Framework_Save_ReadIntArray(const char* key, int* buffer, int bufferSize);
    __declspec(dllexport) int   Framework_Save_ReadFloatArray(const char* key, float* buffer, int bufferSize);

    // Check if key exists
    __declspec(dllexport) bool  Framework_Save_HasKey(const char* key);

    // Save metadata (stored with each save)
    __declspec(dllexport) void  Framework_Save_SetMetadata(const char* key, const char* value);
    __declspec(dllexport) const char* Framework_Save_GetMetadata(int slot, const char* key);

    // Auto-save
    __declspec(dllexport) void  Framework_Save_SetAutoSaveEnabled(bool enabled);
    __declspec(dllexport) bool  Framework_Save_IsAutoSaveEnabled();
    __declspec(dllexport) void  Framework_Save_SetAutoSaveInterval(float seconds);
    __declspec(dllexport) float Framework_Save_GetAutoSaveInterval();
    __declspec(dllexport) void  Framework_Save_SetAutoSaveSlot(int slot);  // -1 for rotating slots
    __declspec(dllexport) int   Framework_Save_GetAutoSaveSlot();
    __declspec(dllexport) void  Framework_Save_TriggerAutoSave();  // Force auto-save now
    __declspec(dllexport) void  Framework_Save_Update(float dt);   // Call each frame for auto-save timing

    // Quick save/load (slot 0)
    __declspec(dllexport) bool  Framework_Save_QuickSave();
    __declspec(dllexport) bool  Framework_Save_QuickLoad();

    // Settings (separate from game saves, persistent across sessions)
    __declspec(dllexport) void  Framework_Settings_SetInt(const char* key, int value);
    __declspec(dllexport) int   Framework_Settings_GetInt(const char* key, int defaultValue);
    __declspec(dllexport) void  Framework_Settings_SetFloat(const char* key, float value);
    __declspec(dllexport) float Framework_Settings_GetFloat(const char* key, float defaultValue);
    __declspec(dllexport) void  Framework_Settings_SetBool(const char* key, bool value);
    __declspec(dllexport) bool  Framework_Settings_GetBool(const char* key, bool defaultValue);
    __declspec(dllexport) void  Framework_Settings_SetString(const char* key, const char* value);
    __declspec(dllexport) const char* Framework_Settings_GetString(const char* key, const char* defaultValue);
    __declspec(dllexport) bool  Framework_Settings_Save();  // Save settings to disk
    __declspec(dllexport) bool  Framework_Settings_Load();  // Load settings from disk
    __declspec(dllexport) void  Framework_Settings_Clear(); // Clear all settings

    // ========================================================================
    // TWEENING SYSTEM - Property Animation & Interpolation
    // ========================================================================
    // Float tweens
    __declspec(dllexport) int   Framework_Tween_Float(float from, float to, float duration, int easing);  // Returns tween handle
    __declspec(dllexport) int   Framework_Tween_FloatTo(float* target, float to, float duration, int easing);  // Tweens pointer directly
    __declspec(dllexport) int   Framework_Tween_FloatFromTo(float* target, float from, float to, float duration, int easing);

    // Vector2 tweens
    __declspec(dllexport) int   Framework_Tween_Vector2(float fromX, float fromY, float toX, float toY, float duration, int easing);
    __declspec(dllexport) int   Framework_Tween_Vector2To(float* targetX, float* targetY, float toX, float toY, float duration, int easing);

    // Color tweens (RGBA bytes)
    __declspec(dllexport) int   Framework_Tween_Color(unsigned char fromR, unsigned char fromG, unsigned char fromB, unsigned char fromA,
                                                       unsigned char toR, unsigned char toG, unsigned char toB, unsigned char toA,
                                                       float duration, int easing);

    // Tween control
    __declspec(dllexport) void  Framework_Tween_Play(int tweenId);
    __declspec(dllexport) void  Framework_Tween_Pause(int tweenId);
    __declspec(dllexport) void  Framework_Tween_Resume(int tweenId);
    __declspec(dllexport) void  Framework_Tween_Stop(int tweenId);
    __declspec(dllexport) void  Framework_Tween_Restart(int tweenId);
    __declspec(dllexport) void  Framework_Tween_Kill(int tweenId);  // Stop and remove
    __declspec(dllexport) void  Framework_Tween_Complete(int tweenId);  // Jump to end

    // Tween state queries
    __declspec(dllexport) bool  Framework_Tween_IsValid(int tweenId);
    __declspec(dllexport) int   Framework_Tween_GetState(int tweenId);  // TweenState enum
    __declspec(dllexport) bool  Framework_Tween_IsPlaying(int tweenId);
    __declspec(dllexport) bool  Framework_Tween_IsPaused(int tweenId);
    __declspec(dllexport) bool  Framework_Tween_IsCompleted(int tweenId);
    __declspec(dllexport) float Framework_Tween_GetProgress(int tweenId);  // 0-1 normalized time
    __declspec(dllexport) float Framework_Tween_GetElapsed(int tweenId);   // Elapsed seconds
    __declspec(dllexport) float Framework_Tween_GetDuration(int tweenId);

    // Tween value getters
    __declspec(dllexport) float Framework_Tween_GetFloat(int tweenId);
    __declspec(dllexport) void  Framework_Tween_GetVector2(int tweenId, float* x, float* y);
    __declspec(dllexport) void  Framework_Tween_GetColor(int tweenId, unsigned char* r, unsigned char* g, unsigned char* b, unsigned char* a);

    // Tween configuration
    __declspec(dllexport) void  Framework_Tween_SetDelay(int tweenId, float delay);  // Delay before start
    __declspec(dllexport) float Framework_Tween_GetDelay(int tweenId);
    __declspec(dllexport) void  Framework_Tween_SetLoopMode(int tweenId, int loopMode);  // TweenLoopMode
    __declspec(dllexport) int   Framework_Tween_GetLoopMode(int tweenId);
    __declspec(dllexport) void  Framework_Tween_SetLoopCount(int tweenId, int count);  // -1 = infinite
    __declspec(dllexport) int   Framework_Tween_GetLoopCount(int tweenId);
    __declspec(dllexport) int   Framework_Tween_GetCurrentLoop(int tweenId);
    __declspec(dllexport) void  Framework_Tween_SetTimeScale(int tweenId, float scale);  // 1.0 = normal speed
    __declspec(dllexport) float Framework_Tween_GetTimeScale(int tweenId);
    __declspec(dllexport) void  Framework_Tween_SetAutoKill(int tweenId, bool autoKill);  // Remove when complete

    // Tween callbacks
    __declspec(dllexport) void  Framework_Tween_SetOnStart(int tweenId, TweenCallback callback);
    __declspec(dllexport) void  Framework_Tween_SetOnUpdate(int tweenId, TweenUpdateCallback callback);
    __declspec(dllexport) void  Framework_Tween_SetOnComplete(int tweenId, TweenCallback callback);
    __declspec(dllexport) void  Framework_Tween_SetOnLoop(int tweenId, TweenCallback callback);
    __declspec(dllexport) void  Framework_Tween_SetOnKill(int tweenId, TweenCallback callback);

    // Sequence building (chain tweens)
    __declspec(dllexport) int   Framework_Tween_CreateSequence();  // Returns sequence handle
    __declspec(dllexport) void  Framework_Tween_SequenceAppend(int seqId, int tweenId);  // Add tween to run after previous
    __declspec(dllexport) void  Framework_Tween_SequenceJoin(int seqId, int tweenId);    // Add tween to run with previous
    __declspec(dllexport) void  Framework_Tween_SequenceInsert(int seqId, float atTime, int tweenId);  // Insert at specific time
    __declspec(dllexport) void  Framework_Tween_SequenceAppendDelay(int seqId, float delay);  // Add delay
    __declspec(dllexport) void  Framework_Tween_SequenceAppendCallback(int seqId, TweenCallback callback);  // Add callback point
    __declspec(dllexport) void  Framework_Tween_PlaySequence(int seqId);
    __declspec(dllexport) void  Framework_Tween_PauseSequence(int seqId);
    __declspec(dllexport) void  Framework_Tween_StopSequence(int seqId);
    __declspec(dllexport) void  Framework_Tween_KillSequence(int seqId);
    __declspec(dllexport) bool  Framework_Tween_IsSequenceValid(int seqId);
    __declspec(dllexport) bool  Framework_Tween_IsSequencePlaying(int seqId);
    __declspec(dllexport) float Framework_Tween_GetSequenceDuration(int seqId);

    // Entity property tweens (convenience)
    __declspec(dllexport) int   Framework_Tween_EntityPosition(int entity, float toX, float toY, float duration, int easing);
    __declspec(dllexport) int   Framework_Tween_EntityRotation(int entity, float toRotation, float duration, int easing);
    __declspec(dllexport) int   Framework_Tween_EntityScale(int entity, float toScaleX, float toScaleY, float duration, int easing);
    __declspec(dllexport) int   Framework_Tween_EntityAlpha(int entity, unsigned char toAlpha, float duration, int easing);

    // Global tween management
    __declspec(dllexport) void  Framework_Tween_Update(float dt);  // Call each frame
    __declspec(dllexport) void  Framework_Tween_PauseAll();
    __declspec(dllexport) void  Framework_Tween_ResumeAll();
    __declspec(dllexport) void  Framework_Tween_KillAll();
    __declspec(dllexport) int   Framework_Tween_GetActiveCount();
    __declspec(dllexport) void  Framework_Tween_SetGlobalTimeScale(float scale);
    __declspec(dllexport) float Framework_Tween_GetGlobalTimeScale();

    // Easing function (standalone utility)
    __declspec(dllexport) float Framework_Tween_Ease(float t, int easing);  // Apply easing to 0-1 value

    // ========================================================================
    // EVENT SYSTEM - Publish/Subscribe messaging
    // ========================================================================

    // Event data types for payloads
    enum EventDataType {
        EVENT_DATA_NONE = 0,
        EVENT_DATA_INT = 1,
        EVENT_DATA_FLOAT = 2,
        EVENT_DATA_STRING = 3,
        EVENT_DATA_VECTOR2 = 4,
        EVENT_DATA_ENTITY = 5,
        EVENT_DATA_POINTER = 6
    };

    // Event callback types
    typedef void (*EventCallback)(int eventId, void* userData);
    typedef void (*EventCallbackInt)(int eventId, int value, void* userData);
    typedef void (*EventCallbackFloat)(int eventId, float value, void* userData);
    typedef void (*EventCallbackString)(int eventId, const char* value, void* userData);
    typedef void (*EventCallbackVector2)(int eventId, float x, float y, void* userData);
    typedef void (*EventCallbackEntity)(int eventId, int entity, void* userData);

    // Event registration and naming
    __declspec(dllexport) int   Framework_Event_Register(const char* eventName);  // Returns event ID
    __declspec(dllexport) int   Framework_Event_GetId(const char* eventName);     // Get ID by name (-1 if not found)
    __declspec(dllexport) const char* Framework_Event_GetName(int eventId);       // Get name by ID
    __declspec(dllexport) bool  Framework_Event_Exists(const char* eventName);

    // Subscribe to events (returns subscription handle)
    __declspec(dllexport) int   Framework_Event_Subscribe(int eventId, EventCallback callback, void* userData);
    __declspec(dllexport) int   Framework_Event_SubscribeInt(int eventId, EventCallbackInt callback, void* userData);
    __declspec(dllexport) int   Framework_Event_SubscribeFloat(int eventId, EventCallbackFloat callback, void* userData);
    __declspec(dllexport) int   Framework_Event_SubscribeString(int eventId, EventCallbackString callback, void* userData);
    __declspec(dllexport) int   Framework_Event_SubscribeVector2(int eventId, EventCallbackVector2 callback, void* userData);
    __declspec(dllexport) int   Framework_Event_SubscribeEntity(int eventId, EventCallbackEntity callback, void* userData);

    // Subscribe by name (convenience)
    __declspec(dllexport) int   Framework_Event_SubscribeByName(const char* eventName, EventCallback callback, void* userData);

    // One-shot subscriptions (auto-unsubscribe after first trigger)
    __declspec(dllexport) int   Framework_Event_SubscribeOnce(int eventId, EventCallback callback, void* userData);
    __declspec(dllexport) int   Framework_Event_SubscribeOnceInt(int eventId, EventCallbackInt callback, void* userData);

    // Unsubscribe
    __declspec(dllexport) void  Framework_Event_Unsubscribe(int subscriptionId);
    __declspec(dllexport) void  Framework_Event_UnsubscribeAll(int eventId);      // Remove all listeners for event
    __declspec(dllexport) void  Framework_Event_UnsubscribeCallback(int eventId, EventCallback callback);  // Remove specific callback

    // Publish events (immediate dispatch)
    __declspec(dllexport) void  Framework_Event_Publish(int eventId);
    __declspec(dllexport) void  Framework_Event_PublishInt(int eventId, int value);
    __declspec(dllexport) void  Framework_Event_PublishFloat(int eventId, float value);
    __declspec(dllexport) void  Framework_Event_PublishString(int eventId, const char* value);
    __declspec(dllexport) void  Framework_Event_PublishVector2(int eventId, float x, float y);
    __declspec(dllexport) void  Framework_Event_PublishEntity(int eventId, int entity);

    // Publish by name (convenience)
    __declspec(dllexport) void  Framework_Event_PublishByName(const char* eventName);
    __declspec(dllexport) void  Framework_Event_PublishByNameInt(const char* eventName, int value);

    // Queued/deferred events (processed on Framework_Event_ProcessQueue)
    __declspec(dllexport) void  Framework_Event_Queue(int eventId);
    __declspec(dllexport) void  Framework_Event_QueueInt(int eventId, int value);
    __declspec(dllexport) void  Framework_Event_QueueFloat(int eventId, float value);
    __declspec(dllexport) void  Framework_Event_QueueString(int eventId, const char* value);
    __declspec(dllexport) void  Framework_Event_QueueDelayed(int eventId, float delay);  // Fire after delay
    __declspec(dllexport) void  Framework_Event_QueueDelayedInt(int eventId, int value, float delay);

    // Entity-specific events
    __declspec(dllexport) int   Framework_Event_SubscribeToEntity(int entity, int eventId, EventCallbackEntity callback, void* userData);
    __declspec(dllexport) void  Framework_Event_PublishToEntity(int entity, int eventId);
    __declspec(dllexport) void  Framework_Event_PublishToEntityInt(int entity, int eventId, int value);
    __declspec(dllexport) void  Framework_Event_UnsubscribeFromEntity(int entity, int eventId);
    __declspec(dllexport) void  Framework_Event_UnsubscribeAllFromEntity(int entity);  // Clear all entity subscriptions

    // Priority control (higher = called first, default = 0)
    __declspec(dllexport) void  Framework_Event_SetPriority(int subscriptionId, int priority);
    __declspec(dllexport) int   Framework_Event_GetPriority(int subscriptionId);

    // Event state and management
    __declspec(dllexport) void  Framework_Event_SetEnabled(int subscriptionId, bool enabled);
    __declspec(dllexport) bool  Framework_Event_IsEnabled(int subscriptionId);
    __declspec(dllexport) bool  Framework_Event_IsSubscriptionValid(int subscriptionId);
    __declspec(dllexport) int   Framework_Event_GetSubscriberCount(int eventId);

    // Queue processing and management
    __declspec(dllexport) void  Framework_Event_ProcessQueue(float dt);  // Process queued/delayed events
    __declspec(dllexport) void  Framework_Event_ClearQueue();
    __declspec(dllexport) int   Framework_Event_GetQueuedCount();

    // Global event system management
    __declspec(dllexport) void  Framework_Event_PauseAll();   // Stop processing events
    __declspec(dllexport) void  Framework_Event_ResumeAll();
    __declspec(dllexport) bool  Framework_Event_IsPaused();
    __declspec(dllexport) void  Framework_Event_Clear();      // Clear all events and subscriptions
    __declspec(dllexport) int   Framework_Event_GetEventCount();
    __declspec(dllexport) int   Framework_Event_GetTotalSubscriptions();

    // ========================================================================
    // TIMER SYSTEM - Delayed execution and scheduling
    // ========================================================================

    // Timer callback types
    typedef void (*TimerCallback)(int timerId, void* userData);
    typedef void (*TimerCallbackInt)(int timerId, int value, void* userData);
    typedef void (*TimerCallbackFloat)(int timerId, float value, void* userData);

    // Timer states
    enum TimerState {
        TIMER_STATE_PENDING = 0,    // Not yet started (has delay)
        TIMER_STATE_RUNNING = 1,    // Currently active
        TIMER_STATE_PAUSED = 2,     // Temporarily stopped
        TIMER_STATE_COMPLETED = 3,  // Finished (for one-shot)
        TIMER_STATE_CANCELLED = 4   // Manually stopped
    };

    // Basic timers (one-shot)
    __declspec(dllexport) int   Framework_Timer_After(float delay, TimerCallback callback, void* userData);
    __declspec(dllexport) int   Framework_Timer_AfterInt(float delay, TimerCallbackInt callback, int value, void* userData);
    __declspec(dllexport) int   Framework_Timer_AfterFloat(float delay, TimerCallbackFloat callback, float value, void* userData);

    // Repeating timers
    __declspec(dllexport) int   Framework_Timer_Every(float interval, TimerCallback callback, void* userData);
    __declspec(dllexport) int   Framework_Timer_EveryInt(float interval, TimerCallbackInt callback, int value, void* userData);
    __declspec(dllexport) int   Framework_Timer_EveryLimit(float interval, int repeatCount, TimerCallback callback, void* userData);

    // Timer with initial delay then repeat
    __declspec(dllexport) int   Framework_Timer_AfterThenEvery(float delay, float interval, TimerCallback callback, void* userData);

    // Timer control
    __declspec(dllexport) void  Framework_Timer_Cancel(int timerId);
    __declspec(dllexport) void  Framework_Timer_Pause(int timerId);
    __declspec(dllexport) void  Framework_Timer_Resume(int timerId);
    __declspec(dllexport) void  Framework_Timer_Reset(int timerId);  // Restart from beginning

    // Timer state queries
    __declspec(dllexport) bool  Framework_Timer_IsValid(int timerId);
    __declspec(dllexport) bool  Framework_Timer_IsRunning(int timerId);
    __declspec(dllexport) bool  Framework_Timer_IsPaused(int timerId);
    __declspec(dllexport) int   Framework_Timer_GetState(int timerId);  // Returns TimerState
    __declspec(dllexport) float Framework_Timer_GetElapsed(int timerId);
    __declspec(dllexport) float Framework_Timer_GetRemaining(int timerId);
    __declspec(dllexport) int   Framework_Timer_GetRepeatCount(int timerId);
    __declspec(dllexport) int   Framework_Timer_GetCurrentRepeat(int timerId);

    // Timer configuration
    __declspec(dllexport) void  Framework_Timer_SetTimeScale(int timerId, float scale);
    __declspec(dllexport) float Framework_Timer_GetTimeScale(int timerId);
    __declspec(dllexport) void  Framework_Timer_SetInterval(int timerId, float interval);
    __declspec(dllexport) float Framework_Timer_GetInterval(int timerId);

    // Entity-bound timers (auto-cancel when entity destroyed)
    __declspec(dllexport) int   Framework_Timer_AfterEntity(int entity, float delay, TimerCallback callback, void* userData);
    __declspec(dllexport) int   Framework_Timer_EveryEntity(int entity, float interval, TimerCallback callback, void* userData);
    __declspec(dllexport) void  Framework_Timer_CancelAllForEntity(int entity);

    // Sequence building (chain timed actions)
    __declspec(dllexport) int   Framework_Timer_CreateSequence();
    __declspec(dllexport) void  Framework_Timer_SequenceAppend(int seqId, float delay, TimerCallback callback, void* userData);
    __declspec(dllexport) void  Framework_Timer_SequenceAppendInt(int seqId, float delay, TimerCallbackInt callback, int value, void* userData);
    __declspec(dllexport) void  Framework_Timer_SequenceStart(int seqId);
    __declspec(dllexport) void  Framework_Timer_SequencePause(int seqId);
    __declspec(dllexport) void  Framework_Timer_SequenceResume(int seqId);
    __declspec(dllexport) void  Framework_Timer_SequenceCancel(int seqId);
    __declspec(dllexport) void  Framework_Timer_SequenceReset(int seqId);
    __declspec(dllexport) bool  Framework_Timer_SequenceIsValid(int seqId);
    __declspec(dllexport) bool  Framework_Timer_SequenceIsRunning(int seqId);
    __declspec(dllexport) float Framework_Timer_SequenceGetDuration(int seqId);
    __declspec(dllexport) float Framework_Timer_SequenceGetElapsed(int seqId);
    __declspec(dllexport) void  Framework_Timer_SequenceSetLoop(int seqId, bool loop);

    // Global timer management
    __declspec(dllexport) void  Framework_Timer_Update(float dt);  // Call each frame
    __declspec(dllexport) void  Framework_Timer_PauseAll();
    __declspec(dllexport) void  Framework_Timer_ResumeAll();
    __declspec(dllexport) void  Framework_Timer_CancelAll();
    __declspec(dllexport) int   Framework_Timer_GetActiveCount();
    __declspec(dllexport) void  Framework_Timer_SetGlobalTimeScale(float scale);
    __declspec(dllexport) float Framework_Timer_GetGlobalTimeScale();

    // Frame-based timers (for frame-precise timing)
    __declspec(dllexport) int   Framework_Timer_AfterFrames(int frames, TimerCallback callback, void* userData);
    __declspec(dllexport) int   Framework_Timer_EveryFrames(int frames, TimerCallback callback, void* userData);

    // Utility functions
    __declspec(dllexport) void  Framework_Timer_ClearCompleted();  // Remove finished one-shot timers

    // ========================================================================
    // OBJECT POOLING - Efficient object reuse
    // ========================================================================

    // Forward declarations for functions used by entity pools
    __declspec(dllexport) void  Framework_Ecs_DestroyEntity(int entity);
    __declspec(dllexport) void  Framework_Ecs_SetEnabled(int entity, bool enabled);
    __declspec(dllexport) int   Framework_Prefab_Instantiate(int prefabH, int parentEntity, float x, float y);

    // Pool callback types
    typedef void (*PoolResetCallback)(int poolId, int objectIndex, void* userData);
    typedef void (*PoolInitCallback)(int poolId, int objectIndex, void* userData);

    // Pool creation and management
    __declspec(dllexport) int   Framework_Pool_Create(const char* poolName, int initialCapacity, int maxCapacity);
    __declspec(dllexport) int   Framework_Pool_GetByName(const char* poolName);
    __declspec(dllexport) void  Framework_Pool_Destroy(int poolId);
    __declspec(dllexport) bool  Framework_Pool_IsValid(int poolId);

    // Pool configuration
    __declspec(dllexport) void  Framework_Pool_SetAutoGrow(int poolId, bool autoGrow);
    __declspec(dllexport) bool  Framework_Pool_GetAutoGrow(int poolId);
    __declspec(dllexport) void  Framework_Pool_SetGrowAmount(int poolId, int amount);  // How many to add when growing
    __declspec(dllexport) int   Framework_Pool_GetGrowAmount(int poolId);
    __declspec(dllexport) void  Framework_Pool_SetResetCallback(int poolId, PoolResetCallback callback, void* userData);
    __declspec(dllexport) void  Framework_Pool_SetInitCallback(int poolId, PoolInitCallback callback, void* userData);

    // Acquire and release objects
    __declspec(dllexport) int   Framework_Pool_Acquire(int poolId);  // Returns object index, -1 if empty
    __declspec(dllexport) void  Framework_Pool_Release(int poolId, int objectIndex);
    __declspec(dllexport) void  Framework_Pool_ReleaseAll(int poolId);  // Return all to pool

    // Pool state queries
    __declspec(dllexport) int   Framework_Pool_GetCapacity(int poolId);
    __declspec(dllexport) int   Framework_Pool_GetActiveCount(int poolId);
    __declspec(dllexport) int   Framework_Pool_GetAvailableCount(int poolId);
    __declspec(dllexport) bool  Framework_Pool_IsEmpty(int poolId);  // No available objects
    __declspec(dllexport) bool  Framework_Pool_IsFull(int poolId);   // All objects in use
    __declspec(dllexport) bool  Framework_Pool_IsObjectActive(int poolId, int objectIndex);

    // Pool statistics
    __declspec(dllexport) int   Framework_Pool_GetTotalAcquires(int poolId);
    __declspec(dllexport) int   Framework_Pool_GetTotalReleases(int poolId);
    __declspec(dllexport) int   Framework_Pool_GetPeakUsage(int poolId);
    __declspec(dllexport) void  Framework_Pool_ResetStats(int poolId);

    // Pre-warming (allocate objects ahead of time)
    __declspec(dllexport) void  Framework_Pool_Warmup(int poolId, int count);
    __declspec(dllexport) void  Framework_Pool_Shrink(int poolId);  // Remove unused capacity

    // Entity pools (special pools that manage ECS entities)
    __declspec(dllexport) int   Framework_Pool_CreateEntityPool(const char* poolName, int prefabId, int initialCapacity, int maxCapacity);
    __declspec(dllexport) int   Framework_Pool_AcquireEntity(int poolId);  // Returns entity ID
    __declspec(dllexport) void  Framework_Pool_ReleaseEntity(int poolId, int entity);

    // Iterate active objects
    __declspec(dllexport) int   Framework_Pool_GetFirstActive(int poolId);  // Returns first active index, -1 if none
    __declspec(dllexport) int   Framework_Pool_GetNextActive(int poolId, int currentIndex);  // Returns next active, -1 if none

    // Bulk operations
    __declspec(dllexport) int   Framework_Pool_AcquireMultiple(int poolId, int count, int* outIndices);  // Returns actual count acquired
    __declspec(dllexport) void  Framework_Pool_ReleaseMultiple(int poolId, int* indices, int count);

    // Global pool management
    __declspec(dllexport) int   Framework_Pool_GetPoolCount();
    __declspec(dllexport) void  Framework_Pool_DestroyAll();
    __declspec(dllexport) void  Framework_Pool_ReleaseAllPools();  // Release all objects in all pools

    // ========================================================================
    // STATE MACHINE - Finite State Machines for game logic and AI
    // ========================================================================

    // State callback types
    typedef void (*StateEnterCallback)(int fsmId, int stateId, int previousState, void* userData);
    typedef void (*StateUpdateCallback)(int fsmId, int stateId, float deltaTime, void* userData);
    typedef void (*StateExitCallback)(int fsmId, int stateId, int nextState, void* userData);
    typedef bool (*TransitionCondition)(int fsmId, int fromState, int toState, void* userData);

    // FSM creation and management
    __declspec(dllexport) int   Framework_FSM_Create(const char* name);
    __declspec(dllexport) int   Framework_FSM_CreateForEntity(const char* name, int entity);
    __declspec(dllexport) void  Framework_FSM_Destroy(int fsmId);
    __declspec(dllexport) int   Framework_FSM_GetByName(const char* name);
    __declspec(dllexport) int   Framework_FSM_GetForEntity(int entity);
    __declspec(dllexport) bool  Framework_FSM_IsValid(int fsmId);

    // State registration
    __declspec(dllexport) int   Framework_FSM_AddState(int fsmId, const char* stateName);
    __declspec(dllexport) int   Framework_FSM_GetState(int fsmId, const char* stateName);
    __declspec(dllexport) const char* Framework_FSM_GetStateName(int fsmId, int stateId);
    __declspec(dllexport) void  Framework_FSM_RemoveState(int fsmId, int stateId);
    __declspec(dllexport) int   Framework_FSM_GetStateCount(int fsmId);

    // State callbacks
    __declspec(dllexport) void  Framework_FSM_SetStateEnter(int fsmId, int stateId, StateEnterCallback callback, void* userData);
    __declspec(dllexport) void  Framework_FSM_SetStateUpdate(int fsmId, int stateId, StateUpdateCallback callback, void* userData);
    __declspec(dllexport) void  Framework_FSM_SetStateExit(int fsmId, int stateId, StateExitCallback callback, void* userData);

    // Transitions
    __declspec(dllexport) int   Framework_FSM_AddTransition(int fsmId, int fromState, int toState);
    __declspec(dllexport) void  Framework_FSM_SetTransitionCondition(int fsmId, int transitionId, TransitionCondition condition, void* userData);
    __declspec(dllexport) void  Framework_FSM_RemoveTransition(int fsmId, int transitionId);
    __declspec(dllexport) bool  Framework_FSM_CanTransition(int fsmId, int fromState, int toState);

    // Any-state transitions (can trigger from any state)
    __declspec(dllexport) int   Framework_FSM_AddAnyTransition(int fsmId, int toState);
    __declspec(dllexport) void  Framework_FSM_SetAnyTransitionCondition(int fsmId, int transitionId, TransitionCondition condition, void* userData);

    // State machine control
    __declspec(dllexport) void  Framework_FSM_SetInitialState(int fsmId, int stateId);
    __declspec(dllexport) void  Framework_FSM_Start(int fsmId);
    __declspec(dllexport) void  Framework_FSM_Stop(int fsmId);
    __declspec(dllexport) void  Framework_FSM_Pause(int fsmId);
    __declspec(dllexport) void  Framework_FSM_Resume(int fsmId);
    __declspec(dllexport) bool  Framework_FSM_IsRunning(int fsmId);
    __declspec(dllexport) bool  Framework_FSM_IsPaused(int fsmId);

    // State queries
    __declspec(dllexport) int   Framework_FSM_GetCurrentState(int fsmId);
    __declspec(dllexport) int   Framework_FSM_GetPreviousState(int fsmId);
    __declspec(dllexport) float Framework_FSM_GetTimeInState(int fsmId);
    __declspec(dllexport) int   Framework_FSM_GetStateChangeCount(int fsmId);

    // Manual transitions
    __declspec(dllexport) bool  Framework_FSM_TransitionTo(int fsmId, int stateId);  // Force transition
    __declspec(dllexport) bool  Framework_FSM_TransitionToByName(int fsmId, const char* stateName);
    __declspec(dllexport) bool  Framework_FSM_TryTransition(int fsmId, int toState);  // Only if condition passes
    __declspec(dllexport) void  Framework_FSM_RevertToPrevious(int fsmId);  // Go back to previous state

    // State history
    __declspec(dllexport) void  Framework_FSM_SetHistorySize(int fsmId, int size);  // How many states to remember
    __declspec(dllexport) int   Framework_FSM_GetHistoryState(int fsmId, int index);  // 0 = most recent
    __declspec(dllexport) int   Framework_FSM_GetHistoryCount(int fsmId);

    // Triggers (named events that can cause transitions)
    __declspec(dllexport) int   Framework_FSM_AddTrigger(int fsmId, const char* triggerName, int fromState, int toState);
    __declspec(dllexport) void  Framework_FSM_FireTrigger(int fsmId, const char* triggerName);
    __declspec(dllexport) void  Framework_FSM_FireTriggerWithData(int fsmId, const char* triggerName, void* data);
    __declspec(dllexport) void  Framework_FSM_RemoveTrigger(int fsmId, int triggerId);

    // Update (call each frame)
    __declspec(dllexport) void  Framework_FSM_Update(int fsmId, float deltaTime);
    __declspec(dllexport) void  Framework_FSM_UpdateAll(float deltaTime);  // Update all FSMs

    // Global FSM management
    __declspec(dllexport) int   Framework_FSM_GetCount();
    __declspec(dllexport) void  Framework_FSM_DestroyAll();
    __declspec(dllexport) void  Framework_FSM_PauseAll();
    __declspec(dllexport) void  Framework_FSM_ResumeAll();

    // Debug
    __declspec(dllexport) void  Framework_FSM_SetDebugEnabled(int fsmId, bool enabled);
    __declspec(dllexport) bool  Framework_FSM_GetDebugEnabled(int fsmId);

    // ========================================================================
    // AI & PATHFINDING - Navigation grids, A* pathfinding, steering behaviors
    // ========================================================================

    // Steering behavior types
    enum SteeringBehavior {
        STEER_NONE = 0,
        STEER_SEEK = 1,
        STEER_FLEE = 2,
        STEER_ARRIVE = 3,
        STEER_PURSUE = 4,
        STEER_EVADE = 5,
        STEER_WANDER = 6,
        STEER_PATH_FOLLOW = 7,
        STEER_OBSTACLE_AVOID = 8,
        STEER_SEPARATION = 9,
        STEER_ALIGNMENT = 10,
        STEER_COHESION = 11
    };

    // Navigation grid creation and management
    __declspec(dllexport) int   Framework_NavGrid_Create(int width, int height, float cellSize);
    __declspec(dllexport) void  Framework_NavGrid_Destroy(int gridId);
    __declspec(dllexport) bool  Framework_NavGrid_IsValid(int gridId);
    __declspec(dllexport) void  Framework_NavGrid_SetOrigin(int gridId, float x, float y);
    __declspec(dllexport) void  Framework_NavGrid_GetOrigin(int gridId, float* outX, float* outY);

    // Grid cell properties
    __declspec(dllexport) void  Framework_NavGrid_SetWalkable(int gridId, int cellX, int cellY, bool walkable);
    __declspec(dllexport) bool  Framework_NavGrid_IsWalkable(int gridId, int cellX, int cellY);
    __declspec(dllexport) void  Framework_NavGrid_SetCost(int gridId, int cellX, int cellY, float cost);
    __declspec(dllexport) float Framework_NavGrid_GetCost(int gridId, int cellX, int cellY);
    __declspec(dllexport) void  Framework_NavGrid_SetAllWalkable(int gridId, bool walkable);
    __declspec(dllexport) void  Framework_NavGrid_Fill(int gridId, bool walkable);  // Alias for SetAllWalkable
    __declspec(dllexport) int   Framework_NavGrid_GetWidth(int gridId);
    __declspec(dllexport) int   Framework_NavGrid_GetHeight(int gridId);
    __declspec(dllexport) float Framework_NavGrid_GetCellSize(int gridId);
    __declspec(dllexport) void  Framework_NavGrid_SetDiagonalEnabled(int gridId, bool enabled);
    __declspec(dllexport) bool  Framework_NavGrid_GetDiagonalEnabled(int gridId);
    __declspec(dllexport) void  Framework_NavGrid_SetDiagonalCost(int gridId, float cost);
    __declspec(dllexport) float Framework_NavGrid_GetDiagonalCost(int gridId);
    __declspec(dllexport) void  Framework_NavGrid_SetHeuristic(int gridId, int heuristic);
    __declspec(dllexport) int   Framework_NavGrid_GetHeuristic(int gridId);
    __declspec(dllexport) void  Framework_NavGrid_SetRect(int gridId, int x, int y, int w, int h, bool walkable);
    __declspec(dllexport) void  Framework_NavGrid_SetCircle(int gridId, int centerX, int centerY, int radius, bool walkable);

    // World to grid coordinate conversion
    __declspec(dllexport) void  Framework_NavGrid_WorldToCell(int gridId, float worldX, float worldY, int* outCellX, int* outCellY);
    __declspec(dllexport) void  Framework_NavGrid_CellToWorld(int gridId, int cellX, int cellY, float* outWorldX, float* outWorldY);
    __declspec(dllexport) bool  Framework_NavGrid_IsWorldPosWalkable(int gridId, float worldX, float worldY);

    // A* Pathfinding
    __declspec(dllexport) int   Framework_Path_Find(int gridId, float startX, float startY, float endX, float endY);  // Returns path handle
    __declspec(dllexport) int   Framework_Path_FindCell(int gridId, int startCellX, int startCellY, int endCellX, int endCellY);
    __declspec(dllexport) void  Framework_Path_Destroy(int pathId);
    __declspec(dllexport) bool  Framework_Path_IsValid(int pathId);
    __declspec(dllexport) int   Framework_Path_GetLength(int pathId);  // Number of waypoints
    __declspec(dllexport) void  Framework_Path_GetWaypoint(int pathId, int index, float* outX, float* outY);
    __declspec(dllexport) float Framework_Path_GetTotalDistance(int pathId);

    // Path smoothing
    __declspec(dllexport) void  Framework_Path_Smooth(int pathId);  // Remove unnecessary waypoints
    __declspec(dllexport) void  Framework_Path_SimplifyRDP(int pathId, float epsilon);  // Ramer-Douglas-Peucker
    __declspec(dllexport) void  Framework_Path_Reverse(int pathId);  // Swap start and end

    // Pathfinding options
    __declspec(dllexport) void  Framework_Path_SetDiagonalEnabled(int gridId, bool enabled);
    __declspec(dllexport) void  Framework_Path_SetDiagonalCost(int gridId, float cost);  // Default 1.414
    __declspec(dllexport) void  Framework_Path_SetHeuristic(int gridId, int heuristic);  // 0=Manhattan, 1=Euclidean, 2=Chebyshev

    // Steering agent creation
    __declspec(dllexport) int   Framework_Steer_CreateAgent(int entity);  // Bind steering to entity
    __declspec(dllexport) void  Framework_Steer_DestroyAgent(int agentId);
    __declspec(dllexport) int   Framework_Steer_GetAgentForEntity(int entity);
    __declspec(dllexport) bool  Framework_Steer_IsAgentValid(int agentId);

    // Agent properties
    __declspec(dllexport) void  Framework_Steer_SetMaxSpeed(int agentId, float maxSpeed);
    __declspec(dllexport) float Framework_Steer_GetMaxSpeed(int agentId);
    __declspec(dllexport) void  Framework_Steer_SetMaxForce(int agentId, float maxForce);
    __declspec(dllexport) float Framework_Steer_GetMaxForce(int agentId);
    __declspec(dllexport) void  Framework_Steer_SetMass(int agentId, float mass);
    __declspec(dllexport) float Framework_Steer_GetMass(int agentId);
    __declspec(dllexport) void  Framework_Steer_SetSlowingRadius(int agentId, float radius);  // For arrive behavior
    __declspec(dllexport) void  Framework_Steer_SetWanderRadius(int agentId, float radius);
    __declspec(dllexport) void  Framework_Steer_SetWanderDistance(int agentId, float distance);
    __declspec(dllexport) void  Framework_Steer_SetWanderJitter(int agentId, float jitter);

    // Velocity
    __declspec(dllexport) void  Framework_Steer_GetVelocity(int agentId, float* outX, float* outY);
    __declspec(dllexport) void  Framework_Steer_SetVelocity(int agentId, float x, float y);

    // Steering behaviors - Enable/Disable
    __declspec(dllexport) void  Framework_Steer_EnableBehavior(int agentId, int behavior, bool enabled);
    __declspec(dllexport) bool  Framework_Steer_IsBehaviorEnabled(int agentId, int behavior);
    __declspec(dllexport) void  Framework_Steer_SetBehaviorWeight(int agentId, int behavior, float weight);
    __declspec(dllexport) float Framework_Steer_GetBehaviorWeight(int agentId, int behavior);

    // Steering targets
    __declspec(dllexport) void  Framework_Steer_SetTargetPosition(int agentId, float x, float y);
    __declspec(dllexport) void  Framework_Steer_SetTargetEntity(int agentId, int targetEntity);
    __declspec(dllexport) void  Framework_Steer_SetPath(int agentId, int pathId);  // For path following
    __declspec(dllexport) void  Framework_Steer_ClearPath(int agentId);  // Stop following a path
    __declspec(dllexport) void  Framework_Steer_SetPathOffset(int agentId, float offset);  // How far ahead to look

    // Flocking neighbors
    __declspec(dllexport) void  Framework_Steer_SetNeighborRadius(int agentId, float radius);
    __declspec(dllexport) void  Framework_Steer_SetSeparationRadius(int agentId, float radius);

    // Obstacle avoidance
    __declspec(dllexport) void  Framework_Steer_SetAvoidanceRadius(int agentId, float radius);
    __declspec(dllexport) void  Framework_Steer_SetAvoidanceForce(int agentId, float force);

    // Update and calculate steering
    __declspec(dllexport) void  Framework_Steer_Update(int agentId, float deltaTime);
    __declspec(dllexport) void  Framework_Steer_UpdateAll(float deltaTime);  // Update all agents
    __declspec(dllexport) void  Framework_Steer_GetSteeringForce(int agentId, float* outX, float* outY);

    // Path following state
    __declspec(dllexport) int   Framework_Steer_GetCurrentWaypoint(int agentId);
    __declspec(dllexport) bool  Framework_Steer_HasReachedTarget(int agentId);
    __declspec(dllexport) bool  Framework_Steer_HasReachedPathEnd(int agentId);
    __declspec(dllexport) void  Framework_Steer_ResetPath(int agentId);

    // Debug visualization
    __declspec(dllexport) void  Framework_NavGrid_DrawDebug(int gridId);
    __declspec(dllexport) void  Framework_Path_DrawDebug(int pathId, unsigned char r, unsigned char g, unsigned char b);
    __declspec(dllexport) void  Framework_Steer_DrawDebug(int agentId);
    __declspec(dllexport) void  Framework_Steer_SetDebugEnabled(int agentId, bool enabled);

    // Steering aliases for VB wrapper
    __declspec(dllexport) bool  Framework_Steer_IsValid(int agentId);
    __declspec(dllexport) void  Framework_Steer_SetTarget(int agentId, float x, float y);
    __declspec(dllexport) void  Framework_Steer_ClearTarget(int agentId);

    // Obstacle management
    __declspec(dllexport) void  Framework_Steer_AddObstacle(float x, float y, float radius);
    __declspec(dllexport) void  Framework_Steer_ClearObstacles();
    __declspec(dllexport) int   Framework_Steer_GetObstacleCount();

    // AI/Pathfinding global counts
    __declspec(dllexport) int   Framework_AI_GetAgentCount();
    __declspec(dllexport) int   Framework_AI_GetPathCount();
    __declspec(dllexport) int   Framework_AI_GetGridCount();
    __declspec(dllexport) void  Framework_AI_DestroyAll();

    // Global management
    __declspec(dllexport) void  Framework_NavGrid_DestroyAll();
    __declspec(dllexport) void  Framework_Path_DestroyAll();
    __declspec(dllexport) void  Framework_Steer_DestroyAllAgents();

    // ========================================================================
    // DIALOGUE SYSTEM - Branching conversations and dialogue trees
    // ========================================================================

    // Dialogue callback types
    typedef void (*DialogueCallback)(int dialogueId, int nodeId, void* userData);
    typedef void (*DialogueChoiceCallback)(int dialogueId, int nodeId, int choiceIndex, void* userData);
    typedef bool (*DialogueConditionCallback)(int dialogueId, const char* condition, void* userData);

    // Dialogue creation and management
    __declspec(dllexport) int   Framework_Dialogue_Create(const char* name);
    __declspec(dllexport) void  Framework_Dialogue_Destroy(int dialogueId);
    __declspec(dllexport) int   Framework_Dialogue_GetByName(const char* name);
    __declspec(dllexport) bool  Framework_Dialogue_IsValid(int dialogueId);
    __declspec(dllexport) void  Framework_Dialogue_Clear(int dialogueId);  // Remove all nodes

    // Node creation - returns node ID
    __declspec(dllexport) int   Framework_Dialogue_AddNode(int dialogueId, const char* nodeTag);  // Optional tag for identification
    __declspec(dllexport) void  Framework_Dialogue_RemoveNode(int dialogueId, int nodeId);
    __declspec(dllexport) int   Framework_Dialogue_GetNodeByTag(int dialogueId, const char* tag);
    __declspec(dllexport) int   Framework_Dialogue_GetNodeCount(int dialogueId);

    // Node content
    __declspec(dllexport) void  Framework_Dialogue_SetNodeSpeaker(int dialogueId, int nodeId, const char* speaker);
    __declspec(dllexport) const char* Framework_Dialogue_GetNodeSpeaker(int dialogueId, int nodeId);
    __declspec(dllexport) void  Framework_Dialogue_SetNodeText(int dialogueId, int nodeId, const char* text);
    __declspec(dllexport) const char* Framework_Dialogue_GetNodeText(int dialogueId, int nodeId);
    __declspec(dllexport) void  Framework_Dialogue_SetNodePortrait(int dialogueId, int nodeId, int textureHandle);
    __declspec(dllexport) int   Framework_Dialogue_GetNodePortrait(int dialogueId, int nodeId);

    // Node connections - simple linear flow
    __declspec(dllexport) void  Framework_Dialogue_SetNextNode(int dialogueId, int nodeId, int nextNodeId);  // -1 = end dialogue
    __declspec(dllexport) int   Framework_Dialogue_GetNextNode(int dialogueId, int nodeId);
    __declspec(dllexport) void  Framework_Dialogue_SetStartNode(int dialogueId, int nodeId);
    __declspec(dllexport) int   Framework_Dialogue_GetStartNode(int dialogueId);

    // Choices/responses - for branching dialogue
    __declspec(dllexport) int   Framework_Dialogue_AddChoice(int dialogueId, int nodeId, const char* choiceText, int targetNodeId);
    __declspec(dllexport) void  Framework_Dialogue_RemoveChoice(int dialogueId, int nodeId, int choiceIndex);
    __declspec(dllexport) int   Framework_Dialogue_GetChoiceCount(int dialogueId, int nodeId);
    __declspec(dllexport) const char* Framework_Dialogue_GetChoiceText(int dialogueId, int nodeId, int choiceIndex);
    __declspec(dllexport) int   Framework_Dialogue_GetChoiceTarget(int dialogueId, int nodeId, int choiceIndex);
    __declspec(dllexport) void  Framework_Dialogue_SetChoiceCondition(int dialogueId, int nodeId, int choiceIndex, const char* condition);
    __declspec(dllexport) const char* Framework_Dialogue_GetChoiceCondition(int dialogueId, int nodeId, int choiceIndex);

    // Conditional nodes - node only shows if condition is met
    __declspec(dllexport) void  Framework_Dialogue_SetNodeCondition(int dialogueId, int nodeId, const char* condition);
    __declspec(dllexport) const char* Framework_Dialogue_GetNodeCondition(int dialogueId, int nodeId);

    // Node events/triggers
    __declspec(dllexport) void  Framework_Dialogue_SetNodeEvent(int dialogueId, int nodeId, const char* eventName);
    __declspec(dllexport) const char* Framework_Dialogue_GetNodeEvent(int dialogueId, int nodeId);

    // Dialogue variables (for conditions and text substitution)
    __declspec(dllexport) void  Framework_Dialogue_SetVarInt(const char* varName, int value);
    __declspec(dllexport) int   Framework_Dialogue_GetVarInt(const char* varName);
    __declspec(dllexport) void  Framework_Dialogue_SetVarFloat(const char* varName, float value);
    __declspec(dllexport) float Framework_Dialogue_GetVarFloat(const char* varName);
    __declspec(dllexport) void  Framework_Dialogue_SetVarBool(const char* varName, bool value);
    __declspec(dllexport) bool  Framework_Dialogue_GetVarBool(const char* varName);
    __declspec(dllexport) void  Framework_Dialogue_SetVarString(const char* varName, const char* value);
    __declspec(dllexport) const char* Framework_Dialogue_GetVarString(const char* varName);
    __declspec(dllexport) void  Framework_Dialogue_ClearVar(const char* varName);
    __declspec(dllexport) void  Framework_Dialogue_ClearAllVars();

    // Playback - active dialogue state
    __declspec(dllexport) void  Framework_Dialogue_Start(int dialogueId);
    __declspec(dllexport) void  Framework_Dialogue_StartAtNode(int dialogueId, int nodeId);
    __declspec(dllexport) void  Framework_Dialogue_Stop();
    __declspec(dllexport) bool  Framework_Dialogue_IsActive();
    __declspec(dllexport) int   Framework_Dialogue_GetActiveDialogue();
    __declspec(dllexport) int   Framework_Dialogue_GetCurrentNode();

    // Advance dialogue
    __declspec(dllexport) bool  Framework_Dialogue_Continue();  // Move to next node (returns false if ended)
    __declspec(dllexport) bool  Framework_Dialogue_SelectChoice(int choiceIndex);  // Select a choice

    // Current node queries during playback
    __declspec(dllexport) const char* Framework_Dialogue_GetCurrentSpeaker();
    __declspec(dllexport) const char* Framework_Dialogue_GetCurrentText();
    __declspec(dllexport) int   Framework_Dialogue_GetCurrentPortrait();
    __declspec(dllexport) int   Framework_Dialogue_GetCurrentChoiceCount();  // 0 if not a choice node
    __declspec(dllexport) const char* Framework_Dialogue_GetCurrentChoiceText(int choiceIndex);
    __declspec(dllexport) bool  Framework_Dialogue_IsCurrentChoiceAvailable(int choiceIndex);  // Check condition

    // Typewriter effect
    __declspec(dllexport) void  Framework_Dialogue_SetTypewriterEnabled(bool enabled);
    __declspec(dllexport) bool  Framework_Dialogue_IsTypewriterEnabled();
    __declspec(dllexport) void  Framework_Dialogue_SetTypewriterSpeed(float charsPerSecond);
    __declspec(dllexport) float Framework_Dialogue_GetTypewriterSpeed();
    __declspec(dllexport) void  Framework_Dialogue_SkipTypewriter();  // Complete text instantly
    __declspec(dllexport) bool  Framework_Dialogue_IsTypewriterComplete();
    __declspec(dllexport) const char* Framework_Dialogue_GetVisibleText();  // Text shown so far
    __declspec(dllexport) int   Framework_Dialogue_GetVisibleCharCount();

    // Callbacks
    __declspec(dllexport) void  Framework_Dialogue_SetOnStartCallback(DialogueCallback callback, void* userData);
    __declspec(dllexport) void  Framework_Dialogue_SetOnEndCallback(DialogueCallback callback, void* userData);
    __declspec(dllexport) void  Framework_Dialogue_SetOnNodeEnterCallback(DialogueCallback callback, void* userData);
    __declspec(dllexport) void  Framework_Dialogue_SetOnNodeExitCallback(DialogueCallback callback, void* userData);
    __declspec(dllexport) void  Framework_Dialogue_SetOnChoiceCallback(DialogueChoiceCallback callback, void* userData);
    __declspec(dllexport) void  Framework_Dialogue_SetConditionHandler(DialogueConditionCallback callback, void* userData);

    // Dialogue update (for typewriter effect)
    __declspec(dllexport) void  Framework_Dialogue_Update(float dt);

    // Speaker management (for portraits and names)
    __declspec(dllexport) void  Framework_Dialogue_RegisterSpeaker(const char* speakerId, const char* displayName, int defaultPortrait);
    __declspec(dllexport) void  Framework_Dialogue_UnregisterSpeaker(const char* speakerId);
    __declspec(dllexport) const char* Framework_Dialogue_GetSpeakerDisplayName(const char* speakerId);
    __declspec(dllexport) int   Framework_Dialogue_GetSpeakerPortrait(const char* speakerId);
    __declspec(dllexport) void  Framework_Dialogue_SetSpeakerPortrait(const char* speakerId, int textureHandle);

    // History/log
    __declspec(dllexport) void  Framework_Dialogue_SetHistoryEnabled(bool enabled);
    __declspec(dllexport) bool  Framework_Dialogue_IsHistoryEnabled();
    __declspec(dllexport) int   Framework_Dialogue_GetHistoryCount();
    __declspec(dllexport) const char* Framework_Dialogue_GetHistorySpeaker(int index);
    __declspec(dllexport) const char* Framework_Dialogue_GetHistoryText(int index);
    __declspec(dllexport) void  Framework_Dialogue_ClearHistory();

    // Save/Load dialogue state
    __declspec(dllexport) bool  Framework_Dialogue_SaveToFile(int dialogueId, const char* filename);
    __declspec(dllexport) int   Framework_Dialogue_LoadFromFile(const char* filename);  // Returns dialogue ID

    // Global dialogue management
    __declspec(dllexport) void  Framework_Dialogue_DestroyAll();
    __declspec(dllexport) int   Framework_Dialogue_GetCount();

    // ========================================================================
    // INVENTORY SYSTEM - Item management and equipment
    // ========================================================================

    // Item rarity levels
    enum ItemRarity {
        ITEM_RARITY_COMMON = 0,
        ITEM_RARITY_UNCOMMON = 1,
        ITEM_RARITY_RARE = 2,
        ITEM_RARITY_EPIC = 3,
        ITEM_RARITY_LEGENDARY = 4
    };

    // Equipment slot types
    enum EquipSlot {
        EQUIP_SLOT_NONE = 0,
        EQUIP_SLOT_HEAD = 1,
        EQUIP_SLOT_CHEST = 2,
        EQUIP_SLOT_LEGS = 3,
        EQUIP_SLOT_FEET = 4,
        EQUIP_SLOT_HANDS = 5,
        EQUIP_SLOT_MAIN_HAND = 6,
        EQUIP_SLOT_OFF_HAND = 7,
        EQUIP_SLOT_ACCESSORY1 = 8,
        EQUIP_SLOT_ACCESSORY2 = 9
    };

    // Inventory callbacks
    typedef void (*InventoryCallback)(int inventoryId, int slotIndex, int itemId, void* userData);
    typedef void (*ItemUseCallback)(int inventoryId, int slotIndex, int itemId, int quantity, void* userData);
    typedef bool (*ItemDropCallback)(int inventoryId, int slotIndex, int itemId, int quantity, void* userData);

    // ---- Item Definition (template/prototype) ----
    __declspec(dllexport) int   Framework_Item_Define(const char* itemName, const char* description);
    __declspec(dllexport) void  Framework_Item_Undefine(int itemDefId);
    __declspec(dllexport) int   Framework_Item_GetDefByName(const char* itemName);
    __declspec(dllexport) bool  Framework_Item_IsDefValid(int itemDefId);

    // Item definition properties
    __declspec(dllexport) const char* Framework_Item_GetName(int itemDefId);
    __declspec(dllexport) void  Framework_Item_SetDisplayName(int itemDefId, const char* displayName);
    __declspec(dllexport) const char* Framework_Item_GetDisplayName(int itemDefId);
    __declspec(dllexport) void  Framework_Item_SetDescription(int itemDefId, const char* description);
    __declspec(dllexport) const char* Framework_Item_GetDescription(int itemDefId);
    __declspec(dllexport) void  Framework_Item_SetIcon(int itemDefId, int textureHandle);
    __declspec(dllexport) int   Framework_Item_GetIcon(int itemDefId);
    __declspec(dllexport) void  Framework_Item_SetIconRect(int itemDefId, float x, float y, float w, float h);

    // Stacking
    __declspec(dllexport) void  Framework_Item_SetStackable(int itemDefId, bool stackable, int maxStack);
    __declspec(dllexport) bool  Framework_Item_IsStackable(int itemDefId);
    __declspec(dllexport) void  Framework_Item_SetMaxStack(int itemDefId, int maxStack);
    __declspec(dllexport) int   Framework_Item_GetMaxStack(int itemDefId);

    // Category and rarity
    __declspec(dllexport) void  Framework_Item_SetCategory(int itemDefId, const char* category);
    __declspec(dllexport) const char* Framework_Item_GetCategory(int itemDefId);
    __declspec(dllexport) void  Framework_Item_SetRarity(int itemDefId, int rarity);
    __declspec(dllexport) int   Framework_Item_GetRarity(int itemDefId);

    // Equipment properties
    __declspec(dllexport) void  Framework_Item_SetEquipSlot(int itemDefId, int equipSlot);
    __declspec(dllexport) int   Framework_Item_GetEquipSlot(int itemDefId);
    __declspec(dllexport) void  Framework_Item_SetUsable(int itemDefId, bool usable);
    __declspec(dllexport) bool  Framework_Item_IsUsable(int itemDefId);
    __declspec(dllexport) void  Framework_Item_SetConsumable(int itemDefId, bool consumable);
    __declspec(dllexport) bool  Framework_Item_IsConsumable(int itemDefId);

    // Item stats (generic key-value for RPG stats)
    __declspec(dllexport) void  Framework_Item_SetStatInt(int itemDefId, const char* statName, int value);
    __declspec(dllexport) int   Framework_Item_GetStatInt(int itemDefId, const char* statName);
    __declspec(dllexport) void  Framework_Item_SetStatFloat(int itemDefId, const char* statName, float value);
    __declspec(dllexport) float Framework_Item_GetStatFloat(int itemDefId, const char* statName);

    // Value/price
    __declspec(dllexport) void  Framework_Item_SetValue(int itemDefId, int value);
    __declspec(dllexport) int   Framework_Item_GetValue(int itemDefId);
    __declspec(dllexport) void  Framework_Item_SetWeight(int itemDefId, float weight);
    __declspec(dllexport) float Framework_Item_GetWeight(int itemDefId);

    // ---- Inventory Container ----
    __declspec(dllexport) int   Framework_Inventory_Create(const char* name, int slotCount);
    __declspec(dllexport) void  Framework_Inventory_Destroy(int inventoryId);
    __declspec(dllexport) int   Framework_Inventory_GetByName(const char* name);
    __declspec(dllexport) bool  Framework_Inventory_IsValid(int inventoryId);

    // Inventory properties
    __declspec(dllexport) void  Framework_Inventory_SetSlotCount(int inventoryId, int slotCount);
    __declspec(dllexport) int   Framework_Inventory_GetSlotCount(int inventoryId);
    __declspec(dllexport) int   Framework_Inventory_GetCapacity(int inventoryId);  // Alias for GetSlotCount
    __declspec(dllexport) void  Framework_Inventory_SetMaxWeight(int inventoryId, float maxWeight);
    __declspec(dllexport) float Framework_Inventory_GetMaxWeight(int inventoryId);
    __declspec(dllexport) float Framework_Inventory_GetCurrentWeight(int inventoryId);
    __declspec(dllexport) bool  Framework_Inventory_IsWeightLimited(int inventoryId);
    __declspec(dllexport) void  Framework_Inventory_SetAutoStack(int inventoryId, bool autoStack);
    __declspec(dllexport) bool  Framework_Inventory_GetAutoStack(int inventoryId);

    // Adding items
    __declspec(dllexport) bool  Framework_Inventory_AddItem(int inventoryId, int itemDefId, int quantity);  // Auto-stack/find slot
    __declspec(dllexport) bool  Framework_Inventory_AddItemToSlot(int inventoryId, int slotIndex, int itemDefId, int quantity);
    __declspec(dllexport) int   Framework_Inventory_AddItemGetRemaining(int inventoryId, int itemDefId, int quantity);  // Returns leftover

    // Removing items
    __declspec(dllexport) bool  Framework_Inventory_RemoveItem(int inventoryId, int itemDefId, int quantity);  // From any slot
    __declspec(dllexport) bool  Framework_Inventory_RemoveItemFromSlot(int inventoryId, int slotIndex, int quantity);
    __declspec(dllexport) int   Framework_Inventory_RemoveFromSlot(int inventoryId, int slotIndex, int quantity);  // Alias, returns remaining
    __declspec(dllexport) void  Framework_Inventory_ClearSlot(int inventoryId, int slotIndex);
    __declspec(dllexport) void  Framework_Inventory_Clear(int inventoryId);

    // Slot queries
    __declspec(dllexport) int   Framework_Inventory_GetItemAt(int inventoryId, int slotIndex);  // Returns itemDefId or -1
    __declspec(dllexport) int   Framework_Inventory_GetSlotItem(int inventoryId, int slotIndex);  // Alias for GetItemAt
    __declspec(dllexport) int   Framework_Inventory_GetQuantityAt(int inventoryId, int slotIndex);
    __declspec(dllexport) int   Framework_Inventory_GetSlotQuantity(int inventoryId, int slotIndex);  // Alias for GetQuantityAt
    __declspec(dllexport) bool  Framework_Inventory_IsSlotEmpty(int inventoryId, int slotIndex);
    __declspec(dllexport) bool  Framework_Inventory_IsFull(int inventoryId);  // True when no slot is empty
    __declspec(dllexport) int   Framework_Inventory_GetFirstEmptySlot(int inventoryId);
    __declspec(dllexport) int   Framework_Inventory_GetEmptySlotCount(int inventoryId);
    __declspec(dllexport) int   Framework_Inventory_GetUsedSlotCount(int inventoryId);

    // Item queries
    __declspec(dllexport) bool  Framework_Inventory_HasItem(int inventoryId, int itemDefId);
    __declspec(dllexport) int   Framework_Inventory_CountItem(int inventoryId, int itemDefId);  // Total quantity
    __declspec(dllexport) int   Framework_Inventory_FindItem(int inventoryId, int itemDefId);  // Returns first slot index or -1
    __declspec(dllexport) int   Framework_Inventory_FindItemByCategory(int inventoryId, const char* category);

    // Moving/swapping items
    __declspec(dllexport) bool  Framework_Inventory_MoveItem(int inventoryId, int fromSlot, int toSlot);
    __declspec(dllexport) bool  Framework_Inventory_SwapSlots(int inventoryId, int slotA, int slotB);
    __declspec(dllexport) bool  Framework_Inventory_TransferItem(int fromInvId, int fromSlot, int toInvId, int toSlot, int quantity);
    __declspec(dllexport) bool  Framework_Inventory_SplitStack(int inventoryId, int slotIndex, int quantity, int targetSlot);

    // Sorting
    __declspec(dllexport) void  Framework_Inventory_Sort(int inventoryId, int sortMode);  // 0=name, 1=rarity, 2=value, 3=weight
    __declspec(dllexport) void  Framework_Inventory_SortByRarity(int inventoryId);
    __declspec(dllexport) void  Framework_Inventory_Compact(int inventoryId);  // Move items to fill gaps

    // Using items
    __declspec(dllexport) bool  Framework_Inventory_UseItem(int inventoryId, int slotIndex);
    __declspec(dllexport) void  Framework_Inventory_SetUseCallback(int inventoryId, ItemUseCallback callback, void* userData);

    // ---- Equipment System ----
    __declspec(dllexport) int   Framework_Equipment_Create(const char* name);
    __declspec(dllexport) void  Framework_Equipment_Destroy(int equipId);
    __declspec(dllexport) int   Framework_Equipment_GetByName(const char* name);
    __declspec(dllexport) bool  Framework_Equipment_IsValid(int equipId);

    // Equip/unequip
    __declspec(dllexport) bool  Framework_Equipment_Equip(int equipId, int itemDefId, int slot);
    __declspec(dllexport) bool  Framework_Equipment_EquipFromInventory(int equipId, int inventoryId, int invSlot, int equipSlot);
    __declspec(dllexport) int   Framework_Equipment_Unequip(int equipId, int slot);  // Returns itemDefId
    __declspec(dllexport) bool  Framework_Equipment_UnequipToInventory(int equipId, int slot, int inventoryId);
    __declspec(dllexport) void  Framework_Equipment_UnequipAll(int equipId);

    // Equipment queries
    __declspec(dllexport) int   Framework_Equipment_GetItemAt(int equipId, int slot);  // Returns itemDefId or -1
    __declspec(dllexport) bool  Framework_Equipment_IsSlotEmpty(int equipId, int slot);
    __declspec(dllexport) bool  Framework_Equipment_CanEquip(int equipId, int itemDefId, int slot);

    // Equipment stats (sum of all equipped item stats)
    __declspec(dllexport) int   Framework_Equipment_GetTotalStatInt(int equipId, const char* statName);
    __declspec(dllexport) float Framework_Equipment_GetTotalStatFloat(int equipId, const char* statName);

    // ---- Callbacks ----
    __declspec(dllexport) void  Framework_Inventory_SetOnAddCallback(int inventoryId, InventoryCallback callback, void* userData);
    __declspec(dllexport) void  Framework_Inventory_SetOnRemoveCallback(int inventoryId, InventoryCallback callback, void* userData);
    __declspec(dllexport) void  Framework_Inventory_SetOnChangeCallback(int inventoryId, InventoryCallback callback, void* userData);
    __declspec(dllexport) void  Framework_Inventory_SetDropCallback(int inventoryId, ItemDropCallback callback, void* userData);
    __declspec(dllexport) bool  Framework_Inventory_DropItem(int inventoryId, int slotIndex, int quantity);  // The drop callback may return false to refuse

    // ---- Loot Tables ----
    __declspec(dllexport) int   Framework_LootTable_Create(const char* name);
    __declspec(dllexport) int   Framework_LootTable_GetByName(const char* name);  // -1 if there is none
    __declspec(dllexport) void  Framework_LootTable_Destroy(int tableId);
    __declspec(dllexport) void  Framework_LootTable_AddEntry(int tableId, int itemDefId, float weight, int minQty, int maxQty);
    __declspec(dllexport) void  Framework_LootTable_RemoveEntry(int tableId, int itemDefId);
    __declspec(dllexport) void  Framework_LootTable_ClearEntries(int tableId);
    __declspec(dllexport) int   Framework_LootTable_Roll(int tableId, int* outQuantity);  // Returns itemDefId
    __declspec(dllexport) void  Framework_LootTable_RollMultiple(int tableId, int rolls, int* outItems, int* outQuantities, int bufferSize);

    // ---- Save/Load ----
    __declspec(dllexport) bool  Framework_Inventory_SaveToSlot(int inventoryId, int saveSlot, const char* key);
    __declspec(dllexport) bool  Framework_Inventory_LoadFromSlot(int inventoryId, int saveSlot, const char* key);
    __declspec(dllexport) bool  Framework_Equipment_SaveToSlot(int equipId, int saveSlot, const char* key);
    __declspec(dllexport) bool  Framework_Equipment_LoadFromSlot(int equipId, int saveSlot, const char* key);

    // ---- Global Management ----
    __declspec(dllexport) void  Framework_Item_UndefineAll();
    __declspec(dllexport) void  Framework_Inventory_DestroyAll();
    __declspec(dllexport) void  Framework_Equipment_DestroyAll();
    __declspec(dllexport) void  Framework_LootTable_DestroyAll();
    __declspec(dllexport) int   Framework_Item_GetDefCount();
    __declspec(dllexport) int   Framework_Inventory_GetCount();
    __declspec(dllexport) int   Framework_Equipment_GetCount();

    // ========================================================================
    // QUEST SYSTEM
    // ========================================================================
    // Quest and objective management for tracking player progress

    // Quest States
    #define QUEST_STATE_NOT_STARTED  0
    #define QUEST_STATE_IN_PROGRESS  1
    #define QUEST_STATE_COMPLETED    2
    #define QUEST_STATE_FAILED       3

    // Objective Types
    #define OBJECTIVE_TYPE_CUSTOM    0   // Generic, manual completion
    #define OBJECTIVE_TYPE_KILL      1   // Kill X of target type
    #define OBJECTIVE_TYPE_COLLECT   2   // Collect X of item type
    #define OBJECTIVE_TYPE_TALK      3   // Talk to specific NPC
    #define OBJECTIVE_TYPE_REACH     4   // Reach a location
    #define OBJECTIVE_TYPE_INTERACT  5   // Interact with object
    #define OBJECTIVE_TYPE_ESCORT    6   // Escort entity to location
    #define OBJECTIVE_TYPE_DEFEND    7   // Defend for X seconds
    #define OBJECTIVE_TYPE_EXPLORE   8   // Discover X locations

    // Quest callback types
    typedef void (*QuestStateCallback)(int questId, int newState);
    typedef void (*ObjectiveUpdateCallback)(int questId, int objectiveIndex, int currentProgress, int requiredProgress);

    // ---- Quest Definition ----
    __declspec(dllexport) int   Framework_Quest_Define(const char* questId);
    __declspec(dllexport) void  Framework_Quest_SetName(int questHandle, const char* name);
    __declspec(dllexport) void  Framework_Quest_SetDescription(int questHandle, const char* description);
    __declspec(dllexport) void  Framework_Quest_SetCategory(int questHandle, const char* category);
    __declspec(dllexport) void  Framework_Quest_SetLevel(int questHandle, int level);
    __declspec(dllexport) void  Framework_Quest_SetRepeatable(int questHandle, bool repeatable);
    __declspec(dllexport) void  Framework_Quest_SetAutoComplete(int questHandle, bool autoComplete);
    __declspec(dllexport) void  Framework_Quest_SetHidden(int questHandle, bool hidden);
    __declspec(dllexport) void  Framework_Quest_SetTimeLimit(int questHandle, float seconds);

    // ---- Quest Prerequisites ----
    __declspec(dllexport) void  Framework_Quest_AddPrerequisite(int questHandle, const char* requiredQuestId);
    __declspec(dllexport) void  Framework_Quest_SetMinLevel(int questHandle, int minLevel);
    __declspec(dllexport) bool  Framework_Quest_CheckPrerequisites(int questHandle);

    // ---- Objectives ----
    __declspec(dllexport) int   Framework_Quest_AddObjective(int questHandle, int objectiveType, const char* description, int requiredCount);
    __declspec(dllexport) void  Framework_Quest_SetObjectiveTarget(int questHandle, int objectiveIndex, const char* targetId);
    __declspec(dllexport) void  Framework_Quest_SetObjectiveLocation(int questHandle, int objectiveIndex, float x, float y, float radius);
    __declspec(dllexport) void  Framework_Quest_SetObjectiveOptional(int questHandle, int objectiveIndex, bool optional);
    __declspec(dllexport) void  Framework_Quest_SetObjectiveHidden(int questHandle, int objectiveIndex, bool hidden);
    __declspec(dllexport) int   Framework_Quest_GetObjectiveCount(int questHandle);
    __declspec(dllexport) const char* Framework_Quest_GetObjectiveDescription(int questHandle, int objectiveIndex);
    __declspec(dllexport) int   Framework_Quest_GetObjectiveType(int questHandle, int objectiveIndex);
    __declspec(dllexport) int   Framework_Quest_GetObjectiveProgress(int questHandle, int objectiveIndex);
    __declspec(dllexport) int   Framework_Quest_GetObjectiveRequired(int questHandle, int objectiveIndex);
    __declspec(dllexport) bool  Framework_Quest_IsObjectiveComplete(int questHandle, int objectiveIndex);

    // ---- Rewards ----
    __declspec(dllexport) void  Framework_Quest_AddRewardItem(int questHandle, int itemDefId, int quantity);
    __declspec(dllexport) void  Framework_Quest_SetRewardExperience(int questHandle, int experience);
    __declspec(dllexport) void  Framework_Quest_SetRewardCurrency(int questHandle, int currencyType, int amount);
    __declspec(dllexport) void  Framework_Quest_AddRewardUnlock(int questHandle, const char* unlockId);

    // ---- Quest State Management ----
    __declspec(dllexport) bool  Framework_Quest_Start(int questHandle);
    __declspec(dllexport) bool  Framework_Quest_Complete(int questHandle);
    __declspec(dllexport) bool  Framework_Quest_Fail(int questHandle);
    __declspec(dllexport) bool  Framework_Quest_Abandon(int questHandle);
    __declspec(dllexport) bool  Framework_Quest_Reset(int questHandle);
    __declspec(dllexport) int   Framework_Quest_GetState(int questHandle);
    __declspec(dllexport) bool  Framework_Quest_IsActive(int questHandle);
    __declspec(dllexport) bool  Framework_Quest_IsCompleted(int questHandle);
    __declspec(dllexport) bool  Framework_Quest_CanStart(int questHandle);

    // ---- Progress Tracking ----
    __declspec(dllexport) void  Framework_Quest_SetObjectiveProgress(int questHandle, int objectiveIndex, int progress);
    __declspec(dllexport) void  Framework_Quest_AddObjectiveProgress(int questHandle, int objectiveIndex, int amount);
    __declspec(dllexport) float Framework_Quest_GetCompletionPercent(int questHandle);

    // ---- Auto-Progress Reporting ----
    __declspec(dllexport) void  Framework_Quest_ReportKill(const char* targetType, int count);
    __declspec(dllexport) void  Framework_Quest_ReportCollect(int itemDefId, int count);
    __declspec(dllexport) void  Framework_Quest_ReportTalk(const char* npcId);
    __declspec(dllexport) void  Framework_Quest_ReportLocation(float x, float y);
    __declspec(dllexport) void  Framework_Quest_ReportInteract(const char* objectId);
    __declspec(dllexport) void  Framework_Quest_ReportCustom(const char* eventType, const char* eventData);

    // ---- Quest Queries ----
    __declspec(dllexport) int   Framework_Quest_GetByStringId(const char* questId);
    __declspec(dllexport) const char* Framework_Quest_GetName(int questHandle);
    __declspec(dllexport) const char* Framework_Quest_GetDescription(int questHandle);
    __declspec(dllexport) const char* Framework_Quest_GetCategory(int questHandle);
    __declspec(dllexport) const char* Framework_Quest_GetStringId(int questHandle);
    __declspec(dllexport) int   Framework_Quest_GetLevel(int questHandle);
    __declspec(dllexport) float Framework_Quest_GetTimeRemaining(int questHandle);
    __declspec(dllexport) float Framework_Quest_GetTimeElapsed(int questHandle);

    // ---- Active Quest List ----
    __declspec(dllexport) int   Framework_Quest_GetActiveCount();
    __declspec(dllexport) int   Framework_Quest_GetActiveAt(int index);
    __declspec(dllexport) int   Framework_Quest_GetCompletedCount();
    __declspec(dllexport) int   Framework_Quest_GetCompletedAt(int index);
    __declspec(dllexport) int   Framework_Quest_GetAvailableCount();
    __declspec(dllexport) int   Framework_Quest_GetAvailableAt(int index);

    // ---- Quest Tracking (HUD) ----
    __declspec(dllexport) void  Framework_Quest_SetTracked(int questHandle, bool tracked);
    __declspec(dllexport) bool  Framework_Quest_IsTracked(int questHandle);
    __declspec(dllexport) int   Framework_Quest_GetTrackedCount();
    __declspec(dllexport) int   Framework_Quest_GetTrackedAt(int index);
    __declspec(dllexport) void  Framework_Quest_SetMaxTracked(int maxTracked);

    // ---- Callbacks ----
    __declspec(dllexport) void  Framework_Quest_SetOnStateChange(QuestStateCallback callback);
    __declspec(dllexport) void  Framework_Quest_SetOnObjectiveUpdate(ObjectiveUpdateCallback callback);

    // ---- Quest Chains ----
    __declspec(dllexport) int   Framework_QuestChain_Create(const char* chainId);
    __declspec(dllexport) void  Framework_QuestChain_AddQuest(int chainHandle, int questHandle);
    __declspec(dllexport) int   Framework_QuestChain_GetCurrentQuest(int chainHandle);
    __declspec(dllexport) int   Framework_QuestChain_GetProgress(int chainHandle);
    __declspec(dllexport) int   Framework_QuestChain_GetLength(int chainHandle);
    __declspec(dllexport) bool  Framework_QuestChain_IsComplete(int chainHandle);

    // ---- Save/Load ----
    __declspec(dllexport) bool  Framework_Quest_SaveProgress(int saveSlot, const char* key);
    __declspec(dllexport) bool  Framework_Quest_LoadProgress(int saveSlot, const char* key);

    // ---- Global Management ----
    __declspec(dllexport) void  Framework_Quest_Update(float deltaTime);
    __declspec(dllexport) void  Framework_Quest_UndefineAll();
    __declspec(dllexport) void  Framework_Quest_ResetAllProgress();
    __declspec(dllexport) int   Framework_Quest_GetDefinedCount();

    // ========================================================================
    // 2D LIGHTING SYSTEM
    // ========================================================================
    // Dynamic 2D lighting with shadows for atmospheric effects

    // Light Types
    #define LIGHT_TYPE_POINT       0   // Radial light (torch, lamp)
    #define LIGHT_TYPE_SPOT        1   // Directional cone (flashlight)
    #define LIGHT_TYPE_DIRECTIONAL 2   // Global directional (sun/moon)

    // Shadow Quality
    #define SHADOW_QUALITY_NONE    0   // No shadows
    #define SHADOW_QUALITY_HARD    1   // Hard-edged shadows
    #define SHADOW_QUALITY_SOFT    2   // Soft shadows with blur

    // Blend Modes for lighting
    #define LIGHT_BLEND_ADDITIVE   0   // Add light to scene
    #define LIGHT_BLEND_MULTIPLY   1   // Multiply with scene

    // ---- Lighting System Control ----
    __declspec(dllexport) void  Framework_Lighting_Initialize(int width, int height);
    __declspec(dllexport) void  Framework_Lighting_Shutdown();
    __declspec(dllexport) void  Framework_Lighting_SetEnabled(bool enabled);
    __declspec(dllexport) bool  Framework_Lighting_IsEnabled();
    __declspec(dllexport) void  Framework_Lighting_SetResolution(int width, int height);

    // ---- Ambient Light ----
    __declspec(dllexport) void  Framework_Lighting_SetAmbientColor(unsigned char r, unsigned char g, unsigned char b);
    __declspec(dllexport) void  Framework_Lighting_SetAmbientIntensity(float intensity);
    __declspec(dllexport) float Framework_Lighting_GetAmbientIntensity();

    // ---- Point Lights ----
    __declspec(dllexport) int   Framework_Light_CreatePoint(float x, float y, float radius);
    __declspec(dllexport) void  Framework_Light_Destroy(int lightId);
    __declspec(dllexport) void  Framework_Light_SetPosition(int lightId, float x, float y);
    __declspec(dllexport) void  Framework_Light_GetPosition(int lightId, float* x, float* y);
    __declspec(dllexport) void  Framework_Light_SetColor(int lightId, unsigned char r, unsigned char g, unsigned char b);
    __declspec(dllexport) void  Framework_Light_SetIntensity(int lightId, float intensity);
    __declspec(dllexport) float Framework_Light_GetIntensity(int lightId);
    __declspec(dllexport) void  Framework_Light_SetRadius(int lightId, float radius);
    __declspec(dllexport) float Framework_Light_GetRadius(int lightId);
    __declspec(dllexport) void  Framework_Light_SetEnabled(int lightId, bool enabled);
    __declspec(dllexport) bool  Framework_Light_IsEnabled(int lightId);

    // ---- Spot Lights ----
    __declspec(dllexport) int   Framework_Light_CreateSpot(float x, float y, float radius, float angle, float coneAngle);
    __declspec(dllexport) void  Framework_Light_SetDirection(int lightId, float angle);
    __declspec(dllexport) float Framework_Light_GetDirection(int lightId);
    __declspec(dllexport) void  Framework_Light_SetConeAngle(int lightId, float angle);
    __declspec(dllexport) float Framework_Light_GetConeAngle(int lightId);
    __declspec(dllexport) void  Framework_Light_SetSoftEdge(int lightId, float softness);

    // ---- Directional Light (Global) ----
    __declspec(dllexport) void  Framework_Lighting_SetDirectionalAngle(float angle);
    __declspec(dllexport) void  Framework_Lighting_SetDirectionalColor(unsigned char r, unsigned char g, unsigned char b);
    __declspec(dllexport) void  Framework_Lighting_SetDirectionalIntensity(float intensity);
    __declspec(dllexport) void  Framework_Lighting_SetDirectionalEnabled(bool enabled);

    // ---- Light Properties ----
    __declspec(dllexport) void  Framework_Light_SetFalloff(int lightId, float falloff);
    __declspec(dllexport) float Framework_Light_GetFalloff(int lightId);
    __declspec(dllexport) void  Framework_Light_SetFlicker(int lightId, float amount, float speed);
    __declspec(dllexport) void  Framework_Light_SetPulse(int lightId, float minIntensity, float maxIntensity, float speed);
    __declspec(dllexport) void  Framework_Light_SetLayer(int lightId, int layer);
    __declspec(dllexport) int   Framework_Light_GetLayer(int lightId);

    // ---- Light Attachment ----
    __declspec(dllexport) void  Framework_Light_AttachToEntity(int lightId, int entityId, float offsetX, float offsetY);
    __declspec(dllexport) void  Framework_Light_Detach(int lightId);

    // ---- Shadow Occluders ----
    __declspec(dllexport) int   Framework_Shadow_CreateBox(float x, float y, float width, float height);
    __declspec(dllexport) int   Framework_Shadow_CreateCircle(float x, float y, float radius);
    __declspec(dllexport) int   Framework_Shadow_CreatePolygon(const float* points, int pointCount);
    __declspec(dllexport) void  Framework_Shadow_Destroy(int occluderId);
    __declspec(dllexport) void  Framework_Shadow_SetPosition(int occluderId, float x, float y);
    __declspec(dllexport) void  Framework_Shadow_SetRotation(int occluderId, float angle);
    __declspec(dllexport) void  Framework_Shadow_SetEnabled(int occluderId, bool enabled);
    __declspec(dllexport) void  Framework_Shadow_AttachToEntity(int occluderId, int entityId, float offsetX, float offsetY);
    __declspec(dllexport) void  Framework_Shadow_Detach(int occluderId);

    // ---- Shadow Settings ----
    __declspec(dllexport) void  Framework_Lighting_SetShadowQuality(int quality);
    __declspec(dllexport) int   Framework_Lighting_GetShadowQuality();
    __declspec(dllexport) void  Framework_Lighting_SetShadowBlur(float blur);
    __declspec(dllexport) void  Framework_Lighting_SetShadowColor(unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // ---- Day/Night Cycle ----
    __declspec(dllexport) void  Framework_Lighting_SetTimeOfDay(float time);  // 0-24 hours
    __declspec(dllexport) float Framework_Lighting_GetTimeOfDay();
    __declspec(dllexport) void  Framework_Lighting_SetDayNightSpeed(float speed);  // 1.0 = real time
    __declspec(dllexport) void  Framework_Lighting_SetDayNightEnabled(bool enabled);
    __declspec(dllexport) void  Framework_Lighting_SetSunriseTime(float hour);
    __declspec(dllexport) void  Framework_Lighting_SetSunsetTime(float hour);
    __declspec(dllexport) void  Framework_Lighting_SetDayAmbient(unsigned char r, unsigned char g, unsigned char b, float intensity);
    __declspec(dllexport) void  Framework_Lighting_SetNightAmbient(unsigned char r, unsigned char g, unsigned char b, float intensity);

    // ---- Rendering ----
    __declspec(dllexport) void  Framework_Lighting_BeginLightPass();   // Call before drawing lit objects
    __declspec(dllexport) void  Framework_Lighting_EndLightPass();     // Call after drawing lit objects
    __declspec(dllexport) void  Framework_Lighting_RenderToScreen();   // Apply lighting to final output
    __declspec(dllexport) void  Framework_Lighting_Update(float deltaTime);

    // ---- Light Queries ----
    __declspec(dllexport) int   Framework_Light_GetCount();
    __declspec(dllexport) int   Framework_Light_GetAt(int index);
    __declspec(dllexport) int   Framework_Light_GetType(int lightId);
    __declspec(dllexport) float Framework_Light_GetBrightnessAt(float x, float y);  // Sample light intensity at point

    // ---- Global Management ----
    __declspec(dllexport) void  Framework_Light_DestroyAll();
    __declspec(dllexport) void  Framework_Shadow_DestroyAll();

    // ========================================================================
    // SCREEN EFFECTS SYSTEM
    // ========================================================================
    // Post-processing visual effects for screen-wide transformations

    // Effect Types (for queries)
    #define EFFECT_VIGNETTE         0
    #define EFFECT_BLUR             1
    #define EFFECT_CHROMATIC        2
    #define EFFECT_PIXELATE         3
    #define EFFECT_SCANLINES        4
    #define EFFECT_CRT              5
    #define EFFECT_GRAYSCALE        6
    #define EFFECT_SEPIA            7
    #define EFFECT_INVERT           8
    #define EFFECT_TINT             9
    #define EFFECT_BRIGHTNESS       10
    #define EFFECT_CONTRAST         11
    #define EFFECT_SATURATION       12
    #define EFFECT_FILMGRAIN        13

    // ---- System Control ----
    __declspec(dllexport) void  Framework_Effects_Initialize(int width, int height);
    __declspec(dllexport) void  Framework_Effects_Shutdown();
    __declspec(dllexport) void  Framework_Effects_SetEnabled(bool enabled);
    __declspec(dllexport) bool  Framework_Effects_IsEnabled();
    __declspec(dllexport) void  Framework_Effects_SetResolution(int width, int height);

    // ---- Vignette Effect ----
    __declspec(dllexport) void  Framework_Effects_SetVignetteEnabled(bool enabled);
    __declspec(dllexport) void  Framework_Effects_SetVignetteIntensity(float intensity);
    __declspec(dllexport) void  Framework_Effects_SetVignetteRadius(float radius);
    __declspec(dllexport) void  Framework_Effects_SetVignetteSoftness(float softness);
    __declspec(dllexport) void  Framework_Effects_SetVignetteColor(unsigned char r, unsigned char g, unsigned char b);

    // ---- Blur Effect ----
    __declspec(dllexport) void  Framework_Effects_SetBlurEnabled(bool enabled);
    __declspec(dllexport) void  Framework_Effects_SetBlurAmount(float amount);
    __declspec(dllexport) void  Framework_Effects_SetBlurIterations(int iterations);

    // ---- Chromatic Aberration ----
    __declspec(dllexport) void  Framework_Effects_SetChromaticEnabled(bool enabled);
    __declspec(dllexport) void  Framework_Effects_SetChromaticOffset(float offset);
    __declspec(dllexport) void  Framework_Effects_SetChromaticAngle(float angle);

    // ---- Pixelate Effect ----
    __declspec(dllexport) void  Framework_Effects_SetPixelateEnabled(bool enabled);
    __declspec(dllexport) void  Framework_Effects_SetPixelateSize(int pixelSize);

    // ---- Scanlines Effect ----
    __declspec(dllexport) void  Framework_Effects_SetScanlinesEnabled(bool enabled);
    __declspec(dllexport) void  Framework_Effects_SetScanlinesIntensity(float intensity);
    __declspec(dllexport) void  Framework_Effects_SetScanlinesCount(int count);
    __declspec(dllexport) void  Framework_Effects_SetScanlinesSpeed(float speed);

    // ---- CRT Effect ----
    __declspec(dllexport) void  Framework_Effects_SetCRTEnabled(bool enabled);
    __declspec(dllexport) void  Framework_Effects_SetCRTCurvature(float curvature);
    __declspec(dllexport) void  Framework_Effects_SetCRTVignetteIntensity(float intensity);

    // ---- Color Effects ----
    __declspec(dllexport) void  Framework_Effects_SetGrayscaleEnabled(bool enabled);
    __declspec(dllexport) void  Framework_Effects_SetGrayscaleAmount(float amount);
    __declspec(dllexport) void  Framework_Effects_SetSepiaEnabled(bool enabled);
    __declspec(dllexport) void  Framework_Effects_SetSepiaAmount(float amount);
    __declspec(dllexport) void  Framework_Effects_SetInvertEnabled(bool enabled);
    __declspec(dllexport) void  Framework_Effects_SetInvertAmount(float amount);

    // ---- Color Grading ----
    __declspec(dllexport) void  Framework_Effects_SetTintEnabled(bool enabled);
    __declspec(dllexport) void  Framework_Effects_SetTintColor(unsigned char r, unsigned char g, unsigned char b);
    __declspec(dllexport) void  Framework_Effects_SetTintAmount(float amount);
    __declspec(dllexport) void  Framework_Effects_SetBrightness(float brightness);
    __declspec(dllexport) void  Framework_Effects_SetContrast(float contrast);
    __declspec(dllexport) void  Framework_Effects_SetSaturation(float saturation);
    __declspec(dllexport) void  Framework_Effects_SetGamma(float gamma);

    // ---- Film Grain / Noise ----
    __declspec(dllexport) void  Framework_Effects_SetFilmGrainEnabled(bool enabled);
    __declspec(dllexport) void  Framework_Effects_SetFilmGrainIntensity(float intensity);
    __declspec(dllexport) void  Framework_Effects_SetFilmGrainSpeed(float speed);

    // ---- Screen Flash ----
    __declspec(dllexport) void  Framework_Effects_Flash(unsigned char r, unsigned char g, unsigned char b, float duration);
    __declspec(dllexport) void  Framework_Effects_FlashWhite(float duration);
    __declspec(dllexport) void  Framework_Effects_FlashDamage(float duration);
    __declspec(dllexport) bool  Framework_Effects_IsFlashing();

    // ---- Screen Fade ----
    __declspec(dllexport) void  Framework_Effects_FadeIn(float duration);
    __declspec(dllexport) void  Framework_Effects_FadeOut(float duration);
    __declspec(dllexport) void  Framework_Effects_FadeToColor(unsigned char r, unsigned char g, unsigned char b, float duration);
    __declspec(dllexport) void  Framework_Effects_SetFadeColor(unsigned char r, unsigned char g, unsigned char b);
    __declspec(dllexport) float Framework_Effects_GetFadeAmount();
    __declspec(dllexport) bool  Framework_Effects_IsFading();

    // ---- Screen Shake ----
    __declspec(dllexport) void  Framework_Effects_Shake(float intensity, float duration);
    __declspec(dllexport) void  Framework_Effects_ShakeDecay(float intensity, float duration, float decay);
    __declspec(dllexport) void  Framework_Effects_StopShake();
    __declspec(dllexport) bool  Framework_Effects_IsShaking();
    __declspec(dllexport) void  Framework_Effects_GetShakeOffset(float* x, float* y);

    // ---- Rendering ----
    __declspec(dllexport) void  Framework_Effects_BeginCapture();   // Begin capturing scene to buffer
    __declspec(dllexport) void  Framework_Effects_EndCapture();     // End capture
    __declspec(dllexport) void  Framework_Effects_Apply();          // Apply all effects and render to screen
    __declspec(dllexport) void  Framework_Effects_DrawOverlays(int screenWidth, int screenHeight);  // Draw overlays without render texture
    __declspec(dllexport) void  Framework_Effects_Update(float deltaTime);

    // ---- Presets ----
    __declspec(dllexport) void  Framework_Effects_ApplyPresetRetro();
    __declspec(dllexport) void  Framework_Effects_ApplyPresetDream();
    __declspec(dllexport) void  Framework_Effects_ApplyPresetHorror();
    __declspec(dllexport) void  Framework_Effects_ApplyPresetNoir();
    __declspec(dllexport) void  Framework_Effects_ResetAll();

    // ========================================================================
    // LOCALIZATION SYSTEM
    // ========================================================================
    // Multi-language support with string tables and language switching

    // ---- System Control ----
    __declspec(dllexport) void  Framework_Locale_Initialize();
    __declspec(dllexport) void  Framework_Locale_Shutdown();
    __declspec(dllexport) bool  Framework_Locale_LoadLanguage(const char* languageCode, const char* filePath);
    __declspec(dllexport) bool  Framework_Locale_SetLanguage(const char* languageCode);
    __declspec(dllexport) const char* Framework_Locale_GetCurrentLanguage();
    __declspec(dllexport) int   Framework_Locale_GetLanguageCount();
    __declspec(dllexport) const char* Framework_Locale_GetLanguageAt(int index);

    // ---- String Retrieval ----
    __declspec(dllexport) const char* Framework_Locale_GetString(const char* key);
    __declspec(dllexport) const char* Framework_Locale_GetStringDefault(const char* key, const char* defaultValue);
    __declspec(dllexport) const char* Framework_Locale_Format(const char* key, const char* arg1);
    __declspec(dllexport) const char* Framework_Locale_Format2(const char* key, const char* arg1, const char* arg2);
    __declspec(dllexport) const char* Framework_Locale_Format3(const char* key, const char* arg1, const char* arg2, const char* arg3);
    __declspec(dllexport) bool  Framework_Locale_HasString(const char* key);

    // ---- String Table Management ----
    __declspec(dllexport) void  Framework_Locale_SetString(const char* key, const char* value);
    __declspec(dllexport) void  Framework_Locale_RemoveString(const char* key);
    __declspec(dllexport) int   Framework_Locale_GetStringCount();
    __declspec(dllexport) void  Framework_Locale_ClearStrings();

    // ---- File Operations ----
    __declspec(dllexport) bool  Framework_Locale_SaveLanguage(const char* languageCode, const char* filePath);
    __declspec(dllexport) bool  Framework_Locale_ReloadCurrent();

    // ---- Callbacks ----
    typedef void (*LocaleChangedCallback)(const char* newLanguage);
    __declspec(dllexport) void  Framework_Locale_SetOnLanguageChanged(LocaleChangedCallback callback);

    // ========================================================================
    // ACHIEVEMENT SYSTEM
    // ========================================================================
    // Unlock achievements, track progress, and display notifications

    // Achievement State
    #define ACHIEVEMENT_LOCKED      0
    #define ACHIEVEMENT_UNLOCKED    1
    #define ACHIEVEMENT_HIDDEN      2

    // ---- Achievement Definition ----
    __declspec(dllexport) int   Framework_Achievement_Create(const char* id, const char* name, const char* description);
    __declspec(dllexport) void  Framework_Achievement_SetIcon(int achievementId, int textureHandle);
    __declspec(dllexport) void  Framework_Achievement_SetHidden(int achievementId, bool hidden);
    __declspec(dllexport) void  Framework_Achievement_SetPoints(int achievementId, int points);

    // ---- Progress Achievements ----
    __declspec(dllexport) void  Framework_Achievement_SetProgressTarget(int achievementId, int target);
    __declspec(dllexport) void  Framework_Achievement_SetProgress(int achievementId, int progress);
    __declspec(dllexport) void  Framework_Achievement_AddProgress(int achievementId, int amount);
    __declspec(dllexport) int   Framework_Achievement_GetProgress(int achievementId);
    __declspec(dllexport) int   Framework_Achievement_GetProgressTarget(int achievementId);
    __declspec(dllexport) float Framework_Achievement_GetProgressPercent(int achievementId);

    // ---- Unlock/Lock ----
    __declspec(dllexport) void  Framework_Achievement_Unlock(int achievementId);
    __declspec(dllexport) void  Framework_Achievement_Lock(int achievementId);
    __declspec(dllexport) bool  Framework_Achievement_IsUnlocked(int achievementId);
    __declspec(dllexport) int   Framework_Achievement_GetState(int achievementId);

    // ---- Queries ----
    __declspec(dllexport) int   Framework_Achievement_GetByName(const char* id);
    __declspec(dllexport) const char* Framework_Achievement_GetName(int achievementId);
    __declspec(dllexport) const char* Framework_Achievement_GetDescription(int achievementId);
    __declspec(dllexport) int   Framework_Achievement_GetPoints(int achievementId);
    __declspec(dllexport) int   Framework_Achievement_GetCount();
    __declspec(dllexport) int   Framework_Achievement_GetUnlockedCount();
    __declspec(dllexport) int   Framework_Achievement_GetTotalPoints();
    __declspec(dllexport) int   Framework_Achievement_GetEarnedPoints();

    // ---- Notifications ----
    __declspec(dllexport) void  Framework_Achievement_SetNotificationsEnabled(bool enabled);
    __declspec(dllexport) void  Framework_Achievement_SetNotificationDuration(float seconds);
    __declspec(dllexport) void  Framework_Achievement_SetNotificationPosition(int x, int y);
    __declspec(dllexport) void  Framework_Achievement_Update(float deltaTime);
    __declspec(dllexport) void  Framework_Achievement_DrawNotifications();

    // ---- Persistence ----
    __declspec(dllexport) bool  Framework_Achievement_Save(const char* filePath);
    __declspec(dllexport) bool  Framework_Achievement_Load(const char* filePath);
    __declspec(dllexport) void  Framework_Achievement_ResetAll();

    // ---- Callbacks ----
    typedef void (*AchievementUnlockedCallback)(int achievementId, const char* name);
    __declspec(dllexport) void  Framework_Achievement_SetOnUnlocked(AchievementUnlockedCallback callback);

    // ========================================================================
    // CUTSCENE SYSTEM
    // ========================================================================
    // Scripted sequences with actor commands and camera control

    // Command Types
    #define CUTSCENE_CMD_WAIT           0
    #define CUTSCENE_CMD_DIALOGUE       1
    #define CUTSCENE_CMD_MOVE_ACTOR     2
    #define CUTSCENE_CMD_FADE_IN        3
    #define CUTSCENE_CMD_FADE_OUT       4
    #define CUTSCENE_CMD_PLAY_SOUND     5
    #define CUTSCENE_CMD_PLAY_MUSIC     6
    #define CUTSCENE_CMD_STOP_MUSIC     7
    #define CUTSCENE_CMD_CAMERA_PAN     8
    #define CUTSCENE_CMD_CAMERA_ZOOM    9
    #define CUTSCENE_CMD_SHAKE          10
    #define CUTSCENE_CMD_SET_VISIBLE    11
    #define CUTSCENE_CMD_ANIMATE        12
    #define CUTSCENE_CMD_CALLBACK       13

    // Cutscene State
    #define CUTSCENE_STATE_IDLE         0
    #define CUTSCENE_STATE_PLAYING      1
    #define CUTSCENE_STATE_PAUSED       2
    #define CUTSCENE_STATE_FINISHED     3

    // ---- Cutscene Management ----
    __declspec(dllexport) int   Framework_Cutscene_Create(const char* name);
    __declspec(dllexport) void  Framework_Cutscene_Destroy(int cutsceneId);
    __declspec(dllexport) int   Framework_Cutscene_GetByName(const char* name);

    // ---- Adding Commands ----
    __declspec(dllexport) void  Framework_Cutscene_AddWait(int cutsceneId, float duration);
    __declspec(dllexport) void  Framework_Cutscene_AddDialogue(int cutsceneId, const char* speaker, const char* text, float duration);
    __declspec(dllexport) void  Framework_Cutscene_AddMoveActor(int cutsceneId, int entityId, float targetX, float targetY, float duration);
    __declspec(dllexport) void  Framework_Cutscene_AddFadeIn(int cutsceneId, float duration);
    __declspec(dllexport) void  Framework_Cutscene_AddFadeOut(int cutsceneId, float duration);
    __declspec(dllexport) void  Framework_Cutscene_AddPlaySound(int cutsceneId, int soundHandle);
    __declspec(dllexport) void  Framework_Cutscene_AddPlayMusic(int cutsceneId, const char* musicPath);
    __declspec(dllexport) void  Framework_Cutscene_AddStopMusic(int cutsceneId, float fadeTime);
    __declspec(dllexport) void  Framework_Cutscene_AddCameraPan(int cutsceneId, float targetX, float targetY, float duration);
    __declspec(dllexport) void  Framework_Cutscene_AddCameraZoom(int cutsceneId, float targetZoom, float duration);
    __declspec(dllexport) void  Framework_Cutscene_AddShake(int cutsceneId, float intensity, float duration);
    __declspec(dllexport) void  Framework_Cutscene_AddSetVisible(int cutsceneId, int entityId, bool visible);
    __declspec(dllexport) void  Framework_Cutscene_AddAnimate(int cutsceneId, int entityId, const char* animationName);
    typedef void (*CutsceneCallback)();
    __declspec(dllexport) void  Framework_Cutscene_AddCallback(int cutsceneId, CutsceneCallback callback);

    // ---- Playback Control ----
    __declspec(dllexport) void  Framework_Cutscene_Play(int cutsceneId);
    __declspec(dllexport) void  Framework_Cutscene_Pause(int cutsceneId);
    __declspec(dllexport) void  Framework_Cutscene_Resume(int cutsceneId);
    __declspec(dllexport) void  Framework_Cutscene_Stop(int cutsceneId);
    __declspec(dllexport) void  Framework_Cutscene_Skip(int cutsceneId);
    __declspec(dllexport) void  Framework_Cutscene_SetSkippable(int cutsceneId, bool skippable);

    // ---- State Queries ----
    __declspec(dllexport) int   Framework_Cutscene_GetState(int cutsceneId);
    __declspec(dllexport) bool  Framework_Cutscene_IsPlaying(int cutsceneId);
    __declspec(dllexport) bool  Framework_Cutscene_IsPaused(int cutsceneId);
    __declspec(dllexport) bool  Framework_Cutscene_IsFinished(int cutsceneId);
    __declspec(dllexport) float Framework_Cutscene_GetProgress(int cutsceneId);
    __declspec(dllexport) int   Framework_Cutscene_GetCurrentCommand(int cutsceneId);
    __declspec(dllexport) int   Framework_Cutscene_GetCommandCount(int cutsceneId);

    // ---- Update & Render ----
    __declspec(dllexport) void  Framework_Cutscene_Update(float deltaTime);
    __declspec(dllexport) void  Framework_Cutscene_DrawDialogue();

    // ---- Dialogue Display Settings ----
    __declspec(dllexport) void  Framework_Cutscene_SetDialogueFont(int fontHandle);
    __declspec(dllexport) void  Framework_Cutscene_SetDialogueBox(int x, int y, int width, int height);
    __declspec(dllexport) void  Framework_Cutscene_SetDialogueColors(unsigned char bgR, unsigned char bgG, unsigned char bgB, unsigned char bgA,
                                                                      unsigned char textR, unsigned char textG, unsigned char textB);
    __declspec(dllexport) void  Framework_Cutscene_SetTypewriterSpeed(float charsPerSecond);

    // ---- Callbacks ----
    typedef void (*CutsceneFinishedCallback)(int cutsceneId);
    __declspec(dllexport) void  Framework_Cutscene_SetOnFinished(CutsceneFinishedCallback callback);

    // ========================================================================
    // LEADERBOARD SYSTEM
    // ========================================================================
    // Score tracking with sorting and persistence

    // Sort Order
    #define LEADERBOARD_SORT_DESC   0   // Higher is better
    #define LEADERBOARD_SORT_ASC    1   // Lower is better

    // ---- Leaderboard Management ----
    __declspec(dllexport) int   Framework_Leaderboard_Create(const char* name, int sortOrder, int maxEntries);
    __declspec(dllexport) void  Framework_Leaderboard_Destroy(int leaderboardId);
    __declspec(dllexport) int   Framework_Leaderboard_GetByName(const char* name);
    __declspec(dllexport) void  Framework_Leaderboard_Clear(int leaderboardId);

    // ---- Score Submission ----
    __declspec(dllexport) int   Framework_Leaderboard_SubmitScore(int leaderboardId, const char* playerName, int score);
    __declspec(dllexport) int   Framework_Leaderboard_SubmitScoreEx(int leaderboardId, const char* playerName, int score, const char* metadata);
    __declspec(dllexport) bool  Framework_Leaderboard_IsHighScore(int leaderboardId, int score);
    __declspec(dllexport) int   Framework_Leaderboard_GetRankForScore(int leaderboardId, int score);

    // ---- Entry Queries ----
    __declspec(dllexport) int   Framework_Leaderboard_GetEntryCount(int leaderboardId);
    __declspec(dllexport) const char* Framework_Leaderboard_GetEntryName(int leaderboardId, int rank);
    __declspec(dllexport) int   Framework_Leaderboard_GetEntryScore(int leaderboardId, int rank);
    __declspec(dllexport) const char* Framework_Leaderboard_GetEntryMetadata(int leaderboardId, int rank);
    __declspec(dllexport) const char* Framework_Leaderboard_GetEntryDate(int leaderboardId, int rank);

    // ---- Player Queries ----
    __declspec(dllexport) int   Framework_Leaderboard_GetPlayerRank(int leaderboardId, const char* playerName);
    __declspec(dllexport) int   Framework_Leaderboard_GetPlayerBestScore(int leaderboardId, const char* playerName);
    __declspec(dllexport) int   Framework_Leaderboard_GetPlayerEntryCount(int leaderboardId, const char* playerName);

    // ---- Top Scores ----
    __declspec(dllexport) int   Framework_Leaderboard_GetTopScore(int leaderboardId);
    __declspec(dllexport) const char* Framework_Leaderboard_GetTopPlayer(int leaderboardId);

    // ---- Persistence ----
    __declspec(dllexport) bool  Framework_Leaderboard_Save(int leaderboardId, const char* filePath);
    __declspec(dllexport) bool  Framework_Leaderboard_Load(int leaderboardId, const char* filePath);
    __declspec(dllexport) bool  Framework_Leaderboard_SaveAll(const char* filePath);
    __declspec(dllexport) bool  Framework_Leaderboard_LoadAll(const char* filePath);

    // ---- Global Management ----
    __declspec(dllexport) int   Framework_Leaderboard_GetCount();
    __declspec(dllexport) void  Framework_Leaderboard_DestroyAll();

    // ========================================================================
    // SPRITE BATCHING SYSTEM
    // ========================================================================
    // Reduce draw calls by grouping sprites with same texture

    // Batch management
    __declspec(dllexport) int   Framework_Batch_Create(int maxSprites);
    __declspec(dllexport) void  Framework_Batch_Destroy(int batchId);
    __declspec(dllexport) void  Framework_Batch_Clear(int batchId);
    __declspec(dllexport) bool  Framework_Batch_IsValid(int batchId);

    // Adding sprites
    __declspec(dllexport) void  Framework_Batch_AddSprite(int batchId, int textureHandle,
        float destX, float destY, float destW, float destH,
        float srcX, float srcY, float srcW, float srcH,
        float rotation, float originX, float originY,
        unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_Batch_AddSpriteSimple(int batchId, int textureHandle,
        float x, float y, unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // Rendering
    __declspec(dllexport) void  Framework_Batch_Draw(int batchId);
    __declspec(dllexport) void  Framework_Batch_DrawSorted(int batchId);

    // Statistics & settings
    __declspec(dllexport) int   Framework_Batch_GetSpriteCount(int batchId);
    __declspec(dllexport) int   Framework_Batch_GetDrawCallCount(int batchId);
    __declspec(dllexport) void  Framework_Batch_SetAutoCull(int batchId, bool enabled);
    __declspec(dllexport) bool  Framework_Batch_GetAutoCull(int batchId);

    // ========================================================================
    // TEXTURE ATLAS SYSTEM
    // ========================================================================
    // Pack multiple sprites into single textures for efficiency

    // Atlas creation
    __declspec(dllexport) int   Framework_Atlas_Create(int width, int height);
    __declspec(dllexport) void  Framework_Atlas_Destroy(int atlasId);
    __declspec(dllexport) bool  Framework_Atlas_IsValid(int atlasId);

    // Adding sprites to atlas
    __declspec(dllexport) int   Framework_Atlas_AddImage(int atlasId, const char* imagePath);
    __declspec(dllexport) int   Framework_Atlas_AddRegion(int atlasId, int textureHandle, int srcX, int srcY, int srcW, int srcH);
    __declspec(dllexport) int   Framework_Atlas_AddRegionNamed(int atlasId, const char* name, int textureHandle, int srcX, int srcY, int srcW, int srcH);
    __declspec(dllexport) bool  Framework_Atlas_Pack(int atlasId);

    // Querying sprites
    __declspec(dllexport) void  Framework_Atlas_GetSpriteRect(int atlasId, int spriteIndex, float* x, float* y, float* w, float* h);
    __declspec(dllexport) int   Framework_Atlas_GetSpriteCount(int atlasId);
    __declspec(dllexport) int   Framework_Atlas_GetTextureHandle(int atlasId);
    __declspec(dllexport) int   Framework_Atlas_GetSpriteByName(int atlasId, const char* name);
    __declspec(dllexport) const char* Framework_Atlas_GetSpriteName(int atlasId, int spriteIndex);

    // Drawing
    __declspec(dllexport) void  Framework_Atlas_DrawSprite(int atlasId, int spriteIndex, float x, float y,
        unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_Atlas_DrawSpriteEx(int atlasId, int spriteIndex, float x, float y,
        float rotation, float scale, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_Atlas_DrawSpritePro(int atlasId, int spriteIndex,
        float destX, float destY, float destW, float destH, float originX, float originY, float rotation,
        unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // Load/Save
    __declspec(dllexport) int   Framework_Atlas_LoadFromFile(const char* jsonPath, const char* imagePath);
    __declspec(dllexport) bool  Framework_Atlas_SaveToFile(int atlasId, const char* jsonPath, const char* imagePath);

    // Global
    __declspec(dllexport) int   Framework_Atlas_GetCount();
    __declspec(dllexport) void  Framework_Atlas_DestroyAll();

    // ========================================================================
    // LEVEL EDITOR SYSTEM
    // ========================================================================
    // Runtime level loading/saving with JSON format

    // Level management
    __declspec(dllexport) int   Framework_Level_Create(const char* name);
    __declspec(dllexport) void  Framework_Level_Destroy(int levelId);
    __declspec(dllexport) int   Framework_Level_GetByName(const char* name);
    __declspec(dllexport) bool  Framework_Level_IsValid(int levelId);
    __declspec(dllexport) const char* Framework_Level_GetName(int levelId);

    // Level properties
    __declspec(dllexport) void  Framework_Level_SetSize(int levelId, int widthTiles, int heightTiles);
    __declspec(dllexport) void  Framework_Level_GetSize(int levelId, int* width, int* height);
    __declspec(dllexport) void  Framework_Level_SetTileSize(int levelId, int tileWidth, int tileHeight);
    __declspec(dllexport) void  Framework_Level_GetTileSize(int levelId, int* tileWidth, int* tileHeight);
    __declspec(dllexport) void  Framework_Level_SetBackground(int levelId, unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // Tile layers
    __declspec(dllexport) int   Framework_Level_AddLayer(int levelId, const char* layerName);
    __declspec(dllexport) void  Framework_Level_RemoveLayer(int levelId, int layerIndex);
    __declspec(dllexport) int   Framework_Level_GetLayerCount(int levelId);
    __declspec(dllexport) const char* Framework_Level_GetLayerName(int levelId, int layerIndex);
    __declspec(dllexport) void  Framework_Level_SetLayerVisible(int levelId, int layerIndex, bool visible);
    __declspec(dllexport) bool  Framework_Level_GetLayerVisible(int levelId, int layerIndex);

    // Tile operations
    __declspec(dllexport) void  Framework_Level_SetTile(int levelId, int layerIndex, int x, int y, int tileId);
    __declspec(dllexport) int   Framework_Level_GetTile(int levelId, int layerIndex, int x, int y);
    __declspec(dllexport) void  Framework_Level_FillTiles(int levelId, int layerIndex, int x, int y, int w, int h, int tileId);
    __declspec(dllexport) void  Framework_Level_ClearLayer(int levelId, int layerIndex);

    // Level objects
    __declspec(dllexport) int   Framework_Level_AddObject(int levelId, const char* objectType, float x, float y);
    __declspec(dllexport) void  Framework_Level_RemoveObject(int levelId, int objectId);
    __declspec(dllexport) int   Framework_Level_GetObjectCount(int levelId);
    __declspec(dllexport) void  Framework_Level_SetObjectPosition(int levelId, int objectId, float x, float y);
    __declspec(dllexport) void  Framework_Level_GetObjectPosition(int levelId, int objectId, float* x, float* y);
    __declspec(dllexport) void  Framework_Level_SetObjectRotation(int levelId, int objectId, float rotation);
    __declspec(dllexport) float Framework_Level_GetObjectRotation(int levelId, int objectId);
    __declspec(dllexport) void  Framework_Level_SetObjectScale(int levelId, int objectId, float scaleX, float scaleY);
    __declspec(dllexport) void  Framework_Level_SetObjectProperty(int levelId, int objectId, const char* key, const char* value);
    __declspec(dllexport) const char* Framework_Level_GetObjectProperty(int levelId, int objectId, const char* key);
    __declspec(dllexport) const char* Framework_Level_GetObjectType(int levelId, int objectId);

    // Collision shapes
    __declspec(dllexport) int   Framework_Level_AddCollisionRect(int levelId, float x, float y, float w, float h);
    __declspec(dllexport) int   Framework_Level_AddCollisionCircle(int levelId, float x, float y, float radius);
    __declspec(dllexport) void  Framework_Level_RemoveCollision(int levelId, int collisionId);
    __declspec(dllexport) void  Framework_Level_ClearCollisions(int levelId);
    __declspec(dllexport) int   Framework_Level_GetCollisionCount(int levelId);

    // Load/Save
    __declspec(dllexport) bool  Framework_Level_SaveToFile(int levelId, const char* filePath);
    __declspec(dllexport) int   Framework_Level_LoadFromFile(const char* filePath);

    // Rendering
    __declspec(dllexport) void  Framework_Level_Draw(int levelId, int tilesetHandle, int tilesPerRow);
    __declspec(dllexport) void  Framework_Level_DrawLayer(int levelId, int layerIndex, int tilesetHandle, int tilesPerRow);
    __declspec(dllexport) void  Framework_Level_DrawCollisions(int levelId, unsigned char r, unsigned char g, unsigned char b, unsigned char a);  // Outlines, for debugging

    // ECS Integration
    __declspec(dllexport) void  Framework_Level_SpawnObjects(int levelId);
    __declspec(dllexport) void  Framework_Level_CreateCollisionBodies(int levelId);

    // Global
    __declspec(dllexport) int   Framework_Level_GetCount();
    __declspec(dllexport) void  Framework_Level_DestroyAll();

    // Coordinate conversion
    __declspec(dllexport) void  Framework_Level_WorldToTile(int levelId, float worldX, float worldY, int* tileX, int* tileY);
    __declspec(dllexport) void  Framework_Level_TileToWorld(int levelId, int tileX, int tileY, float* worldX, float* worldY);
    __declspec(dllexport) void  Framework_Level_TileToWorldCenter(int levelId, int tileX, int tileY, float* worldX, float* worldY);

    // Flood fill
    __declspec(dllexport) int   Framework_Level_FloodFill(int levelId, int layerIndex, int x, int y, int newTileId);

    // Selection/Region operations
    __declspec(dllexport) void  Framework_Level_CopyRegion(int levelId, int layerIndex, int x, int y, int w, int h);
    __declspec(dllexport) void  Framework_Level_PasteRegion(int levelId, int layerIndex, int x, int y);
    __declspec(dllexport) void  Framework_Level_ClearSelection();
    __declspec(dllexport) void  Framework_Level_GetSelectionSize(int* width, int* height);

    // Undo/Redo
    __declspec(dllexport) void  Framework_Level_Undo(int levelId);
    __declspec(dllexport) void  Framework_Level_Redo(int levelId);
    __declspec(dllexport) bool  Framework_Level_CanUndo(int levelId);
    __declspec(dllexport) bool  Framework_Level_CanRedo(int levelId);
    __declspec(dllexport) void  Framework_Level_BeginEdit(int levelId);  // Call before batch edits
    __declspec(dllexport) void  Framework_Level_EndEdit(int levelId);    // Call after batch edits to commit

    // Tile properties/flags
    __declspec(dllexport) void  Framework_Level_SetTileCollision(int levelId, int tileId, bool solid);
    __declspec(dllexport) bool  Framework_Level_GetTileCollision(int levelId, int tileId);
    __declspec(dllexport) void  Framework_Level_SetTileProperty(int levelId, int tileId, const char* key, const char* value);
    __declspec(dllexport) const char* Framework_Level_GetTileProperty(int levelId, int tileId, const char* key);

    // Auto-tiling support
    __declspec(dllexport) void  Framework_Level_SetAutoTileRules(int levelId, int baseTileId, const int* tileMapping);  // 16 tile IDs for 4-bit neighbors
    __declspec(dllexport) void  Framework_Level_PlaceAutoTile(int levelId, int layerIndex, int x, int y, int baseTileId);
    __declspec(dllexport) void  Framework_Level_RefreshAutoTiles(int levelId, int layerIndex);

    // Query helpers
    __declspec(dllexport) bool  Framework_Level_IsTileSolid(int levelId, int layerIndex, int x, int y);
    __declspec(dllexport) bool  Framework_Level_RaycastTiles(int levelId, int layerIndex, float startX, float startY, float endX, float endY, int* hitTileX, int* hitTileY);

    // ========================================================================
    // NETWORKING SYSTEM
    // ========================================================================
    // Client-server multiplayer support

    // Callback types
    typedef void (*NetConnectCallback)(int connectionId, void* userData);
    typedef void (*NetDisconnectCallback)(int connectionId, void* userData);
    typedef void (*NetMessageCallback)(int connectionId, const char* channel, const void* data, int dataSize, void* userData);

    // Server
    __declspec(dllexport) int   Framework_Net_CreateServer(int port, int maxClients);
    __declspec(dllexport) void  Framework_Net_DestroyServer(int serverId);
    __declspec(dllexport) bool  Framework_Net_ServerIsRunning(int serverId);
    __declspec(dllexport) int   Framework_Net_GetClientCount(int serverId);
    __declspec(dllexport) void  Framework_Net_DisconnectClient(int serverId, int clientId);
    __declspec(dllexport) void  Framework_Net_BroadcastMessage(int serverId, const char* channel, const void* data, int dataSize, bool reliable);
    __declspec(dllexport) void  Framework_Net_SendToClient(int serverId, int clientId, const char* channel, const void* data, int dataSize, bool reliable);

    // Client
    __declspec(dllexport) int   Framework_Net_CreateClient();
    __declspec(dllexport) void  Framework_Net_DestroyClient(int clientId);
    __declspec(dllexport) bool  Framework_Net_Connect(int clientId, const char* host, int port);
    __declspec(dllexport) void  Framework_Net_Disconnect(int clientId);
    __declspec(dllexport) bool  Framework_Net_IsConnected(int clientId);
    __declspec(dllexport) void  Framework_Net_SendMessage(int clientId, const char* channel, const void* data, int dataSize, bool reliable);

    // Update
    __declspec(dllexport) void  Framework_Net_UpdateServer(int serverId);
    __declspec(dllexport) void  Framework_Net_UpdateClient(int clientId);

    // Server callbacks
    __declspec(dllexport) void  Framework_Net_SetOnClientConnected(int serverId, NetConnectCallback callback, void* userData);
    __declspec(dllexport) void  Framework_Net_SetOnClientDisconnected(int serverId, NetDisconnectCallback callback, void* userData);
    __declspec(dllexport) void  Framework_Net_SetOnServerMessage(int serverId, NetMessageCallback callback, void* userData);

    // Client callbacks
    __declspec(dllexport) void  Framework_Net_SetOnConnected(int clientId, NetConnectCallback callback, void* userData);
    __declspec(dllexport) void  Framework_Net_SetOnDisconnected(int clientId, NetDisconnectCallback callback, void* userData);
    __declspec(dllexport) void  Framework_Net_SetOnMessage(int clientId, NetMessageCallback callback, void* userData);

    // Stats
    __declspec(dllexport) int   Framework_Net_GetPing(int clientId);
    __declspec(dllexport) int   Framework_Net_GetBytesSent(int connectionId);
    __declspec(dllexport) int   Framework_Net_GetBytesReceived(int connectionId);

    // Utility
    __declspec(dllexport) const char* Framework_Net_GetClientAddress(int serverId, int clientId);
    __declspec(dllexport) int   Framework_Net_GetClientId(int serverId, int index);

    // Global
    __declspec(dllexport) void  Framework_Net_Shutdown();

    // ========================================================================
    // SHADER SYSTEM
    // ========================================================================
    // Custom shader loading and uniform management

    // Shader loading
    __declspec(dllexport) int   Framework_Shader_Load(const char* vsPath, const char* fsPath);
    __declspec(dllexport) int   Framework_Shader_LoadFromMemory(const char* vsCode, const char* fsCode);
    __declspec(dllexport) void  Framework_Shader_Unload(int shaderId);
    __declspec(dllexport) bool  Framework_Shader_IsValid(int shaderId);

    // Shader usage
    __declspec(dllexport) void  Framework_Shader_Begin(int shaderId);
    __declspec(dllexport) void  Framework_Shader_End();
    __declspec(dllexport) int   Framework_Shader_GetActive();

    // Uniform locations
    __declspec(dllexport) int   Framework_Shader_GetUniformLocation(int shaderId, const char* uniformName);
    __declspec(dllexport) int   Framework_Shader_GetAttributeLocation(int shaderId, const char* attribName);

    // Set uniforms by location
    __declspec(dllexport) void  Framework_Shader_SetInt(int shaderId, int loc, int value);
    __declspec(dllexport) void  Framework_Shader_SetFloat(int shaderId, int loc, float value);
    __declspec(dllexport) void  Framework_Shader_SetVec2(int shaderId, int loc, float x, float y);
    __declspec(dllexport) void  Framework_Shader_SetVec3(int shaderId, int loc, float x, float y, float z);
    __declspec(dllexport) void  Framework_Shader_SetVec4(int shaderId, int loc, float x, float y, float z, float w);
    __declspec(dllexport) void  Framework_Shader_SetMat4(int shaderId, int loc, const float* matrix);
    __declspec(dllexport) void  Framework_Shader_SetTexture(int shaderId, int loc, int textureHandle);

    // Set uniforms by name (convenience)
    __declspec(dllexport) void  Framework_Shader_SetIntByName(int shaderId, const char* name, int value);
    __declspec(dllexport) void  Framework_Shader_SetFloatByName(int shaderId, const char* name, float value);
    __declspec(dllexport) void  Framework_Shader_SetVec2ByName(int shaderId, const char* name, float x, float y);
    __declspec(dllexport) void  Framework_Shader_SetVec3ByName(int shaderId, const char* name, float x, float y, float z);
    __declspec(dllexport) void  Framework_Shader_SetVec4ByName(int shaderId, const char* name, float x, float y, float z, float w);
    __declspec(dllexport) void  Framework_Shader_SetMat4ByName(int shaderId, const char* name, const float* matrix);  // 16 floats
    __declspec(dllexport) void  Framework_Shader_SetTextureByName(int shaderId, const char* name, int textureHandle);

    // Built-in shader uniforms (auto-set)
    __declspec(dllexport) void  Framework_Shader_SetTime(int shaderId, float time);
    __declspec(dllexport) void  Framework_Shader_SetResolution(int shaderId, float width, float height);
    __declspec(dllexport) void  Framework_Shader_SetMouse(int shaderId, float x, float y);

    // Built-in shaders
    __declspec(dllexport) int   Framework_Shader_LoadGrayscale();
    __declspec(dllexport) int   Framework_Shader_LoadBlur();
    __declspec(dllexport) int   Framework_Shader_LoadCRT();
    __declspec(dllexport) int   Framework_Shader_LoadOutline();
    __declspec(dllexport) int   Framework_Shader_LoadGlow();
    __declspec(dllexport) int   Framework_Shader_LoadDistortion();
    __declspec(dllexport) int   Framework_Shader_LoadChromatic();
    __declspec(dllexport) int   Framework_Shader_LoadPixelate();
    __declspec(dllexport) int   Framework_Shader_LoadVignette();
    __declspec(dllexport) int   Framework_Shader_LoadBloom();
    __declspec(dllexport) int   Framework_Shader_LoadWave();
    __declspec(dllexport) int   Framework_Shader_LoadSharpen();
    __declspec(dllexport) int   Framework_Shader_LoadFilmGrain();
    __declspec(dllexport) int   Framework_Shader_LoadColorAdjust();

    // Global
    __declspec(dllexport) int   Framework_Shader_GetCount();
    __declspec(dllexport) void  Framework_Shader_UnloadAll();

    // ========================================================================
    // SKELETAL ANIMATION SYSTEM
    // ========================================================================
    // Bone-based 2D character animation

    // Skeleton creation
    __declspec(dllexport) int   Framework_Skeleton_Create(const char* name);
    __declspec(dllexport) void  Framework_Skeleton_Destroy(int skeletonId);
    __declspec(dllexport) bool  Framework_Skeleton_IsValid(int skeletonId);
    __declspec(dllexport) int   Framework_Skeleton_GetByName(const char* name);  // Oldest match, -1 if there is none

    // Bone management
    __declspec(dllexport) int   Framework_Skeleton_AddBone(int skeletonId, const char* boneName, int parentBoneId, float x, float y, float rotation, float length);
    __declspec(dllexport) int   Framework_Skeleton_GetBoneByName(int skeletonId, const char* boneName);
    __declspec(dllexport) int   Framework_Skeleton_GetBoneCount(int skeletonId);
    __declspec(dllexport) int   Framework_Skeleton_GetBoneParent(int skeletonId, int boneId);
    __declspec(dllexport) const char* Framework_Skeleton_GetBoneName(int skeletonId, int boneId);

    // Bone transforms (local space)
    __declspec(dllexport) void  Framework_Skeleton_SetBonePosition(int skeletonId, int boneId, float x, float y);
    __declspec(dllexport) void  Framework_Skeleton_SetBoneRotation(int skeletonId, int boneId, float rotation);
    __declspec(dllexport) void  Framework_Skeleton_SetBoneScale(int skeletonId, int boneId, float scaleX, float scaleY);
    __declspec(dllexport) void  Framework_Skeleton_SetBoneLocalTransform(int skeletonId, int boneId, float x, float y, float rotation, float scaleX, float scaleY);
    __declspec(dllexport) void  Framework_Skeleton_GetBonePosition(int skeletonId, int boneId, float* x, float* y);
    __declspec(dllexport) float Framework_Skeleton_GetBoneRotation(int skeletonId, int boneId);

    // World space queries
    __declspec(dllexport) void  Framework_Skeleton_GetBoneWorldPosition(int skeletonId, int boneId, float* x, float* y);
    __declspec(dllexport) float Framework_Skeleton_GetBoneWorldRotation(int skeletonId, int boneId);
    __declspec(dllexport) void  Framework_Skeleton_UpdateWorldTransforms(int skeletonId);

    // Skin/sprite attachment
    __declspec(dllexport) void  Framework_Skeleton_AttachSprite(int skeletonId, int boneId, int textureHandle, float offsetX, float offsetY, float width, float height);
    __declspec(dllexport) void  Framework_Skeleton_AttachSpriteRegion(int skeletonId, int boneId, int textureHandle, float srcX, float srcY, float srcW, float srcH, float offsetX, float offsetY);
    __declspec(dllexport) void  Framework_Skeleton_DetachSprite(int skeletonId, int boneId);

    // Animation clips
    __declspec(dllexport) int   Framework_Skeleton_CreateAnimation(int skeletonId, const char* animName, float duration);
    __declspec(dllexport) void  Framework_Skeleton_AddKeyframe(int skeletonId, int animId, int boneId, float time, float x, float y, float rotation, float scaleX, float scaleY);
    __declspec(dllexport) int   Framework_Skeleton_GetAnimationByName(int skeletonId, const char* animName);
    __declspec(dllexport) int   Framework_Skeleton_GetAnimationCount(int skeletonId);
    __declspec(dllexport) float Framework_Skeleton_GetAnimationDuration(int skeletonId, int animId);

    // Animation playback
    __declspec(dllexport) void  Framework_Skeleton_PlayAnimation(int skeletonId, int animId, bool loop);
    __declspec(dllexport) void  Framework_Skeleton_StopAnimation(int skeletonId);
    __declspec(dllexport) void  Framework_Skeleton_PauseAnimation(int skeletonId);
    __declspec(dllexport) void  Framework_Skeleton_ResumeAnimation(int skeletonId);
    __declspec(dllexport) void  Framework_Skeleton_SetAnimationTime(int skeletonId, float time);
    __declspec(dllexport) float Framework_Skeleton_GetAnimationTime(int skeletonId);
    __declspec(dllexport) bool  Framework_Skeleton_IsAnimationPlaying(int skeletonId);
    __declspec(dllexport) int   Framework_Skeleton_GetCurrentAnimation(int skeletonId);  // -1 if none was played
    __declspec(dllexport) void  Framework_Skeleton_SetAnimationSpeed(int skeletonId, float speed);

    // Animation blending
    __declspec(dllexport) void  Framework_Skeleton_BlendToAnimation(int skeletonId, int animId, float blendTime, bool loop);
    __declspec(dllexport) void  Framework_Skeleton_SetBlendWeight(int skeletonId, int animId, float weight);

    // Pose
    __declspec(dllexport) void  Framework_Skeleton_SetPose(int skeletonId, int animId, float time);
    __declspec(dllexport) void  Framework_Skeleton_ResetPose(int skeletonId);

    // Update and render
    __declspec(dllexport) void  Framework_Skeleton_Update(int skeletonId, float deltaTime);
    __declspec(dllexport) void  Framework_Skeleton_Draw(int skeletonId, float x, float y, float scale, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_Skeleton_DrawDebug(int skeletonId, float x, float y, float scale);

    // Save/Load
    __declspec(dllexport) bool  Framework_Skeleton_SaveToFile(int skeletonId, const char* filePath);
    __declspec(dllexport) int   Framework_Skeleton_LoadFromFile(const char* filePath);

    // Global
    __declspec(dllexport) int   Framework_Skeleton_GetCount();
    __declspec(dllexport) void  Framework_Skeleton_DestroyAll();

    // ========================================================================
    // COMMAND CONSOLE SYSTEM
    // ========================================================================
    // Runtime command console for debugging with cvars and input

    // Command callbacks
    typedef void (*CmdConsoleCallback)(const char* args, void* userData);

    // Console management
    __declspec(dllexport) void  Framework_Cmd_Init();
    __declspec(dllexport) void  Framework_Cmd_Shutdown();
    __declspec(dllexport) void  Framework_Cmd_Toggle();
    __declspec(dllexport) void  Framework_Cmd_Show();
    __declspec(dllexport) void  Framework_Cmd_Hide();
    __declspec(dllexport) bool  Framework_Cmd_IsVisible();

    // Command registration
    __declspec(dllexport) void  Framework_Cmd_RegisterCommand(const char* cmdName, const char* description, CmdConsoleCallback callback, void* userData);
    __declspec(dllexport) void  Framework_Cmd_UnregisterCommand(const char* cmdName);
    __declspec(dllexport) bool  Framework_Cmd_HasCommand(const char* cmdName);

    // Command execution
    __declspec(dllexport) void  Framework_Cmd_Execute(const char* commandLine);
    __declspec(dllexport) void  Framework_Cmd_ExecuteFile(const char* filePath);

    // Logging
    __declspec(dllexport) void  Framework_Cmd_Log(const char* message);
    __declspec(dllexport) void  Framework_Cmd_LogInfo(const char* message);
    __declspec(dllexport) void  Framework_Cmd_LogWarning(const char* message);
    __declspec(dllexport) void  Framework_Cmd_LogError(const char* message);
    __declspec(dllexport) void  Framework_Cmd_LogDebug(const char* message);
    __declspec(dllexport) void  Framework_Cmd_Clear();

    // Console variables (cvars)
    __declspec(dllexport) void  Framework_Cmd_SetCvarInt(const char* name, int value);
    __declspec(dllexport) void  Framework_Cmd_SetCvarFloat(const char* name, float value);
    __declspec(dllexport) void  Framework_Cmd_SetCvarBool(const char* name, bool value);
    __declspec(dllexport) void  Framework_Cmd_SetCvarString(const char* name, const char* value);
    __declspec(dllexport) int   Framework_Cmd_GetCvarInt(const char* name);
    __declspec(dllexport) float Framework_Cmd_GetCvarFloat(const char* name);
    __declspec(dllexport) bool  Framework_Cmd_GetCvarBool(const char* name);
    __declspec(dllexport) const char* Framework_Cmd_GetCvarString(const char* name);

    // History
    __declspec(dllexport) int   Framework_Cmd_GetHistoryCount();
    __declspec(dllexport) const char* Framework_Cmd_GetHistoryItem(int index);
    __declspec(dllexport) void  Framework_Cmd_ClearHistory();

    // Update and render
    __declspec(dllexport) void  Framework_Cmd_Update(float deltaTime);
    __declspec(dllexport) void  Framework_Cmd_Draw();
    __declspec(dllexport) void  Framework_Cmd_HandleInput();

    // Configuration
    __declspec(dllexport) void  Framework_Cmd_SetMaxLines(int maxLines);
    __declspec(dllexport) void  Framework_Cmd_SetBackgroundColor(unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_Cmd_SetTextColor(unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_Cmd_SetFontSize(int size);
    __declspec(dllexport) void  Framework_Cmd_SetToggleKey(int keyCode);

    // ========================================================================
    // ASSET PIPELINE TOOLS
    // ========================================================================
    // Tools for processing and validating game assets

    // Sprite Packer - Pack loose images into atlas
    __declspec(dllexport) int   Framework_Asset_PackSprites(const char* inputFolder, const char* outputAtlasPath, const char* outputJsonPath, int maxWidth, int maxHeight, int padding);
    __declspec(dllexport) int   Framework_Asset_PackSpritesWithOptions(const char* inputFolder, const char* outputAtlasPath, const char* outputJsonPath, int maxWidth, int maxHeight, int padding, bool generateMipmaps, bool powerOfTwo, bool trimTransparent);
    __declspec(dllexport) int   Framework_Asset_GetLastPackedCount();  // Returns number of sprites packed
    __declspec(dllexport) const char* Framework_Asset_GetLastPackedError();  // Returns error message if failed

    // Tiled Map Importer - Import .tmx files
    __declspec(dllexport) int   Framework_Asset_ImportTiledMap(const char* tmxFilePath);  // Returns levelId
    __declspec(dllexport) bool  Framework_Asset_ImportTiledMapToFile(const char* tmxFilePath, const char* outputJsonPath);
    __declspec(dllexport) int   Framework_Asset_GetImportWarningCount();
    __declspec(dllexport) const char* Framework_Asset_GetImportWarning(int index);

    // Asset Validator - Validate game assets
    __declspec(dllexport) bool  Framework_Asset_ValidateTexture(const char* filePath, int* width, int* height, int* format);
    __declspec(dllexport) bool  Framework_Asset_ValidateSound(const char* filePath, int* sampleRate, int* channels, int* bitsPerSample);
    __declspec(dllexport) bool  Framework_Asset_ValidateAtlas(const char* jsonPath);
    __declspec(dllexport) bool  Framework_Asset_ValidateLevel(const char* jsonPath);
    __declspec(dllexport) bool  Framework_Asset_ValidateAll(const char* assetFolder);  // Validates all assets in folder

    // Validation options and results
    __declspec(dllexport) void  Framework_Asset_SetValidationOptions(int maxTextureSize, bool requirePowerOfTwo, int maxSoundDuration);
    __declspec(dllexport) int   Framework_Asset_GetValidationErrorCount();
    __declspec(dllexport) const char* Framework_Asset_GetValidationError(int index);
    __declspec(dllexport) void  Framework_Asset_ClearValidationErrors();

    // Image processing utilities
    __declspec(dllexport) bool  Framework_Asset_ResizeImage(const char* inputPath, const char* outputPath, int newWidth, int newHeight);
    __declspec(dllexport) bool  Framework_Asset_ConvertImageFormat(const char* inputPath, const char* outputPath);  // Auto-detects format from extension
    __declspec(dllexport) bool  Framework_Asset_GenerateMipmaps(const char* inputPath, const char* outputFolder);
    __declspec(dllexport) bool  Framework_Asset_TrimTransparent(const char* inputPath, const char* outputPath, int* offsetX, int* offsetY);

    // Sound processing utilities
    __declspec(dllexport) bool  Framework_Asset_ConvertSoundFormat(const char* inputPath, const char* outputPath);  // Convert between wav/ogg
    __declspec(dllexport) bool  Framework_Asset_NormalizeSound(const char* inputPath, const char* outputPath, float targetDb);
    __declspec(dllexport) bool  Framework_Asset_GetSoundInfo(const char* filePath, float* duration, int* sampleRate, int* channels);

    // Font utilities
    __declspec(dllexport) bool  Framework_Asset_GenerateBitmapFont(const char* ttfPath, const char* outputPath, int fontSize, const char* characters);
    __declspec(dllexport) bool  Framework_Asset_ValidateFont(const char* fontPath, bool isBitmapFont);

    // Batch processing
    __declspec(dllexport) int   Framework_Asset_BatchConvert(const char* inputFolder, const char* outputFolder, const char* extension);
    __declspec(dllexport) int   Framework_Asset_BatchResize(const char* inputFolder, const char* outputFolder, int maxWidth, int maxHeight, bool maintainAspect);

    // Asset manifest
    __declspec(dllexport) bool  Framework_Asset_GenerateManifest(const char* assetFolder, const char* outputJsonPath);
    __declspec(dllexport) bool  Framework_Asset_VerifyManifest(const char* manifestPath, const char* assetFolder);

    // ========================================================================
    // BEZIER CURVES & SPLINES
    // ========================================================================

    // Quadratic bezier curve (3 control points)
    __declspec(dllexport) void  Framework_DrawBezierQuad(float x0, float y0, float cx, float cy, float x1, float y1, float thick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    // Cubic bezier curve (4 control points)
    __declspec(dllexport) void  Framework_DrawBezierCubic(float x0, float y0, float cx0, float cy0, float cx1, float cy1, float x1, float y1, float thick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    // Evaluate point on quadratic bezier at t (0-1)
    __declspec(dllexport) void  Framework_BezierQuadPoint(float x0, float y0, float cx, float cy, float x1, float y1, float t, float* outX, float* outY);
    // Evaluate point on cubic bezier at t (0-1)
    __declspec(dllexport) void  Framework_BezierCubicPoint(float x0, float y0, float cx0, float cy0, float cx1, float cy1, float x1, float y1, float t, float* outX, float* outY);
    // Draw a Catmull-Rom spline through a set of points
    __declspec(dllexport) void  Framework_DrawSpline(const float* points, int pointCount, float thick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    // Evaluate point on Catmull-Rom spline at t (0 to pointCount-1)
    __declspec(dllexport) void  Framework_SplinePoint(const float* points, int pointCount, float t, float* outX, float* outY);

    // ========================================================================
    // GRADIENT DRAWING
    // ========================================================================

    // Rectangle with horizontal gradient (left-to-right)
    __declspec(dllexport) void  Framework_DrawGradientRectH(int x, int y, int width, int height,
        unsigned char r1, unsigned char g1, unsigned char b1, unsigned char a1,
        unsigned char r2, unsigned char g2, unsigned char b2, unsigned char a2);
    // Rectangle with vertical gradient (top-to-bottom)
    __declspec(dllexport) void  Framework_DrawGradientRectV(int x, int y, int width, int height,
        unsigned char r1, unsigned char g1, unsigned char b1, unsigned char a1,
        unsigned char r2, unsigned char g2, unsigned char b2, unsigned char a2);
    // Rectangle with 4-corner gradient
    __declspec(dllexport) void  Framework_DrawGradientRect4(int x, int y, int width, int height,
        unsigned char tlR, unsigned char tlG, unsigned char tlB, unsigned char tlA,
        unsigned char trR, unsigned char trG, unsigned char trB, unsigned char trA,
        unsigned char blR, unsigned char blG, unsigned char blB, unsigned char blA,
        unsigned char brR, unsigned char brG, unsigned char brB, unsigned char brA);
    // Radial gradient circle (center color to edge color)
    __declspec(dllexport) void  Framework_DrawGradientCircle(int centerX, int centerY, float radius, int segments,
        unsigned char r1, unsigned char g1, unsigned char b1, unsigned char a1,
        unsigned char r2, unsigned char g2, unsigned char b2, unsigned char a2);
    // Gradient line (thick line with color transition)
    __declspec(dllexport) void  Framework_DrawGradientLine(float x0, float y0, float x1, float y1, float thick,
        unsigned char r1, unsigned char g1, unsigned char b1, unsigned char a1,
        unsigned char r2, unsigned char g2, unsigned char b2, unsigned char a2);

    // ========================================================================
    // PARALLAX SCROLLING
    // ========================================================================

    // Create a parallax layer (returns layer ID). scrollSpeedX/Y: multiplier vs camera (0=static, 1=moves with camera, <1=background)
    __declspec(dllexport) int   Framework_Parallax_CreateLayer(int textureHandle, float scrollSpeedX, float scrollSpeedY);
    __declspec(dllexport) void  Framework_Parallax_DestroyLayer(int layerId);
    __declspec(dllexport) bool  Framework_Parallax_IsValid(int layerId);

    // Layer properties
    __declspec(dllexport) void  Framework_Parallax_SetScrollSpeed(int layerId, float speedX, float speedY);
    __declspec(dllexport) void  Framework_Parallax_GetScrollSpeed(int layerId, float* speedX, float* speedY);
    __declspec(dllexport) void  Framework_Parallax_SetOffset(int layerId, float offsetX, float offsetY);
    __declspec(dllexport) void  Framework_Parallax_GetOffset(int layerId, float* offsetX, float* offsetY);
    __declspec(dllexport) void  Framework_Parallax_SetScale(int layerId, float scaleX, float scaleY);
    __declspec(dllexport) void  Framework_Parallax_SetTint(int layerId, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_Parallax_SetVisible(int layerId, bool visible);
    __declspec(dllexport) bool  Framework_Parallax_IsVisible(int layerId);
    __declspec(dllexport) void  Framework_Parallax_SetRepeat(int layerId, bool repeatX, bool repeatY);
    __declspec(dllexport) void  Framework_Parallax_SetZOrder(int layerId, int zOrder);  // Lower = drawn first (behind)
    __declspec(dllexport) int   Framework_Parallax_GetZOrder(int layerId);
    __declspec(dllexport) void  Framework_Parallax_SetTexture(int layerId, int textureHandle);

    // Auto-scrolling (for clouds, water, etc.)
    __declspec(dllexport) void  Framework_Parallax_SetAutoScroll(int layerId, float velX, float velY);  // Pixels per second
    __declspec(dllexport) void  Framework_Parallax_GetAutoScroll(int layerId, float* velX, float* velY);

    // Draw all layers relative to a camera position
    __declspec(dllexport) void  Framework_Parallax_Draw(float cameraX, float cameraY);
    // Draw a single layer
    __declspec(dllexport) void  Framework_Parallax_DrawLayer(int layerId, float cameraX, float cameraY);
    // Update auto-scroll timers
    __declspec(dllexport) void  Framework_Parallax_Update(float dt);

    // Management
    __declspec(dllexport) int   Framework_Parallax_GetLayerCount();
    __declspec(dllexport) void  Framework_Parallax_DestroyAll();

    // ========================================================================
    // TRAIL RENDERER
    // ========================================================================

    // Create a trail renderer (returns trail ID). maxPoints = max trail segments stored
    __declspec(dllexport) int   Framework_Trail_Create(int maxPoints, float width);
    __declspec(dllexport) void  Framework_Trail_Destroy(int trailId);
    __declspec(dllexport) bool  Framework_Trail_IsValid(int trailId);

    // Add a new point to the trail (call each frame with entity position)
    __declspec(dllexport) void  Framework_Trail_AddPoint(int trailId, float x, float y);

    // Trail properties
    __declspec(dllexport) void  Framework_Trail_SetWidth(int trailId, float startWidth, float endWidth);  // Taper from start to end
    __declspec(dllexport) void  Framework_Trail_SetColor(int trailId,
        unsigned char r1, unsigned char g1, unsigned char b1, unsigned char a1,
        unsigned char r2, unsigned char g2, unsigned char b2, unsigned char a2);  // Start color to end color
    __declspec(dllexport) void  Framework_Trail_SetMinDistance(int trailId, float minDist);  // Min distance between points
    __declspec(dllexport) void  Framework_Trail_SetLifetime(int trailId, float seconds);  // Points fade after this time
    __declspec(dllexport) void  Framework_Trail_SetEnabled(int trailId, bool enabled);
    __declspec(dllexport) bool  Framework_Trail_IsEnabled(int trailId);
    __declspec(dllexport) void  Framework_Trail_SetTextured(int trailId, int textureHandle);  // Optional texture
    __declspec(dllexport) void  Framework_Trail_SetSmoothing(int trailId, bool enabled);  // Catmull-Rom smoothing

    // Trail management
    __declspec(dllexport) void  Framework_Trail_Clear(int trailId);  // Remove all points
    __declspec(dllexport) int   Framework_Trail_GetPointCount(int trailId);
    __declspec(dllexport) void  Framework_Trail_Draw(int trailId);  // Draw single trail
    __declspec(dllexport) void  Framework_Trail_DrawAll();  // Draw all active trails
    __declspec(dllexport) void  Framework_Trail_Update(float dt);  // Update lifetimes
    __declspec(dllexport) void  Framework_Trail_AttachToEntity(int trailId, int entityId);  // Auto-add points from entity position
    __declspec(dllexport) void  Framework_Trail_Detach(int trailId);

    // Global management
    __declspec(dllexport) int   Framework_Trail_GetCount();
    __declspec(dllexport) void  Framework_Trail_DestroyAll();

    // ========================================================================
    // RANDOM NUMBER GENERATOR
    // ========================================================================
    __declspec(dllexport) void  Framework_Random_Seed(int seed);
    __declspec(dllexport) int   Framework_Random_Int();
    __declspec(dllexport) int   Framework_Random_IntRange(int min, int max);
    __declspec(dllexport) float Framework_Random_Float();
    __declspec(dllexport) float Framework_Random_FloatRange(float min, float max);
    __declspec(dllexport) bool  Framework_Random_Bool();
    __declspec(dllexport) bool  Framework_Random_Chance(int percent);
    __declspec(dllexport) void  Framework_Random_Direction(float* outX, float* outY);
    __declspec(dllexport) float Framework_Random_PointInCircle(float cx, float cy, float radius, float* outX, float* outY);
    __declspec(dllexport) void  Framework_Random_PointInRect(float x, float y, float w, float h, float* outX, float* outY);
    __declspec(dllexport) int   Framework_Random_WeightedIndex(float* weights, int count);
    __declspec(dllexport) int   Framework_Random_DiceRoll(int sides);

    // ========================================================================
    // ADDITIONAL SHAPE DRAWING
    // ========================================================================
    __declspec(dllexport) void  Framework_DrawEllipse(int cx, int cy, float radiusH, float radiusV, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawEllipseLines(int cx, int cy, float radiusH, float radiusV, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawRing(float cx, float cy, float innerRadius, float outerRadius, float startAngle, float endAngle, int segments, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawRingLines(float cx, float cy, float innerRadius, float outerRadius, float startAngle, float endAngle, int segments, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawRectangleRounded(float x, float y, float w, float h, float roundness, int segments, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawRectangleRoundedLines(float x, float y, float w, float h, float roundness, int segments, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawPoly(float cx, float cy, int sides, float radius, float rotation, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawPolyLines(float cx, float cy, int sides, float radius, float rotation, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawCircleSector(float cx, float cy, float radius, float startAngle, float endAngle, int segments, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawCircleSectorLines(float cx, float cy, float radius, float startAngle, float endAngle, int segments, unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // ========================================================================
    // SHAPES (raylib 5.5 passthrough — Batch 1)
    // ========================================================================
    // --- Group A: simple draws ---
    __declspec(dllexport) void  Framework_DrawPixelV(Vector2 position, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawLineV(Vector2 startPos, Vector2 endPos, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawLineEx(Vector2 startPos, Vector2 endPos, float thick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawLineBezier(Vector2 startPos, Vector2 endPos, float thick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawCircleGradient(int centerX, int centerY, float radius, unsigned char innerR, unsigned char innerG, unsigned char innerB, unsigned char innerA, unsigned char outerR, unsigned char outerG, unsigned char outerB, unsigned char outerA);
    __declspec(dllexport) void  Framework_DrawCircleV(Vector2 center, float radius, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawCircleLinesV(Vector2 center, float radius, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawRectangleV(Vector2 position, Vector2 size, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawRectangleRec(Rectangle rec, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawRectanglePro(Rectangle rec, Vector2 origin, float rotation, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawRectangleGradientV(int posX, int posY, int width, int height, unsigned char topR, unsigned char topG, unsigned char topB, unsigned char topA, unsigned char botR, unsigned char botG, unsigned char botB, unsigned char botA);
    __declspec(dllexport) void  Framework_DrawRectangleGradientH(int posX, int posY, int width, int height, unsigned char leftR, unsigned char leftG, unsigned char leftB, unsigned char leftA, unsigned char rightR, unsigned char rightG, unsigned char rightB, unsigned char rightA);
    __declspec(dllexport) void  Framework_DrawRectangleGradientEx(Rectangle rec, unsigned char tlR, unsigned char tlG, unsigned char tlB, unsigned char tlA, unsigned char blR, unsigned char blG, unsigned char blB, unsigned char blA, unsigned char trR, unsigned char trG, unsigned char trB, unsigned char trA, unsigned char brR, unsigned char brG, unsigned char brB, unsigned char brA);
    __declspec(dllexport) void  Framework_DrawRectangleLinesEx(Rectangle rec, float lineThick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawRectangleRoundedLinesEx(Rectangle rec, float roundness, int segments, float lineThick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawPolyLinesEx(Vector2 center, int sides, float radius, float rotation, float lineThick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawSplineSegmentLinear(Vector2 p1, Vector2 p2, float thick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawSplineSegmentBasis(Vector2 p1, Vector2 p2, Vector2 p3, Vector2 p4, float thick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawSplineSegmentCatmullRom(Vector2 p1, Vector2 p2, Vector2 p3, Vector2 p4, float thick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawSplineSegmentBezierQuadratic(Vector2 p1, Vector2 c2, Vector2 p3, float thick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawSplineSegmentBezierCubic(Vector2 p1, Vector2 c2, Vector2 c3, Vector2 p4, float thick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    // --- Group B: Vector2[] draws ---
    __declspec(dllexport) void  Framework_DrawLineStrip(const Vector2 *points, int pointCount, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawTriangleFan(const Vector2 *points, int pointCount, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawTriangleStrip(const Vector2 *points, int pointCount, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawSplineLinear(const Vector2 *points, int pointCount, float thick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawSplineBasis(const Vector2 *points, int pointCount, float thick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawSplineCatmullRom(const Vector2 *points, int pointCount, float thick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawSplineBezierQuadratic(const Vector2 *points, int pointCount, float thick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawSplineBezierCubic(const Vector2 *points, int pointCount, float thick, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    // --- Group C: spline-point evaluations (return Vector2) ---
    __declspec(dllexport) Vector2 Framework_GetSplinePointLinear(Vector2 startPos, Vector2 endPos, float t);
    __declspec(dllexport) Vector2 Framework_GetSplinePointBasis(Vector2 p1, Vector2 p2, Vector2 p3, Vector2 p4, float t);
    __declspec(dllexport) Vector2 Framework_GetSplinePointCatmullRom(Vector2 p1, Vector2 p2, Vector2 p3, Vector2 p4, float t);
    __declspec(dllexport) Vector2 Framework_GetSplinePointBezierQuad(Vector2 p1, Vector2 c2, Vector2 p3, float t);
    __declspec(dllexport) Vector2 Framework_GetSplinePointBezierCubic(Vector2 p1, Vector2 c2, Vector2 c3, Vector2 p4, float t);
    // --- Group D: shapes-texture state ---
    __declspec(dllexport) void      Framework_SetShapesTexture(Texture2D texture, Rectangle source);
    __declspec(dllexport) Texture2D Framework_GetShapesTexture();
    __declspec(dllexport) Rectangle Framework_GetShapesTextureRectangle();

    // ========================================================================
    // ==== TEXT (raylib 5.5 passthrough — Batch 2) ====
    // ========================================================================
    // --- Group 1a: font/draw/glyph/codepoint (non-string-return) ---
    __declspec(dllexport) Font Framework_GetFontDefault();
    __declspec(dllexport) Font Framework_LoadFont(const char* fileName);
    __declspec(dllexport) Font Framework_LoadFontFromImage(Image image, unsigned char r, unsigned char g, unsigned char b, unsigned char a, int firstChar);
    __declspec(dllexport) Font Framework_LoadFontFromMemory(const char* fileType, const unsigned char* fileData, int dataSize, int fontSize, int* codepoints, int codepointCount);
    __declspec(dllexport) bool Framework_IsFontValid(Font font);
    __declspec(dllexport) bool Framework_ExportFontAsCode(Font font, const char* fileName);
    __declspec(dllexport) void Framework_DrawTextPro(Font font, const char* text, Vector2 position, Vector2 origin, float rotation, float fontSize, float spacing, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawTextCodepoint(Font font, int codepoint, Vector2 position, float fontSize, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_DrawTextCodepoints(Font font, const int* codepoints, int count, Vector2 position, float fontSize, float spacing, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void Framework_SetTextLineSpacing(int spacing);
    __declspec(dllexport) int  Framework_GetGlyphIndex(Font font, int codepoint);
    __declspec(dllexport) GlyphInfo Framework_GetGlyphInfo(Font font, int codepoint);
    __declspec(dllexport) Rectangle Framework_GetGlyphAtlasRec(Font font, int codepoint);
    __declspec(dllexport) int  Framework_GetCodepointCount(const char* text);
    __declspec(dllexport) int  Framework_GetCodepoint(const char* text, int* codepointSize);
    __declspec(dllexport) int  Framework_GetCodepointNext(const char* text, int* codepointSize);
    __declspec(dllexport) int  Framework_GetCodepointPrevious(const char* text, int* codepointSize);
    __declspec(dllexport) bool Framework_TextIsEqual(const char* text1, const char* text2);
    __declspec(dllexport) unsigned int Framework_TextLength(const char* text);
    __declspec(dllexport) int  Framework_TextFindIndex(const char* text, const char* find);
    __declspec(dllexport) int  Framework_TextToInteger(const char* text);
    __declspec(dllexport) float Framework_TextToFloat(const char* text);
    // --- Group 1b: string returns (raylib static buffer; caller copies before next call) ---
    __declspec(dllexport) const char* Framework_TextSubtext(const char* text, int position, int length);
    __declspec(dllexport) const char* Framework_TextToUpper(const char* text);
    __declspec(dllexport) const char* Framework_TextToLower(const char* text);
    __declspec(dllexport) const char* Framework_TextToPascal(const char* text);
    __declspec(dllexport) const char* Framework_TextToSnake(const char* text);
    __declspec(dllexport) const char* Framework_TextToCamel(const char* text);
    __declspec(dllexport) const char* Framework_CodepointToUTF8(int codepoint, int* utf8Size);
    // --- Faithful MeasureTextEx (Vector2 return; handle-based Framework_MeasureTextEx retained) ---
    __declspec(dllexport) Vector2 Framework_MeasureTextExV(Font font, const char* text, float fontSize, float spacing);
    // --- Malloc-return string wrappers (engine copies to a static buffer, then frees raylib's alloc) ---
    __declspec(dllexport) const char* Framework_TextReplace(const char* text, const char* replace, const char* by);
    __declspec(dllexport) const char* Framework_TextInsert(const char* text, const char* insert, int position);
    __declspec(dllexport) const char* Framework_LoadUTF8(const int* codepoints, int length);
    // --- Array/buffer wrappers (caller buffers; raylib's internal allocations freed here) ---
    __declspec(dllexport) int Framework_LoadCodepoints(const char* text, int* outCodepoints, int outCapacity);
    __declspec(dllexport) const char* Framework_TextJoin(const char** textList, int count, const char* delimiter);
    __declspec(dllexport) int Framework_TextCopy(char* dst, const char* src);
    __declspec(dllexport) void Framework_TextAppend(char* text, const char* append, int* position);
    __declspec(dllexport) int Framework_TextSplit(const char* text, char delimiter, char* outBuf, int outCapacity);

    // ========================================================================
    // TEXT MEASUREMENT
    // ========================================================================
    __declspec(dllexport) int   Framework_MeasureText(const char* text, int fontSize);
    __declspec(dllexport) void  Framework_MeasureTextEx(int fontHandle, const char* text, float fontSize, float spacing, float* outWidth, float* outHeight);
    __declspec(dllexport) void  Framework_DrawTextCentered(const char* text, int centerX, int centerY, int fontSize, unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) void  Framework_DrawTextRight(const char* text, int rightX, int y, int fontSize, unsigned char r, unsigned char g, unsigned char b, unsigned char a);

    // ========================================================================
    // GAMEPAD INPUT
    // ========================================================================
    __declspec(dllexport) bool  Framework_IsGamepadAvailable(int gamepad);
    __declspec(dllexport) const char* Framework_GetGamepadName(int gamepad);
    __declspec(dllexport) bool  Framework_IsGamepadButtonPressed(int gamepad, int button);
    __declspec(dllexport) bool  Framework_IsGamepadButtonDown(int gamepad, int button);
    __declspec(dllexport) bool  Framework_IsGamepadButtonReleased(int gamepad, int button);
    __declspec(dllexport) bool  Framework_IsGamepadButtonUp(int gamepad, int button);
    __declspec(dllexport) int   Framework_GetGamepadButtonPressed();
    __declspec(dllexport) int   Framework_GetGamepadAxisCount(int gamepad);
    __declspec(dllexport) float Framework_GetGamepadAxisMovement(int gamepad, int axis);
    __declspec(dllexport) int   Framework_SetGamepadMappings(const char* mappings);

    // ========================================================================
    // COLOR UTILITIES
    // ========================================================================
    __declspec(dllexport) void  Framework_Color_FromHSV(float h, float s, float v, unsigned char* outR, unsigned char* outG, unsigned char* outB);
    __declspec(dllexport) void  Framework_Color_ToHSV(unsigned char r, unsigned char g, unsigned char b, float* outH, float* outS, float* outV);
    __declspec(dllexport) void  Framework_Color_Lerp(unsigned char r1, unsigned char g1, unsigned char b1, unsigned char r2, unsigned char g2, unsigned char b2, float t, unsigned char* outR, unsigned char* outG, unsigned char* outB);
    __declspec(dllexport) unsigned char Framework_Color_Alpha(unsigned char r, unsigned char g, unsigned char b, unsigned char a, float alpha);
    __declspec(dllexport) void  Framework_Color_Brighten(unsigned char r, unsigned char g, unsigned char b, float factor, unsigned char* outR, unsigned char* outG, unsigned char* outB);
    __declspec(dllexport) void  Framework_Color_Invert(unsigned char r, unsigned char g, unsigned char b, unsigned char* outR, unsigned char* outG, unsigned char* outB);

    // ==== COLOR/PIXEL (raylib 5.5 passthrough — Batch 3a) ====
    __declspec(dllexport) bool    Framework_ColorIsEqual(unsigned char r, unsigned char g, unsigned char b, unsigned char a, unsigned char r2, unsigned char g2, unsigned char b2, unsigned char a2);
    __declspec(dllexport) Color   Framework_Fade(unsigned char r, unsigned char g, unsigned char b, unsigned char a, float alpha);
    __declspec(dllexport) int     Framework_ColorToInt(unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) Vector4 Framework_ColorNormalize(unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) Color   Framework_ColorFromNormalized(Vector4 normalized);
    __declspec(dllexport) Vector3 Framework_ColorToHSV(unsigned char r, unsigned char g, unsigned char b, unsigned char a);
    __declspec(dllexport) Color   Framework_ColorFromHSV(float h, float s, float v);
    __declspec(dllexport) Color   Framework_ColorTint(unsigned char r, unsigned char g, unsigned char b, unsigned char a, unsigned char tr, unsigned char tg, unsigned char tb, unsigned char ta);
    __declspec(dllexport) Color   Framework_ColorBrightness(unsigned char r, unsigned char g, unsigned char b, unsigned char a, float factor);
    __declspec(dllexport) Color   Framework_ColorContrast(unsigned char r, unsigned char g, unsigned char b, unsigned char a, float contrast);
    __declspec(dllexport) Color   Framework_ColorAlpha(unsigned char r, unsigned char g, unsigned char b, unsigned char a, float alpha);
    __declspec(dllexport) Color   Framework_ColorAlphaBlend(unsigned char dr, unsigned char dg, unsigned char db, unsigned char da, unsigned char sr, unsigned char sg, unsigned char sb, unsigned char sa, unsigned char tr, unsigned char tg, unsigned char tb, unsigned char ta);
    __declspec(dllexport) Color   Framework_ColorLerp(unsigned char r, unsigned char g, unsigned char b, unsigned char a, unsigned char r2, unsigned char g2, unsigned char b2, unsigned char a2, float factor);
    __declspec(dllexport) Color   Framework_GetColor(unsigned int hexValue);
    __declspec(dllexport) Color   Framework_GetPixelColor(void* srcPtr, int format);
    __declspec(dllexport) void    Framework_SetPixelColor(void* dstPtr, unsigned char r, unsigned char g, unsigned char b, unsigned char a, int format);
    __declspec(dllexport) int     Framework_GetPixelDataSize(int width, int height, int format);

    // ========================================================================
    // WINDOW/DISPLAY UTILITIES
    // ========================================================================
    __declspec(dllexport) void  Framework_ToggleFullscreen();
    __declspec(dllexport) void  Framework_ToggleBorderlessWindowed();
    __declspec(dllexport) void  Framework_SetWindowSize(int width, int height);
    __declspec(dllexport) void  Framework_SetWindowMinSize(int width, int height);
    __declspec(dllexport) void  Framework_SetWindowTitle(const char* title);
    __declspec(dllexport) int   Framework_GetScreenWidth();
    __declspec(dllexport) int   Framework_GetScreenHeight();
    __declspec(dllexport) int   Framework_GetMonitorWidth(int monitor);
    __declspec(dllexport) int   Framework_GetMonitorHeight(int monitor);
    __declspec(dllexport) int   Framework_GetMonitorCount();
    __declspec(dllexport) int   Framework_GetMonitorRefreshRate(int monitor);
    __declspec(dllexport) int   Framework_GetCurrentMonitor();

    // ========================================================================
    // STANDALONE SPRITE ANIMATION PLAYER
    // ========================================================================
    __declspec(dllexport) int   Framework_CreateAnimationPlayer();
    __declspec(dllexport) void  Framework_DestroyAnimationPlayer(int handle);
    __declspec(dllexport) void  Framework_AnimPlayerAddAnimation(int handle, const char* name, int startFrame, int endFrame, float fps);
    __declspec(dllexport) void  Framework_AnimPlayerPlay(int handle, const char* animName, bool loop);
    __declspec(dllexport) void  Framework_AnimPlayerStop(int handle);
    __declspec(dllexport) void  Framework_AnimPlayerPause(int handle);
    __declspec(dllexport) void  Framework_AnimPlayerResume(int handle);
    __declspec(dllexport) void  Framework_AnimPlayerUpdate(int handle, float deltaTime);
    __declspec(dllexport) int   Framework_AnimPlayerGetCurrentFrame(int handle);
    __declspec(dllexport) bool  Framework_AnimPlayerIsPlaying(int handle);
    __declspec(dllexport) void  Framework_AnimPlayerSetSpeed(int handle, float speed);
    __declspec(dllexport) const char* Framework_AnimPlayerGetAnimation(int handle);
    __declspec(dllexport) void  Framework_AnimPlayerSetTexture(int handle, int textureHandle);
    __declspec(dllexport) void  Framework_AnimPlayerDraw(int handle, float x, float y, float width, float height);

    // ========================================================================
    // TILEMAP COLLISION INTEGRATION
    // ========================================================================
    __declspec(dllexport) int   Framework_CreateTilemap(int width, int height, int tileWidth, int tileHeight);
    __declspec(dllexport) void  Framework_DestroyTilemap(int handle);
    __declspec(dllexport) void  Framework_TilemapSetTile(int handle, int x, int y, int tileId);
    __declspec(dllexport) int   Framework_TilemapGetTile(int handle, int x, int y);
    __declspec(dllexport) void  Framework_TilemapSetCollision(int handle, int tileId, bool solid);
    __declspec(dllexport) bool  Framework_TilemapCheckCollision(int handle, float x, float y, float w, float h);
    __declspec(dllexport) int   Framework_TilemapGetCollisionTiles(int handle, float x, float y, float w, float h, int* outTiles, int maxCount);
    __declspec(dllexport) void  Framework_TilemapWorldToTile(int handle, float worldX, float worldY, int* tileX, int* tileY);
    __declspec(dllexport) void  Framework_TilemapTileToWorld(int handle, int tileX, int tileY, float* worldX, float* worldY);
    __declspec(dllexport) void  Framework_TilemapDraw(int handle, int textureHandle, float offsetX, float offsetY);
    __declspec(dllexport) void  Framework_TilemapSetLayerVisible(int handle, bool visible);
    __declspec(dllexport) void  Framework_TilemapGetSize(int handle, int* width, int* height);

    // ========================================================================
    // NINE-SLICE DRAWING
    // ========================================================================
    __declspec(dllexport) void  Framework_DrawNineSlice(int textureHandle, float x, float y, float w, float h, int left, int top, int right, int bottom);
    __declspec(dllexport) void  Framework_DrawNineSliceTinted(int textureHandle, float x, float y, float w, float h, int left, int top, int right, int bottom, int r, int g, int b, int a);
    __declspec(dllexport) void  Framework_SetNineSliceBorders(int* handle, int left, int top, int right, int bottom);
    __declspec(dllexport) void  Framework_DrawNineSliceEx(int textureHandle, int nineSliceHandle, float x, float y, float w, float h);
    __declspec(dllexport) int   Framework_CreateNineSliceConfig(int left, int top, int right, int bottom);
    __declspec(dllexport) void  Framework_DestroyNineSliceConfig(int handle);

    // ========================================================================
    // TOUCH INPUT
    // ========================================================================
    __declspec(dllexport) int   Framework_GetTouchPointCount();
    __declspec(dllexport) int   Framework_GetTouchPointId(int index);
    __declspec(dllexport) float Framework_GetTouchX(int index);
    __declspec(dllexport) float Framework_GetTouchY(int index);
    __declspec(dllexport) bool  Framework_IsTouchDown(int index);
    __declspec(dllexport) bool  Framework_IsTouchPressed(int index);
    __declspec(dllexport) bool  Framework_IsTouchReleased(int index);
    __declspec(dllexport) float Framework_GetTouchDeltaX(int index);
    __declspec(dllexport) float Framework_GetTouchDeltaY(int index);
    __declspec(dllexport) int   Framework_GetGesture();

    // ========================================================================
    // SCREENSHOT / RECORDING
    // ========================================================================
    __declspec(dllexport) void  Framework_TakeScreenshot(const char* filename);
    __declspec(dllexport) void  Framework_BeginRecording(const char* filename, int fps);
    __declspec(dllexport) void  Framework_EndRecording();
    __declspec(dllexport) bool  Framework_IsRecording();

    // ========================================================================
    // CLEANUP
    // ========================================================================
    __declspec(dllexport) void  Framework_ResourcesShutdown();

} // extern "C"
