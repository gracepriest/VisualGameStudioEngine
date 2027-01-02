' RaylibWrapper.vb - Visual Game Studio Engine
' Framework v1.0 / Engine v0.5 - Complete P/Invoke Wrapper
Imports System.Drawing
Imports System.Net.Mime.MediaTypeNames
Imports System.Numerics
Imports System.Runtime.CompilerServices
Imports System.Runtime.InteropServices

Public Module FrameworkWrapper

    ' Define the callback delegate
    Public Delegate Sub DrawCallback()

    Friend Const ENGINE_DLL As String = "VisualGameStudioEngine.dll"

#Region "Engine State & Lifecycle"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Initialize(width As Integer, height As Integer, title As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Update()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ShouldClose() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shutdown()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetState() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Pause()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resume()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quit()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsPaused() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
#End Region

#Region "Draw Control"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetDrawCallback(callback As DrawCallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_BeginDrawing()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_EndDrawing()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ClearBackground(r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawText(text As String, x As Integer, y As Integer, fontSize As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawRectangle(x As Integer, y As Integer, width As Integer, height As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawLine(startPosX As Integer, startPosY As Integer, endPosX As Integer, endPosY As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawCircle(startPosX As Integer, startPosY As Integer, endPosX As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawCircleLines(cx As Integer, cy As Integer, radius As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawRectangleLines(x As Integer, y As Integer, width As Integer, height As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawFPS(x As Integer, y As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawGrid(slices As Integer, spacing As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTriangle(x1 As Integer, y1 As Integer, x2 As Integer, y2 As Integer, x3 As Integer, y3 As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTriangleLines(x1 As Integer, y1 As Integer, x2 As Integer, y2 As Integer, x3 As Integer, y3 As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
#End Region

#Region "Timing"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetTargetFPS(fps As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetFrameTime() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetDeltaTime() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetTime() As Double
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetFPS() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetFrameCount() As ULong
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetTimeScale(scale As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetTimeScale() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetFixedStep(seconds As Double)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ResetFixedClock()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_StepFixed() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetFixedStep() As Double
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetAccumulator() As Double
    End Function
#End Region

#Region "Input - Keyboard"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsKeyPressed(key As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsKeyPressedRepeat(key As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsKeyDown(key As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsKeyReleased(key As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsKeyUp(key As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetKeyPressed() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetCharPressed() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetExitKey(key As Integer)
    End Sub
#End Region

#Region "Input - Mouse"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetMouseX() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetMouseY() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsMouseButtonPressed(button As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsMouseButtonDown(button As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsMouseButtonReleased(button As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsMouseButtonUp(button As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetMousePosition() As Vector2
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetMouseDelta() As Vector2
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetMousePosition(x As Integer, y As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetMouseOffset(offsetX As Integer, offsetY As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetMouseScale(scaleX As Single, scaleY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetMouseWheelMove() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetMouseWheelMoveV() As Vector2
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetMouseCursor(cursor As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ShowCursor()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_HideCursor()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsCursorHidden() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_EnableCursor()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DisableCursor()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsCursorOnScreen() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Draws one pixel</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawPixel(posX As Integer, posY As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
#End Region

#Region "Collisions"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CheckCollisionRecs(rec1 As Rectangle, rec2 As Rectangle) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CheckCollisionCircles(center1 As Vector2, radius1 As Single, center2 As Vector2, radius2 As Single) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CheckCollisionCircleRec(center As Vector2, radius As Single, rec As Rectangle) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CheckCollisionCircleLine(center As Vector2, radius As Single, p1 As Vector2, p2 As Vector2) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CheckCollisionPointRec(point As Vector2, rec As Rectangle) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CheckCollisionPointCircle(point As Vector2, center As Vector2, radius As Single) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CheckCollisionPointTriangle(point As Vector2, p1 As Vector2, p2 As Vector2, p3 As Vector2) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CheckCollisionPointLine(point As Vector2, p1 As Vector2, p2 As Vector2, threshold As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Checks if a point is inside a polygon defined by an array of points</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CheckCollisionPointPoly(point As Vector2, points As Vector2(), pointCount As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Checks if two lines intersect, returns collision point via out parameters</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CheckCollisionLines(startPos1 As Vector2, endPos1 As Vector2, startPos2 As Vector2, endPos2 As Vector2, ByRef collisionPoint As Vector2) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetCollisionRec(rec1 As Rectangle, rec2 As Rectangle) As Rectangle
    End Function
#End Region

#Region "Textures (raw)"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadTexture(fileName As String) As Texture2D
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadTexture(tex As Texture2D)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsTextureValid(tex As Texture2D) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTexture(tex As Texture2D, x As Integer, y As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTextureV(tex As Texture2D, position As Vector2, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTextureEx(tex As Texture2D, position As Vector2, rotation As Single, scale As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTextureRec(tex As Texture2D, source As Rectangle, position As Vector2, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTexturePro(tex As Texture2D, source As Rectangle, dest As Rectangle, origin As Vector2, rotation As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTextureNPatch(tex As Texture2D, nInfo As NPatchInfo, dest As Rectangle, origin As Vector2, rotation As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UpdateTexture(tex As Texture2D, pixels As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UpdateTextureRec(tex As Texture2D, rec As Rectangle, pixels As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_GenTextureMipmaps(ByRef tex As Texture2D)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetTextureFilter(tex As Texture2D, filter As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetTextureWrap(tex As Texture2D, wrap As Integer)
    End Sub
#End Region

#Region "Textures (handle-based)"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AcquireTextureH(path As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ReleaseTextureH(h As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsTextureValidH(h As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTextureH(h As Integer, x As Integer, y As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTextureVH(h As Integer, pos As Vector2, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTextureExH(h As Integer, pos As Vector2, rotation As Single, scale As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTextureRecH(h As Integer, src As Rectangle, pos As Vector2, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTextureProH(h As Integer, src As Rectangle, dst As Rectangle, origin As Vector2, rotation As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetTextureWidth(h As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetTextureHeight(h As Integer) As Integer
    End Function
#End Region

#Region "Images"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadImage(fileName As String) As Image
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadImage(img As Image)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageColorInvert(ByRef img As Image)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageResize(ByRef img As Image, width As Integer, height As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageFlipVertical(ByRef img As Image)
    End Sub
#End Region

#Region "Render Textures & Camera2D (raw)"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadRenderTexture(width As Integer, height As Integer) As RenderTexture2D
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadRenderTexture(target As RenderTexture2D)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsRenderTextureValid(target As RenderTexture2D) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_BeginTextureMode(target As RenderTexture2D)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_EndTextureMode()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_BeginMode2D(cam As Camera2D)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_EndMode2D()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_SpriteFrame(sheetArea As Rectangle, frameW As Integer, frameH As Integer, index As Integer, columns As Integer) As Rectangle
    End Function
#End Region

#Region "Camera2D (managed)"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_SetPosition(x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_SetTarget(x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_SetRotation(rotation As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_SetZoom(zoom As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_SetOffset(x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Camera_GetPosition() As Vector2
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Camera_GetZoom() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Camera_GetRotation() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_FollowEntity(entity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_BeginMode()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_EndMode()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Camera_ScreenToWorld(screenX As Single, screenY As Single) As Vector2
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Camera_WorldToScreen(worldX As Single, worldY As Single) As Vector2
    End Function

    ' Enhanced Camera - Smooth follow
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_SetFollowTarget(x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_SetFollowLerp(lerpSpeed As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Camera_GetFollowLerp() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_SetFollowEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Camera_IsFollowEnabled() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' Enhanced Camera - Deadzone
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_SetDeadzone(width As Single, height As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_GetDeadzone(ByRef width As Single, ByRef height As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_SetDeadzoneEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Camera_IsDeadzoneEnabled() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' Enhanced Camera - Look-ahead
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_SetLookahead(distance As Single, smoothing As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_SetLookaheadEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_SetLookaheadVelocity(vx As Single, vy As Single)
    End Sub

    ' Enhanced Camera - Screen shake
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_Shake(intensity As Single, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_ShakeEx(intensity As Single, duration As Single, frequency As Single, decay As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_StopShake()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Camera_IsShaking() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Camera_GetShakeIntensity() As Single
    End Function

    ' Enhanced Camera - Bounds
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_SetBounds(minX As Single, minY As Single, maxX As Single, maxY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_GetBounds(ByRef minX As Single, ByRef minY As Single, ByRef maxX As Single, ByRef maxY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_SetBoundsEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Camera_IsBoundsEnabled() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_ClearBounds()
    End Sub

    ' Enhanced Camera - Zoom controls
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_SetZoomLimits(minZoom As Single, maxZoom As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_ZoomTo(targetZoom As Single, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_ZoomAt(targetZoom As Single, worldX As Single, worldY As Single, duration As Single)
    End Sub

    ' Enhanced Camera - Rotation
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_RotateTo(targetRotation As Single, duration As Single)
    End Sub

    ' Enhanced Camera - Pan/move
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_PanTo(worldX As Single, worldY As Single, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_PanBy(deltaX As Single, deltaY As Single, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Camera_IsPanning() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_StopPan()
    End Sub

    ' Enhanced Camera - Flash effect
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_Flash(r As Byte, g As Byte, b As Byte, a As Byte, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Camera_IsFlashing() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_DrawFlash()
    End Sub

    ' Enhanced Camera - Update and Reset
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_Update(dt As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Camera_Reset()
    End Sub
#End Region

#Region "Fonts (raw)"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadFontEx(fileName As String, fontSize As Integer, glyphs As IntPtr, glyphCount As Integer) As Font
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadFont(font As Font)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_DrawTextEx(font As Font, text As String, pos As Vector2, fontSize As Single, spacing As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ' --- Low-level font-data construction (Batch text-fontdata — closes raylib.h 100%; TextFormat stays out, variadic). ---
    ' GlyphInfo/Image/Rectangle already declared. LoadFontData mirrors LoadFontFromMemory's marshaling (Byte() fileData +
    ' Integer() codepoints, Nothing=NULL=default ASCII) and returns the raylib-owned GlyphInfo* array as IntPtr. GenImageFontAtlas
    ' takes that array pointer (IntPtr), writes the packed Rectangle* out through ByRef glyphRecs (free via Framework_MemFree),
    ' and returns the atlas Image by value. UnloadFontData frees the GlyphInfo array. All CPU (no GL).

    ''' <summary>Rasterizes font-file bytes into a raylib-owned GlyphInfo array; returns it as IntPtr (free via Framework_UnloadFontData).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadFontData(fileData As Byte(), dataSize As Integer, fontSize As Integer, codepoints As Integer(), codepointCount As Integer, type As Integer) As IntPtr
    End Function

    ''' <summary>Packs glyphs (the LoadFontData IntPtr) into an atlas Image; writes the packed Rectangle* out via glyphRecs (free via Framework_MemFree).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenImageFontAtlas(glyphs As IntPtr, ByRef glyphRecs As IntPtr, glyphCount As Integer, fontSize As Integer, padding As Integer, packMethod As Integer) As Image
    End Function

    ''' <summary>Unloads a GlyphInfo array (the LoadFontData IntPtr) from RAM.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadFontData(glyphs As IntPtr, glyphCount As Integer)
    End Sub
#End Region

#Region "Fonts (handle-based)"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AcquireFontH(path As String, fontSize As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ReleaseFontH(h As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsFontValidH(h As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_DrawTextExH(h As Integer, text As String, pos As Vector2, fontSize As Single, spacing As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
#End Region

#Region "Shaders"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadShaderF(vsPath As String, fsPath As String) As Shader
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadShader(sh As Shader)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_BeginShaderMode(sh As Shader)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_EndShaderMode()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_GetShaderLocation(sh As Shader, name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetShaderValue1f(sh As Shader, loc As Integer, v As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetShaderValue2f(sh As Shader, loc As Integer, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetShaderValue3f(sh As Shader, loc As Integer, x As Single, y As Single, z As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetShaderValue4f(sh As Shader, loc As Integer, x As Single, y As Single, z As Single, w As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetShaderValue1i(sh As Shader, loc As Integer, v As Integer)
    End Sub
#End Region

#Region "Audio"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_InitAudio() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_CloseAudio()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetMasterVolume(volume As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetMasterVolume() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_PauseAllAudio()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ResumeAllAudio()
    End Sub

    ' Sounds
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadSoundH(path As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadSoundH(h As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_PlaySoundH(h As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_StopSoundH(h As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_PauseSoundH(h As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ResumeSoundH(h As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetSoundVolumeH(h As Integer, v As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetSoundPitchH(h As Integer, p As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetSoundPanH(h As Integer, pan As Single)
    End Sub

    ' Music
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AcquireMusicH(path As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ReleaseMusicH(h As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsMusicValidH(h As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_PlayMusicH(h As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_StopMusicH(h As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_PauseMusicH(h As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ResumeMusicH(h As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetMusicVolumeH(h As Integer, v As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetMusicPitchH(h As Integer, p As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UpdateMusicH(h As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UpdateAllMusic()
    End Sub
#End Region

#Region "Asset Root"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_SetAssetRoot(path As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetAssetRoot() As IntPtr
    End Function
#End Region

#Region "Scene System"
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub SceneVoidFn()
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub SceneUpdateFixedFn(dt As Double)
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub SceneUpdateFrameFn(dt As Single)

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CreateScriptScene(cb As SceneCallbacks) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DestroyScene(sceneHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SceneChange(sceneHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ScenePush(sceneHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ScenePop()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_SceneHas() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SceneTick()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_SceneGetCurrent() As Integer
    End Function
#End Region

#Region "Scene Manager - Transitions & Loading Screens"
    ' Scene Transition Types
    Public Enum SceneTransitionType As Integer
        TRANSITION_NONE = 0
        TRANSITION_FADE = 1
        TRANSITION_FADE_WHITE = 2
        TRANSITION_SLIDE_LEFT = 3
        TRANSITION_SLIDE_RIGHT = 4
        TRANSITION_SLIDE_UP = 5
        TRANSITION_SLIDE_DOWN = 6
        TRANSITION_WIPE_LEFT = 7
        TRANSITION_WIPE_RIGHT = 8
        TRANSITION_WIPE_UP = 9
        TRANSITION_WIPE_DOWN = 10
        TRANSITION_CIRCLE_IN = 11
        TRANSITION_CIRCLE_OUT = 12
        TRANSITION_PIXELATE = 13
        TRANSITION_DISSOLVE = 14
    End Enum

    ' Transition Easing Types
    Public Enum TransitionEasing As Integer
        EASE_LINEAR = 0
        EASE_IN_QUAD = 1
        EASE_OUT_QUAD = 2
        EASE_IN_OUT_QUAD = 3
        EASE_IN_CUBIC = 4
        EASE_OUT_CUBIC = 5
        EASE_IN_OUT_CUBIC = 6
        EASE_IN_EXPO = 7
        EASE_OUT_EXPO = 8
        EASE_IN_OUT_EXPO = 9
    End Enum

    ' Transition State
    Public Enum TransitionState As Integer
        TRANS_STATE_NONE = 0
        TRANS_STATE_OUT = 1
        TRANS_STATE_LOADING = 2
        TRANS_STATE_IN = 3
    End Enum

    ' Scene Manager Callbacks
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub LoadingCallback(progress As Single)
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub LoadingDrawCallback()

    ' Transition Configuration
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Scene_SetTransition(transitionType As Integer, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Scene_SetTransitionEx(transitionType As Integer, duration As Single, easing As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Scene_SetTransitionColor(r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Scene_GetTransitionType() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Scene_GetTransitionDuration() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Scene_GetTransitionEasing() As Integer
    End Function

    ' Scene Change with Transition
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Scene_ChangeWithTransition(sceneHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Scene_ChangeWithTransitionEx(sceneHandle As Integer, transitionType As Integer, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Scene_PushWithTransition(sceneHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Scene_PopWithTransition()
    End Sub

    ' Transition State Queries
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Scene_IsTransitioning() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Scene_GetTransitionState() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Scene_GetTransitionProgress() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Scene_SkipTransition()
    End Sub

    ' Loading Screen
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Scene_SetLoadingEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Scene_IsLoadingEnabled() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Scene_SetLoadingMinDuration(seconds As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Scene_GetLoadingMinDuration() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Scene_SetLoadingCallback(callback As LoadingCallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Scene_SetLoadingDrawCallback(callback As LoadingDrawCallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Scene_SetLoadingProgress(progress As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Scene_GetLoadingProgress() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Scene_IsLoading() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' Scene Stack Queries
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Scene_GetStackSize() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Scene_GetSceneAt(index As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Scene_GetPreviousScene() As Integer
    End Function

    ' Scene Update (handles transitions, loading, and scene ticks)
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Scene_Update(dt As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Scene_Draw()
    End Sub

    ' Preloading
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Scene_PreloadStart(sceneHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Scene_IsPreloading() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Scene_PreloadCancel()
    End Sub
#End Region

#Region "ECS - Entities"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_CreateEntity() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_DestroyEntity(entity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_IsAlive(entity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_ClearAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetEntityCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetAllEntities(buffer As Integer(), bufferSize As Integer) As Integer
    End Function
#End Region

#Region "ECS - Name Component"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Ecs_SetName(entity As Integer, name As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetName(entity As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_HasName(entity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Ecs_FindByName(name As String) As Integer
    End Function

    Public Function Ecs_GetName(entity As Integer) As String
        Dim ptr = Framework_Ecs_GetName(entity)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function
#End Region

#Region "ECS - Tag Component"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Ecs_SetTag(entity As Integer, tag As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetTag(entity As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_HasTag(entity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Ecs_FindAllByTag(tag As String, buffer As Integer(), bufferSize As Integer) As Integer
    End Function

    Public Function Ecs_GetTag(entity As Integer) As String
        Dim ptr = Framework_Ecs_GetTag(entity)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function
#End Region

#Region "ECS - Enabled Component"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEnabled(entity As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_IsEnabled(entity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_IsActiveInHierarchy(entity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
#End Region

#Region "ECS - Hierarchy Component"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetParent(entity As Integer, parent As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetParent(entity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetFirstChild(entity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetNextSibling(entity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetChildCount(entity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetChildren(entity As Integer, buffer As Integer(), bufferSize As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_DetachFromParent(entity As Integer)
    End Sub
#End Region

#Region "ECS - Transform2D Component"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_AddTransform2D(entity As Integer, x As Single, y As Single, rotation As Single, sx As Single, sy As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_HasTransform2D(entity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetTransformPosition(entity As Integer, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetTransformRotation(entity As Integer, rotation As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetTransformScale(entity As Integer, sx As Single, sy As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetTransformPosition(entity As Integer) As Vector2
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetTransformScale(entity As Integer) As Vector2
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetTransformRotation(entity As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetWorldPosition(entity As Integer) As Vector2
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetWorldRotation(entity As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetWorldScale(entity As Integer) As Vector2
    End Function
#End Region

#Region "ECS - Velocity2D Component"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_AddVelocity2D(entity As Integer, vx As Single, vy As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_HasVelocity2D(entity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetVelocity(entity As Integer, vx As Single, vy As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetVelocity(entity As Integer) As Vector2
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_RemoveVelocity2D(entity As Integer)
    End Sub
#End Region

#Region "ECS - BoxCollider2D Component"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_AddBoxCollider2D(entity As Integer, offsetX As Single, offsetY As Single, width As Single, height As Single, <MarshalAs(UnmanagedType.I1)> isTrigger As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_HasBoxCollider2D(entity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetBoxCollider(entity As Integer, offsetX As Single, offsetY As Single, width As Single, height As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetBoxColliderTrigger(entity As Integer, <MarshalAs(UnmanagedType.I1)> isTrigger As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetBoxColliderWorldBounds(entity As Integer) As Rectangle
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_RemoveBoxCollider2D(entity As Integer)
    End Sub
#End Region

#Region "ECS - Sprite2D Component"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_AddSprite2D(entity As Integer, textureHandle As Integer, srcX As Single, srcY As Single, srcW As Single, srcH As Single, r As Byte, g As Byte, b As Byte, a As Byte, layer As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_HasSprite2D(entity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetSpriteTint(entity As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetSpriteVisible(entity As Integer, <MarshalAs(UnmanagedType.I1)> visible As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetSpriteLayer(entity As Integer, layer As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetSpriteSource(entity As Integer, srcX As Single, srcY As Single, srcW As Single, srcH As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetSpriteTexture(entity As Integer, textureHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_RemoveSprite2D(entity As Integer)
    End Sub
#End Region

#Region "ECS - Systems"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_UpdateVelocities(dt As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_DrawSprites()
    End Sub
#End Region

#Region "Physics - Overlap Queries"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_OverlapBox(x As Single, y As Single, w As Single, h As Single, buffer As Integer(), bufferSize As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_OverlapCircle(x As Single, y As Single, radius As Single, buffer As Integer(), bufferSize As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_CheckEntityOverlap(entityA As Integer, entityB As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_GetOverlappingEntities(entity As Integer, buffer As Integer(), bufferSize As Integer) As Integer
    End Function
#End Region

#Region "Introspection (Editor-ready)"
    ' ---- Entity Component Queries ----

    ''' <summary>Gets the number of components attached to an entity</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Entity_GetComponentCount(entity As Integer) As Integer
    End Function

    ''' <summary>Gets the component type ID at the given index for an entity</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Entity_GetComponentTypeAt(entity As Integer, index As Integer) As Integer
    End Function

    ''' <summary>Checks if an entity has a component of the given type</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Entity_HasComponent(entity As Integer, compType As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Component Field Info (static, doesn't need entity) ----

    ''' <summary>Gets the number of fields in a component type</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Component_GetFieldCount(compType As Integer) As Integer
    End Function

    ''' <summary>Gets the name of a field in a component type</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Component_GetFieldName(compType As Integer, fieldIndex As Integer) As IntPtr
    End Function

    ''' <summary>Gets the type of a field (0=float, 1=int, 2=bool, 3=string)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Component_GetFieldType(compType As Integer, fieldIndex As Integer) As Integer
    End Function

    ' ---- Field Get/Set (by entity + component type + field index) ----

    ''' <summary>Gets a float field value from a component on an entity</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Component_GetFieldFloat(entity As Integer, compType As Integer, fieldIndex As Integer) As Single
    End Function

    ''' <summary>Gets an integer field value from a component on an entity</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Component_GetFieldInt(entity As Integer, compType As Integer, fieldIndex As Integer) As Integer
    End Function

    ''' <summary>Gets a boolean field value from a component on an entity</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Component_GetFieldBool(entity As Integer, compType As Integer, fieldIndex As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Gets a string field value from a component on an entity</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Component_GetFieldString(entity As Integer, compType As Integer, fieldIndex As Integer) As IntPtr
    End Function

    ''' <summary>Sets a float field value on a component on an entity</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Component_SetFieldFloat(entity As Integer, compType As Integer, fieldIndex As Integer, value As Single)
    End Sub

    ''' <summary>Sets an integer field value on a component on an entity</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Component_SetFieldInt(entity As Integer, compType As Integer, fieldIndex As Integer, value As Integer)
    End Sub

    ''' <summary>Sets a boolean field value on a component on an entity</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Component_SetFieldBool(entity As Integer, compType As Integer, fieldIndex As Integer, <MarshalAs(UnmanagedType.I1)> value As Boolean)
    End Sub

    ''' <summary>Sets a string field value on a component on an entity</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Component_SetFieldString(entity As Integer, compType As Integer, fieldIndex As Integer, <MarshalAs(UnmanagedType.LPStr)> value As String)
    End Sub
#End Region

#Region "Debug Overlay"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Debug_SetEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Debug_IsEnabled() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Debug_DrawEntityBounds(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Debug_DrawHierarchy(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Debug_DrawStats(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Debug_Render()
    End Sub
#End Region

#Region "Prefabs & Serialization"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Scene_Save(path As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Scene_Load(path As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Prefab_Load(path As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Prefab_Instantiate(prefabH As Integer, parentEntity As Integer, x As Single, y As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Prefab_Unload(prefabH As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Prefab_SaveEntity(entity As Integer, path As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
#End Region

#Region "Tilemap System"
    ' Tileset management
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tileset_Create(textureHandle As Integer, tileWidth As Integer, tileHeight As Integer, columns As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tileset_Destroy(tilesetHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tileset_IsValid(tilesetHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tileset_GetTileWidth(tilesetHandle As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tileset_GetTileHeight(tilesetHandle As Integer) As Integer
    End Function

    ' Tilemap component
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_AddTilemap(entity As Integer, tilesetHandle As Integer, mapWidth As Integer, mapHeight As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_HasTilemap(entity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_RemoveTilemap(entity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetTile(entity As Integer, x As Integer, y As Integer, tileIndex As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetTile(entity As Integer, x As Integer, y As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_FillTiles(entity As Integer, tileIndex As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetTileCollision(entity As Integer, tileIndex As Integer, <MarshalAs(UnmanagedType.I1)> solid As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetTileCollision(entity As Integer, tileIndex As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetTilemapWidth(entity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetTilemapHeight(entity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_DrawTilemap(entity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tilemaps_Draw()
    End Sub

    ' Tilemap collision queries
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tilemap_PointSolid(entity As Integer, worldX As Single, worldY As Single) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tilemap_BoxSolid(entity As Integer, worldX As Single, worldY As Single, w As Single, h As Single) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
#End Region

#Region "Animation System"
    ' Animation clip management
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AnimClip_Create(name As String, frameCount As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimClip_Destroy(clipHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimClip_IsValid(clipHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimClip_SetFrame(clipHandle As Integer, frameIndex As Integer, srcX As Single, srcY As Single, srcW As Single, srcH As Single, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimClip_SetLoopMode(clipHandle As Integer, loopMode As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimClip_GetFrameCount(clipHandle As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimClip_GetTotalDuration(clipHandle As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AnimClip_FindByName(name As String) As Integer
    End Function

    ' Animator component
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_AddAnimator(entity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_HasAnimator(entity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_RemoveAnimator(entity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetAnimatorClip(entity As Integer, clipHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_GetAnimatorClip(entity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_AnimatorPlay(entity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_AnimatorPause(entity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_AnimatorStop(entity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_AnimatorSetSpeed(entity As Integer, speed As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_AnimatorIsPlaying(entity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_AnimatorGetFrame(entity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_AnimatorSetFrame(entity As Integer, frameIndex As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Animators_Update(dt As Single)
    End Sub
#End Region

#Region "Animation Controller System"
    ' Callback delegate for state enter/exit events
    Public Delegate Sub AnimStateCallback(instanceId As Integer, stateId As Integer, userData As IntPtr)

    ' ---- Controller Management ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AnimCtrl_Create(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_Destroy(controllerId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AnimCtrl_Get(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_IsValid(controllerId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AnimCtrl_Clone(controllerId As Integer, newName As String) As Integer
    End Function

    ' ---- State Management ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AnimCtrl_AddState(controllerId As Integer, stateName As String, animClipId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AnimCtrl_AddBlendState1D(controllerId As Integer, stateName As String, paramName As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AnimCtrl_AddBlendState2D(controllerId As Integer, stateName As String, paramX As String, paramY As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_RemoveState(controllerId As Integer, stateId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AnimCtrl_GetState(controllerId As Integer, stateName As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_GetStateCount(controllerId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_SetDefaultState(controllerId As Integer, stateId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_GetDefaultState(controllerId As Integer) As Integer
    End Function

    ' ---- Blend State Configuration ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_AddBlendClip(controllerId As Integer, stateId As Integer, animClipId As Integer, threshold As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_AddBlendClip2D(controllerId As Integer, stateId As Integer, animClipId As Integer, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_GetBlendClipCount(controllerId As Integer, stateId As Integer) As Integer
    End Function

    ' ---- State Properties ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_SetStateSpeed(controllerId As Integer, stateId As Integer, speed As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_GetStateSpeed(controllerId As Integer, stateId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_SetStateLoop(controllerId As Integer, stateId As Integer, <MarshalAs(UnmanagedType.I1)> loopState As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_GetStateLoop(controllerId As Integer, stateId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Transition Management ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_AddTransition(controllerId As Integer, fromState As Integer, toState As Integer, duration As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_RemoveTransition(controllerId As Integer, transitionId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_GetTransitionCount(controllerId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_SetTransitionDuration(controllerId As Integer, transitionId As Integer, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_GetTransitionDuration(controllerId As Integer, transitionId As Integer) As Single
    End Function

    ' ---- Any-State Transitions ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_AddAnyStateTransition(controllerId As Integer, toState As Integer, duration As Single) As Integer
    End Function

    ' ---- Transition Conditions ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_AnimCtrl_AddCondition(controllerId As Integer, transitionId As Integer, paramName As String, conditionType As Integer, threshold As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_AnimCtrl_AddBoolCondition(controllerId As Integer, transitionId As Integer, paramName As String, <MarshalAs(UnmanagedType.I1)> value As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_AnimCtrl_AddTriggerCondition(controllerId As Integer, transitionId As Integer, triggerName As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_ClearConditions(controllerId As Integer, transitionId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_GetConditionCount(controllerId As Integer, transitionId As Integer) As Integer
    End Function

    ' ---- Exit Time ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_SetExitTime(controllerId As Integer, transitionId As Integer, <MarshalAs(UnmanagedType.I1)> hasExitTime As Boolean, exitTimeNormalized As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_HasExitTime(controllerId As Integer, transitionId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Controller Parameters ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_AnimCtrl_SetFloat(controllerId As Integer, paramName As String, value As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AnimCtrl_GetFloat(controllerId As Integer, paramName As String, defaultValue As Single) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_AnimCtrl_SetInt(controllerId As Integer, paramName As String, value As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AnimCtrl_GetInt(controllerId As Integer, paramName As String, defaultValue As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_AnimCtrl_SetBool(controllerId As Integer, paramName As String, <MarshalAs(UnmanagedType.I1)> value As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AnimCtrl_GetBool(controllerId As Integer, paramName As String, <MarshalAs(UnmanagedType.I1)> defaultValue As Boolean) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_AnimCtrl_SetTrigger(controllerId As Integer, triggerName As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_AnimCtrl_ResetTrigger(controllerId As Integer, triggerName As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AnimCtrl_HasParameter(controllerId As Integer, paramName As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Controller Instance (bound to entity) ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_CreateInstance(controllerId As Integer, entityId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_DestroyInstance(instanceId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_IsInstanceValid(instanceId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Instance State ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_UpdateInstance(instanceId As Integer, dt As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_GetCurrentState(instanceId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_GetCurrentStateName(instanceId As Integer) As IntPtr
    End Function

    ''' <summary>Gets the current state name as a managed string</summary>
    Public Function AnimCtrl_GetCurrentStateName(instanceId As Integer) As String
        Dim ptr = Framework_AnimCtrl_GetCurrentStateName(instanceId)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_IsInTransition(instanceId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_GetTransitionProgress(instanceId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_GetNormalizedTime(instanceId As Integer) As Single
    End Function

    ' ---- Instance Parameters (override controller defaults) ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_AnimCtrl_InstanceSetFloat(instanceId As Integer, paramName As String, value As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AnimCtrl_InstanceGetFloat(instanceId As Integer, paramName As String, defaultValue As Single) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_AnimCtrl_InstanceSetInt(instanceId As Integer, paramName As String, value As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AnimCtrl_InstanceGetInt(instanceId As Integer, paramName As String, defaultValue As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_AnimCtrl_InstanceSetBool(instanceId As Integer, paramName As String, <MarshalAs(UnmanagedType.I1)> value As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AnimCtrl_InstanceGetBool(instanceId As Integer, paramName As String, <MarshalAs(UnmanagedType.I1)> defaultValue As Boolean) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_AnimCtrl_InstanceSetTrigger(instanceId As Integer, triggerName As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_AnimCtrl_InstanceResetTrigger(instanceId As Integer, triggerName As String)
    End Sub

    ' ---- Force State Change ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_ForceState(instanceId As Integer, stateId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_CrossFade(instanceId As Integer, stateId As Integer, duration As Single)
    End Sub

    ' ---- Playback Control ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_Pause(instanceId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_Resume(instanceId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_IsPaused(instanceId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_SetSpeed(instanceId As Integer, speed As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_GetSpeed(instanceId As Integer) As Single
    End Function

    ' ---- Callbacks ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_SetOnStateEnter(controllerId As Integer, callback As AnimStateCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimCtrl_SetOnStateExit(controllerId As Integer, callback As AnimStateCallback, userData As IntPtr)
    End Sub

    ' ---- Debug ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_GetControllerCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimCtrl_GetInstanceCount() As Integer
    End Function
#End Region

#Region "Sprite Sheet Tools"
    ' Create a sprite sheet definition (grid-based layout)
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_SpriteSheet_Create(textureHandle As Integer, frameWidth As Integer, frameHeight As Integer, columns As Integer, rows As Integer, paddingX As Integer, paddingY As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SpriteSheet_Destroy(sheetId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_SpriteSheet_IsValid(sheetId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' Query sprite sheet info
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_SpriteSheet_GetTextureHandle(sheetId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_SpriteSheet_GetFrameCount(sheetId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_SpriteSheet_GetColumns(sheetId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_SpriteSheet_GetRows(sheetId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SpriteSheet_GetFrameSize(sheetId As Integer, ByRef width As Integer, ByRef height As Integer)
    End Sub

    ' Get frame rectangle by index (0-based, row-major order)
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SpriteSheet_GetFrameRect(sheetId As Integer, frameIndex As Integer, ByRef x As Single, ByRef y As Single, ByRef w As Single, ByRef h As Single)
    End Sub

    ' Get frame rectangle by row and column
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SpriteSheet_GetFrameRectRC(sheetId As Integer, row As Integer, col As Integer, ByRef x As Single, ByRef y As Single, ByRef w As Single, ByRef h As Single)
    End Sub

    ' Create animation clip from sprite sheet
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AnimClip_CreateFromSheet(name As String, sheetId As Integer, startFrame As Integer, frameCount As Integer, frameDuration As Single, loopMode As Integer) As Integer
    End Function

    ' Create animation clip from a row in sprite sheet
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_AnimClip_CreateFromSheetRow(name As String, sheetId As Integer, row As Integer, startCol As Integer, colCount As Integer, frameDuration As Single, loopMode As Integer) As Integer
    End Function

    ' Quick draw from sprite sheet (doesn't require entity)
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SpriteSheet_DrawFrame(sheetId As Integer, frameIndex As Integer, x As Single, y As Single, scale As Single, rotation As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ' Global sprite sheet management
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_SpriteSheet_GetCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SpriteSheet_DestroyAll()
    End Sub
#End Region

#Region "Particle System"
    ' Particle emitter component
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_AddParticleEmitter(entity As Integer, textureHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_HasParticleEmitter(entity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_RemoveParticleEmitter(entity As Integer)
    End Sub

    ' Emitter configuration
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterRate(entity As Integer, particlesPerSecond As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterLifetime(entity As Integer, minLife As Single, maxLife As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterVelocity(entity As Integer, minVx As Single, minVy As Single, maxVx As Single, maxVy As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterColorStart(entity As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterColorEnd(entity As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterSize(entity As Integer, startSize As Single, endSize As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterGravity(entity As Integer, gx As Single, gy As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterSpread(entity As Integer, angleDegrees As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterDirection(entity As Integer, dirX As Single, dirY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterMaxParticles(entity As Integer, maxParticles As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterSourceRect(entity As Integer, srcX As Single, srcY As Single, srcW As Single, srcH As Single)
    End Sub

    ' Emitter control
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_EmitterStart(entity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_EmitterStop(entity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_EmitterBurst(entity As Integer, count As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_EmitterIsActive(entity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Ecs_EmitterGetParticleCount(entity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_EmitterClear(entity As Integer)
    End Sub

    ' Particle systems update/draw
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Particles_Update(dt As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Particles_Draw()
    End Sub

    ' Enhanced Particle System - Emitter Shapes
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterShape(entity As Integer, shape As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterShapeRadius(entity As Integer, radius As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterShapeSize(entity As Integer, width As Single, height As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterShapeInnerRadius(entity As Integer, innerRadius As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterShapeLine(entity As Integer, x1 As Single, y1 As Single, x2 As Single, y2 As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterEdgeEmission(entity As Integer, <MarshalAs(UnmanagedType.I1)> edgeOnly As Boolean)
    End Sub

    ' Enhanced Particle System - Rotation/Spin
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterRotation(entity As Integer, startMin As Single, startMax As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterSpin(entity As Integer, spinMin As Single, spinMax As Single)
    End Sub

    ' Enhanced Particle System - Blend Mode
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterBlendMode(entity As Integer, blendMode As Integer)
    End Sub

    ' Enhanced Particle System - Color Gradient
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterColorGradient(entity As Integer, stopCount As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterColorStop(entity As Integer, stopIndex As Integer, time As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ' Enhanced Particle System - Size Over Lifetime
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterSizeOverLifetime(entity As Integer, t0Size As Single, t1Size As Single, t2Size As Single, t3Size As Single)
    End Sub

    ' Enhanced Particle System - Velocity Modifiers
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterDrag(entity As Integer, drag As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterAcceleration(entity As Integer, ax As Single, ay As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterRadialAccel(entity As Integer, radialAccel As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterTangentialAccel(entity As Integer, tangentAccel As Single)
    End Sub

    ' Enhanced Particle System - Noise
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterNoise(entity As Integer, strength As Single, frequency As Single, scrollSpeed As Single)
    End Sub

    ' Enhanced Particle System - Attractors
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Particle_CreateAttractor(x As Single, y As Single, strength As Single, radius As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Particle_DestroyAttractor(attractorId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Particle_SetAttractorPosition(attractorId As Integer, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Particle_SetAttractorStrength(attractorId As Integer, strength As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Particle_SetAttractorRadius(attractorId As Integer, radius As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Particle_SetAttractorFalloff(attractorId As Integer, falloffPower As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Particle_GetAttractorCount() As Integer
    End Function

    ' Enhanced Particle System - Sub-emitters
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterSubEmitter(entity As Integer, subEmitterEntity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterSubEmitterOnBirth(entity As Integer, subEmitterEntity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_ClearSubEmitters(entity As Integer)
    End Sub

    ' Enhanced Particle System - Trail
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterTrail(entity As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean, trailLength As Integer, trailWidth As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterTrailColor(entity As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ' Enhanced Particle System - Collision
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterCollision(entity As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterCollisionBounce(entity As Integer, bounciness As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterCollisionFriction(entity As Integer, friction As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterCollisionLifetimeLoss(entity As Integer, lifetimeLoss As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterCollisionKillOnCollide(entity As Integer, <MarshalAs(UnmanagedType.I1)> kill As Boolean)
    End Sub

    ' Enhanced Particle System - Animation
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterAnimation(entity As Integer, columns As Integer, rows As Integer, fps As Single, <MarshalAs(UnmanagedType.I1)> randomStart As Boolean)
    End Sub

    ' Enhanced Particle System - Texture Sheet
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterTextureSheet(entity As Integer, textureHandle As Integer, columns As Integer, rows As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterRandomTexture(entity As Integer, <MarshalAs(UnmanagedType.I1)> randomize As Boolean)
    End Sub

    ' Enhanced Particle System - Sorting
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_SetEmitterSortMode(entity As Integer, sortMode As Integer)
    End Sub

    ' Enhanced Particle System - Pre-warming
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Ecs_EmitterPrewarm(entity As Integer, simulateTime As Single)
    End Sub

    ' Enhanced Particle System - Pool Statistics
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Particles_GetTotalCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Particles_GetEmitterCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Particles_SetGlobalTimeScale(scale As Single)
    End Sub
#End Region

#Region "UI System"
    ' Callbacks. Keep a reference to the delegate for as long as the engine may call it.
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub UICallback(elementId As Integer)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub UIValueCallback(elementId As Integer, value As Single)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub UITextCallback(elementId As Integer, text As IntPtr)

    ' UI Element lifecycle
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_UI_CreateLabel(text As String, x As Single, y As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_UI_CreateButton(text As String, x As Single, y As Single, width As Single, height As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_CreatePanel(x As Single, y As Single, width As Single, height As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_CreateSlider(x As Single, y As Single, width As Single, minVal As Single, maxVal As Single, initialVal As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_UI_CreateCheckbox(text As String, x As Single, y As Single, <MarshalAs(UnmanagedType.I1)> initialState As Boolean) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_UI_CreateTextInput(x As Single, y As Single, width As Single, height As Single, placeholder As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_CreateProgressBar(x As Single, y As Single, width As Single, height As Single, initialValue As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_CreateImage(textureHandle As Integer, x As Single, y As Single, width As Single, height As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_Destroy(elementId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_DestroyAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_IsValid(elementId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' UI Element properties - Common
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetPosition(elementId As Integer, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetSize(elementId As Integer, width As Single, height As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetAnchor(elementId As Integer, anchor As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetVisible(elementId As Integer, <MarshalAs(UnmanagedType.I1)> visible As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetEnabled(elementId As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetParent(elementId As Integer, parentId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetLayer(elementId As Integer, layer As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_GetX(elementId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_GetY(elementId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_GetWidth(elementId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_GetHeight(elementId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_GetState(elementId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_GetType(elementId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_IsVisible(elementId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_IsEnabled(elementId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' UI Element properties - Text/Font
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_UI_SetText(elementId As Integer, text As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_GetText(elementId As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetFont(elementId As Integer, fontHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetFontSize(elementId As Integer, size As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetTextColor(elementId As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetTextAlign(elementId As Integer, anchor As Integer)
    End Sub

    ' UI Element properties - Colors
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetBackgroundColor(elementId As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetBorderColor(elementId As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetHoverColor(elementId As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetPressedColor(elementId As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetDisabledColor(elementId As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetBorderWidth(elementId As Integer, width As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetCornerRadius(elementId As Integer, radius As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetPadding(elementId As Integer, left As Single, top As Single, right As Single, bottom As Single)
    End Sub

    ' UI Element properties - Value-based
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetValue(elementId As Integer, value As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_GetValue(elementId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetMinMax(elementId As Integer, minVal As Single, maxVal As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetChecked(elementId As Integer, <MarshalAs(UnmanagedType.I1)> checked As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_IsChecked(elementId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' UI Element properties - TextInput specific
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_UI_SetPlaceholder(elementId As Integer, text As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetMaxLength(elementId As Integer, maxLength As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetPasswordMode(elementId As Integer, <MarshalAs(UnmanagedType.I1)> isPassword As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetCursorPosition(elementId As Integer, position As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_GetCursorPosition(elementId As Integer) As Integer
    End Function

    ' UI Element properties - Image specific
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetTexture(elementId As Integer, textureHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetSourceRect(elementId As Integer, srcX As Single, srcY As Single, srcW As Single, srcH As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetTint(elementId As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetClickCallback(elementId As Integer, callback As UICallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetHoverCallback(elementId As Integer, callback As UICallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetValueChangedCallback(elementId As Integer, callback As UIValueCallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetTextChangedCallback(elementId As Integer, callback As UITextCallback)
    End Sub

    ' UI System update/draw
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_Update()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_Draw()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_GetHovered() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_GetFocused() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_SetFocus(elementId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_UI_HasFocus() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' UI Layout helpers
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_LayoutVertical(parentId As Integer, spacing As Single, paddingX As Single, paddingY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UI_LayoutHorizontal(parentId As Integer, spacing As Single, paddingX As Single, paddingY As Single)
    End Sub

    ' UI Constants
    Public Const UI_LABEL As Integer = 0
    Public Const UI_BUTTON As Integer = 1
    Public Const UI_PANEL As Integer = 2
    Public Const UI_SLIDER As Integer = 3
    Public Const UI_CHECKBOX As Integer = 4
    Public Const UI_TEXTINPUT As Integer = 5
    Public Const UI_PROGRESSBAR As Integer = 6
    Public Const UI_IMAGE As Integer = 7

    Public Const UI_ANCHOR_TOP_LEFT As Integer = 0
    Public Const UI_ANCHOR_TOP_CENTER As Integer = 1
    Public Const UI_ANCHOR_TOP_RIGHT As Integer = 2
    Public Const UI_ANCHOR_CENTER_LEFT As Integer = 3
    Public Const UI_ANCHOR_CENTER As Integer = 4
    Public Const UI_ANCHOR_CENTER_RIGHT As Integer = 5
    Public Const UI_ANCHOR_BOTTOM_LEFT As Integer = 6
    Public Const UI_ANCHOR_BOTTOM_CENTER As Integer = 7
    Public Const UI_ANCHOR_BOTTOM_RIGHT As Integer = 8

    Public Const UI_STATE_NORMAL As Integer = 0
    Public Const UI_STATE_HOVERED As Integer = 1
    Public Const UI_STATE_PRESSED As Integer = 2
    Public Const UI_STATE_DISABLED As Integer = 3
    Public Const UI_STATE_FOCUSED As Integer = 4
#End Region

#Region "Physics System"
    ' Callback. Keep a reference to the delegate for as long as the engine may call it.
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub PhysicsCollisionCallback(bodyA As Integer, bodyB As Integer, normalX As Single, normalY As Single, depth As Single)

    ' World settings
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetGravity(gx As Single, gy As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_GetGravity(ByRef gx As Single, ByRef gy As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetIterations(velocityIterations As Integer, positionIterations As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_IsEnabled() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' Body creation/destruction
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_CreateBody(bodyType As Integer, x As Single, y As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_DestroyBody(bodyHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_IsBodyValid(bodyHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_DestroyAllBodies()
    End Sub

    ' Body type
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyType(bodyHandle As Integer, bodyType As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_GetBodyType(bodyHandle As Integer) As Integer
    End Function

    ' Body transform
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyPosition(bodyHandle As Integer, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_GetBodyPosition(bodyHandle As Integer, ByRef x As Single, ByRef y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyRotation(bodyHandle As Integer, radians As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_GetBodyRotation(bodyHandle As Integer) As Single
    End Function

    ' Body dynamics
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyVelocity(bodyHandle As Integer, vx As Single, vy As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_GetBodyVelocity(bodyHandle As Integer, ByRef vx As Single, ByRef vy As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyAngularVelocity(bodyHandle As Integer, omega As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_GetBodyAngularVelocity(bodyHandle As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_ApplyForce(bodyHandle As Integer, fx As Single, fy As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_ApplyForceAtPoint(bodyHandle As Integer, fx As Single, fy As Single, px As Single, py As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_ApplyImpulse(bodyHandle As Integer, ix As Single, iy As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_ApplyTorque(bodyHandle As Integer, torque As Single)
    End Sub

    ' Body properties
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyMass(bodyHandle As Integer, mass As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_GetBodyMass(bodyHandle As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyRestitution(bodyHandle As Integer, restitution As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_GetBodyRestitution(bodyHandle As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyFriction(bodyHandle As Integer, friction As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_GetBodyFriction(bodyHandle As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyGravityScale(bodyHandle As Integer, scale As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_GetBodyGravityScale(bodyHandle As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyLinearDamping(bodyHandle As Integer, damping As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyAngularDamping(bodyHandle As Integer, damping As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyFixedRotation(bodyHandle As Integer, <MarshalAs(UnmanagedType.I1)> fixed As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_IsBodyFixedRotation(bodyHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodySleepingAllowed(bodyHandle As Integer, <MarshalAs(UnmanagedType.I1)> allowed As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_WakeBody(bodyHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_IsBodyAwake(bodyHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' Collision shapes
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyCircle(bodyHandle As Integer, radius As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyCircleOffset(bodyHandle As Integer, radius As Single, offsetX As Single, offsetY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyBox(bodyHandle As Integer, width As Single, height As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyBoxOffset(bodyHandle As Integer, width As Single, height As Single, offsetX As Single, offsetY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyPolygon(bodyHandle As Integer, vertices As Single(), vertexCount As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_GetBodyShapeType(bodyHandle As Integer) As Integer
    End Function

    ' Collision filtering
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyLayer(bodyHandle As Integer, layer As UInteger)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyMask(bodyHandle As Integer, mask As UInteger)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyTrigger(bodyHandle As Integer, <MarshalAs(UnmanagedType.I1)> isTrigger As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_IsBodyTrigger(bodyHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' Entity binding
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_BindToEntity(bodyHandle As Integer, entityId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_GetBoundEntity(bodyHandle As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_GetEntityBody(entityId As Integer) As Integer
    End Function

    ' User data
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetBodyUserData(bodyHandle As Integer, userData As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_GetBodyUserData(bodyHandle As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetCollisionEnterCallback(callback As PhysicsCollisionCallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetCollisionStayCallback(callback As PhysicsCollisionCallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetCollisionExitCallback(callback As PhysicsCollisionCallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetTriggerEnterCallback(callback As PhysicsCollisionCallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetTriggerExitCallback(callback As PhysicsCollisionCallback)
    End Sub

    ' Physics queries
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_RaycastFirst(startX As Single, startY As Single, dirX As Single, dirY As Single, maxDist As Single,
        ByRef hitX As Single, ByRef hitY As Single, ByRef hitNormalX As Single, ByRef hitNormalY As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_RaycastAll(startX As Single, startY As Single, dirX As Single, dirY As Single, maxDist As Single,
        bodyBuffer As Integer(), bufferSize As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_QueryCircle(x As Single, y As Single, radius As Single, bodyBuffer As Integer(), bufferSize As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_QueryBox(x As Single, y As Single, width As Single, height As Single, bodyBuffer As Integer(), bufferSize As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_TestOverlap(bodyA As Integer, bodyB As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' Simulation
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_Step(dt As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SyncToEntities()
    End Sub

    ' Debug rendering
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_SetDebugDraw(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Physics_IsDebugDrawEnabled() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Physics_DrawDebug()
    End Sub

    ' Physics body type constants
    Public Const BODY_STATIC As Integer = 0
    Public Const BODY_DYNAMIC As Integer = 1
    Public Const BODY_KINEMATIC As Integer = 2

    ' Collision shape type constants
    Public Const SHAPE_CIRCLE As Integer = 0
    Public Const SHAPE_BOX As Integer = 1
    Public Const SHAPE_POLYGON As Integer = 2
#End Region

#Region "Physics Joints"
    ' Joint type constants
    Public Const JOINT_TYPE_REVOLUTE As Integer = 0
    Public Const JOINT_TYPE_DISTANCE As Integer = 1
    Public Const JOINT_TYPE_PRISMATIC As Integer = 2
    Public Const JOINT_TYPE_PULLEY As Integer = 3
    Public Const JOINT_TYPE_WELD As Integer = 4
    Public Const JOINT_TYPE_MOTOR As Integer = 5
    Public Const JOINT_TYPE_WHEEL As Integer = 6
    Public Const JOINT_TYPE_ROPE As Integer = 7

    ' Joint creation
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_CreateRevolute(bodyA As Integer, bodyB As Integer, anchorX As Single, anchorY As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_CreateDistance(bodyA As Integer, bodyB As Integer, anchorAX As Single, anchorAY As Single, anchorBX As Single, anchorBY As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_CreatePrismatic(bodyA As Integer, bodyB As Integer, anchorX As Single, anchorY As Single, axisX As Single, axisY As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_CreatePulley(bodyA As Integer, bodyB As Integer, groundAX As Single, groundAY As Single, groundBX As Single, groundBY As Single, anchorAX As Single, anchorAY As Single, anchorBX As Single, anchorBY As Single, ratio As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_CreateWeld(bodyA As Integer, bodyB As Integer, anchorX As Single, anchorY As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_CreateMotor(bodyA As Integer, bodyB As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_CreateWheel(bodyA As Integer, bodyB As Integer, anchorX As Single, anchorY As Single, axisX As Single, axisY As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_CreateRope(bodyA As Integer, bodyB As Integer, anchorAX As Single, anchorAY As Single, anchorBX As Single, anchorBY As Single, maxLength As Single) As Integer
    End Function

    ' Joint destruction
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_Destroy(jointHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_DestroyAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_IsValid(jointHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_GetType(jointHandle As Integer) As Integer
    End Function

    ' Joint queries
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_GetBodyA(jointHandle As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_GetBodyB(jointHandle As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_GetAnchorA(jointHandle As Integer, ByRef x As Single, ByRef y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_GetAnchorB(jointHandle As Integer, ByRef x As Single, ByRef y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_GetReactionForce(jointHandle As Integer, ByRef fx As Single, ByRef fy As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_GetReactionTorque(jointHandle As Integer) As Single
    End Function

    ' Revolute joint configuration
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_SetRevoluteLimits(jointHandle As Integer, lowerAngle As Single, upperAngle As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_GetRevoluteLimits(jointHandle As Integer, ByRef lowerAngle As Single, ByRef upperAngle As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_EnableRevoluteLimits(jointHandle As Integer, <MarshalAs(UnmanagedType.I1)> enable As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_AreRevoluteLimitsEnabled(jointHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_SetRevoluteMotor(jointHandle As Integer, speed As Single, maxTorque As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_EnableRevoluteMotor(jointHandle As Integer, <MarshalAs(UnmanagedType.I1)> enable As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_IsRevoluteMotorEnabled(jointHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_GetRevoluteAngle(jointHandle As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_GetRevoluteSpeed(jointHandle As Integer) As Single
    End Function

    ' Distance joint configuration
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_SetDistanceLength(jointHandle As Integer, length As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_GetDistanceLength(jointHandle As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_SetDistanceMinMax(jointHandle As Integer, minLength As Single, maxLength As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_SetDistanceStiffness(jointHandle As Integer, stiffness As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_GetDistanceStiffness(jointHandle As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_SetDistanceDamping(jointHandle As Integer, damping As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_GetDistanceDamping(jointHandle As Integer) As Single
    End Function

    ' Prismatic joint configuration
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_SetPrismaticLimits(jointHandle As Integer, lowerTranslation As Single, upperTranslation As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_GetPrismaticLimits(jointHandle As Integer, ByRef lower As Single, ByRef upper As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_EnablePrismaticLimits(jointHandle As Integer, <MarshalAs(UnmanagedType.I1)> enable As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_ArePrismaticLimitsEnabled(jointHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_SetPrismaticMotor(jointHandle As Integer, speed As Single, maxForce As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_EnablePrismaticMotor(jointHandle As Integer, <MarshalAs(UnmanagedType.I1)> enable As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_IsPrismaticMotorEnabled(jointHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_GetPrismaticTranslation(jointHandle As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_GetPrismaticSpeed(jointHandle As Integer) As Single
    End Function

    ' Motor joint configuration
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_SetMotorTarget(jointHandle As Integer, targetX As Single, targetY As Single, targetAngle As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_SetMotorMaxForce(jointHandle As Integer, maxForce As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_SetMotorMaxTorque(jointHandle As Integer, maxTorque As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_SetMotorCorrectionFactor(jointHandle As Integer, factor As Single)
    End Sub

    ' Wheel joint configuration
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_SetWheelMotor(jointHandle As Integer, speed As Single, maxTorque As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_EnableWheelMotor(jointHandle As Integer, <MarshalAs(UnmanagedType.I1)> enable As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_IsWheelMotorEnabled(jointHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_SetWheelStiffness(jointHandle As Integer, stiffness As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_SetWheelDamping(jointHandle As Integer, damping As Single)
    End Sub

    ' Rope joint configuration
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_SetRopeMaxLength(jointHandle As Integer, maxLength As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_GetRopeMaxLength(jointHandle As Integer) As Single
    End Function

    ' General joint properties
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_SetCollideConnected(jointHandle As Integer, <MarshalAs(UnmanagedType.I1)> collide As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_GetCollideConnected(jointHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_SetUserData(jointHandle As Integer, userData As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_GetUserData(jointHandle As Integer) As Integer
    End Function

    ' Joint count and iteration
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_GetCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Joint_GetByIndex(index As Integer) As Integer
    End Function

    ' Joint debug drawing
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Joint_DrawDebug()
    End Sub
#End Region

#Region "Behavior Trees"
    ' Tree management
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_BT_CreateTree(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_BT_DestroyTree(treeId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_BT_GetTree(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_IsTreeValid(treeId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_BT_CloneTree(treeId As Integer, newName As String) As Integer
    End Function

    ' Node creation
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_CreateSelector(treeId As Integer, parentId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_CreateSequence(treeId As Integer, parentId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_CreateParallel(treeId As Integer, parentId As Integer, successPolicy As Integer, failurePolicy As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_BT_CreateAction(treeId As Integer, parentId As Integer, actionName As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_BT_CreateCondition(treeId As Integer, parentId As Integer, conditionName As String) As Integer
    End Function

    ' Decorator creation
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_CreateInverter(treeId As Integer, parentId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_CreateSucceeder(treeId As Integer, parentId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_CreateFailer(treeId As Integer, parentId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_CreateRepeater(treeId As Integer, parentId As Integer, repeatCount As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_CreateRepeatUntilFail(treeId As Integer, parentId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_CreateRepeatUntilSuccess(treeId As Integer, parentId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_CreateCooldown(treeId As Integer, parentId As Integer, cooldownTime As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_CreateLimiter(treeId As Integer, parentId As Integer, maxExecutions As Integer) As Integer
    End Function

    ' Node configuration
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_BT_SetNodeName(treeId As Integer, nodeId As Integer, name As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_GetNodeName(treeId As Integer, nodeId As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_GetNodeType(treeId As Integer, nodeId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_GetNodeParent(treeId As Integer, nodeId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_GetNodeChildCount(treeId As Integer, nodeId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_GetNodeChild(treeId As Integer, nodeId As Integer, childIndex As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_BT_RemoveNode(treeId As Integer, nodeId As Integer)
    End Sub

    ' Callback registration (use delegates in VB.NET)
    Public Delegate Function BTActionCallbackDelegate(treeId As Integer, nodeId As Integer, entityId As Integer, dt As Single, userData As IntPtr) As Integer
    Public Delegate Function BTConditionCallbackDelegate(treeId As Integer, nodeId As Integer, entityId As Integer, userData As IntPtr) As <MarshalAs(UnmanagedType.I1)> Boolean

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_BT_RegisterAction(actionName As String, callback As BTActionCallbackDelegate, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_BT_RegisterCondition(conditionName As String, callback As BTConditionCallbackDelegate, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_BT_UnregisterAction(actionName As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_BT_UnregisterCondition(conditionName As String)
    End Sub

    ' Tree execution
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_Execute(treeId As Integer, entityId As Integer, dt As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_BT_Reset(treeId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_BT_Abort(treeId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_GetLastStatus(treeId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_GetRunningNode(treeId As Integer) As Integer
    End Function

    ' Blackboard (shared data)
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_BT_SetBlackboardInt(treeId As Integer, key As String, value As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_BT_GetBlackboardInt(treeId As Integer, key As String, defaultValue As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_BT_SetBlackboardFloat(treeId As Integer, key As String, value As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_BT_GetBlackboardFloat(treeId As Integer, key As String, defaultValue As Single) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_BT_SetBlackboardBool(treeId As Integer, key As String, <MarshalAs(UnmanagedType.I1)> value As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_BT_GetBlackboardBool(treeId As Integer, key As String, <MarshalAs(UnmanagedType.I1)> defaultValue As Boolean) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_BT_SetBlackboardString(treeId As Integer, key As String, value As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_BT_GetBlackboardString(treeId As Integer, key As String, defaultValue As String) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_BT_SetBlackboardVector2(treeId As Integer, key As String, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_BT_GetBlackboardVector2(treeId As Integer, key As String, ByRef x As Single, ByRef y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_BT_ClearBlackboard(treeId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_BT_HasBlackboardKey(treeId As Integer, key As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_BT_RemoveBlackboardKey(treeId As Integer, key As String)
    End Sub

    ' Built-in actions
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_BT_RegisterBuiltinActions()
    End Sub

    ' Debug
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_BT_SetDebugEnabled(treeId As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_IsDebugEnabled(treeId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_GetTreeCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_BT_GetNodeCount(treeId As Integer) As Integer
    End Function
#End Region

#Region "Audio Manager"
    ' Group volume control
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetGroupVolume(group As Integer, volume As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_GetGroupVolume(group As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetGroupMuted(group As Integer, <MarshalAs(UnmanagedType.I1)> muted As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_IsGroupMuted(group As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_FadeGroupVolume(group As Integer, targetVolume As Single, duration As Single)
    End Sub

    ' Sound with group assignment
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Audio_LoadSound(path As String, group As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_UnloadSound(handle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlaySound(handle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlaySoundEx(handle As Integer, volume As Single, pitch As Single, pan As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_StopSound(handle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetSoundGroup(handle As Integer, group As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_GetSoundGroup(handle As Integer) As Integer
    End Function

    ' Spatial audio
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetListenerPosition(x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_GetListenerPosition(ByRef x As Single, ByRef y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlaySoundAt(handle As Integer, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlaySoundAtEx(handle As Integer, x As Single, y As Single, volume As Single, pitch As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetSpatialFalloff(minDist As Single, maxDist As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetSpatialEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    ' Sound pooling
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Audio_CreatePool(path As String, poolSize As Integer, group As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_DestroyPool(poolHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlayFromPool(poolHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlayFromPoolAt(poolHandle As Integer, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlayFromPoolEx(poolHandle As Integer, volume As Single, pitch As Single, pan As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_StopPool(poolHandle As Integer)
    End Sub

    ' Music with advanced features
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Audio_LoadMusic(path As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_UnloadMusic(handle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlayMusic(handle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_StopMusic(handle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PauseMusic(handle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_ResumeMusic(handle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetMusicVolume(handle As Integer, volume As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetMusicPitch(handle As Integer, pitch As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetMusicLooping(handle As Integer, <MarshalAs(UnmanagedType.I1)> looping As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_IsMusicPlaying(handle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_GetMusicLength(handle As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_GetMusicPosition(handle As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SeekMusic(handle As Integer, position As Single)
    End Sub

    ' Music crossfading
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_CrossfadeTo(newMusicHandle As Integer, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_FadeOutMusic(handle As Integer, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_FadeInMusic(handle As Integer, duration As Single, targetVolume As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_IsCrossfading() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' Playlist system
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_CreatePlaylist() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_DestroyPlaylist(playlistHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlaylistAdd(playlistHandle As Integer, musicHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlaylistRemove(playlistHandle As Integer, index As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlaylistClear(playlistHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlaylistPlay(playlistHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlaylistStop(playlistHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlaylistNext(playlistHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlaylistPrev(playlistHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlaylistSetShuffle(playlistHandle As Integer, <MarshalAs(UnmanagedType.I1)> shuffle As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlaylistSetRepeat(playlistHandle As Integer, mode As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_PlaylistGetCurrent(playlistHandle As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_PlaylistGetCount(playlistHandle As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlaylistSetCrossfade(playlistHandle As Integer, duration As Single)
    End Sub

    ' Audio manager update
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_Update(dt As Single)
    End Sub

    ' Audio group constants
    Public Const AUDIO_GROUP_MASTER As Integer = 0
    Public Const AUDIO_GROUP_MUSIC As Integer = 1
    Public Const AUDIO_GROUP_SFX As Integer = 2
    Public Const AUDIO_GROUP_VOICE As Integer = 3
    Public Const AUDIO_GROUP_AMBIENT As Integer = 4

    ' Enhanced Audio - Filter type constants
    Public Const AUDIO_FILTER_LOWPASS As Integer = 0
    Public Const AUDIO_FILTER_HIGHPASS As Integer = 1
    Public Const AUDIO_FILTER_BANDPASS As Integer = 2
    Public Const AUDIO_FILTER_NOTCH As Integer = 3
    Public Const AUDIO_FILTER_PEAKING As Integer = 4

    ' Enhanced Audio - Effect type constants
    Public Const AUDIO_EFFECT_REVERB As Integer = 0
    Public Const AUDIO_EFFECT_ECHO As Integer = 1
    Public Const AUDIO_EFFECT_DISTORTION As Integer = 2
    Public Const AUDIO_EFFECT_COMPRESSOR As Integer = 3
    Public Const AUDIO_EFFECT_CHORUS As Integer = 4
    Public Const AUDIO_EFFECT_FLANGER As Integer = 5

    ' Enhanced Audio - Filters
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_CreateFilter(filterType As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_DestroyFilter(filterId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetFilterCutoff(filterId As Integer, frequency As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetFilterResonance(filterId As Integer, q As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetFilterGain(filterId As Integer, gain As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_ApplyFilterToSound(soundHandle As Integer, filterId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_ApplyFilterToGroup(group As Integer, filterId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_RemoveFilterFromSound(soundHandle As Integer, filterId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_RemoveFilterFromGroup(group As Integer, filterId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetFilterEnabled(filterId As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_IsFilterEnabled(filterId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' Enhanced Audio - Reverb
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_CreateReverb() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_DestroyReverb(reverbId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetReverbDecay(reverbId As Integer, decayTime As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetReverbDensity(reverbId As Integer, density As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetReverbDiffusion(reverbId As Integer, diffusion As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetReverbRoomSize(reverbId As Integer, size As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetReverbWetDry(reverbId As Integer, wet As Single, dry As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetReverbPreDelay(reverbId As Integer, delayMs As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_ApplyReverbToSound(soundHandle As Integer, reverbId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_ApplyReverbToGroup(group As Integer, reverbId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_RemoveReverbFromSound(soundHandle As Integer, reverbId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_RemoveReverbFromGroup(group As Integer, reverbId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetReverbPreset(reverbId As Integer, preset As Integer)
    End Sub

    ' Enhanced Audio - Echo
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_CreateEcho() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_DestroyEcho(echoId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetEchoDelay(echoId As Integer, delayMs As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetEchoFeedback(echoId As Integer, feedback As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetEchoWetDry(echoId As Integer, wet As Single, dry As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_ApplyEchoToSound(soundHandle As Integer, echoId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_RemoveEchoFromSound(soundHandle As Integer, echoId As Integer)
    End Sub

    ' Enhanced Audio - Distortion
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_CreateDistortion() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_DestroyDistortion(distortionId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetDistortionGain(distortionId As Integer, gain As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetDistortionTone(distortionId As Integer, tone As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetDistortionOutput(distortionId As Integer, output As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_ApplyDistortionToSound(soundHandle As Integer, distortionId As Integer)
    End Sub

    ' Enhanced Audio - Compressor
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_CreateCompressor() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_DestroyCompressor(compressorId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetCompressorThreshold(compressorId As Integer, thresholdDb As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetCompressorRatio(compressorId As Integer, ratio As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetCompressorAttack(compressorId As Integer, attackMs As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetCompressorRelease(compressorId As Integer, releaseMs As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetCompressorMakeupGain(compressorId As Integer, gainDb As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_ApplyCompressorToGroup(group As Integer, compressorId As Integer)
    End Sub

    ' Enhanced Audio - 3D Audio
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetListenerVelocity(vx As Single, vy As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetListenerOrientation(forwardX As Single, forwardY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetDopplerFactor(factor As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetSpeedOfSound(speed As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlaySoundWithVelocity(handle As Integer, x As Single, y As Single, vx As Single, vy As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetSoundVelocity(handle As Integer, vx As Single, vy As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetSoundPosition(handle As Integer, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetSpatialRolloff(rolloffMode As Integer)
    End Sub

    ' Enhanced Audio - Ducking
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetDuckingTarget(group As Integer, duckVolume As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetDuckingDurations(group As Integer, attackMs As Single, releaseMs As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_TriggerDucking(group As Integer, durationMs As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_PlaySoundWithDucking(handle As Integer, duckGroup As Integer)
    End Sub

    ' Enhanced Audio - Bus System
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Audio_CreateBus(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_DestroyBus(busId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_RouteSoundToBus(soundHandle As Integer, busId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_RouteGroupToBus(group As Integer, busId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetBusVolume(busId As Integer, volume As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SetBusMuted(busId As Integer, <MarshalAs(UnmanagedType.I1)> muted As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_ApplyFilterToBus(busId As Integer, filterId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_ApplyReverbToBus(busId As Integer, reverbId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_ChainBuses(sourceBusId As Integer, destBusId As Integer)
    End Sub

    ' Enhanced Audio - Snapshots
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Audio_CreateSnapshot(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_DestroySnapshot(snapshotId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SnapshotSetGroupVolume(snapshotId As Integer, group As Integer, volume As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SnapshotSetBusVolume(snapshotId As Integer, busId As Integer, volume As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_SnapshotSetFilterEnabled(snapshotId As Integer, filterId As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_TransitionToSnapshot(snapshotId As Integer, durationMs As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_GetActiveSnapshot() As Integer
    End Function

    ' Enhanced Audio - Analysis
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_GetMasterLevel() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_GetGroupLevel(group As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Audio_GetSoundLevel(soundHandle As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Audio_GetSpectrum(bandCount As Integer, outBands As Single())
    End Sub
#End Region

#Region "Input Manager"
    ' Input source type constants
    Public Const INPUT_SOURCE_KEYBOARD As Integer = 0
    Public Const INPUT_SOURCE_MOUSE_BUTTON As Integer = 1
    Public Const INPUT_SOURCE_MOUSE_AXIS As Integer = 2
    Public Const INPUT_SOURCE_GAMEPAD_BUTTON As Integer = 3
    Public Const INPUT_SOURCE_GAMEPAD_AXIS As Integer = 4
    Public Const INPUT_SOURCE_GAMEPAD_TRIGGER As Integer = 5

    ' Mouse axis constants
    Public Const MOUSE_AXIS_X As Integer = 0
    Public Const MOUSE_AXIS_Y As Integer = 1
    Public Const MOUSE_AXIS_WHEEL As Integer = 2
    Public Const MOUSE_AXIS_WHEEL_H As Integer = 3

    ' Gamepad axis constants (FW_ prefix to avoid raylib conflict)
    Public Const FW_GAMEPAD_AXIS_LEFT_X As Integer = 0
    Public Const FW_GAMEPAD_AXIS_LEFT_Y As Integer = 1
    Public Const FW_GAMEPAD_AXIS_RIGHT_X As Integer = 2
    Public Const FW_GAMEPAD_AXIS_RIGHT_Y As Integer = 3
    Public Const FW_GAMEPAD_AXIS_LEFT_TRIGGER As Integer = 4
    Public Const FW_GAMEPAD_AXIS_RIGHT_TRIGGER As Integer = 5

    ' Action management
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Input_CreateAction(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_DestroyAction(actionHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Input_GetAction(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_IsActionValid(actionHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_ClearAllActions()
    End Sub

    ' Keyboard bindings
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_BindKey(actionHandle As Integer, keyCode As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_UnbindKey(actionHandle As Integer, keyCode As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_ClearKeyBindings(actionHandle As Integer)
    End Sub

    ' Mouse button bindings
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_BindMouseButton(actionHandle As Integer, button As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_UnbindMouseButton(actionHandle As Integer, button As Integer)
    End Sub

    ' Gamepad button bindings
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_BindGamepadButton(actionHandle As Integer, button As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_UnbindGamepadButton(actionHandle As Integer, button As Integer)
    End Sub

    ' Axis bindings
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_BindMouseAxis(actionHandle As Integer, axis As Integer, scale As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_BindGamepadAxis(actionHandle As Integer, axis As Integer, scale As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_ClearAxisBindings(actionHandle As Integer)
    End Sub

    ' Action state queries
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_IsActionPressed(actionHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_IsActionDown(actionHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_IsActionReleased(actionHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_GetActionValue(actionHandle As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_GetActionRawValue(actionHandle As Integer) As Single
    End Function

    ' Action configuration
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_SetActionDeadzone(actionHandle As Integer, deadzone As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_GetActionDeadzone(actionHandle As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_SetActionSensitivity(actionHandle As Integer, sensitivity As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_GetActionSensitivity(actionHandle As Integer) As Single
    End Function

    ' Gamepad management
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_IsGamepadAvailable(gamepadId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_GetGamepadName(gamepadId As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_GetGamepadCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_SetActiveGamepad(gamepadId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_GetActiveGamepad() As Integer
    End Function

    ' Direct gamepad queries
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_IsGamepadButtonPressed(gamepadId As Integer, button As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_IsGamepadButtonDown(gamepadId As Integer, button As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_IsGamepadButtonReleased(gamepadId As Integer, button As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_GetGamepadAxisValue(gamepadId As Integer, axis As Integer) As Single
    End Function

    ' Rebinding support
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_StartListening(actionHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_IsListening() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_StopListening()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_WasBindingCaptured() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_GetCapturedSourceType() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_GetCapturedCode() As Integer
    End Function

    ' Rumble/vibration
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_SetGamepadVibration(gamepadId As Integer, leftMotor As Single, rightMotor As Single, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_StopGamepadVibration(gamepadId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_PulseGamepad(gamepadId As Integer, intensity As Single, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_ImpactRumble(gamepadId As Integer, intensity As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_EngineRumble(gamepadId As Integer, intensity As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_IsGamepadVibrating(gamepadId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Input_GetVibrationTimeRemaining(gamepadId As Integer) As Single
    End Function

    ' Input system update
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Input_Update()
    End Sub

    ' Serialization
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Input_SaveBindings(filename As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Input_LoadBindings(filename As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
#End Region

#Region "Save/Load System"
    ' Save slot management
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Save_SetDirectory(directory As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Save_GetDirectory() As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Save_GetSlotCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Save_SlotExists(slot As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Save_DeleteSlot(slot As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Save_CopySlot(fromSlot As Integer, toSlot As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Save_GetSlotInfo(slot As Integer) As IntPtr
    End Function

    ' Save/Load operations
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Save_BeginSave(slot As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Save_EndSave() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Save_BeginLoad(slot As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Save_EndLoad() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' Data serialization - Write
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Save_WriteInt(key As String, value As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Save_WriteFloat(key As String, value As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Save_WriteBool(key As String, <MarshalAs(UnmanagedType.I1)> value As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Save_WriteString(key As String, value As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Save_WriteVector2(key As String, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Save_WriteIntArray(key As String, values As Integer(), count As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Save_WriteFloatArray(key As String, values As Single(), count As Integer)
    End Sub

    ' Data serialization - Read
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Save_ReadInt(key As String, defaultValue As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Save_ReadFloat(key As String, defaultValue As Single) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Save_ReadBool(key As String, <MarshalAs(UnmanagedType.I1)> defaultValue As Boolean) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Save_ReadString(key As String, defaultValue As String) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Save_ReadVector2(key As String, ByRef x As Single, ByRef y As Single, defX As Single, defY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Save_ReadIntArray(key As String, buffer As Integer(), bufferSize As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Save_ReadFloatArray(key As String, buffer As Single(), bufferSize As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Save_HasKey(key As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' Metadata
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Save_SetMetadata(key As String, value As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Save_GetMetadata(slot As Integer, key As String) As IntPtr
    End Function

    ' Auto-save
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Save_SetAutoSaveEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Save_IsAutoSaveEnabled() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Save_SetAutoSaveInterval(seconds As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Save_GetAutoSaveInterval() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Save_SetAutoSaveSlot(slot As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Save_GetAutoSaveSlot() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Save_TriggerAutoSave()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Save_Update(dt As Single)
    End Sub

    ' Quick save/load
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Save_QuickSave() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Save_QuickLoad() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' Settings
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Settings_SetInt(key As String, value As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Settings_GetInt(key As String, defaultValue As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Settings_SetFloat(key As String, value As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Settings_GetFloat(key As String, defaultValue As Single) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Settings_SetBool(key As String, <MarshalAs(UnmanagedType.I1)> value As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Settings_GetBool(key As String, <MarshalAs(UnmanagedType.I1)> defaultValue As Boolean) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Settings_SetString(key As String, value As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Settings_GetString(key As String, defaultValue As String) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Settings_Save() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Settings_Load() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Settings_Clear()
    End Sub
#End Region

#Region "Tweening System"
    ' Tween Easing Types
    Public Enum TweenEasing As Integer
        TWEEN_LINEAR = 0
        TWEEN_IN_QUAD = 1
        TWEEN_OUT_QUAD = 2
        TWEEN_IN_OUT_QUAD = 3
        TWEEN_IN_CUBIC = 4
        TWEEN_OUT_CUBIC = 5
        TWEEN_IN_OUT_CUBIC = 6
        TWEEN_IN_EXPO = 7
        TWEEN_OUT_EXPO = 8
        TWEEN_IN_OUT_EXPO = 9
        TWEEN_IN_SINE = 10
        TWEEN_OUT_SINE = 11
        TWEEN_IN_OUT_SINE = 12
        TWEEN_IN_BACK = 13
        TWEEN_OUT_BACK = 14
        TWEEN_IN_OUT_BACK = 15
        TWEEN_IN_ELASTIC = 16
        TWEEN_OUT_ELASTIC = 17
        TWEEN_IN_OUT_ELASTIC = 18
        TWEEN_IN_BOUNCE = 19
        TWEEN_OUT_BOUNCE = 20
        TWEEN_IN_OUT_BOUNCE = 21
    End Enum

    ' Tween Loop Mode
    Public Enum TweenLoopMode As Integer
        TWEEN_LOOP_NONE = 0
        TWEEN_LOOP_RESTART = 1
        TWEEN_LOOP_YOYO = 2
        TWEEN_LOOP_INCREMENT = 3
    End Enum

    ' Tween State
    Public Enum TweenState As Integer
        TWEEN_STATE_IDLE = 0
        TWEEN_STATE_PLAYING = 1
        TWEEN_STATE_PAUSED = 2
        TWEEN_STATE_COMPLETED = 3
    End Enum

    ' Tween Callbacks
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub TweenCallback(tweenId As Integer)
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub TweenUpdateCallback(tweenId As Integer, value As Single)

    ' Float Tweens
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_Float(fromValue As Single, toValue As Single, duration As Single, easing As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_FloatTo(ByRef target As Single, toValue As Single, duration As Single, easing As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_FloatFromTo(ByRef target As Single, fromValue As Single, toValue As Single, duration As Single, easing As Integer) As Integer
    End Function

    ' Vector2 Tweens
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_Vector2(fromX As Single, fromY As Single, toX As Single, toY As Single, duration As Single, easing As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_Vector2To(ByRef targetX As Single, ByRef targetY As Single, toX As Single, toY As Single, duration As Single, easing As Integer) As Integer
    End Function

    ' Color Tweens
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_Color(fromR As Byte, fromG As Byte, fromB As Byte, fromA As Byte, toR As Byte, toG As Byte, toB As Byte, toA As Byte, duration As Single, easing As Integer) As Integer
    End Function

    ' Tween Control
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_Play(tweenId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_Pause(tweenId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_Resume(tweenId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_Stop(tweenId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_Restart(tweenId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_Kill(tweenId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_Complete(tweenId As Integer)
    End Sub

    ' Tween State Queries
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_IsValid(tweenId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_GetState(tweenId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_IsPlaying(tweenId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_IsPaused(tweenId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_IsCompleted(tweenId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_GetProgress(tweenId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_GetElapsed(tweenId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_GetDuration(tweenId As Integer) As Single
    End Function

    ' Tween Value Getters
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_GetFloat(tweenId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_GetVector2(tweenId As Integer, ByRef x As Single, ByRef y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_GetColor(tweenId As Integer, ByRef r As Byte, ByRef g As Byte, ByRef b As Byte, ByRef a As Byte)
    End Sub

    ' Tween Configuration
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_SetDelay(tweenId As Integer, delay As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_GetDelay(tweenId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_SetLoopMode(tweenId As Integer, loopMode As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_GetLoopMode(tweenId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_SetLoopCount(tweenId As Integer, count As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_GetLoopCount(tweenId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_GetCurrentLoop(tweenId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_SetTimeScale(tweenId As Integer, scale As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_GetTimeScale(tweenId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_SetAutoKill(tweenId As Integer, <MarshalAs(UnmanagedType.I1)> autoKill As Boolean)
    End Sub

    ' Tween Callbacks
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_SetOnStart(tweenId As Integer, callback As TweenCallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_SetOnUpdate(tweenId As Integer, callback As TweenUpdateCallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_SetOnComplete(tweenId As Integer, callback As TweenCallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_SetOnLoop(tweenId As Integer, callback As TweenCallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_SetOnKill(tweenId As Integer, callback As TweenCallback)
    End Sub

    ' Sequence Building
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_CreateSequence() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_SequenceAppend(seqId As Integer, tweenId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_SequenceJoin(seqId As Integer, tweenId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_SequenceInsert(seqId As Integer, atTime As Single, tweenId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_SequenceAppendDelay(seqId As Integer, delay As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_SequenceAppendCallback(seqId As Integer, callback As TweenCallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_PlaySequence(seqId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_PauseSequence(seqId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_StopSequence(seqId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_KillSequence(seqId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_IsSequenceValid(seqId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_IsSequencePlaying(seqId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_GetSequenceDuration(seqId As Integer) As Single
    End Function

    ' Entity Property Tweens
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_EntityPosition(entity As Integer, toX As Single, toY As Single, duration As Single, easing As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_EntityRotation(entity As Integer, toRotation As Single, duration As Single, easing As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_EntityScale(entity As Integer, toScaleX As Single, toScaleY As Single, duration As Single, easing As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_EntityAlpha(entity As Integer, toAlpha As Byte, duration As Single, easing As Integer) As Integer
    End Function

    ' Global Tween Management
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_Update(dt As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_PauseAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_ResumeAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_KillAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_GetActiveCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Tween_SetGlobalTimeScale(scale As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_GetGlobalTimeScale() As Single
    End Function

    ' Easing Function Utility
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Tween_Ease(t As Single, easing As Integer) As Single
    End Function
#End Region

#Region "Event System"
    ' ========================================================================
    ' EVENT SYSTEM - Publish/Subscribe messaging
    ' ========================================================================

    ' Event Data Types
    Public Enum EventDataType
        None = 0
        Int = 1
        Float = 2
        StringType = 3
        Vector2Type = 4
        Entity = 5
        Pointer = 6
    End Enum

    ' Event Callback Delegates
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub EventCallback(eventId As Integer, userData As IntPtr)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub EventCallbackInt(eventId As Integer, value As Integer, userData As IntPtr)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub EventCallbackFloat(eventId As Integer, value As Single, userData As IntPtr)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub EventCallbackString(eventId As Integer, value As IntPtr, userData As IntPtr)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub EventCallbackVector2(eventId As Integer, x As Single, y As Single, userData As IntPtr)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub EventCallbackEntity(eventId As Integer, entity As Integer, userData As IntPtr)

    ' Event Registration and Naming
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_Register(eventName As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_GetId(eventName As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_GetName(eventId As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_Exists(eventName As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' Subscribe to Events (returns subscription handle)
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_Subscribe(eventId As Integer, callback As EventCallback, userData As IntPtr) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_SubscribeInt(eventId As Integer, callback As EventCallbackInt, userData As IntPtr) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_SubscribeFloat(eventId As Integer, callback As EventCallbackFloat, userData As IntPtr) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_SubscribeString(eventId As Integer, callback As EventCallbackString, userData As IntPtr) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_SubscribeVector2(eventId As Integer, callback As EventCallbackVector2, userData As IntPtr) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_SubscribeEntity(eventId As Integer, callback As EventCallbackEntity, userData As IntPtr) As Integer
    End Function

    ' Subscribe by Name (convenience)
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_SubscribeByName(eventName As String, callback As EventCallback, userData As IntPtr) As Integer
    End Function

    ' One-shot Subscriptions (auto-unsubscribe after first trigger)
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_SubscribeOnce(eventId As Integer, callback As EventCallback, userData As IntPtr) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_SubscribeOnceInt(eventId As Integer, callback As EventCallbackInt, userData As IntPtr) As Integer
    End Function

    ' Unsubscribe
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_Unsubscribe(subscriptionId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_UnsubscribeAll(eventId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_UnsubscribeCallback(eventId As Integer, callback As EventCallback)
    End Sub

    ' Publish Events (immediate dispatch)
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_Publish(eventId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_PublishInt(eventId As Integer, value As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_PublishFloat(eventId As Integer, value As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_PublishString(eventId As Integer, value As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_PublishVector2(eventId As Integer, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_PublishEntity(eventId As Integer, entity As Integer)
    End Sub

    ' Publish by Name (convenience)
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_PublishByName(eventName As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_PublishByNameInt(eventName As String, value As Integer)
    End Sub

    ' Queued/Deferred Events
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_Queue(eventId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_QueueInt(eventId As Integer, value As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_QueueFloat(eventId As Integer, value As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_QueueString(eventId As Integer, value As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_QueueDelayed(eventId As Integer, delay As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_QueueDelayedInt(eventId As Integer, value As Integer, delay As Single)
    End Sub

    ' Entity-Specific Events
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_SubscribeToEntity(entity As Integer, eventId As Integer, callback As EventCallbackEntity, userData As IntPtr) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_PublishToEntity(entity As Integer, eventId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_PublishToEntityInt(entity As Integer, eventId As Integer, value As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_UnsubscribeFromEntity(entity As Integer, eventId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_UnsubscribeAllFromEntity(entity As Integer)
    End Sub

    ' Priority Control
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_SetPriority(subscriptionId As Integer, priority As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_GetPriority(subscriptionId As Integer) As Integer
    End Function

    ' Event State and Management
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_SetEnabled(subscriptionId As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_IsEnabled(subscriptionId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_IsSubscriptionValid(subscriptionId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_GetSubscriberCount(eventId As Integer) As Integer
    End Function

    ' Queue Processing and Management
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_ProcessQueue(dt As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_ClearQueue()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_GetQueuedCount() As Integer
    End Function

    ' Global Event System Management
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_PauseAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_ResumeAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_IsPaused() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Event_Clear()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_GetEventCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Event_GetTotalSubscriptions() As Integer
    End Function
#End Region

#Region "Timer System"
    ' ========================================================================
    ' TIMER SYSTEM - Delayed execution and scheduling
    ' ========================================================================

    ' Timer States
    Public Enum TimerState
        Pending = 0
        Running = 1
        Paused = 2
        Completed = 3
        Cancelled = 4
    End Enum

    ' Timer Callback Delegates
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub TimerCallback(timerId As Integer, userData As IntPtr)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub TimerCallbackInt(timerId As Integer, value As Integer, userData As IntPtr)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub TimerCallbackFloat(timerId As Integer, value As Single, userData As IntPtr)

    ' Basic Timers (one-shot)
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_After(delay As Single, callback As TimerCallback, userData As IntPtr) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_AfterInt(delay As Single, callback As TimerCallbackInt, value As Integer, userData As IntPtr) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_AfterFloat(delay As Single, callback As TimerCallbackFloat, value As Single, userData As IntPtr) As Integer
    End Function

    ' Repeating Timers
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_Every(interval As Single, callback As TimerCallback, userData As IntPtr) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_EveryInt(interval As Single, callback As TimerCallbackInt, value As Integer, userData As IntPtr) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_EveryLimit(interval As Single, repeatCount As Integer, callback As TimerCallback, userData As IntPtr) As Integer
    End Function

    ' Timer with Initial Delay then Repeat
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_AfterThenEvery(delay As Single, interval As Single, callback As TimerCallback, userData As IntPtr) As Integer
    End Function

    ' Timer Control
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_Cancel(timerId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_Pause(timerId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_Resume(timerId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_Reset(timerId As Integer)
    End Sub

    ' Timer State Queries
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_IsValid(timerId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_IsRunning(timerId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_IsPaused(timerId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_GetState(timerId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_GetElapsed(timerId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_GetRemaining(timerId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_GetRepeatCount(timerId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_GetCurrentRepeat(timerId As Integer) As Integer
    End Function

    ' Timer Configuration
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_SetTimeScale(timerId As Integer, scale As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_GetTimeScale(timerId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_SetInterval(timerId As Integer, interval As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_GetInterval(timerId As Integer) As Single
    End Function

    ' Entity-Bound Timers
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_AfterEntity(entity As Integer, delay As Single, callback As TimerCallback, userData As IntPtr) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_EveryEntity(entity As Integer, interval As Single, callback As TimerCallback, userData As IntPtr) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_CancelAllForEntity(entity As Integer)
    End Sub

    ' Sequence Building
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_CreateSequence() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_SequenceAppend(seqId As Integer, delay As Single, callback As TimerCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_SequenceAppendInt(seqId As Integer, delay As Single, callback As TimerCallbackInt, value As Integer, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_SequenceStart(seqId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_SequencePause(seqId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_SequenceResume(seqId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_SequenceCancel(seqId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_SequenceReset(seqId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_SequenceIsValid(seqId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_SequenceIsRunning(seqId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_SequenceGetDuration(seqId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_SequenceGetElapsed(seqId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_SequenceSetLoop(seqId As Integer, <MarshalAs(UnmanagedType.I1)> shouldLoop As Boolean)
    End Sub

    ' Global Timer Management
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_Update(dt As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_PauseAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_ResumeAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_CancelAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_GetActiveCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_SetGlobalTimeScale(scale As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_GetGlobalTimeScale() As Single
    End Function

    ' Frame-Based Timers
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_AfterFrames(frames As Integer, callback As TimerCallback, userData As IntPtr) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Timer_EveryFrames(frames As Integer, callback As TimerCallback, userData As IntPtr) As Integer
    End Function

    ' Utility Functions
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Timer_ClearCompleted()
    End Sub
#End Region

#Region "Object Pooling"
    ' ========================================================================
    ' OBJECT POOLING - Efficient object reuse
    ' ========================================================================

    ' Pool Callback Delegates
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub PoolResetCallback(poolId As Integer, objectIndex As Integer, userData As IntPtr)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub PoolInitCallback(poolId As Integer, objectIndex As Integer, userData As IntPtr)

    ' Pool Creation and Management
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_Create(poolName As String, initialCapacity As Integer, maxCapacity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_GetByName(poolName As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Pool_Destroy(poolId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_IsValid(poolId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' Pool Configuration
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Pool_SetAutoGrow(poolId As Integer, <MarshalAs(UnmanagedType.I1)> autoGrow As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_GetAutoGrow(poolId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Pool_SetGrowAmount(poolId As Integer, amount As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_GetGrowAmount(poolId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Pool_SetResetCallback(poolId As Integer, callback As PoolResetCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Pool_SetInitCallback(poolId As Integer, callback As PoolInitCallback, userData As IntPtr)
    End Sub

    ' Acquire and Release Objects
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_Acquire(poolId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Pool_Release(poolId As Integer, objectIndex As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Pool_ReleaseAll(poolId As Integer)
    End Sub

    ' Pool State Queries
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_GetCapacity(poolId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_GetActiveCount(poolId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_GetAvailableCount(poolId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_IsEmpty(poolId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_IsFull(poolId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_IsObjectActive(poolId As Integer, objectIndex As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' Pool Statistics
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_GetTotalAcquires(poolId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_GetTotalReleases(poolId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_GetPeakUsage(poolId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Pool_ResetStats(poolId As Integer)
    End Sub

    ' Pre-warming
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Pool_Warmup(poolId As Integer, count As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Pool_Shrink(poolId As Integer)
    End Sub

    ' Entity Pools
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_CreateEntityPool(poolName As String, prefabId As Integer, initialCapacity As Integer, maxCapacity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_AcquireEntity(poolId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Pool_ReleaseEntity(poolId As Integer, entity As Integer)
    End Sub

    ' Iterate Active Objects
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_GetFirstActive(poolId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_GetNextActive(poolId As Integer, currentIndex As Integer) As Integer
    End Function

    ' Bulk Operations
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_AcquireMultiple(poolId As Integer, count As Integer, outIndices As Integer()) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Pool_ReleaseMultiple(poolId As Integer, indices As Integer(), count As Integer)
    End Sub

    ' Global Pool Management
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_GetPoolCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Pool_DestroyAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Pool_ReleaseAllPools()
    End Sub
#End Region

#Region "State Machine"
    ' State callback delegates
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub StateEnterCallback(fsmId As Integer, stateId As Integer, previousState As Integer, userData As IntPtr)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub StateUpdateCallback(fsmId As Integer, stateId As Integer, deltaTime As Single, userData As IntPtr)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub StateExitCallback(fsmId As Integer, stateId As Integer, nextState As Integer, userData As IntPtr)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Function TransitionCondition(fsmId As Integer, fromState As Integer, toState As Integer, userData As IntPtr) As <MarshalAs(UnmanagedType.I1)> Boolean

    ' FSM creation and management
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_Create(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_CreateForEntity(name As String, entity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_Destroy(fsmId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_GetByName(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_GetForEntity(entity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_IsValid(fsmId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' State registration
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_AddState(fsmId As Integer, stateName As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_GetState(fsmId As Integer, stateName As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_GetStateName(fsmId As Integer, stateId As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_RemoveState(fsmId As Integer, stateId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_GetStateCount(fsmId As Integer) As Integer
    End Function

    ' State callbacks
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_SetStateEnter(fsmId As Integer, stateId As Integer, callback As StateEnterCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_SetStateUpdate(fsmId As Integer, stateId As Integer, callback As StateUpdateCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_SetStateExit(fsmId As Integer, stateId As Integer, callback As StateExitCallback, userData As IntPtr)
    End Sub

    ' Transitions
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_AddTransition(fsmId As Integer, fromState As Integer, toState As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_SetTransitionCondition(fsmId As Integer, transitionId As Integer, condition As TransitionCondition, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_RemoveTransition(fsmId As Integer, transitionId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_CanTransition(fsmId As Integer, fromState As Integer, toState As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' Any-state transitions
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_AddAnyTransition(fsmId As Integer, toState As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_SetAnyTransitionCondition(fsmId As Integer, transitionId As Integer, condition As TransitionCondition, userData As IntPtr)
    End Sub

    ' State machine control
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_SetInitialState(fsmId As Integer, stateId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_Start(fsmId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_Stop(fsmId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_Pause(fsmId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_Resume(fsmId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_IsRunning(fsmId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_IsPaused(fsmId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' State queries
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_GetCurrentState(fsmId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_GetPreviousState(fsmId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_GetTimeInState(fsmId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_GetStateChangeCount(fsmId As Integer) As Integer
    End Function

    ' Manual transitions
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_TransitionTo(fsmId As Integer, stateId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_TransitionToByName(fsmId As Integer, stateName As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_TryTransition(fsmId As Integer, toState As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_RevertToPrevious(fsmId As Integer)
    End Sub

    ' State history
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_SetHistorySize(fsmId As Integer, size As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_GetHistoryState(fsmId As Integer, index As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_GetHistoryCount(fsmId As Integer) As Integer
    End Function

    ' Triggers
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_AddTrigger(fsmId As Integer, triggerName As String, fromState As Integer, toState As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_FireTrigger(fsmId As Integer, triggerName As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_FireTriggerWithData(fsmId As Integer, triggerName As String, data As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_RemoveTrigger(fsmId As Integer, triggerId As Integer)
    End Sub

    ' Update
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_Update(fsmId As Integer, deltaTime As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_UpdateAll(deltaTime As Single)
    End Sub

    ' Global FSM management
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_GetCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_DestroyAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_PauseAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_ResumeAll()
    End Sub

    ' Debug
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_FSM_SetDebugEnabled(fsmId As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_FSM_GetDebugEnabled(fsmId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
#End Region

#Region "Profiling and Performance"
    ' Log levels
    Public Const LOG_LEVEL_TRACE As Integer = 0
    Public Const LOG_LEVEL_DEBUG As Integer = 1
    Public Const LOG_LEVEL_INFO As Integer = 2
    Public Const LOG_LEVEL_WARNING As Integer = 3
    Public Const LOG_LEVEL_ERROR As Integer = 4
    Public Const LOG_LEVEL_FATAL As Integer = 5

    ' Frame timing
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Perf_GetFPS() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Perf_GetFrameTime() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Perf_GetFrameTimeAvg() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Perf_GetFrameTimeMin() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Perf_GetFrameTimeMax() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Perf_SetSampleCount(count As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Perf_GetFrameCount() As Integer
    End Function

    ' Draw call tracking
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Perf_GetDrawCalls() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Perf_GetTriangleCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Perf_ResetDrawStats()
    End Sub

    ' Memory tracking
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Perf_GetEntityCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Perf_GetTextureCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Perf_GetSoundCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Perf_GetFontCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Perf_GetTextureMemory() As Long
    End Function

    ' Profiling scopes
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Perf_BeginScope(name As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Perf_EndScope()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Perf_GetScopeTime(name As String) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Perf_GetScopeTimeAvg(name As String) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Perf_GetScopeCallCount(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Perf_ResetScopes()
    End Sub

    ' Performance graphs
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Perf_SetGraphEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Perf_SetGraphPosition(x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Perf_SetGraphSize(width As Single, height As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Perf_DrawGraph()
    End Sub

    ' Console/Logging
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Log(level As Integer, message As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Log_SetMinLevel(level As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Log_GetMinLevel() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Log_SetFileOutput(filename As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Log_CloseFile()
    End Sub

    ' On-screen console
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Console_SetEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Console_IsEnabled() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Console_SetPosition(x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Console_SetSize(width As Single, height As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Console_SetMaxLines(maxLines As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Console_Clear()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Console_Print(message As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Console_PrintColored(message As String, r As Byte, g As Byte, b As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Console_Draw()
    End Sub

    ' Debug drawing
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DebugDraw_Line(x1 As Single, y1 As Single, x2 As Single, y2 As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DebugDraw_Rect(x As Single, y As Single, w As Single, h As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DebugDraw_RectFilled(x As Single, y As Single, w As Single, h As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DebugDraw_Circle(x As Single, y As Single, radius As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DebugDraw_CircleFilled(x As Single, y As Single, radius As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DebugDraw_Point(x As Single, y As Single, size As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DebugDraw_Arrow(x1 As Single, y1 As Single, x2 As Single, y2 As Single, headSize As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DebugDraw_Text(x As Single, y As Single, text As String, r As Byte, g As Byte, b As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DebugDraw_Grid(cellSize As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DebugDraw_Cross(x As Single, y As Single, size As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ' Debug draw settings
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DebugDraw_SetEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_DebugDraw_IsEnabled() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DebugDraw_SetPersistent(<MarshalAs(UnmanagedType.I1)> persistent As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DebugDraw_Clear()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DebugDraw_Flush()
    End Sub

    ' System overlays
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Debug_SetShowFPS(<MarshalAs(UnmanagedType.I1)> show As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Debug_SetShowFrameTime(<MarshalAs(UnmanagedType.I1)> show As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Debug_SetShowDrawCalls(<MarshalAs(UnmanagedType.I1)> show As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Debug_SetShowEntityCount(<MarshalAs(UnmanagedType.I1)> show As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Debug_SetShowMemory(<MarshalAs(UnmanagedType.I1)> show As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Debug_SetShowPhysics(<MarshalAs(UnmanagedType.I1)> show As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Debug_SetShowColliders(<MarshalAs(UnmanagedType.I1)> show As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Debug_SetOverlayPosition(x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Debug_SetOverlayColor(r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ' Frame profiling
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Perf_BeginFrame()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Perf_EndFrame()
    End Sub
#End Region

#Region "AI and Pathfinding"
    ' ========================================================================
    ' AI AND PATHFINDING - Navigation grids, A* pathfinding, steering behaviors
    ' ========================================================================

    ' Steering Behavior Types
    Public Enum SteeringBehavior As Integer
        STEER_NONE = 0
        STEER_SEEK = 1
        STEER_FLEE = 2
        STEER_ARRIVE = 3
        STEER_PURSUE = 4
        STEER_EVADE = 5
        STEER_WANDER = 6
        STEER_PATH_FOLLOW = 7
        STEER_OBSTACLE_AVOID = 8
        STEER_SEPARATION = 9
        STEER_ALIGNMENT = 10
        STEER_COHESION = 11
    End Enum

    ' Heuristic Types
    Public Enum PathHeuristic As Integer
        HEURISTIC_MANHATTAN = 0
        HEURISTIC_EUCLIDEAN = 1
        HEURISTIC_CHEBYSHEV = 2
    End Enum

    ' ---- Navigation Grid ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_NavGrid_Create(width As Integer, height As Integer, cellSize As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_NavGrid_Destroy(gridId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_NavGrid_IsValid(gridId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_NavGrid_SetOrigin(gridId As Integer, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_NavGrid_GetOrigin(gridId As Integer, ByRef outX As Single, ByRef outY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_NavGrid_SetWalkable(gridId As Integer, cellX As Integer, cellY As Integer, <MarshalAs(UnmanagedType.I1)> walkable As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_NavGrid_IsWalkable(gridId As Integer, cellX As Integer, cellY As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_NavGrid_SetCost(gridId As Integer, cellX As Integer, cellY As Integer, cost As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_NavGrid_GetCost(gridId As Integer, cellX As Integer, cellY As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_NavGrid_SetAllWalkable(gridId As Integer, <MarshalAs(UnmanagedType.I1)> walkable As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_NavGrid_SetDiagonalEnabled(gridId As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_NavGrid_GetDiagonalEnabled(gridId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_NavGrid_SetDiagonalCost(gridId As Integer, cost As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_NavGrid_GetDiagonalCost(gridId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_NavGrid_SetHeuristic(gridId As Integer, heuristic As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_NavGrid_GetHeuristic(gridId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_NavGrid_Fill(gridId As Integer, <MarshalAs(UnmanagedType.I1)> walkable As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_NavGrid_SetRect(gridId As Integer, x As Integer, y As Integer, w As Integer, h As Integer, <MarshalAs(UnmanagedType.I1)> walkable As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_NavGrid_SetCircle(gridId As Integer, centerX As Integer, centerY As Integer, radius As Integer, <MarshalAs(UnmanagedType.I1)> walkable As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_NavGrid_WorldToCell(gridId As Integer, worldX As Single, worldY As Single, ByRef cellX As Integer, ByRef cellY As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_NavGrid_CellToWorld(gridId As Integer, cellX As Integer, cellY As Integer, ByRef worldX As Single, ByRef worldY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_NavGrid_IsWorldPosWalkable(gridId As Integer, worldX As Single, worldY As Single) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_NavGrid_GetWidth(gridId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_NavGrid_GetHeight(gridId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_NavGrid_GetCellSize(gridId As Integer) As Single
    End Function

    ' ---- A* Pathfinding ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Path_Find(gridId As Integer, startX As Single, startY As Single, endX As Single, endY As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Path_FindCell(gridId As Integer, startCellX As Integer, startCellY As Integer, endCellX As Integer, endCellY As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Path_Destroy(pathId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Path_IsValid(pathId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Path_GetLength(pathId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Path_GetWaypoint(pathId As Integer, index As Integer, ByRef x As Single, ByRef y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Path_GetTotalDistance(pathId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Path_Smooth(pathId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Path_SimplifyRDP(pathId As Integer, epsilon As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Path_Reverse(pathId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Path_SetDiagonalEnabled(gridId As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Path_SetDiagonalCost(gridId As Integer, cost As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Path_SetHeuristic(gridId As Integer, heuristic As Integer)
    End Sub

    ' ---- Steering Agents ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Steer_CreateAgent(entity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_DestroyAgent(agentId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Steer_IsValid(agentId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Steer_GetAgentForEntity(entity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Steer_IsAgentValid(agentId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' Agent properties
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetMaxSpeed(agentId As Integer, maxSpeed As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Steer_GetMaxSpeed(agentId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetMaxForce(agentId As Integer, maxForce As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Steer_GetMaxForce(agentId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetMass(agentId As Integer, mass As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Steer_GetMass(agentId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetSlowingRadius(agentId As Integer, radius As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetWanderRadius(agentId As Integer, radius As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetWanderDistance(agentId As Integer, distance As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetWanderJitter(agentId As Integer, jitter As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_GetVelocity(agentId As Integer, ByRef vx As Single, ByRef vy As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetVelocity(agentId As Integer, vx As Single, vy As Single)
    End Sub

    ' Target
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetTarget(agentId As Integer, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetTargetEntity(agentId As Integer, targetEntity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_ClearTarget(agentId As Integer)
    End Sub

    ' Behaviors
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_EnableBehavior(agentId As Integer, behavior As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Steer_IsBehaviorEnabled(agentId As Integer, behavior As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetBehaviorWeight(agentId As Integer, behavior As Integer, weight As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Steer_GetBehaviorWeight(agentId As Integer, behavior As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetTargetPosition(agentId As Integer, x As Single, y As Single)
    End Sub

    ' Path following
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetPath(agentId As Integer, pathId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_ClearPath(agentId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetPathOffset(agentId As Integer, offset As Single)
    End Sub

    ''' <summary>Stored only: the engine has no flocking or obstacle avoidance behaviour yet</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetNeighborRadius(agentId As Integer, radius As Single)
    End Sub

    ''' <summary>Stored only: the engine has no flocking or obstacle avoidance behaviour yet</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetSeparationRadius(agentId As Integer, radius As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Steer_GetCurrentWaypoint(agentId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Steer_HasReachedTarget(agentId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Steer_HasReachedPathEnd(agentId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_ResetPath(agentId As Integer)
    End Sub

    ' Agent update
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_Update(agentId As Integer, dt As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_UpdateAll(dt As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_GetSteeringForce(agentId As Integer, ByRef outX As Single, ByRef outY As Single)
    End Sub

    ' Obstacle avoidance
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetAvoidanceRadius(agentId As Integer, radius As Single)
    End Sub

    ''' <summary>Stored only: the engine has no flocking or obstacle avoidance behaviour yet</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetAvoidanceForce(agentId As Integer, force As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_AddObstacle(x As Single, y As Single, radius As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_ClearObstacles()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Steer_GetObstacleCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_DestroyAllAgents()
    End Sub

    ' Debug visualization
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_NavGrid_DrawDebug(gridId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_NavGrid_DestroyAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Path_DrawDebug(pathId As Integer, r As Byte, g As Byte, b As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Path_DestroyAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_DrawDebug(agentId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Steer_SetDebugEnabled(agentId As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    ' Global AI management
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AI_DestroyAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AI_GetAgentCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AI_GetPathCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AI_GetGridCount() As Integer
    End Function
#End Region

#Region "Dialogue System"
    ' ========================================================================
    ' DIALOGUE SYSTEM - Branching conversations and dialogue trees
    ' ========================================================================

    ' Dialogue Callbacks
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub DialogueCallback(dialogueId As Integer, nodeId As Integer, userData As IntPtr)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub DialogueChoiceCallback(dialogueId As Integer, nodeId As Integer, choiceIndex As Integer, userData As IntPtr)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Function DialogueConditionCallback(dialogueId As Integer, condition As String, userData As IntPtr) As <MarshalAs(UnmanagedType.I1)> Boolean

    ' ---- Dialogue Creation and Management ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Dialogue_Create(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_Destroy(dialogueId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Dialogue_GetByName(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_IsValid(dialogueId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_Clear(dialogueId As Integer)
    End Sub

    ' ---- Node Creation ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Dialogue_AddNode(dialogueId As Integer, nodeTag As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_RemoveNode(dialogueId As Integer, nodeId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Dialogue_GetNodeByTag(dialogueId As Integer, tag As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetNodeCount(dialogueId As Integer) As Integer
    End Function

    ' ---- Node Content ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Dialogue_SetNodeSpeaker(dialogueId As Integer, nodeId As Integer, speaker As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetNodeSpeaker(dialogueId As Integer, nodeId As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Dialogue_SetNodeText(dialogueId As Integer, nodeId As Integer, text As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetNodeText(dialogueId As Integer, nodeId As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_SetNodePortrait(dialogueId As Integer, nodeId As Integer, textureHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetNodePortrait(dialogueId As Integer, nodeId As Integer) As Integer
    End Function

    ' ---- Node Connections ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_SetNextNode(dialogueId As Integer, nodeId As Integer, nextNodeId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetNextNode(dialogueId As Integer, nodeId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_SetStartNode(dialogueId As Integer, nodeId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetStartNode(dialogueId As Integer) As Integer
    End Function

    ' ---- Choices ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Dialogue_AddChoice(dialogueId As Integer, nodeId As Integer, choiceText As String, targetNodeId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_RemoveChoice(dialogueId As Integer, nodeId As Integer, choiceIndex As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetChoiceCount(dialogueId As Integer, nodeId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetChoiceText(dialogueId As Integer, nodeId As Integer, choiceIndex As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetChoiceTarget(dialogueId As Integer, nodeId As Integer, choiceIndex As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Dialogue_SetChoiceCondition(dialogueId As Integer, nodeId As Integer, choiceIndex As Integer, condition As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetChoiceCondition(dialogueId As Integer, nodeId As Integer, choiceIndex As Integer) As IntPtr
    End Function

    ' ---- Conditional Nodes ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Dialogue_SetNodeCondition(dialogueId As Integer, nodeId As Integer, condition As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetNodeCondition(dialogueId As Integer, nodeId As Integer) As IntPtr
    End Function

    ' ---- Node Events ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Dialogue_SetNodeEvent(dialogueId As Integer, nodeId As Integer, eventName As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetNodeEvent(dialogueId As Integer, nodeId As Integer) As IntPtr
    End Function

    ' ---- Variables ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Dialogue_SetVarInt(varName As String, value As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Dialogue_GetVarInt(varName As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Dialogue_SetVarFloat(varName As String, value As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Dialogue_GetVarFloat(varName As String) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Dialogue_SetVarBool(varName As String, <MarshalAs(UnmanagedType.I1)> value As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Dialogue_GetVarBool(varName As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Dialogue_SetVarString(varName As String, value As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Dialogue_GetVarString(varName As String) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Dialogue_ClearVar(varName As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_ClearAllVars()
    End Sub

    ' ---- Playback ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_Start(dialogueId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_StartAtNode(dialogueId As Integer, nodeId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_Stop()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_IsActive() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetActiveDialogue() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetCurrentNode() As Integer
    End Function

    ' ---- Advance Dialogue ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_Continue() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_SelectChoice(choiceIndex As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Current Node Queries ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetCurrentSpeaker() As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetCurrentText() As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetCurrentPortrait() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetCurrentChoiceCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetCurrentChoiceText(choiceIndex As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_IsCurrentChoiceAvailable(choiceIndex As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Typewriter Effect ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_SetTypewriterEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_IsTypewriterEnabled() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_SetTypewriterSpeed(charsPerSecond As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetTypewriterSpeed() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_SkipTypewriter()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_IsTypewriterComplete() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetVisibleText() As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetVisibleCharCount() As Integer
    End Function

    ' ---- Callbacks ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_SetOnStartCallback(callback As DialogueCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_SetOnEndCallback(callback As DialogueCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_SetOnNodeEnterCallback(callback As DialogueCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_SetOnNodeExitCallback(callback As DialogueCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_SetOnChoiceCallback(callback As DialogueChoiceCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_SetConditionHandler(callback As DialogueConditionCallback, userData As IntPtr)
    End Sub

    ' ---- Update ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_Update(dt As Single)
    End Sub

    ' ---- Speaker Management ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Dialogue_RegisterSpeaker(speakerId As String, displayName As String, defaultPortrait As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Dialogue_UnregisterSpeaker(speakerId As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Dialogue_GetSpeakerDisplayName(speakerId As String) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Dialogue_GetSpeakerPortrait(speakerId As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Dialogue_SetSpeakerPortrait(speakerId As String, textureHandle As Integer)
    End Sub

    ' ---- History ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_SetHistoryEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_IsHistoryEnabled() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetHistoryCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetHistorySpeaker(index As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetHistoryText(index As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_ClearHistory()
    End Sub

    ' ---- Save/Load ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Dialogue_SaveToFile(dialogueId As Integer, filename As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Dialogue_LoadFromFile(filename As String) As Integer
    End Function

    ' ---- Global Management ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Dialogue_DestroyAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Dialogue_GetCount() As Integer
    End Function
#End Region

#Region "Inventory System"
    ' ========================================================================
    ' INVENTORY SYSTEM
    ' ========================================================================

    ' Enums
    Public Enum ItemRarity
        Common = 0
        Uncommon = 1
        Rare = 2
        Epic = 3
        Legendary = 4
    End Enum

    Public Enum EquipSlot
        None = 0
        Head = 1
        Chest = 2
        Legs = 3
        Feet = 4
        Hands = 5
        MainHand = 6
        OffHand = 7
        Accessory1 = 8
        Accessory2 = 9
    End Enum

    ' Callbacks
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub InventoryCallback(inventoryId As Integer, slotIndex As Integer, itemId As Integer, userData As IntPtr)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub ItemUseCallback(inventoryId As Integer, slotIndex As Integer, itemId As Integer, quantity As Integer, userData As IntPtr)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Function ItemDropCallback(inventoryId As Integer, slotIndex As Integer, itemId As Integer, quantity As Integer, userData As IntPtr) As <MarshalAs(UnmanagedType.I1)> Boolean

    ' ---- Item Definition API ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Item_Define(name As String, description As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Item_SetIcon(itemDefId As Integer, textureHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Item_GetIcon(itemDefId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Item_SetIconRect(itemDefId As Integer, x As Single, y As Single, w As Single, h As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Item_SetStackable(itemId As Integer, <MarshalAs(UnmanagedType.I1)> stackable As Boolean, maxStack As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Item_SetCategory(itemId As Integer, category As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Item_GetCategory(itemDefId As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Item_SetRarity(itemId As Integer, rarity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Item_SetEquipSlot(itemId As Integer, slot As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Item_SetStatFloat(itemId As Integer, statName As String, value As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Item_SetStatInt(itemId As Integer, statName As String, value As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Item_GetStatFloat(itemId As Integer, statName As String) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Item_GetStatInt(itemId As Integer, statName As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Item_SetValue(itemId As Integer, value As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Item_SetWeight(itemId As Integer, weight As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Item_SetConsumable(itemId As Integer, <MarshalAs(UnmanagedType.I1)> consumable As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Item_SetUsable(itemId As Integer, <MarshalAs(UnmanagedType.I1)> usable As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Item_IsUsable(itemDefId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Item_GetName(itemId As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Item_SetDisplayName(itemDefId As Integer, displayName As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Item_GetDisplayName(itemDefId As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Item_SetDescription(itemDefId As Integer, description As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Item_GetDescription(itemId As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Item_GetRarity(itemId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Item_GetEquipSlot(itemId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Item_GetValue(itemId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Item_GetWeight(itemId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Item_IsStackable(itemId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Item_SetMaxStack(itemDefId As Integer, maxStack As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Item_GetMaxStack(itemId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Item_IsConsumable(itemId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Item_Undefine(itemId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Item_GetDefByName(itemName As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Item_IsDefValid(itemDefId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Item_UndefineAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Item_GetDefCount() As Integer
    End Function

    ' ---- Inventory API ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Inventory_Create(name As String, capacity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Inventory_Destroy(inventoryId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Inventory_GetByName(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_IsValid(inventoryId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Inventory_SetSlotCount(inventoryId As Integer, slotCount As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_GetSlotCount(inventoryId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_GetCapacity(inventoryId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Inventory_SetMaxWeight(inventoryId As Integer, maxWeight As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_GetMaxWeight(inventoryId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_GetCurrentWeight(inventoryId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_IsWeightLimited(inventoryId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Stored only: AddItem always stacks items defined as stackable</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Inventory_SetAutoStack(inventoryId As Integer, <MarshalAs(UnmanagedType.I1)> autoStack As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_GetAutoStack(inventoryId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_AddItem(inventoryId As Integer, itemDefId As Integer, quantity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_AddItemToSlot(inventoryId As Integer, slotIndex As Integer, itemDefId As Integer, quantity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_AddItemGetRemaining(inventoryId As Integer, itemDefId As Integer, quantity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_RemoveItem(inventoryId As Integer, itemDefId As Integer, quantity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_RemoveItemFromSlot(inventoryId As Integer, slotIndex As Integer, quantity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_RemoveFromSlot(inventoryId As Integer, slotIndex As Integer, quantity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Inventory_ClearSlot(inventoryId As Integer, slotIndex As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_SwapSlots(inventoryId As Integer, slotA As Integer, slotB As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_TransferItem(fromInvId As Integer, fromSlot As Integer, toInvId As Integer, toSlot As Integer, quantity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_SplitStack(inventoryId As Integer, slotIndex As Integer, quantity As Integer, targetSlot As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_MoveItem(inventoryId As Integer, fromSlot As Integer, toSlot As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_GetSlotItem(inventoryId As Integer, slotIndex As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_GetQuantityAt(inventoryId As Integer, slotIndex As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_GetSlotQuantity(inventoryId As Integer, slotIndex As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_IsSlotEmpty(inventoryId As Integer, slotIndex As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_CountItem(inventoryId As Integer, itemId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_HasItem(inventoryId As Integer, itemDefId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_FindItem(inventoryId As Integer, itemId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Inventory_FindItemByCategory(inventoryId As Integer, category As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_GetEmptySlotCount(inventoryId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_GetUsedSlotCount(inventoryId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_IsFull(inventoryId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_GetFirstEmptySlot(inventoryId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Inventory_Sort(inventoryId As Integer, sortMode As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Inventory_SortByRarity(inventoryId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Inventory_Compact(inventoryId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Inventory_Clear(inventoryId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_GetItemAt(inventoryId As Integer, slotIndex As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_UseItem(inventoryId As Integer, slotIndex As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Inventory_SetUseCallback(inventoryId As Integer, callback As ItemUseCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Inventory_SetOnAddCallback(inventoryId As Integer, callback As InventoryCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Inventory_SetOnRemoveCallback(inventoryId As Integer, callback As InventoryCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Inventory_SetOnChangeCallback(inventoryId As Integer, callback As InventoryCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Inventory_SetDropCallback(inventoryId As Integer, callback As ItemDropCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_DropItem(inventoryId As Integer, slotIndex As Integer, quantity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>NOT IMPLEMENTED in the engine yet: returns True but saves nothing</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Inventory_SaveToSlot(inventoryId As Integer, saveSlot As Integer, key As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>NOT IMPLEMENTED in the engine yet: returns True but loads nothing</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Inventory_LoadFromSlot(inventoryId As Integer, saveSlot As Integer, key As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Inventory_DestroyAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Inventory_GetCount() As Integer
    End Function

    ' ---- Equipment API ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Equipment_Create(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Equipment_Destroy(equipmentId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Equipment_GetByName(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Equipment_IsValid(equipId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Equipment_Equip(equipId As Integer, itemDefId As Integer, slot As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Equipment_Unequip(equipmentId As Integer, slot As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Equipment_EquipFromInventory(equipId As Integer, inventoryId As Integer, invSlot As Integer, equipSlot As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Equipment_UnequipToInventory(equipmentId As Integer, slot As Integer, inventoryId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Equipment_UnequipAll(equipId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Equipment_GetItemAt(equipId As Integer, slot As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Equipment_IsSlotEmpty(equipId As Integer, slot As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Equipment_CanEquip(equipId As Integer, itemDefId As Integer, slot As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Equipment_GetTotalStatInt(equipId As Integer, statName As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Equipment_GetTotalStatFloat(equipId As Integer, statName As String) As Single
    End Function

    ''' <summary>NOT IMPLEMENTED in the engine yet: returns True but saves nothing</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Equipment_SaveToSlot(equipId As Integer, saveSlot As Integer, key As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>NOT IMPLEMENTED in the engine yet: returns True but loads nothing</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Equipment_LoadFromSlot(equipId As Integer, saveSlot As Integer, key As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Equipment_DestroyAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Equipment_GetCount() As Integer
    End Function

    ' ---- Loot Table API ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LootTable_Create(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_LootTable_Destroy(tableId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LootTable_GetByName(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_LootTable_AddEntry(tableId As Integer, itemDefId As Integer, weight As Single, minQty As Integer, maxQty As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_LootTable_RemoveEntry(tableId As Integer, itemDefId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_LootTable_ClearEntries(tableId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LootTable_Roll(tableId As Integer, ByRef outQuantity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_LootTable_RollMultiple(tableId As Integer, rolls As Integer, <Out> outItems As Integer(), <Out> outQuantities As Integer(), bufferSize As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_LootTable_DestroyAll()
    End Sub
#End Region

#Region "Quest System"
    ' Quest States
    Public Const QUEST_STATE_NOT_STARTED As Integer = 0
    Public Const QUEST_STATE_IN_PROGRESS As Integer = 1
    Public Const QUEST_STATE_COMPLETED As Integer = 2
    Public Const QUEST_STATE_FAILED As Integer = 3

    ' Objective Types
    Public Const OBJECTIVE_TYPE_CUSTOM As Integer = 0
    Public Const OBJECTIVE_TYPE_KILL As Integer = 1
    Public Const OBJECTIVE_TYPE_COLLECT As Integer = 2
    Public Const OBJECTIVE_TYPE_TALK As Integer = 3
    Public Const OBJECTIVE_TYPE_REACH As Integer = 4
    Public Const OBJECTIVE_TYPE_INTERACT As Integer = 5
    Public Const OBJECTIVE_TYPE_ESCORT As Integer = 6
    Public Const OBJECTIVE_TYPE_DEFEND As Integer = 7
    Public Const OBJECTIVE_TYPE_EXPLORE As Integer = 8

    ' Callback delegates
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub QuestStateCallback(questId As Integer, newState As Integer)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub ObjectiveUpdateCallback(questId As Integer, objectiveIndex As Integer, currentProgress As Integer, requiredProgress As Integer)

    ' ---- Quest Definition ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Quest_Define(questId As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Quest_SetName(questHandle As Integer, name As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Quest_SetDescription(questHandle As Integer, description As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Quest_SetCategory(questHandle As Integer, category As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_SetLevel(questHandle As Integer, level As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_SetRepeatable(questHandle As Integer, <MarshalAs(UnmanagedType.I1)> repeatable As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_SetAutoComplete(questHandle As Integer, <MarshalAs(UnmanagedType.I1)> autoComplete As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_SetHidden(questHandle As Integer, <MarshalAs(UnmanagedType.I1)> hidden As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_SetTimeLimit(questHandle As Integer, seconds As Single)
    End Sub

    ' ---- Quest Prerequisites ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Quest_AddPrerequisite(questHandle As Integer, requiredQuestId As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_SetMinLevel(questHandle As Integer, minLevel As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_CheckPrerequisites(questHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Objectives ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Quest_AddObjective(questHandle As Integer, objectiveType As Integer, description As String, requiredCount As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Quest_SetObjectiveTarget(questHandle As Integer, objectiveIndex As Integer, targetId As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_SetObjectiveLocation(questHandle As Integer, objectiveIndex As Integer, x As Single, y As Single, radius As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_SetObjectiveOptional(questHandle As Integer, objectiveIndex As Integer, <MarshalAs(UnmanagedType.I1)> optional_ As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_SetObjectiveHidden(questHandle As Integer, objectiveIndex As Integer, <MarshalAs(UnmanagedType.I1)> hidden As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetObjectiveCount(questHandle As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetObjectiveDescription(questHandle As Integer, objectiveIndex As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetObjectiveType(questHandle As Integer, objectiveIndex As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetObjectiveProgress(questHandle As Integer, objectiveIndex As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetObjectiveRequired(questHandle As Integer, objectiveIndex As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_IsObjectiveComplete(questHandle As Integer, objectiveIndex As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Rewards ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_AddRewardItem(questHandle As Integer, itemDefId As Integer, quantity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_SetRewardExperience(questHandle As Integer, experience As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_SetRewardCurrency(questHandle As Integer, currencyType As Integer, amount As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Quest_AddRewardUnlock(questHandle As Integer, unlockId As String)
    End Sub

    ' ---- Quest State Management ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_Start(questHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_Complete(questHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_Fail(questHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_Abandon(questHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_Reset(questHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetState(questHandle As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_IsActive(questHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_IsCompleted(questHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_CanStart(questHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Progress Tracking ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_SetObjectiveProgress(questHandle As Integer, objectiveIndex As Integer, progress As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_AddObjectiveProgress(questHandle As Integer, objectiveIndex As Integer, amount As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetCompletionPercent(questHandle As Integer) As Single
    End Function

    ' ---- Auto-Progress Reporting ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Quest_ReportKill(targetType As String, count As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_ReportCollect(itemDefId As Integer, count As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Quest_ReportTalk(npcId As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_ReportLocation(x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Quest_ReportInteract(objectId As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Quest_ReportCustom(eventType As String, eventData As String)
    End Sub

    ' ---- Quest Queries ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Quest_GetByStringId(questId As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetName(questHandle As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetDescription(questHandle As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetCategory(questHandle As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetStringId(questHandle As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetLevel(questHandle As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetTimeRemaining(questHandle As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetTimeElapsed(questHandle As Integer) As Single
    End Function

    ' ---- Active Quest List ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetActiveCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetActiveAt(index As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetCompletedCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetCompletedAt(index As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetAvailableCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetAvailableAt(index As Integer) As Integer
    End Function

    ' ---- Quest Tracking (HUD) ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_SetTracked(questHandle As Integer, <MarshalAs(UnmanagedType.I1)> tracked As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_IsTracked(questHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetTrackedCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetTrackedAt(index As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_SetMaxTracked(maxTracked As Integer)
    End Sub

    ' ---- Callbacks ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_SetOnStateChange(callback As QuestStateCallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_SetOnObjectiveUpdate(callback As ObjectiveUpdateCallback)
    End Sub

    ' ---- Quest Chains ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_QuestChain_Create(chainId As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_QuestChain_AddQuest(chainHandle As Integer, questHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_QuestChain_GetCurrentQuest(chainHandle As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_QuestChain_GetProgress(chainHandle As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_QuestChain_GetLength(chainHandle As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_QuestChain_IsComplete(chainHandle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Save/Load ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Quest_SaveProgress(saveSlot As Integer, key As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Quest_LoadProgress(saveSlot As Integer, key As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Global Management ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_Update(deltaTime As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_UndefineAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Quest_ResetAllProgress()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Quest_GetDefinedCount() As Integer
    End Function

    ' ---- Helper Functions ----
    Public Function GetQuestName(questHandle As Integer) As String
        Dim ptr As IntPtr = Framework_Quest_GetName(questHandle)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function

    Public Function GetQuestDescription(questHandle As Integer) As String
        Dim ptr As IntPtr = Framework_Quest_GetDescription(questHandle)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function

    Public Function GetQuestCategory(questHandle As Integer) As String
        Dim ptr As IntPtr = Framework_Quest_GetCategory(questHandle)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function

    Public Function GetQuestStringId(questHandle As Integer) As String
        Dim ptr As IntPtr = Framework_Quest_GetStringId(questHandle)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function

    Public Function GetObjectiveDescription(questHandle As Integer, objectiveIndex As Integer) As String
        Dim ptr As IntPtr = Framework_Quest_GetObjectiveDescription(questHandle, objectiveIndex)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function
#End Region

#Region "2D Lighting System"
    ' Light Types
    Public Const LIGHT_TYPE_POINT As Integer = 0
    Public Const LIGHT_TYPE_SPOT As Integer = 1
    Public Const LIGHT_TYPE_DIRECTIONAL As Integer = 2

    ' Shadow Quality
    Public Const SHADOW_QUALITY_NONE As Integer = 0
    Public Const SHADOW_QUALITY_HARD As Integer = 1
    Public Const SHADOW_QUALITY_SOFT As Integer = 2

    ' Blend Modes
    Public Const LIGHT_BLEND_ADDITIVE As Integer = 0
    Public Const LIGHT_BLEND_MULTIPLY As Integer = 1

    ' ---- Lighting System Control ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_Initialize(width As Integer, height As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_Shutdown()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_SetEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Lighting_IsEnabled() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_SetResolution(width As Integer, height As Integer)
    End Sub

    ' ---- Ambient Light ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_SetAmbientColor(r As Byte, g As Byte, b As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_SetAmbientIntensity(intensity As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Lighting_GetAmbientIntensity() As Single
    End Function

    ' ---- Point Lights ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Light_CreatePoint(x As Single, y As Single, radius As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Light_Destroy(lightId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Light_SetPosition(lightId As Integer, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Light_GetPosition(lightId As Integer, ByRef x As Single, ByRef y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Light_SetColor(lightId As Integer, r As Byte, g As Byte, b As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Light_SetIntensity(lightId As Integer, intensity As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Light_GetIntensity(lightId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Light_SetRadius(lightId As Integer, radius As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Light_GetRadius(lightId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Light_SetEnabled(lightId As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Light_IsEnabled(lightId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Spot Lights ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Light_CreateSpot(x As Single, y As Single, radius As Single, angle As Single, coneAngle As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Light_SetDirection(lightId As Integer, angle As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Light_GetDirection(lightId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Light_SetConeAngle(lightId As Integer, angle As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Light_GetConeAngle(lightId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Light_SetSoftEdge(lightId As Integer, softness As Single)
    End Sub

    ' ---- Directional Light (Global) ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_SetDirectionalAngle(angle As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_SetDirectionalColor(r As Byte, g As Byte, b As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_SetDirectionalIntensity(intensity As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_SetDirectionalEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    ' ---- Light Properties ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Light_SetFalloff(lightId As Integer, falloff As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Light_GetFalloff(lightId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Light_SetFlicker(lightId As Integer, amount As Single, speed As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Light_SetPulse(lightId As Integer, minIntensity As Single, maxIntensity As Single, speed As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Light_SetLayer(lightId As Integer, layer As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Light_GetLayer(lightId As Integer) As Integer
    End Function

    ' ---- Light Attachment ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Light_AttachToEntity(lightId As Integer, entityId As Integer, offsetX As Single, offsetY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Light_Detach(lightId As Integer)
    End Sub

    ' ---- Shadow Occluders ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shadow_CreateBox(x As Single, y As Single, width As Single, height As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shadow_CreateCircle(x As Single, y As Single, radius As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shadow_CreatePolygon(points As Single(), pointCount As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shadow_Destroy(occluderId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shadow_SetPosition(occluderId As Integer, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shadow_SetRotation(occluderId As Integer, angle As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shadow_SetEnabled(occluderId As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shadow_AttachToEntity(occluderId As Integer, entityId As Integer, offsetX As Single, offsetY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shadow_Detach(occluderId As Integer)
    End Sub

    ' ---- Shadow Settings ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_SetShadowQuality(quality As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Lighting_GetShadowQuality() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_SetShadowBlur(blur As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_SetShadowColor(r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ' ---- Day/Night Cycle ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_SetTimeOfDay(time As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Lighting_GetTimeOfDay() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_SetDayNightSpeed(speed As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_SetDayNightEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_SetSunriseTime(hour As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_SetSunsetTime(hour As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_SetDayAmbient(r As Byte, g As Byte, b As Byte, intensity As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_SetNightAmbient(r As Byte, g As Byte, b As Byte, intensity As Single)
    End Sub

    ' ---- Rendering ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_BeginLightPass()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_EndLightPass()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_RenderToScreen()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Lighting_Update(deltaTime As Single)
    End Sub

    ' ---- Light Queries ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Light_GetCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Light_GetAt(index As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Light_GetType(lightId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Light_GetBrightnessAt(x As Single, y As Single) As Single
    End Function

    ' ---- Global Management ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Light_DestroyAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shadow_DestroyAll()
    End Sub
#End Region

#Region "Screen Effects System"
    ' Effect Types
    Public Const EFFECT_VIGNETTE As Integer = 0
    Public Const EFFECT_BLUR As Integer = 1
    Public Const EFFECT_CHROMATIC As Integer = 2
    Public Const EFFECT_PIXELATE As Integer = 3
    Public Const EFFECT_SCANLINES As Integer = 4
    Public Const EFFECT_CRT As Integer = 5
    Public Const EFFECT_GRAYSCALE As Integer = 6
    Public Const EFFECT_SEPIA As Integer = 7
    Public Const EFFECT_INVERT As Integer = 8
    Public Const EFFECT_TINT As Integer = 9
    Public Const EFFECT_BRIGHTNESS As Integer = 10
    Public Const EFFECT_CONTRAST As Integer = 11
    Public Const EFFECT_SATURATION As Integer = 12
    Public Const EFFECT_FILMGRAIN As Integer = 13

    ' ---- System Control ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_Initialize(width As Integer, height As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_Shutdown()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Effects_IsEnabled() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetResolution(width As Integer, height As Integer)
    End Sub

    ' ---- Vignette Effect ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetVignetteEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetVignetteIntensity(intensity As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetVignetteRadius(radius As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetVignetteSoftness(softness As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetVignetteColor(r As Byte, g As Byte, b As Byte)
    End Sub

    ' ---- Blur Effect ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetBlurEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetBlurAmount(amount As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetBlurIterations(iterations As Integer)
    End Sub

    ' ---- Chromatic Aberration ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetChromaticEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetChromaticOffset(offset As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetChromaticAngle(angle As Single)
    End Sub

    ' ---- Pixelate Effect ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetPixelateEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetPixelateSize(pixelSize As Integer)
    End Sub

    ' ---- Scanlines Effect ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetScanlinesEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetScanlinesIntensity(intensity As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetScanlinesCount(count As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetScanlinesSpeed(speed As Single)
    End Sub

    ' ---- CRT Effect ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetCRTEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetCRTCurvature(curvature As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetCRTVignetteIntensity(intensity As Single)
    End Sub

    ' ---- Color Effects ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetGrayscaleEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetGrayscaleAmount(amount As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetSepiaEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetSepiaAmount(amount As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetInvertEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetInvertAmount(amount As Single)
    End Sub

    ' ---- Color Grading ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetTintEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetTintColor(r As Byte, g As Byte, b As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetTintAmount(amount As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetBrightness(brightness As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetContrast(contrast As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetSaturation(saturation As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetGamma(gamma As Single)
    End Sub

    ' ---- Film Grain / Noise ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetFilmGrainEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetFilmGrainIntensity(intensity As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetFilmGrainSpeed(speed As Single)
    End Sub

    ' ---- Screen Flash ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_Flash(r As Byte, g As Byte, b As Byte, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_FlashWhite(duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_FlashDamage(duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Effects_IsFlashing() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Screen Fade ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_FadeIn(duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_FadeOut(duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_FadeToColor(r As Byte, g As Byte, b As Byte, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_SetFadeColor(r As Byte, g As Byte, b As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Effects_GetFadeAmount() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Effects_IsFading() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Screen Shake ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_Shake(intensity As Single, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_ShakeDecay(intensity As Single, duration As Single, decay As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_StopShake()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Effects_IsShaking() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_GetShakeOffset(ByRef x As Single, ByRef y As Single)
    End Sub

    ' ---- Rendering ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_BeginCapture()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_EndCapture()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_Apply()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_DrawOverlays(screenWidth As Integer, screenHeight As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_Update(deltaTime As Single)
    End Sub

    ' ---- Presets ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_ApplyPresetRetro()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_ApplyPresetDream()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_ApplyPresetHorror()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_ApplyPresetNoir()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Effects_ResetAll()
    End Sub
#End Region

#Region "Localization System"
    ' ---- System Control ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Locale_Initialize()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Locale_Shutdown()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Locale_LoadLanguage(languageCode As String, filePath As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Locale_SetLanguage(languageCode As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Locale_GetCurrentLanguage() As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Locale_GetLanguageCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Locale_GetLanguageAt(index As Integer) As IntPtr
    End Function

    ' ---- String Retrieval ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Locale_GetString(key As String) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Locale_GetStringDefault(key As String, defaultValue As String) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Locale_Format(key As String, arg1 As String) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Locale_Format2(key As String, arg1 As String, arg2 As String) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Locale_Format3(key As String, arg1 As String, arg2 As String, arg3 As String) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Locale_HasString(key As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- String Table Management ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Locale_SetString(key As String, value As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Locale_RemoveString(key As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Locale_GetStringCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Locale_ClearStrings()
    End Sub

    ' ---- File Operations ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Locale_SaveLanguage(languageCode As String, filePath As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Locale_ReloadCurrent() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Callbacks ----
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub LocaleChangedCallback(newLanguage As IntPtr)

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Locale_SetOnLanguageChanged(callback As LocaleChangedCallback)
    End Sub
#End Region

#Region "Achievement System"
    ' Achievement State Constants
    Public Const ACHIEVEMENT_LOCKED As Integer = 0
    Public Const ACHIEVEMENT_UNLOCKED As Integer = 1
    Public Const ACHIEVEMENT_HIDDEN As Integer = 2

    ' ---- Achievement Definition ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Achievement_Create(id As String, name As String, description As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Achievement_SetIcon(achievementId As Integer, textureHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Achievement_SetHidden(achievementId As Integer, <MarshalAs(UnmanagedType.I1)> hidden As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Achievement_SetPoints(achievementId As Integer, points As Integer)
    End Sub

    ' ---- Progress Achievements ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Achievement_SetProgressTarget(achievementId As Integer, target As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Achievement_SetProgress(achievementId As Integer, progress As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Achievement_AddProgress(achievementId As Integer, amount As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Achievement_GetProgress(achievementId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Achievement_GetProgressTarget(achievementId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Achievement_GetProgressPercent(achievementId As Integer) As Single
    End Function

    ' ---- Unlock/Lock ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Achievement_Unlock(achievementId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Achievement_Lock(achievementId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Achievement_IsUnlocked(achievementId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Achievement_GetState(achievementId As Integer) As Integer
    End Function

    ' ---- Queries ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Achievement_GetByName(id As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Achievement_GetName(achievementId As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Achievement_GetDescription(achievementId As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Achievement_GetPoints(achievementId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Achievement_GetCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Achievement_GetUnlockedCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Achievement_GetTotalPoints() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Achievement_GetEarnedPoints() As Integer
    End Function

    ' ---- Notifications ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Achievement_SetNotificationsEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Achievement_SetNotificationDuration(seconds As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Achievement_SetNotificationPosition(x As Integer, y As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Achievement_Update(deltaTime As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Achievement_DrawNotifications()
    End Sub

    ' ---- Persistence ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Achievement_Save(filePath As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Achievement_Load(filePath As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Achievement_ResetAll()
    End Sub

    ' ---- Callbacks ----
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub AchievementUnlockedCallback(achievementId As Integer, name As IntPtr)

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Achievement_SetOnUnlocked(callback As AchievementUnlockedCallback)
    End Sub
#End Region

#Region "Cutscene System"
    ' Command Types
    Public Const CUTSCENE_CMD_WAIT As Integer = 0
    Public Const CUTSCENE_CMD_DIALOGUE As Integer = 1
    Public Const CUTSCENE_CMD_MOVE_ACTOR As Integer = 2
    Public Const CUTSCENE_CMD_FADE_IN As Integer = 3
    Public Const CUTSCENE_CMD_FADE_OUT As Integer = 4
    Public Const CUTSCENE_CMD_PLAY_SOUND As Integer = 5
    Public Const CUTSCENE_CMD_PLAY_MUSIC As Integer = 6
    Public Const CUTSCENE_CMD_STOP_MUSIC As Integer = 7
    Public Const CUTSCENE_CMD_CAMERA_PAN As Integer = 8
    Public Const CUTSCENE_CMD_CAMERA_ZOOM As Integer = 9
    Public Const CUTSCENE_CMD_SHAKE As Integer = 10
    Public Const CUTSCENE_CMD_SET_VISIBLE As Integer = 11
    Public Const CUTSCENE_CMD_ANIMATE As Integer = 12
    Public Const CUTSCENE_CMD_CALLBACK As Integer = 13

    ' Cutscene State
    Public Const CUTSCENE_STATE_IDLE As Integer = 0
    Public Const CUTSCENE_STATE_PLAYING As Integer = 1
    Public Const CUTSCENE_STATE_PAUSED As Integer = 2
    Public Const CUTSCENE_STATE_FINISHED As Integer = 3

    ' ---- Cutscene Management ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Cutscene_Create(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_Destroy(cutsceneId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Cutscene_GetByName(name As String) As Integer
    End Function

    ' ---- Adding Commands ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_AddWait(cutsceneId As Integer, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Cutscene_AddDialogue(cutsceneId As Integer, speaker As String, text As String, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_AddMoveActor(cutsceneId As Integer, entityId As Integer, targetX As Single, targetY As Single, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_AddFadeIn(cutsceneId As Integer, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_AddFadeOut(cutsceneId As Integer, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_AddPlaySound(cutsceneId As Integer, soundHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Cutscene_AddPlayMusic(cutsceneId As Integer, musicPath As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_AddStopMusic(cutsceneId As Integer, fadeTime As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_AddCameraPan(cutsceneId As Integer, targetX As Single, targetY As Single, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_AddCameraZoom(cutsceneId As Integer, targetZoom As Single, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_AddShake(cutsceneId As Integer, intensity As Single, duration As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_AddSetVisible(cutsceneId As Integer, entityId As Integer, <MarshalAs(UnmanagedType.I1)> visible As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Cutscene_AddAnimate(cutsceneId As Integer, entityId As Integer, animationName As String)
    End Sub

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub CutsceneCallback()

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_AddCallback(cutsceneId As Integer, callback As CutsceneCallback)
    End Sub

    ' ---- Playback Control ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_Play(cutsceneId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_Pause(cutsceneId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_Resume(cutsceneId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_Stop(cutsceneId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_Skip(cutsceneId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_SetSkippable(cutsceneId As Integer, <MarshalAs(UnmanagedType.I1)> skippable As Boolean)
    End Sub

    ' ---- State Queries ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Cutscene_GetState(cutsceneId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Cutscene_IsPlaying(cutsceneId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Cutscene_IsPaused(cutsceneId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Cutscene_IsFinished(cutsceneId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Cutscene_GetProgress(cutsceneId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Cutscene_GetCurrentCommand(cutsceneId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Cutscene_GetCommandCount(cutsceneId As Integer) As Integer
    End Function

    ' ---- Update & Render ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_Update(deltaTime As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_DrawDialogue()
    End Sub

    ' ---- Dialogue Display Settings ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_SetDialogueFont(fontHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_SetDialogueBox(x As Integer, y As Integer, width As Integer, height As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_SetDialogueColors(bgR As Byte, bgG As Byte, bgB As Byte, bgA As Byte, textR As Byte, textG As Byte, textB As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_SetTypewriterSpeed(charsPerSecond As Single)
    End Sub

    ' ---- Callbacks ----
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub CutsceneFinishedCallback(cutsceneId As Integer)

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cutscene_SetOnFinished(callback As CutsceneFinishedCallback)
    End Sub
#End Region

#Region "Leaderboard System"
    ' Sort Order
    Public Const LEADERBOARD_SORT_DESC As Integer = 0
    Public Const LEADERBOARD_SORT_ASC As Integer = 1

    ' ---- Leaderboard Management ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Leaderboard_Create(name As String, sortOrder As Integer, maxEntries As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Leaderboard_Destroy(leaderboardId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Leaderboard_GetByName(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Leaderboard_Clear(leaderboardId As Integer)
    End Sub

    ' ---- Score Submission ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Leaderboard_SubmitScore(leaderboardId As Integer, playerName As String, score As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Leaderboard_SubmitScoreEx(leaderboardId As Integer, playerName As String, score As Integer, metadata As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Leaderboard_IsHighScore(leaderboardId As Integer, score As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Leaderboard_GetRankForScore(leaderboardId As Integer, score As Integer) As Integer
    End Function

    ' ---- Entry Queries ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Leaderboard_GetEntryCount(leaderboardId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Leaderboard_GetEntryName(leaderboardId As Integer, rank As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Leaderboard_GetEntryScore(leaderboardId As Integer, rank As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Leaderboard_GetEntryMetadata(leaderboardId As Integer, rank As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Leaderboard_GetEntryDate(leaderboardId As Integer, rank As Integer) As IntPtr
    End Function

    ' ---- Player Queries ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Leaderboard_GetPlayerRank(leaderboardId As Integer, playerName As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Leaderboard_GetPlayerBestScore(leaderboardId As Integer, playerName As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Leaderboard_GetPlayerEntryCount(leaderboardId As Integer, playerName As String) As Integer
    End Function

    ' ---- Top Scores ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Leaderboard_GetTopScore(leaderboardId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Leaderboard_GetTopPlayer(leaderboardId As Integer) As IntPtr
    End Function

    ' ---- Persistence ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Leaderboard_Save(leaderboardId As Integer, filePath As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Leaderboard_Load(leaderboardId As Integer, filePath As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Leaderboard_SaveAll(filePath As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Leaderboard_LoadAll(filePath As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Global Management ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Leaderboard_GetCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Leaderboard_DestroyAll()
    End Sub
#End Region

#Region "Sprite Batching System"
    ' ---- Batch Creation/Management ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Batch_Create(maxSprites As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Batch_Destroy(batchId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Batch_Clear(batchId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Batch_IsValid(batchId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Adding Sprites ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Batch_AddSprite(batchId As Integer, textureHandle As Integer, x As Single, y As Single, width As Single, height As Single, srcX As Single, srcY As Single, srcW As Single, srcH As Single, rotation As Single, originX As Single, originY As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Batch_AddSpriteSimple(batchId As Integer, textureHandle As Integer, x As Single, y As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ' ---- Rendering ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Batch_Draw(batchId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Batch_DrawSorted(batchId As Integer)
    End Sub

    ' ---- Statistics ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Batch_GetSpriteCount(batchId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Batch_GetDrawCallCount(batchId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Batch_SetAutoCull(batchId As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Batch_GetAutoCull(batchId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
#End Region

#Region "Texture Atlas System"
    ' ---- Atlas Creation ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Atlas_Create(width As Integer, height As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Atlas_Destroy(atlasId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Atlas_IsValid(atlasId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Adding Sprites ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Atlas_AddImage(atlasId As Integer, imagePath As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Atlas_AddRegion(atlasId As Integer, textureHandle As Integer, srcX As Integer, srcY As Integer, srcW As Integer, srcH As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Atlas_AddRegionNamed(atlasId As Integer, name As String, textureHandle As Integer, srcX As Integer, srcY As Integer, srcW As Integer, srcH As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Atlas_Pack(atlasId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Querying ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Atlas_GetSpriteRect(atlasId As Integer, spriteIndex As Integer, ByRef x As Single, ByRef y As Single, ByRef w As Single, ByRef h As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Atlas_GetSpriteCount(atlasId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Atlas_GetTextureHandle(atlasId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Atlas_GetSpriteByName(atlasId As Integer, name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Atlas_GetSpriteName(atlasId As Integer, spriteIndex As Integer) As IntPtr
    End Function

    ' ---- Drawing ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Atlas_DrawSprite(atlasId As Integer, spriteIndex As Integer, x As Single, y As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Atlas_DrawSpriteEx(atlasId As Integer, spriteIndex As Integer, x As Single, y As Single, rotation As Single, scale As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Atlas_DrawSpritePro(atlasId As Integer, spriteIndex As Integer, destX As Single, destY As Single, destW As Single, destH As Single, originX As Single, originY As Single, rotation As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ' ---- Persistence ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Atlas_LoadFromFile(jsonPath As String, imagePath As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Atlas_SaveToFile(atlasId As Integer, jsonPath As String, imagePath As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Atlas_GetCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Atlas_DestroyAll()
    End Sub
#End Region

#Region "Level Editor System"
    ' ---- Level Management ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Level_Create(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_Destroy(levelId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Level_GetByName(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_IsValid(levelId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_GetName(levelId As Integer) As IntPtr
    End Function

    ' ---- Level Properties ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_SetSize(levelId As Integer, widthTiles As Integer, heightTiles As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_GetSize(levelId As Integer, ByRef widthTiles As Integer, ByRef heightTiles As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_SetTileSize(levelId As Integer, tileWidth As Integer, tileHeight As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_GetTileSize(levelId As Integer, ByRef tileWidth As Integer, ByRef tileHeight As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_SetBackground(levelId As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ' ---- Tile Layers ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Level_AddLayer(levelId As Integer, layerName As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_RemoveLayer(levelId As Integer, layerIndex As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_GetLayerCount(levelId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_GetLayerName(levelId As Integer, layerIndex As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_SetLayerVisible(levelId As Integer, layerIndex As Integer, <MarshalAs(UnmanagedType.I1)> visible As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_GetLayerVisible(levelId As Integer, layerIndex As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Tiles ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_SetTile(levelId As Integer, layerIndex As Integer, x As Integer, y As Integer, tileId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_GetTile(levelId As Integer, layerIndex As Integer, x As Integer, y As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_FillTiles(levelId As Integer, layerIndex As Integer, x As Integer, y As Integer, w As Integer, h As Integer, tileId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_ClearLayer(levelId As Integer, layerIndex As Integer)
    End Sub

    ' ---- Objects ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Level_AddObject(levelId As Integer, objectType As String, x As Single, y As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_RemoveObject(levelId As Integer, objectId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_SetObjectPosition(levelId As Integer, objectId As Integer, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_GetObjectPosition(levelId As Integer, objectId As Integer, ByRef x As Single, ByRef y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_SetObjectRotation(levelId As Integer, objectId As Integer, rotation As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_GetObjectRotation(levelId As Integer, objectId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_SetObjectScale(levelId As Integer, objectId As Integer, scaleX As Single, scaleY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Level_SetObjectProperty(levelId As Integer, objectId As Integer, key As String, value As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Level_GetObjectProperty(levelId As Integer, objectId As Integer, key As String) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_GetObjectCount(levelId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_GetObjectType(levelId As Integer, objectId As Integer) As IntPtr
    End Function

    ' ---- Collisions ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_AddCollisionRect(levelId As Integer, x As Single, y As Single, w As Single, h As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_AddCollisionCircle(levelId As Integer, x As Single, y As Single, radius As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_RemoveCollision(levelId As Integer, collisionId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_ClearCollisions(levelId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_GetCollisionCount(levelId As Integer) As Integer
    End Function

    ' ---- Load/Save ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Level_SaveToFile(levelId As Integer, filePath As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Level_LoadFromFile(filePath As String) As Integer
    End Function

    ' ---- Rendering ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_Draw(levelId As Integer, tilesetHandle As Integer, tilesPerRow As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_DrawLayer(levelId As Integer, layerIndex As Integer, tilesetHandle As Integer, tilesPerRow As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_DrawCollisions(levelId As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_SpawnObjects(levelId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_CreateCollisionBodies(levelId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_GetCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_DestroyAll()
    End Sub

    ' ---- Coordinate conversion ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_WorldToTile(levelId As Integer, worldX As Single, worldY As Single, ByRef tileX As Integer, ByRef tileY As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_TileToWorld(levelId As Integer, tileX As Integer, tileY As Integer, ByRef worldX As Single, ByRef worldY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_TileToWorldCenter(levelId As Integer, tileX As Integer, tileY As Integer, ByRef worldX As Single, ByRef worldY As Single)
    End Sub

    ' ---- Flood fill ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_FloodFill(levelId As Integer, layerIndex As Integer, x As Integer, y As Integer, newTileId As Integer) As Integer
    End Function

    ' ---- Selection/Region operations ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_CopyRegion(levelId As Integer, layerIndex As Integer, x As Integer, y As Integer, w As Integer, h As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_PasteRegion(levelId As Integer, layerIndex As Integer, x As Integer, y As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_ClearSelection()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_GetSelectionSize(ByRef width As Integer, ByRef height As Integer)
    End Sub

    ' ---- Undo/Redo ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_Undo(levelId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_Redo(levelId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_CanUndo(levelId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_CanRedo(levelId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_BeginEdit(levelId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_EndEdit(levelId As Integer)
    End Sub

    ' ---- Tile properties/flags ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_SetTileCollision(levelId As Integer, tileId As Integer, <MarshalAs(UnmanagedType.I1)> solid As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_GetTileCollision(levelId As Integer, tileId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Level_SetTileProperty(levelId As Integer, tileId As Integer, key As String, value As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Level_GetTileProperty(levelId As Integer, tileId As Integer, key As String) As IntPtr
    End Function

    ' ---- Auto-tiling ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_SetAutoTileRules(levelId As Integer, baseTileId As Integer, tileMapping As Integer())
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_PlaceAutoTile(levelId As Integer, layerIndex As Integer, x As Integer, y As Integer, baseTileId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Level_RefreshAutoTiles(levelId As Integer, layerIndex As Integer)
    End Sub

    ' ---- Query helpers ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_IsTileSolid(levelId As Integer, layerIndex As Integer, x As Integer, y As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Level_RaycastTiles(levelId As Integer, layerIndex As Integer, startX As Single, startY As Single, endX As Single, endY As Single, ByRef hitTileX As Integer, ByRef hitTileY As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
#End Region

#Region "Networking System"
    ' ---- Server ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Net_CreateServer(port As Integer, maxClients As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Net_DestroyServer(serverId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Net_ServerIsRunning(serverId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Net_GetClientCount(serverId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Net_DisconnectClient(serverId As Integer, clientId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Net_BroadcastMessage(serverId As Integer, channel As String, data As IntPtr, dataSize As Integer, <MarshalAs(UnmanagedType.I1)> reliable As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Net_SendToClient(serverId As Integer, clientId As Integer, channel As String, data As IntPtr, dataSize As Integer, <MarshalAs(UnmanagedType.I1)> reliable As Boolean)
    End Sub

    ' ---- Client ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Net_CreateClient() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Net_DestroyClient(clientId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Net_Connect(clientId As Integer, host As String, port As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Net_Disconnect(clientId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Net_IsConnected(clientId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Net_SendMessage(clientId As Integer, channel As String, data As IntPtr, dataSize As Integer, <MarshalAs(UnmanagedType.I1)> reliable As Boolean)
    End Sub

    ' ---- Update ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Net_UpdateServer(serverId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Net_UpdateClient(clientId As Integer)
    End Sub

    ' ---- Callbacks ----
    Public Delegate Sub NetConnectCallback(connectionId As Integer, userData As IntPtr)
    Public Delegate Sub NetDisconnectCallback(connectionId As Integer, userData As IntPtr)
    Public Delegate Sub NetMessageCallback(connectionId As Integer, <MarshalAs(UnmanagedType.LPStr)> channel As String, data As IntPtr, dataSize As Integer, userData As IntPtr)

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Net_SetOnClientConnected(serverId As Integer, callback As NetConnectCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Net_SetOnClientDisconnected(serverId As Integer, callback As NetDisconnectCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Net_SetOnServerMessage(serverId As Integer, callback As NetMessageCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Net_SetOnConnected(clientId As Integer, callback As NetConnectCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Net_SetOnDisconnected(clientId As Integer, callback As NetDisconnectCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Net_SetOnMessage(clientId As Integer, callback As NetMessageCallback, userData As IntPtr)
    End Sub

    ' ---- Stats ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Net_GetPing(clientId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Net_GetBytesSent(connectionId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Net_GetBytesReceived(connectionId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Net_GetClientAddress(serverId As Integer, clientId As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Net_GetClientId(serverId As Integer, index As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Net_Shutdown()
    End Sub
#End Region

#Region "Shader System"
    ' ---- Shader Loading ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Shader_Load(vsPath As String, fsPath As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Shader_LoadFromMemory(vsCode As String, fsCode As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shader_Unload(shaderId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shader_IsValid(shaderId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Shader Usage ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shader_Begin(shaderId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shader_End()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shader_GetActive() As Integer
    End Function

    ' ---- Uniform Locations ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Shader_GetUniformLocation(shaderId As Integer, uniformName As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Shader_GetAttributeLocation(shaderId As Integer, attribName As String) As Integer
    End Function

    ' ---- Set Uniforms ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shader_SetInt(shaderId As Integer, loc As Integer, value As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shader_SetFloat(shaderId As Integer, loc As Integer, value As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shader_SetVec2(shaderId As Integer, loc As Integer, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shader_SetVec3(shaderId As Integer, loc As Integer, x As Single, y As Single, z As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shader_SetVec4(shaderId As Integer, loc As Integer, x As Single, y As Single, z As Single, w As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shader_SetMat4(shaderId As Integer, loc As Integer, matrix As Single())
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shader_SetTexture(shaderId As Integer, loc As Integer, textureHandle As Integer)
    End Sub

    ' ---- Set Uniforms by Name ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Shader_SetIntByName(shaderId As Integer, uniformName As String, value As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Shader_SetFloatByName(shaderId As Integer, uniformName As String, value As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Shader_SetVec2ByName(shaderId As Integer, uniformName As String, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Shader_SetVec3ByName(shaderId As Integer, uniformName As String, x As Single, y As Single, z As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Shader_SetVec4ByName(shaderId As Integer, uniformName As String, x As Single, y As Single, z As Single, w As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Shader_SetMat4ByName(shaderId As Integer, uniformName As String, matrix As Single())
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Shader_SetTextureByName(shaderId As Integer, uniformName As String, textureHandle As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shader_SetTime(shaderId As Integer, time As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shader_SetResolution(shaderId As Integer, width As Single, height As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shader_SetMouse(shaderId As Integer, x As Single, y As Single)
    End Sub

    ' ---- Built-in Shaders ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shader_LoadGrayscale() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shader_LoadBlur() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shader_LoadCRT() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shader_LoadOutline() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shader_LoadGlow() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shader_LoadDistortion() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shader_LoadChromatic() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shader_LoadPixelate() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shader_LoadVignette() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shader_LoadBloom() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shader_LoadWave() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shader_LoadSharpen() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shader_LoadFilmGrain() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shader_LoadColorAdjust() As Integer
    End Function

    ' ---- Global ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Shader_GetCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Shader_UnloadAll()
    End Sub
#End Region

#Region "Skeletal Animation System"
    ' ---- Skeleton Management ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Skeleton_Create(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_Destroy(skeletonId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Skeleton_GetByName(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Skeleton_IsValid(skeletonId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Bone Management ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Skeleton_AddBone(skeletonId As Integer, boneName As String, parentBoneId As Integer, x As Single, y As Single, rotation As Single, length As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Skeleton_GetBoneByName(skeletonId As Integer, boneName As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Skeleton_GetBoneCount(skeletonId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Skeleton_GetBoneParent(skeletonId As Integer, boneId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Skeleton_GetBoneName(skeletonId As Integer, boneId As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_SetBonePosition(skeletonId As Integer, boneId As Integer, x As Single, y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_SetBoneRotation(skeletonId As Integer, boneId As Integer, rotation As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_SetBoneScale(skeletonId As Integer, boneId As Integer, scaleX As Single, scaleY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_SetBoneLocalTransform(skeletonId As Integer, boneId As Integer, x As Single, y As Single, rotation As Single, scaleX As Single, scaleY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_GetBonePosition(skeletonId As Integer, boneId As Integer, ByRef x As Single, ByRef y As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Skeleton_GetBoneRotation(skeletonId As Integer, boneId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_GetBoneWorldPosition(skeletonId As Integer, boneId As Integer, ByRef outX As Single, ByRef outY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Skeleton_GetBoneWorldRotation(skeletonId As Integer, boneId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_UpdateWorldTransforms(skeletonId As Integer)
    End Sub

    ' ---- Sprite Attachment ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_AttachSprite(skeletonId As Integer, boneId As Integer, textureHandle As Integer, offsetX As Single, offsetY As Single, width As Single, height As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_AttachSpriteRegion(skeletonId As Integer, boneId As Integer, textureHandle As Integer, srcX As Single, srcY As Single, srcW As Single, srcH As Single, offsetX As Single, offsetY As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_DetachSprite(skeletonId As Integer, boneId As Integer)
    End Sub

    ' ---- Animation Creation ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Skeleton_CreateAnimation(skeletonId As Integer, animName As String, duration As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Skeleton_GetAnimationByName(skeletonId As Integer, animName As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Skeleton_GetAnimationCount(skeletonId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Skeleton_GetAnimationDuration(skeletonId As Integer, animId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_AddKeyframe(skeletonId As Integer, animId As Integer, boneId As Integer, time As Single, x As Single, y As Single, rotation As Single, scaleX As Single, scaleY As Single)
    End Sub

    ' ---- Animation Playback ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_PlayAnimation(skeletonId As Integer, animId As Integer, <MarshalAs(UnmanagedType.I1)> looping As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_StopAnimation(skeletonId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_PauseAnimation(skeletonId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_ResumeAnimation(skeletonId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_SetAnimationTime(skeletonId As Integer, time As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_SetAnimationSpeed(skeletonId As Integer, speed As Single)
    End Sub

    ''' <summary>NOT IMPLEMENTED in the engine yet: the target is recorded but Update never blends to it</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_BlendToAnimation(skeletonId As Integer, animId As Integer, blendTime As Single, <MarshalAs(UnmanagedType.I1)> shouldLoop As Boolean)
    End Sub

    ''' <summary>NOT IMPLEMENTED in the engine yet: has no visible effect</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_SetBlendWeight(skeletonId As Integer, animId As Integer, weight As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Skeleton_GetAnimationTime(skeletonId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Skeleton_IsAnimationPlaying(skeletonId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Skeleton_GetCurrentAnimation(skeletonId As Integer) As Integer
    End Function

    ' ---- Pose ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_SetPose(skeletonId As Integer, animId As Integer, time As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_ResetPose(skeletonId As Integer)
    End Sub

    ' ---- Update and Render ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_Update(skeletonId As Integer, deltaTime As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_Draw(skeletonId As Integer, x As Single, y As Single, scale As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_DrawDebug(skeletonId As Integer, x As Single, y As Single, scale As Single)
    End Sub

    ''' <summary>Saves the name and bones only, not animations or sprites</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Skeleton_SaveToFile(skeletonId As Integer, filePath As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>NOT IMPLEMENTED in the engine yet: does not read the file, returns a new skeleton with no bones</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Skeleton_LoadFromFile(filePath As String) As Integer
    End Function

    ' ---- Global ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Skeleton_GetCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Skeleton_DestroyAll()
    End Sub
#End Region

#Region "Command Console System"
    ' ---- Command Callback Delegate ----
    Public Delegate Sub CmdConsoleCallback(<MarshalAs(UnmanagedType.LPStr)> args As String, userData As IntPtr)

    ' ---- Console Management ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cmd_Init()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cmd_Shutdown()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cmd_Toggle()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cmd_Show()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cmd_Hide()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Cmd_IsVisible() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Command Registration ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Cmd_RegisterCommand(cmdName As String, description As String, callback As CmdConsoleCallback, userData As IntPtr)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Cmd_UnregisterCommand(cmdName As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Cmd_HasCommand(cmdName As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Command Execution ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Cmd_Execute(commandLine As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Cmd_ExecuteFile(filePath As String)
    End Sub

    ' ---- Logging ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Cmd_Log(message As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Cmd_LogInfo(message As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Cmd_LogWarning(message As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Cmd_LogError(message As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Cmd_LogDebug(message As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cmd_Clear()
    End Sub

    ' ---- Console Variables (CVars) ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Cmd_SetCvarInt(name As String, value As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Cmd_SetCvarFloat(name As String, value As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Cmd_SetCvarBool(name As String, <MarshalAs(UnmanagedType.I1)> value As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_Cmd_SetCvarString(name As String, value As String)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Cmd_GetCvarInt(name As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Cmd_GetCvarFloat(name As String) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Cmd_GetCvarBool(name As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Cmd_GetCvarString(name As String) As IntPtr
    End Function

    ' ---- History ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Cmd_GetHistoryCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Cmd_GetHistoryItem(index As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cmd_ClearHistory()
    End Sub

    ' ---- Update and Render ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cmd_Update(deltaTime As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cmd_Draw()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cmd_HandleInput()
    End Sub

    ' ---- Configuration ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cmd_SetMaxLines(maxLines As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cmd_SetBackgroundColor(r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cmd_SetTextColor(r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cmd_SetFontSize(size As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Cmd_SetToggleKey(keyCode As Integer)
    End Sub
#End Region

#Region "Performance Optimization"
    ' ---- Spatial Partitioning ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Spatial_CreateGrid(worldWidth As Single, worldHeight As Single, cellSize As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Spatial_DestroyGrid(gridId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Spatial_Clear(gridId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Spatial_InsertEntity(gridId As Integer, entity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Spatial_RemoveEntity(gridId As Integer, entity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Spatial_UpdateEntity(gridId As Integer, entity As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Spatial_UpdateAll(gridId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Spatial_QueryRect(gridId As Integer, x As Single, y As Single, w As Single, h As Single, outEntities As Integer(), maxResults As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Spatial_QueryCircle(gridId As Integer, cx As Single, cy As Single, radius As Single, outEntities As Integer(), maxResults As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Spatial_QueryPoint(gridId As Integer, x As Single, y As Single, outEntities As Integer(), maxResults As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Spatial_GetNearestEntity(gridId As Integer, x As Single, y As Single, maxDist As Single) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Spatial_GetCellCount(gridId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Spatial_GetEntityCount(gridId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Spatial_SetDebugDraw(gridId As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    ' ---- Viewport Culling ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Culling_SetEnabled(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Culling_IsEnabled() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Culling_SetViewport(x As Single, y As Single, width As Single, height As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Culling_SetPadding(padding As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Culling_IsVisible(entity As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Culling_IsRectVisible(x As Single, y As Single, w As Single, h As Single) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Culling_GetVisibleCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Culling_GetCulledCount() As Integer
    End Function

    ' ---- Memory Tracking ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Memory_BeginTracking()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Memory_EndTracking()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Memory_GetTotalAllocated() As Long
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Memory_GetCurrentUsage() As Long
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Memory_GetPeakUsage() As Long
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Memory_GetAllocationCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Memory_GetActiveAllocations() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Memory_ResetPeak()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Memory_DumpLeaks()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Memory_SetWarningThreshold(bytes As Long)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Memory_IsOverBudget() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Frame Budget System ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Budget_SetTargetFPS(fps As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Budget_SetWarningThreshold(percent As Single)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Budget_GetTargetFrameTime() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Budget_GetBudgetUsed() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Budget_GetBudgetRemaining() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Budget_IsOverBudget() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Budget_GetOverBudgetFrames() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Budget_ResetStats()
    End Sub

    ' ---- Async Asset Loading ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Async_LoadTexture(path As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Async_LoadSound(path As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_Async_LoadFont(path As String, size As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Async_IsComplete(requestId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Async_IsFailed(requestId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Async_GetProgress(requestId As Integer) As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Async_GetResult(requestId As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Async_Cancel(requestId As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Async_CancelAll()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Async_GetPendingCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Async_SetMaxConcurrent(maxLoads As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Async_Update()
    End Sub

    ' ---- Object Pooling Statistics ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_GetTotalMemory() As Long
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_GetActivePoolCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_GetTotalObjectCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_GetTotalAcquired() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Pool_GetUtilization() As Single
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Pool_ShrinkAll()
    End Sub

    ' ---- Batch Rendering Statistics ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Render_GetBatchCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Render_GetSpritesRendered() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Render_GetTextureSwaps() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Render_SetAutoBatching(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Render_IsAutoBatching() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Performance Warnings/Alerts ----
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub PerformanceWarningCallback(<MarshalAs(UnmanagedType.LPStr)> message As String)

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Perf_SetWarningCallback(callback As PerformanceWarningCallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Perf_EnableWarnings(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Perf_SetEntityWarningThreshold(count As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Perf_SetDrawCallWarningThreshold(count As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Perf_SetMemoryWarningThreshold(bytes As Long)
    End Sub
#End Region

#Region "Resource Validation / Leak Detection"
    ' ---- Resource Counts by Type ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetEntityCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetTextureCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetSoundCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetFontCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetAnimClipCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetTilesetCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetUIElementCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetPhysicsBodyCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetTimerCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetTweenCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetPoolCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetFSMCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetEventCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetDialogueCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetInventoryCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetQuestCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetLightCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetEmitterCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetBatchCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetAtlasCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetLevelCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetSkeletonCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetBehaviorTreeCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetJointCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetSpatialGridCount() As Integer
    End Function

    ' ---- Validation and Leak Detection ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_ValidateAll() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_GetTotalActiveCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DumpReport()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DumpLeakReport()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_HasLeaks() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Snapshot-based Leak Detection ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_TakeSnapshot()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Resource_CompareSnapshot() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DumpSnapshotDiff()
    End Sub

    ' ---- Cleanup Helpers ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DestroyAllEntities()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DestroyAllUI()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DestroyAllPhysics()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DestroyAllTimers()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DestroyAllTweens()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DestroyAllPools()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DestroyAllFSMs()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DestroyAllEvents()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DestroyAllDialogues()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DestroyAllInventories()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DestroyAllQuests()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DestroyAllLights()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DestroyAllEmitters()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DestroyAllBatches()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DestroyAllAtlases()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_DestroyAllLevels()
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_CleanupAll()
    End Sub

    ' ---- Resource Lifecycle Callbacks ----
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub ResourceCreatedCallback(<MarshalAs(UnmanagedType.LPStr)> resourceType As String, resourceId As Integer)

    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub ResourceDestroyedCallback(<MarshalAs(UnmanagedType.LPStr)> resourceType As String, resourceId As Integer)

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_SetCreatedCallback(callback As ResourceCreatedCallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_SetDestroyedCallback(callback As ResourceDestroyedCallback)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Resource_EnableTracking(<MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub
#End Region

#Region "Asset Pipeline Tools"
    ' ---- Sprite Packer ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_PackSprites(<MarshalAs(UnmanagedType.LPStr)> inputFolder As String, <MarshalAs(UnmanagedType.LPStr)> outputAtlasPath As String, <MarshalAs(UnmanagedType.LPStr)> outputJsonPath As String, maxWidth As Integer, maxHeight As Integer, padding As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_PackSpritesWithOptions(<MarshalAs(UnmanagedType.LPStr)> inputFolder As String, <MarshalAs(UnmanagedType.LPStr)> outputAtlasPath As String, <MarshalAs(UnmanagedType.LPStr)> outputJsonPath As String, maxWidth As Integer, maxHeight As Integer, padding As Integer, <MarshalAs(UnmanagedType.I1)> generateMipmaps As Boolean, <MarshalAs(UnmanagedType.I1)> powerOfTwo As Boolean, <MarshalAs(UnmanagedType.I1)> trimTransparent As Boolean) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_GetLastPackedCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_GetLastPackedError() As IntPtr
    End Function

    ' ---- Tiled Map Importer ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_ImportTiledMap(<MarshalAs(UnmanagedType.LPStr)> tmxFilePath As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_ImportTiledMapToFile(<MarshalAs(UnmanagedType.LPStr)> tmxFilePath As String, <MarshalAs(UnmanagedType.LPStr)> outputJsonPath As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_GetImportWarningCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_GetImportWarning(index As Integer) As IntPtr
    End Function

    ' ---- Asset Validator ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_ValidateTexture(<MarshalAs(UnmanagedType.LPStr)> filePath As String, ByRef width As Integer, ByRef height As Integer, ByRef format As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_ValidateSound(<MarshalAs(UnmanagedType.LPStr)> filePath As String, ByRef sampleRate As Integer, ByRef channels As Integer, ByRef bitsPerSample As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_ValidateAtlas(<MarshalAs(UnmanagedType.LPStr)> jsonPath As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_ValidateLevel(<MarshalAs(UnmanagedType.LPStr)> jsonPath As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_ValidateAll(<MarshalAs(UnmanagedType.LPStr)> assetFolder As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Asset_SetValidationOptions(maxTextureSize As Integer, <MarshalAs(UnmanagedType.I1)> requirePowerOfTwo As Boolean, maxSoundDuration As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_GetValidationErrorCount() As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_GetValidationError(index As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Asset_ClearValidationErrors()
    End Sub

    ' ---- Image Processing ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_ResizeImage(<MarshalAs(UnmanagedType.LPStr)> inputPath As String, <MarshalAs(UnmanagedType.LPStr)> outputPath As String, newWidth As Integer, newHeight As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_ConvertImageFormat(<MarshalAs(UnmanagedType.LPStr)> inputPath As String, <MarshalAs(UnmanagedType.LPStr)> outputPath As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_GenerateMipmaps(<MarshalAs(UnmanagedType.LPStr)> inputPath As String, <MarshalAs(UnmanagedType.LPStr)> outputFolder As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_TrimTransparent(<MarshalAs(UnmanagedType.LPStr)> inputPath As String, <MarshalAs(UnmanagedType.LPStr)> outputPath As String, ByRef offsetX As Integer, ByRef offsetY As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Sound Processing ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_ConvertSoundFormat(<MarshalAs(UnmanagedType.LPStr)> inputPath As String, <MarshalAs(UnmanagedType.LPStr)> outputPath As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_NormalizeSound(<MarshalAs(UnmanagedType.LPStr)> inputPath As String, <MarshalAs(UnmanagedType.LPStr)> outputPath As String, targetDb As Single) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_GetSoundInfo(<MarshalAs(UnmanagedType.LPStr)> filePath As String, ByRef duration As Single, ByRef sampleRate As Integer, ByRef channels As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Font Utilities ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_GenerateBitmapFont(<MarshalAs(UnmanagedType.LPStr)> ttfPath As String, <MarshalAs(UnmanagedType.LPStr)> outputPath As String, fontSize As Integer, <MarshalAs(UnmanagedType.LPStr)> characters As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_ValidateFont(<MarshalAs(UnmanagedType.LPStr)> fontPath As String, <MarshalAs(UnmanagedType.I1)> isBitmapFont As Boolean) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ' ---- Batch Processing ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_BatchConvert(<MarshalAs(UnmanagedType.LPStr)> inputFolder As String, <MarshalAs(UnmanagedType.LPStr)> outputFolder As String, <MarshalAs(UnmanagedType.LPStr)> extension As String) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_BatchResize(<MarshalAs(UnmanagedType.LPStr)> inputFolder As String, <MarshalAs(UnmanagedType.LPStr)> outputFolder As String, maxWidth As Integer, maxHeight As Integer, <MarshalAs(UnmanagedType.I1)> maintainAspect As Boolean) As Integer
    End Function

    ' ---- Asset Manifest ----
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_GenerateManifest(<MarshalAs(UnmanagedType.LPStr)> assetFolder As String, <MarshalAs(UnmanagedType.LPStr)> outputJsonPath As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Asset_VerifyManifest(<MarshalAs(UnmanagedType.LPStr)> manifestPath As String, <MarshalAs(UnmanagedType.LPStr)> assetFolder As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
#End Region

#Region "Cleanup"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ResourcesShutdown()
    End Sub
#End Region

#Region "Entity Convenience Functions"
    ' These provide a simpler API that wraps the ECS system
    ' Used by BasicLang FrameworkStdLib for easier game development

    ''' <summary>Creates a new entity and adds Transform2D component</summary>
    Public Function Framework_Entity_Create() As Integer
        Dim entity = Framework_Ecs_CreateEntity()
        Framework_Ecs_AddTransform2D(entity, 0, 0, 0, 1, 1)
        Return entity
    End Function

    ''' <summary>Destroys an entity</summary>
    Public Sub Framework_Entity_Destroy(entity As Integer)
        Framework_Ecs_DestroyEntity(entity)
    End Sub

    ''' <summary>Sets the position of an entity</summary>
    Public Sub Framework_Entity_SetPosition(entity As Integer, x As Single, y As Single)
        If Not Framework_Ecs_HasTransform2D(entity) Then
            Framework_Ecs_AddTransform2D(entity, x, y, 0, 1, 1)
        Else
            Framework_Ecs_SetTransformPosition(entity, x, y)
        End If
    End Sub

    ''' <summary>Gets the X position of an entity</summary>
    Public Function Framework_Entity_GetPositionX(entity As Integer) As Single
        If Not Framework_Ecs_HasTransform2D(entity) Then Return 0
        Dim pos = Framework_Ecs_GetTransformPosition(entity)
        Return pos.X
    End Function

    ''' <summary>Gets the Y position of an entity</summary>
    Public Function Framework_Entity_GetPositionY(entity As Integer) As Single
        If Not Framework_Ecs_HasTransform2D(entity) Then Return 0
        Dim pos = Framework_Ecs_GetTransformPosition(entity)
        Return pos.Y
    End Function

    ''' <summary>Sets the velocity of an entity</summary>
    Public Sub Framework_Entity_SetVelocity(entity As Integer, vx As Single, vy As Single)
        If Not Framework_Ecs_HasVelocity2D(entity) Then
            Framework_Ecs_AddVelocity2D(entity, vx, vy)
        Else
            Framework_Ecs_SetVelocity(entity, vx, vy)
        End If
    End Sub

    ''' <summary>Sets the sprite texture for an entity</summary>
    Public Sub Framework_Entity_SetSprite(entity As Integer, textureHandle As Integer)
        If Not Framework_Ecs_HasSprite2D(entity) Then
            ' AddSprite2D params: entity, textureHandle, srcX, srcY, srcW, srcH, r, g, b, a, layer
            ' Use 0,0,0,0 for source (meaning full texture), white tint (255,255,255,255), layer 0
            Framework_Ecs_AddSprite2D(entity, textureHandle, 0, 0, 0, 0, 255, 255, 255, 255, 0)
        Else
            Framework_Ecs_SetSpriteTexture(entity, textureHandle)
        End If
    End Sub

    ''' <summary>Sets a box collider for an entity</summary>
    Public Sub Framework_Entity_SetColliderBox(entity As Integer, width As Single, height As Single)
        If Not Framework_Ecs_HasBoxCollider2D(entity) Then
            Framework_Ecs_AddBoxCollider2D(entity, 0, 0, width, height, False)
        Else
            Framework_Ecs_SetBoxCollider(entity, 0, 0, width, height)
        End If
    End Sub

    ''' <summary>Checks if an entity is active/enabled</summary>
    Public Function Framework_Entity_IsActive(entity As Integer) As Boolean
        Return Framework_Ecs_IsEnabled(entity)
    End Function

    ''' <summary>Sets whether an entity is active/enabled</summary>
    Public Sub Framework_Entity_SetActive(entity As Integer, active As Boolean)
        Framework_Ecs_SetEnabled(entity, active)
    End Sub
#End Region

#Region "Sound Convenience Functions"
    ' These provide simpler sound functions using handles

    ''' <summary>Loads a sound and returns a handle</summary>
    Public Function Framework_LoadSound(path As String) As Integer
        Return Framework_LoadSoundH(path)
    End Function

    ''' <summary>Plays a sound by handle</summary>
    Public Sub Framework_PlaySound(handle As Integer)
        Framework_PlaySoundH(handle)
    End Sub

    ''' <summary>Stops a sound by handle</summary>
    Public Sub Framework_StopSound(handle As Integer)
        Framework_StopSoundH(handle)
    End Sub

    ''' <summary>Sets the volume of a sound by handle</summary>
    Public Sub Framework_SetSoundVolume(handle As Integer, volume As Single)
        Framework_SetSoundVolumeH(handle, volume)
    End Sub

    ''' <summary>Loads music and returns a handle</summary>
    Public Function Framework_LoadMusic(path As String) As Integer
        Return Framework_Audio_LoadMusic(path)
    End Function

    ''' <summary>Plays music by handle</summary>
    Public Sub Framework_PlayMusic(handle As Integer)
        Framework_Audio_PlayMusic(handle)
    End Sub

    ''' <summary>Stops music by handle</summary>
    Public Sub Framework_StopMusic(handle As Integer)
        Framework_Audio_StopMusic(handle)
    End Sub
#End Region

#Region "Camera Convenience Functions"
    ''' <summary>Makes camera follow an entity with smoothing</summary>
    Public Sub Framework_Camera_Follow(entity As Integer, lerp As Single)
        Framework_Camera_FollowEntity(entity)
        Framework_Camera_SetFollowLerp(lerp)
    End Sub
#End Region

#Region "UI Convenience Functions"
    ''' <summary>Checks if a UI button was clicked this frame</summary>
    Public Function Framework_UI_IsClicked(elementId As Integer) As Boolean
        Return Framework_UI_GetState(elementId) = 3 ' State 3 = Clicked
    End Function

    ''' <summary>Renders all UI elements (alias for Framework_UI_Draw)</summary>
    Public Sub Framework_UI_Render()
        Framework_UI_Draw()
    End Sub
#End Region

#Region "Timer Convenience Functions"
    ''' <summary>Simplified timer that fires once after delay (no callback)</summary>
    Public Function Framework_Timer_After(delay As Single) As Integer
        Return Framework_Timer_After(delay, Nothing, IntPtr.Zero)
    End Function

    ''' <summary>Checks if a timer has finished</summary>
    Public Function Framework_Timer_IsFinished(timerId As Integer) As Boolean
        If Not Framework_Timer_IsValid(timerId) Then Return True
        Return Not Framework_Timer_IsRunning(timerId) AndAlso Not Framework_Timer_IsPaused(timerId)
    End Function
#End Region

#Region "Tween Convenience Functions"
    ' Framework_Tween_EntityPosition already exists at line 4267
#End Region

#Region "Math Helper Functions"
    Private ReadOnly _random As New Random()

    ''' <summary>Linearly interpolates between two values</summary>
    Public Function Framework_Lerp(start As Single, [end] As Single, t As Single) As Single
        Return start + ([end] - start) * t
    End Function

    ''' <summary>Clamps a value between min and max</summary>
    Public Function Framework_Clamp(value As Single, min As Single, max As Single) As Single
        If value < min Then Return min
        If value > max Then Return max
        Return value
    End Function

    ''' <summary>Returns a random integer in range [min, max]</summary>
    Public Function Framework_RandomInt(min As Integer, max As Integer) As Integer
        Return _random.Next(min, max + 1)
    End Function

    ''' <summary>Returns a random float in range [min, max)</summary>
    Public Function Framework_RandomFloat(min As Single, max As Single) As Single
        Return CSng(_random.NextDouble() * (max - min) + min)
    End Function

    ''' <summary>Calculates the distance between two points</summary>
    Public Function Framework_DistanceBetween(x1 As Single, y1 As Single, x2 As Single, y2 As Single) As Single
        Dim dx = x2 - x1
        Dim dy = y2 - y1
        Return CSng(Math.Sqrt(dx * dx + dy * dy))
    End Function

    ''' <summary>Calculates the angle between two points in degrees</summary>
    Public Function Framework_AngleBetween(x1 As Single, y1 As Single, x2 As Single, y2 As Single) As Single
        Dim dx = x2 - x1
        Dim dy = y2 - y1
        Return CSng(Math.Atan2(dy, dx) * 180 / Math.PI)
    End Function

    ''' <summary>Normalizes an angle to 0-360 degrees</summary>
    Public Function Framework_NormalizeAngle(angle As Single) As Single
        angle = angle Mod 360
        If angle < 0 Then angle += 360
        Return angle
    End Function

    ''' <summary>Smoothly damps a value towards a target</summary>
    Public Function Framework_SmoothDamp(current As Single, target As Single, ByRef velocity As Single, smoothTime As Single, deltaTime As Single) As Single
        ' Based on Game Programming Gems 4 smooth damp
        Dim omega = 2.0F / smoothTime
        Dim x = omega * deltaTime
        Dim exp = 1.0F / (1.0F + x + 0.48F * x * x + 0.235F * x * x * x)
        Dim change = current - target
        Dim temp = (velocity + omega * change) * deltaTime
        velocity = (velocity - omega * temp) * exp
        Return target + (change + temp) * exp
    End Function

    ''' <summary>Remaps a value from one range to another</summary>
    Public Function Framework_Remap(value As Single, fromMin As Single, fromMax As Single, toMin As Single, toMax As Single) As Single
        Dim t = (value - fromMin) / (fromMax - fromMin)
        Return toMin + t * (toMax - toMin)
    End Function
#End Region

#Region "Screen/Window Functions"
    ' Note: Screen width/height and window functions are not currently exported from the native DLL.
    ' These would need to be added to the C++ engine to be accessible.
    ' For now, the screen dimensions are set during Framework_Initialize().
#End Region

#Region "Collision Helper Functions"
    ''' <summary>Checks point-rectangle collision</summary>
    Public Function Framework_CheckCollisionPointRect(px As Single, py As Single, rx As Single, ry As Single, rw As Single, rh As Single) As Boolean
        Return px >= rx AndAlso px <= rx + rw AndAlso py >= ry AndAlso py <= ry + rh
    End Function

    ''' <summary>Checks rectangle-rectangle collision</summary>
    Public Function Framework_CheckCollisionRects(x1 As Single, y1 As Single, w1 As Single, h1 As Single, x2 As Single, y2 As Single, w2 As Single, h2 As Single) As Boolean
        Return x1 < x2 + w2 AndAlso x1 + w1 > x2 AndAlso y1 < y2 + h2 AndAlso y1 + h1 > y2
    End Function

    ''' <summary>Checks circle-circle collision</summary>
    Public Function Framework_CheckCollisionCircles(x1 As Single, y1 As Single, r1 As Single, x2 As Single, y2 As Single, r2 As Single) As Boolean
        Dim dist = Framework_DistanceBetween(x1, y1, x2, y2)
        Return dist <= r1 + r2
    End Function

    ''' <summary>Checks point-circle collision</summary>
    Public Function Framework_CheckCollisionPointCircle(px As Single, py As Single, cx As Single, cy As Single, radius As Single) As Boolean
        Dim dist = Framework_DistanceBetween(px, py, cx, cy)
        Return dist <= radius
    End Function

    ''' <summary>Checks circle-rectangle collision</summary>
    Public Function Framework_CheckCollisionCircleRect(cx As Single, cy As Single, radius As Single, rx As Single, ry As Single, rw As Single, rh As Single) As Boolean
        ' Find closest point on rectangle to circle center
        Dim closestX = Framework_Clamp(cx, rx, rx + rw)
        Dim closestY = Framework_Clamp(cy, ry, ry + rh)
        Return Framework_CheckCollisionPointCircle(closestX, closestY, cx, cy, radius)
    End Function
#End Region

#Region "Physics Body Convenience Functions"
    ''' <summary>Creates a physics body (simplified API)</summary>
    Public Function Framework_Physics_CreateBody(entityId As Integer, bodyType As Integer) As Integer
        Dim pos = Framework_Ecs_GetTransformPosition(entityId)
        Return Framework_Physics_CreateBody(bodyType, pos.X, pos.Y)
    End Function

    ''' <summary>Updates physics simulation (simplified API)</summary>
    Public Sub Framework_Physics_Update(dt As Single)
        Framework_Physics_Step(dt)
        Framework_Physics_SyncToEntities()
    End Sub
#End Region

#Region "Bezier Curves & Splines"
    ''' <summary>Draws a quadratic bezier curve (3 control points)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawBezierQuad(x0 As Single, y0 As Single, cx As Single, cy As Single, x1 As Single, y1 As Single, thick As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a cubic bezier curve (4 control points)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawBezierCubic(x0 As Single, y0 As Single, cx0 As Single, cy0 As Single, cx1 As Single, cy1 As Single, x1 As Single, y1 As Single, thick As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Evaluates a point on a quadratic bezier at t (0-1)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_BezierQuadPoint(x0 As Single, y0 As Single, cx As Single, cy As Single, x1 As Single, y1 As Single, t As Single, ByRef outX As Single, ByRef outY As Single)
    End Sub

    ''' <summary>Evaluates a point on a cubic bezier at t (0-1)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_BezierCubicPoint(x0 As Single, y0 As Single, cx0 As Single, cy0 As Single, cx1 As Single, cy1 As Single, x1 As Single, y1 As Single, t As Single, ByRef outX As Single, ByRef outY As Single)
    End Sub

    ''' <summary>Draws a Catmull-Rom spline through a set of points. Points array is [x0,y0,x1,y1,...]</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawSpline(points As Single(), pointCount As Integer, thick As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Evaluates a point on a Catmull-Rom spline at t (0 to pointCount-1)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SplinePoint(points As Single(), pointCount As Integer, t As Single, ByRef outX As Single, ByRef outY As Single)
    End Sub
#End Region

#Region "Gradient Drawing"
    ''' <summary>Draws a rectangle with horizontal gradient (left to right)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawGradientRectH(x As Integer, y As Integer, width As Integer, height As Integer, r1 As Byte, g1 As Byte, b1 As Byte, a1 As Byte, r2 As Byte, g2 As Byte, b2 As Byte, a2 As Byte)
    End Sub

    ''' <summary>Draws a rectangle with vertical gradient (top to bottom)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawGradientRectV(x As Integer, y As Integer, width As Integer, height As Integer, r1 As Byte, g1 As Byte, b1 As Byte, a1 As Byte, r2 As Byte, g2 As Byte, b2 As Byte, a2 As Byte)
    End Sub

    ''' <summary>Draws a rectangle with 4-corner gradient (topLeft, topRight, bottomLeft, bottomRight)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawGradientRect4(x As Integer, y As Integer, width As Integer, height As Integer, tlR As Byte, tlG As Byte, tlB As Byte, tlA As Byte, trR As Byte, trG As Byte, trB As Byte, trA As Byte, blR As Byte, blG As Byte, blB As Byte, blA As Byte, brR As Byte, brG As Byte, brB As Byte, brA As Byte)
    End Sub

    ''' <summary>Draws a radial gradient circle (center color to edge color)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawGradientCircle(centerX As Integer, centerY As Integer, radius As Single, segments As Integer, r1 As Byte, g1 As Byte, b1 As Byte, a1 As Byte, r2 As Byte, g2 As Byte, b2 As Byte, a2 As Byte)
    End Sub

    ''' <summary>Draws a gradient line (thick line with color transition)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawGradientLine(x0 As Single, y0 As Single, x1 As Single, y1 As Single, thick As Single, r1 As Byte, g1 As Byte, b1 As Byte, a1 As Byte, r2 As Byte, g2 As Byte, b2 As Byte, a2 As Byte)
    End Sub
#End Region

#Region "Parallax Scrolling"
    ''' <summary>Creates a parallax layer. scrollSpeedX/Y: multiplier vs camera (0=static, 1=moves with camera, less than 1=background)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Parallax_CreateLayer(textureHandle As Integer, scrollSpeedX As Single, scrollSpeedY As Single) As Integer
    End Function

    ''' <summary>Destroys a parallax layer</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Parallax_DestroyLayer(layerId As Integer)
    End Sub

    ''' <summary>Checks if a parallax layer is valid</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Parallax_IsValid(layerId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Sets parallax layer scroll speed multiplier</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Parallax_SetScrollSpeed(layerId As Integer, speedX As Single, speedY As Single)
    End Sub

    ''' <summary>Gets parallax layer scroll speed multiplier</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Parallax_GetScrollSpeed(layerId As Integer, ByRef speedX As Single, ByRef speedY As Single)
    End Sub

    ''' <summary>Sets parallax layer offset</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Parallax_SetOffset(layerId As Integer, offsetX As Single, offsetY As Single)
    End Sub

    ''' <summary>Gets parallax layer offset</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Parallax_GetOffset(layerId As Integer, ByRef offsetX As Single, ByRef offsetY As Single)
    End Sub

    ''' <summary>Sets parallax layer scale</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Parallax_SetScale(layerId As Integer, scaleX As Single, scaleY As Single)
    End Sub

    ''' <summary>Sets parallax layer tint color</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Parallax_SetTint(layerId As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Sets parallax layer visibility</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Parallax_SetVisible(layerId As Integer, <MarshalAs(UnmanagedType.I1)> visible As Boolean)
    End Sub

    ''' <summary>Checks if parallax layer is visible</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Parallax_IsVisible(layerId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Sets whether the layer repeats horizontally and/or vertically</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Parallax_SetRepeat(layerId As Integer, <MarshalAs(UnmanagedType.I1)> repeatX As Boolean, <MarshalAs(UnmanagedType.I1)> repeatY As Boolean)
    End Sub

    ''' <summary>Sets draw order (lower = drawn first, behind other layers)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Parallax_SetZOrder(layerId As Integer, zOrder As Integer)
    End Sub

    ''' <summary>Gets draw order</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Parallax_GetZOrder(layerId As Integer) As Integer
    End Function

    ''' <summary>Sets the texture for a parallax layer</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Parallax_SetTexture(layerId As Integer, textureHandle As Integer)
    End Sub

    ''' <summary>Sets auto-scroll velocity in pixels per second (for clouds, water, etc.)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Parallax_SetAutoScroll(layerId As Integer, velX As Single, velY As Single)
    End Sub

    ''' <summary>Gets auto-scroll velocity</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Parallax_GetAutoScroll(layerId As Integer, ByRef velX As Single, ByRef velY As Single)
    End Sub

    ''' <summary>Draws all parallax layers relative to a camera position, sorted by z-order</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Parallax_Draw(cameraX As Single, cameraY As Single)
    End Sub

    ''' <summary>Draws a single parallax layer</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Parallax_DrawLayer(layerId As Integer, cameraX As Single, cameraY As Single)
    End Sub

    ''' <summary>Updates auto-scroll timers</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Parallax_Update(dt As Single)
    End Sub

    ''' <summary>Gets the number of active parallax layers</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Parallax_GetLayerCount() As Integer
    End Function

    ''' <summary>Destroys all parallax layers</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Parallax_DestroyAll()
    End Sub
#End Region

#Region "Trail Renderer"
    ''' <summary>Creates a trail renderer. maxPoints = max trail segments, width = trail width</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Trail_Create(maxPoints As Integer, width As Single) As Integer
    End Function

    ''' <summary>Destroys a trail renderer</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Trail_Destroy(trailId As Integer)
    End Sub

    ''' <summary>Checks if a trail renderer is valid</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Trail_IsValid(trailId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Adds a new point to the trail (call each frame with position)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Trail_AddPoint(trailId As Integer, x As Single, y As Single)
    End Sub

    ''' <summary>Sets trail width tapering from start (newest) to end (oldest)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Trail_SetWidth(trailId As Integer, startWidth As Single, endWidth As Single)
    End Sub

    ''' <summary>Sets trail color gradient from start (newest) to end (oldest)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Trail_SetColor(trailId As Integer, r1 As Byte, g1 As Byte, b1 As Byte, a1 As Byte, r2 As Byte, g2 As Byte, b2 As Byte, a2 As Byte)
    End Sub

    ''' <summary>Sets minimum distance between trail points</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Trail_SetMinDistance(trailId As Integer, minDist As Single)
    End Sub

    ''' <summary>Sets trail point lifetime in seconds (points fade after this time)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Trail_SetLifetime(trailId As Integer, seconds As Single)
    End Sub

    ''' <summary>Enables or disables the trail renderer</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Trail_SetEnabled(trailId As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    ''' <summary>Checks if a trail renderer is enabled</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Trail_IsEnabled(trailId As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Sets an optional texture for the trail</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Trail_SetTextured(trailId As Integer, textureHandle As Integer)
    End Sub

    ''' <summary>Enables or disables Catmull-Rom smoothing for the trail</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Trail_SetSmoothing(trailId As Integer, <MarshalAs(UnmanagedType.I1)> enabled As Boolean)
    End Sub

    ''' <summary>Removes all points from the trail</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Trail_Clear(trailId As Integer)
    End Sub

    ''' <summary>Gets the number of points in the trail</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Trail_GetPointCount(trailId As Integer) As Integer
    End Function

    ''' <summary>Draws a single trail</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Trail_Draw(trailId As Integer)
    End Sub

    ''' <summary>Draws all active trails</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Trail_DrawAll()
    End Sub

    ''' <summary>Updates trail lifetimes and auto-attached entity positions</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Trail_Update(dt As Single)
    End Sub

    ''' <summary>Attaches trail to an entity (auto-adds points from entity position each update)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Trail_AttachToEntity(trailId As Integer, entityId As Integer)
    End Sub

    ''' <summary>Detaches trail from entity</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Trail_Detach(trailId As Integer)
    End Sub

    ''' <summary>Gets the number of active trail renderers</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Trail_GetCount() As Integer
    End Function

    ''' <summary>Destroys all trail renderers</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Trail_DestroyAll()
    End Sub
#End Region

#Region "Random Number Generator"
    ''' <summary>Seeds the random number generator with a specific value for reproducible sequences</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Random_Seed(seed As Integer)
    End Sub

    ''' <summary>Returns a random non-negative integer</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Random_Int() As Integer
    End Function

    ''' <summary>Returns a random integer in the range [min, max]</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Random_IntRange(min As Integer, max As Integer) As Integer
    End Function

    ''' <summary>Returns a random float in the range [0.0, 1.0]</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Random_Float() As Single
    End Function

    ''' <summary>Returns a random float in the range [min, max]</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Random_FloatRange(min As Single, max As Single) As Single
    End Function

    ''' <summary>Returns a random boolean value (True or False)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Random_Bool() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Returns True if a random number (0-99) is less than the given percent</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Random_Chance(percent As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Generates a random unit direction vector</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Random_Direction(ByRef outX As Single, ByRef outY As Single)
    End Sub

    ''' <summary>Generates a random point uniformly distributed inside a circle. Returns distance from center.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Random_PointInCircle(cx As Single, cy As Single, radius As Single, ByRef outX As Single, ByRef outY As Single) As Single
    End Function

    ''' <summary>Generates a random point inside a rectangle</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Random_PointInRect(x As Single, y As Single, w As Single, h As Single, ByRef outX As Single, ByRef outY As Single)
    End Sub

    ''' <summary>Selects a random index from an array of weights (higher weight = more likely)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Random_WeightedIndex(weights As Single(), count As Integer) As Integer
    End Function

    ''' <summary>Simulates rolling a die with the given number of sides (returns 1 to sides)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Random_DiceRoll(sides As Integer) As Integer
    End Function
#End Region

#Region "Additional Shape Drawing"
    ''' <summary>Draws a filled ellipse</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawEllipse(cx As Integer, cy As Integer, radiusH As Single, radiusV As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws an ellipse outline</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawEllipseLines(cx As Integer, cy As Integer, radiusH As Single, radiusV As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a filled ring (annulus sector)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawRing(cx As Single, cy As Single, innerRadius As Single, outerRadius As Single, startAngle As Single, endAngle As Single, segments As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a ring outline</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawRingLines(cx As Single, cy As Single, innerRadius As Single, outerRadius As Single, startAngle As Single, endAngle As Single, segments As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a filled rounded rectangle</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawRectangleRounded(x As Single, y As Single, w As Single, h As Single, roundness As Single, segments As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a rounded rectangle outline</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawRectangleRoundedLines(x As Single, y As Single, w As Single, h As Single, roundness As Single, segments As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a filled regular polygon</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawPoly(cx As Single, cy As Single, sides As Integer, radius As Single, rotation As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a regular polygon outline</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawPolyLines(cx As Single, cy As Single, sides As Integer, radius As Single, rotation As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a filled circle sector (pie slice)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawCircleSector(cx As Single, cy As Single, radius As Single, startAngle As Single, endAngle As Single, segments As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a circle sector outline</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawCircleSectorLines(cx As Single, cy As Single, radius As Single, startAngle As Single, endAngle As Single, segments As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
#End Region

    ' SHAPES (raylib 5.5 passthrough — Batch 1)
#Region "Raylib Shapes (Batch 1)"
    ' --- Group A: simple draws ---
    ''' <summary>Draws a pixel at a Vector2 position</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawPixelV(position As Vector2, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a line using Vector2 start/end points</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawLineV(startPos As Vector2, endPos As Vector2, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a line with thickness</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawLineEx(startPos As Vector2, endPos As Vector2, thick As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a line using cubic-bezier curves in-out</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawLineBezier(startPos As Vector2, endPos As Vector2, thick As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a gradient-filled circle</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawCircleGradient(centerX As Integer, centerY As Integer, radius As Single, innerR As Byte, innerG As Byte, innerB As Byte, innerA As Byte, outerR As Byte, outerG As Byte, outerB As Byte, outerA As Byte)
    End Sub

    ''' <summary>Draws a filled circle at a Vector2 center</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawCircleV(center As Vector2, radius As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a circle outline at a Vector2 center</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawCircleLinesV(center As Vector2, radius As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a filled rectangle using Vector2 position/size</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawRectangleV(position As Vector2, size As Vector2, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a filled rectangle from a Rectangle</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawRectangleRec(rec As Rectangle, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a rectangle with rotation about an origin</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawRectanglePro(rec As Rectangle, origin As Vector2, rotation As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a vertical-gradient rectangle</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawRectangleGradientV(posX As Integer, posY As Integer, width As Integer, height As Integer, topR As Byte, topG As Byte, topB As Byte, topA As Byte, botR As Byte, botG As Byte, botB As Byte, botA As Byte)
    End Sub

    ''' <summary>Draws a horizontal-gradient rectangle</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawRectangleGradientH(posX As Integer, posY As Integer, width As Integer, height As Integer, leftR As Byte, leftG As Byte, leftB As Byte, leftA As Byte, rightR As Byte, rightG As Byte, rightB As Byte, rightA As Byte)
    End Sub

    ''' <summary>Draws a rectangle with a per-corner gradient</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawRectangleGradientEx(rec As Rectangle, tlR As Byte, tlG As Byte, tlB As Byte, tlA As Byte, blR As Byte, blG As Byte, blB As Byte, blA As Byte, trR As Byte, trG As Byte, trB As Byte, trA As Byte, brR As Byte, brG As Byte, brB As Byte, brA As Byte)
    End Sub

    ''' <summary>Draws a rectangle outline with thickness</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawRectangleLinesEx(rec As Rectangle, lineThick As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a rounded-rectangle outline with thickness</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawRectangleRoundedLinesEx(rec As Rectangle, roundness As Single, segments As Integer, lineThick As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a regular-polygon outline with thickness</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawPolyLinesEx(center As Vector2, sides As Integer, radius As Single, rotation As Single, lineThick As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a linear spline segment (2 points)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawSplineSegmentLinear(p1 As Vector2, p2 As Vector2, thick As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a B-Spline segment (4 points)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawSplineSegmentBasis(p1 As Vector2, p2 As Vector2, p3 As Vector2, p4 As Vector2, thick As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a Catmull-Rom spline segment (4 points)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawSplineSegmentCatmullRom(p1 As Vector2, p2 As Vector2, p3 As Vector2, p4 As Vector2, thick As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a quadratic-bezier spline segment (2 points, 1 control)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawSplineSegmentBezierQuadratic(p1 As Vector2, c2 As Vector2, p3 As Vector2, thick As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a cubic-bezier spline segment (2 points, 2 controls)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawSplineSegmentBezierCubic(p1 As Vector2, c2 As Vector2, c3 As Vector2, p4 As Vector2, thick As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ' --- Group B: Vector2() array draws ---
    ''' <summary>Draws lines connecting a sequence of points</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawLineStrip(points As Vector2(), pointCount As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a triangle fan from a point array (first is center)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTriangleFan(points As Vector2(), pointCount As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a triangle strip from a point array</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTriangleStrip(points As Vector2(), pointCount As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a linear spline through a point array</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawSplineLinear(points As Vector2(), pointCount As Integer, thick As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a B-Spline through a point array</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawSplineBasis(points As Vector2(), pointCount As Integer, thick As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a Catmull-Rom spline through a point array</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawSplineCatmullRom(points As Vector2(), pointCount As Integer, thick As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a quadratic-bezier spline through a point array</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawSplineBezierQuadratic(points As Vector2(), pointCount As Integer, thick As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a cubic-bezier spline through a point array</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawSplineBezierCubic(points As Vector2(), pointCount As Integer, thick As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ' --- Group C: spline-point evaluations (return Vector2) ---
    ''' <summary>Evaluates a point on a linear spline segment</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetSplinePointLinear(startPos As Vector2, endPos As Vector2, t As Single) As Vector2
    End Function

    ''' <summary>Evaluates a point on a B-Spline segment</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetSplinePointBasis(p1 As Vector2, p2 As Vector2, p3 As Vector2, p4 As Vector2, t As Single) As Vector2
    End Function

    ''' <summary>Evaluates a point on a Catmull-Rom spline segment</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetSplinePointCatmullRom(p1 As Vector2, p2 As Vector2, p3 As Vector2, p4 As Vector2, t As Single) As Vector2
    End Function

    ''' <summary>Evaluates a point on a quadratic-bezier spline segment</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetSplinePointBezierQuad(p1 As Vector2, c2 As Vector2, p3 As Vector2, t As Single) As Vector2
    End Function

    ''' <summary>Evaluates a point on a cubic-bezier spline segment</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetSplinePointBezierCubic(p1 As Vector2, c2 As Vector2, c3 As Vector2, p4 As Vector2, t As Single) As Vector2
    End Function

    ' --- Group D: shapes-texture state ---
    ''' <summary>Sets the texture and source rectangle used for shape drawing</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetShapesTexture(texture As Texture2D, source As Rectangle)
    End Sub

    ''' <summary>Gets the texture currently used for shape drawing</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetShapesTexture() As Texture2D
    End Function

    ''' <summary>Gets the source rectangle currently used for shape drawing</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetShapesTextureRectangle() As Rectangle
    End Function
#End Region

#Region "Text Measurement"
    ''' <summary>Measures the width in pixels of text at the given font size</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_MeasureText(text As String, fontSize As Integer) As Integer
    End Function

    ''' <summary>Measures text dimensions using a loaded font with custom spacing</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_MeasureTextEx(fontHandle As Integer, text As String, fontSize As Single, spacing As Single, ByRef outWidth As Single, ByRef outHeight As Single)
    End Sub

    ''' <summary>Draws text centered at the given position</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTextCentered(text As String, centerX As Integer, centerY As Integer, fontSize As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws text right-aligned at the given X position</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTextRight(text As String, rightX As Integer, y As Integer, fontSize As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
#End Region

#Region "Gamepad Input"
    ''' <summary>Checks if a gamepad is available (connected)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsGamepadAvailable(gamepad As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Gets the name of the specified gamepad</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetGamepadName(gamepad As Integer) As IntPtr
    End Function

    ''' <summary>Checks if a gamepad button was pressed this frame</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsGamepadButtonPressed(gamepad As Integer, button As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Checks if a gamepad button is currently held down</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsGamepadButtonDown(gamepad As Integer, button As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Checks if a gamepad button was released this frame</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsGamepadButtonReleased(gamepad As Integer, button As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Checks if a gamepad button is NOT being pressed</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsGamepadButtonUp(gamepad As Integer, button As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Gets the last gamepad button pressed</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetGamepadButtonPressed() As Integer
    End Function

    ''' <summary>Gets the number of axes on the specified gamepad</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetGamepadAxisCount(gamepad As Integer) As Integer
    End Function

    ''' <summary>Gets the movement value of a gamepad axis (-1.0 to 1.0)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetGamepadAxisMovement(gamepad As Integer, axis As Integer) As Single
    End Function

    ''' <summary>Sets gamepad mappings (SDL_GameControllerDB format)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_SetGamepadMappings(mappings As String) As Integer
    End Function
#End Region

#Region "Color Utilities"
    ''' <summary>Converts HSV color values to RGB</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Color_FromHSV(h As Single, s As Single, v As Single, ByRef outR As Byte, ByRef outG As Byte, ByRef outB As Byte)
    End Sub

    ''' <summary>Converts RGB color values to HSV</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Color_ToHSV(r As Byte, g As Byte, b As Byte, ByRef outH As Single, ByRef outS As Single, ByRef outV As Single)
    End Sub

    ''' <summary>Linearly interpolates between two colors by factor t (0.0 to 1.0)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Color_Lerp(r1 As Byte, g1 As Byte, b1 As Byte, r2 As Byte, g2 As Byte, b2 As Byte, t As Single, ByRef outR As Byte, ByRef outG As Byte, ByRef outB As Byte)
    End Sub

    ''' <summary>Applies alpha multiplier to a color's alpha channel</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Color_Alpha(r As Byte, g As Byte, b As Byte, a As Byte, alpha As Single) As Byte
    End Function

    ''' <summary>Brightens or darkens a color by the given factor (-1.0 to 1.0)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Color_Brighten(r As Byte, g As Byte, b As Byte, factor As Single, ByRef outR As Byte, ByRef outG As Byte, ByRef outB As Byte)
    End Sub

    ''' <summary>Inverts a color (255 - component for each RGB channel)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_Color_Invert(r As Byte, g As Byte, b As Byte, ByRef outR As Byte, ByRef outG As Byte, ByRef outB As Byte)
    End Sub
#End Region

#Region "Window/Display Utilities"
    ''' <summary>Toggles fullscreen mode</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ToggleFullscreen()
    End Sub

    ''' <summary>Toggles borderless windowed mode</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ToggleBorderlessWindowed()
    End Sub

    ''' <summary>Sets the window size</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetWindowSize(width As Integer, height As Integer)
    End Sub

    ''' <summary>Sets the minimum window size</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetWindowMinSize(width As Integer, height As Integer)
    End Sub

    ''' <summary>Sets the window title</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetWindowTitle(title As String)
    End Sub

    ''' <summary>Gets the current screen/window width</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetScreenWidth() As Integer
    End Function

    ''' <summary>Gets the current screen/window height</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetScreenHeight() As Integer
    End Function

    ''' <summary>Gets the width of the specified monitor</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetMonitorWidth(monitor As Integer) As Integer
    End Function

    ''' <summary>Gets the height of the specified monitor</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetMonitorHeight(monitor As Integer) As Integer
    End Function

    ''' <summary>Gets the number of connected monitors</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetMonitorCount() As Integer
    End Function

    ''' <summary>Gets the refresh rate of the specified monitor</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetMonitorRefreshRate(monitor As Integer) As Integer
    End Function

    ''' <summary>Gets the index of the current monitor (where the window is displayed)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetCurrentMonitor() As Integer
    End Function
#End Region

#Region "Standalone Sprite Animation Player"
    ''' <summary>Creates a new animation player and returns its handle</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CreateAnimationPlayer() As Integer
    End Function

    ''' <summary>Destroys an animation player by handle</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DestroyAnimationPlayer(handle As Integer)
    End Sub

    ''' <summary>Adds a named animation clip with start/end frames and playback FPS</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimPlayerAddAnimation(handle As Integer, name As String, startFrame As Integer, endFrame As Integer, fps As Single)
    End Sub

    ''' <summary>Plays the named animation, optionally looping</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimPlayerPlay(handle As Integer, animName As String, <MarshalAs(UnmanagedType.I1)> [loop] As Boolean)
    End Sub

    ''' <summary>Stops the current animation and resets timer</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimPlayerStop(handle As Integer)
    End Sub

    ''' <summary>Pauses the current animation</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimPlayerPause(handle As Integer)
    End Sub

    ''' <summary>Resumes a paused animation</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimPlayerResume(handle As Integer)
    End Sub

    ''' <summary>Updates the animation player by the given delta time</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimPlayerUpdate(handle As Integer, deltaTime As Single)
    End Sub

    ''' <summary>Gets the current frame index of the animation</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimPlayerGetCurrentFrame(handle As Integer) As Integer
    End Function

    ''' <summary>Returns true if the animation player is actively playing (not paused)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimPlayerIsPlaying(handle As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Sets the playback speed multiplier (1.0 = normal)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimPlayerSetSpeed(handle As Integer, speed As Single)
    End Sub

    ''' <summary>Gets the name of the currently playing animation</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_AnimPlayerGetAnimation(handle As Integer) As IntPtr
    End Function

    ''' <summary>Sets the texture (sprite sheet) handle for the animation player</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimPlayerSetTexture(handle As Integer, textureHandle As Integer)
    End Sub

    ''' <summary>Draws the current animation frame at the given position and size</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AnimPlayerDraw(handle As Integer, x As Single, y As Single, width As Single, height As Single)
    End Sub
#End Region

#Region "Tilemap Collision Integration"
    ''' <summary>Creates a tilemap with the given dimensions and tile size, returns handle</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CreateTilemap(width As Integer, height As Integer, tileWidth As Integer, tileHeight As Integer) As Integer
    End Function

    ''' <summary>Destroys a tilemap by handle</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DestroyTilemap(handle As Integer)
    End Sub

    ''' <summary>Sets the tile ID at the given grid position</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_TilemapSetTile(handle As Integer, x As Integer, y As Integer, tileId As Integer)
    End Sub

    ''' <summary>Gets the tile ID at the given grid position (-1 if out of bounds)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_TilemapGetTile(handle As Integer, x As Integer, y As Integer) As Integer
    End Function

    ''' <summary>Marks a tile ID as solid (collidable) or not</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_TilemapSetCollision(handle As Integer, tileId As Integer, <MarshalAs(UnmanagedType.I1)> solid As Boolean)
    End Sub

    ''' <summary>Checks if an AABB rectangle collides with any solid tiles</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_TilemapCheckCollision(handle As Integer, x As Single, y As Single, w As Single, h As Single) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Gets the tile IDs of solid tiles overlapping an AABB, returns count</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_TilemapGetCollisionTiles(handle As Integer, x As Single, y As Single, w As Single, h As Single, outTiles As Integer(), maxCount As Integer) As Integer
    End Function

    ''' <summary>Converts world coordinates to tile grid coordinates</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_TilemapWorldToTile(handle As Integer, worldX As Single, worldY As Single, ByRef tileX As Integer, ByRef tileY As Integer)
    End Sub

    ''' <summary>Converts tile grid coordinates to world coordinates</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_TilemapTileToWorld(handle As Integer, tileX As Integer, tileY As Integer, ByRef worldX As Single, ByRef worldY As Single)
    End Sub

    ''' <summary>Draws the tilemap using the given texture (tileset) at the given offset</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_TilemapDraw(handle As Integer, textureHandle As Integer, offsetX As Single, offsetY As Single)
    End Sub

    ''' <summary>Sets whether the tilemap layer is visible for drawing</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_TilemapSetLayerVisible(handle As Integer, <MarshalAs(UnmanagedType.I1)> visible As Boolean)
    End Sub

    ''' <summary>Gets the tilemap grid dimensions (width and height in tiles)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_TilemapGetSize(handle As Integer, ByRef width As Integer, ByRef height As Integer)
    End Sub
#End Region

#Region "Nine-Slice Drawing"
    ''' <summary>Draws a texture using nine-slice scaling with the given border insets</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawNineSlice(textureHandle As Integer, x As Single, y As Single, w As Single, h As Single, left As Integer, top As Integer, right As Integer, bottom As Integer)
    End Sub

    ''' <summary>Draws a tinted nine-slice texture with the given border insets and RGBA color</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawNineSliceTinted(textureHandle As Integer, x As Single, y As Single, w As Single, h As Single, left As Integer, top As Integer, right As Integer, bottom As Integer, r As Integer, g As Integer, b As Integer, a As Integer)
    End Sub

    ''' <summary>Creates a reusable nine-slice config and stores the handle in the output parameter</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetNineSliceBorders(ByRef handle As Integer, left As Integer, top As Integer, right As Integer, bottom As Integer)
    End Sub

    ''' <summary>Draws a nine-slice texture using a pre-created config handle</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawNineSliceEx(textureHandle As Integer, nineSliceHandle As Integer, x As Single, y As Single, w As Single, h As Single)
    End Sub

    ''' <summary>Creates a reusable nine-slice border config and returns its handle</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CreateNineSliceConfig(left As Integer, top As Integer, right As Integer, bottom As Integer) As Integer
    End Function

    ''' <summary>Destroys a nine-slice config by handle</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DestroyNineSliceConfig(handle As Integer)
    End Sub
#End Region

#Region "Touch Input"
    ''' <summary>Gets the number of active touch points</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetTouchPointCount() As Integer
    End Function

    ''' <summary>Gets the touch point identifier for the given index</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetTouchPointId(index As Integer) As Integer
    End Function

    ''' <summary>Gets the X coordinate of a touch point by index</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetTouchX(index As Integer) As Single
    End Function

    ''' <summary>Gets the Y coordinate of a touch point by index</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetTouchY(index As Integer) As Single
    End Function

    ''' <summary>Returns true if the touch point at index is currently down</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsTouchDown(index As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Returns true if a touch was just pressed this frame</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsTouchPressed(index As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Returns true if a touch was just released this frame</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsTouchReleased(index As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Gets the X delta (drag) of a touch point</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetTouchDeltaX(index As Integer) As Single
    End Function

    ''' <summary>Gets the Y delta (drag) of a touch point</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetTouchDeltaY(index As Integer) As Single
    End Function

    ''' <summary>Gets the last detected gesture (tap, swipe, drag, etc.)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetGesture() As Integer
    End Function
#End Region

#Region "Screenshot / Recording"
    ''' <summary>Takes a screenshot and saves it to the given filename</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_TakeScreenshot(filename As String)
    End Sub

    ''' <summary>Begins recording frames (stub implementation for future video/GIF recording)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_BeginRecording(filename As String, fps As Integer)
    End Sub

    ''' <summary>Ends the current recording session</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_EndRecording()
    End Sub

    ''' <summary>Returns true if currently recording</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsRecording() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
#End Region

#Region "Raylib Text (Batch 2)"
    ' --- Group 1a: font/draw/glyph/codepoint (non-string-return) ---
    ''' <summary>Gets the default Font</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetFontDefault() As Font
    End Function

    ''' <summary>Loads a font from file into GPU memory (VRAM)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadFont(fileName As String) As Font
    End Function

    ''' <summary>Loads a font from an Image (XNA style)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadFontFromImage(image As Image, r As Byte, g As Byte, b As Byte, a As Byte, firstChar As Integer) As Font
    End Function

    ''' <summary>Loads a font from a memory buffer (fileType = extension, e.g. ".ttf")</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadFontFromMemory(fileType As String, fileData As Byte(), dataSize As Integer, fontSize As Integer, codepoints As Integer(), codepointCount As Integer) As Font
    End Function

    ''' <summary>Checks if a font is valid (font data loaded)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsFontValid(font As Font) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Exports a font as code file; returns true on success</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_ExportFontAsCode(font As Font, fileName As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Draws text using Font and pro parameters (rotation)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_DrawTextPro(font As Font, text As String, position As Vector2, origin As Vector2, rotation As Single, fontSize As Single, spacing As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws one character (codepoint)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTextCodepoint(font As Font, codepoint As Integer, position As Vector2, fontSize As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws multiple characters (codepoints)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTextCodepoints(font As Font, codepoints As Integer(), count As Integer, position As Vector2, fontSize As Single, spacing As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Sets vertical line spacing when drawing with line-breaks</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetTextLineSpacing(spacing As Integer)
    End Sub

    ''' <summary>Gets glyph index position in font for a codepoint</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetGlyphIndex(font As Font, codepoint As Integer) As Integer
    End Function

    ''' <summary>Gets glyph font info data for a codepoint</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetGlyphInfo(font As Font, codepoint As Integer) As GlyphInfo
    End Function

    ''' <summary>Gets glyph rectangle in font atlas for a codepoint</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetGlyphAtlasRec(font As Font, codepoint As Integer) As Rectangle
    End Function

    ''' <summary>Gets the total number of codepoints in a UTF-8 encoded string</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_GetCodepointCount(text As String) As Integer
    End Function

    ''' <summary>Gets the next codepoint in a UTF-8 encoded string (0x3f '?' on failure)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_GetCodepoint(text As String, ByRef codepointSize As Integer) As Integer
    End Function

    ''' <summary>Gets the next codepoint in a UTF-8 encoded string (0x3f '?' on failure)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_GetCodepointNext(text As String, ByRef codepointSize As Integer) As Integer
    End Function

    ''' <summary>Gets the previous codepoint in a UTF-8 encoded string (0x3f '?' on failure)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_GetCodepointPrevious(text As String, ByRef codepointSize As Integer) As Integer
    End Function

    ''' <summary>Checks if two text strings are equal</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_TextIsEqual(text1 As String, text2 As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Gets text length, checks for '\0' ending</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_TextLength(text As String) As UInteger
    End Function

    ''' <summary>Finds first text occurrence within a string</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_TextFindIndex(text As String, find As String) As Integer
    End Function

    ''' <summary>Gets integer value from text (negative values not supported)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_TextToInteger(text As String) As Integer
    End Function

    ''' <summary>Gets float value from text (negative values not supported)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_TextToFloat(text As String) As Single
    End Function

    ' --- Group 1b: string returns (IntPtr + PtrToStringAnsi; NEVER LPStr String) ---
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_TextSubtext(text As String, position As Integer, length As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_TextToUpper(text As String) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_TextToLower(text As String) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_TextToPascal(text As String) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_TextToSnake(text As String) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_TextToCamel(text As String) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CodepointToUTF8(codepoint As Integer, ByRef utf8Size As Integer) As IntPtr
    End Function

    ''' <summary>Gets a piece of a text string</summary>
    Public Function TextSubtext(text As String, position As Integer, length As Integer) As String
        Dim ptr = Framework_TextSubtext(text, position, length)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function

    ''' <summary>Gets upper-case version of the provided string</summary>
    Public Function TextToUpper(text As String) As String
        Dim ptr = Framework_TextToUpper(text)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function

    ''' <summary>Gets lower-case version of the provided string</summary>
    Public Function TextToLower(text As String) As String
        Dim ptr = Framework_TextToLower(text)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function

    ''' <summary>Gets Pascal-case notation version of the provided string</summary>
    Public Function TextToPascal(text As String) As String
        Dim ptr = Framework_TextToPascal(text)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function

    ''' <summary>Gets Snake-case notation version of the provided string</summary>
    Public Function TextToSnake(text As String) As String
        Dim ptr = Framework_TextToSnake(text)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function

    ''' <summary>Gets Camel-case notation version of the provided string</summary>
    Public Function TextToCamel(text As String) As String
        Dim ptr = Framework_TextToCamel(text)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function

    ''' <summary>Encodes one codepoint into a UTF-8 byte array (array length returned via utf8Size)</summary>
    Public Function CodepointToUTF8(codepoint As Integer, ByRef utf8Size As Integer) As String
        Dim ptr = Framework_CodepointToUTF8(codepoint, utf8Size)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function

    ' --- Faithful MeasureTextEx (Vector2 return; handle-based Framework_MeasureTextEx retained) ---
    ''' <summary>Measures string size for a Font (faithful raylib MeasureTextEx)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_MeasureTextExV(font As Font, text As String, fontSize As Single, spacing As Single) As Vector2
    End Function

    ' --- Malloc-return string wrappers (IntPtr + PtrToStringAnsi; engine already copied+freed) ---
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_TextReplace(text As String, replace As String, by As String) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_TextInsert(text As String, insert As String, position As Integer) As IntPtr
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadUTF8(codepoints As Integer(), length As Integer) As IntPtr
    End Function

    ''' <summary>Replaces text string occurrences (memory managed by the engine)</summary>
    Public Function TextReplace(text As String, replace As String, by As String) As String
        Dim ptr = Framework_TextReplace(text, replace, by)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function

    ''' <summary>Inserts text at a position (memory managed by the engine)</summary>
    Public Function TextInsert(text As String, insert As String, position As Integer) As String
        Dim ptr = Framework_TextInsert(text, insert, position)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function

    ''' <summary>Loads UTF-8 text encoded from a codepoints array (memory managed by the engine)</summary>
    Public Function LoadUTF8(codepoints As Integer(), length As Integer) As String
        Dim ptr = Framework_LoadUTF8(codepoints, length)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function

    ' --- Array/buffer wrappers (caller buffers; engine frees raylib's internal allocations) ---
    ''' <summary>Loads all codepoints from a UTF-8 string into a caller buffer; returns the full count (size via GetCodepointCount)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadCodepoints(text As String, outCodepoints As Integer(), outCapacity As Integer) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_TextJoin(<MarshalAs(UnmanagedType.LPArray, ArraySubType:=UnmanagedType.LPStr)> textList As String(), count As Integer, delimiter As String) As IntPtr
    End Function

    ''' <summary>Copies one string to another (dst must be pre-sized); returns bytes copied</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_TextCopy(dst As System.Text.StringBuilder, src As String) As Integer
    End Function

    ''' <summary>Appends text at position and advances the cursor (text must be pre-sized)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_TextAppend(text As System.Text.StringBuilder, append As String, ByRef position As Integer)
    End Sub

    ''' <summary>Splits text on delimiter into '\n'-packed pieces in outBuf; returns piece count (split outBuf on vbLf)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_TextSplit(text As String, delimiter As Byte, outBuf As System.Text.StringBuilder, outCapacity As Integer) As Integer
    End Function

    ''' <summary>Joins text strings with a delimiter</summary>
    Public Function TextJoin(textList As String(), delimiter As String) As String
        Dim ptr = Framework_TextJoin(textList, textList.Length, delimiter)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function
#End Region

#Region "Raylib Color/Pixel (Batch 3a)"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ColorIsEqual(r As Byte, g As Byte, b As Byte, a As Byte, r2 As Byte, g2 As Byte, b2 As Byte, a2 As Byte) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_Fade(r As Byte, g As Byte, b As Byte, a As Byte, alpha As Single) As Color
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ColorToInt(r As Byte, g As Byte, b As Byte, a As Byte) As Integer
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ColorNormalize(r As Byte, g As Byte, b As Byte, a As Byte) As Vector4
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ColorFromNormalized(normalized As Vector4) As Color
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ColorToHSV(r As Byte, g As Byte, b As Byte, a As Byte) As Vector3
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ColorFromHSV(h As Single, s As Single, v As Single) As Color
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ColorTint(r As Byte, g As Byte, b As Byte, a As Byte, tr As Byte, tg As Byte, tb As Byte, ta As Byte) As Color
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ColorBrightness(r As Byte, g As Byte, b As Byte, a As Byte, factor As Single) As Color
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ColorContrast(r As Byte, g As Byte, b As Byte, a As Byte, contrast As Single) As Color
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ColorAlpha(r As Byte, g As Byte, b As Byte, a As Byte, alpha As Single) As Color
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ColorAlphaBlend(dr As Byte, dg As Byte, db As Byte, da As Byte, sr As Byte, sg As Byte, sb As Byte, sa As Byte, tr As Byte, tg As Byte, tb As Byte, ta As Byte) As Color
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ColorLerp(r As Byte, g As Byte, b As Byte, a As Byte, r2 As Byte, g2 As Byte, b2 As Byte, a2 As Byte, factor As Single) As Color
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetColor(hexValue As UInteger) As Color
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetPixelColor(srcPtr As IntPtr, format As Integer) As Color
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetPixelColor(dstPtr As IntPtr, r As Byte, g As Byte, b As Byte, a As Byte, format As Integer)
    End Sub

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetPixelDataSize(width As Integer, height As Integer, format As Integer) As Integer
    End Function
#End Region

#Region "Raylib Image load/gen/query (Batch 3b)"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadImageRaw(fileName As String, width As Integer, height As Integer, format As Integer, headerSize As Integer) As Image
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadImageAnim(fileName As String, ByRef frames As Integer) As Image
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadImageAnimFromMemory(fileType As String, fileData As Byte(), dataSize As Integer, ByRef frames As Integer) As Image
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadImageFromMemory(fileType As String, fileData As Byte(), dataSize As Integer) As Image
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsImageValid(image As Image) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_ExportImage(image As Image, fileName As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_ExportImageAsCode(image As Image, fileName As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenImageColor(width As Integer, height As Integer, r As Byte, g As Byte, b As Byte, a As Byte) As Image
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenImageGradientLinear(width As Integer, height As Integer, direction As Integer, startR As Byte, startG As Byte, startB As Byte, startA As Byte, endR As Byte, endG As Byte, endB As Byte, endA As Byte) As Image
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenImageGradientRadial(width As Integer, height As Integer, density As Single, innerR As Byte, innerG As Byte, innerB As Byte, innerA As Byte, outerR As Byte, outerG As Byte, outerB As Byte, outerA As Byte) As Image
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenImageGradientSquare(width As Integer, height As Integer, density As Single, innerR As Byte, innerG As Byte, innerB As Byte, innerA As Byte, outerR As Byte, outerG As Byte, outerB As Byte, outerA As Byte) As Image
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenImageChecked(width As Integer, height As Integer, checksX As Integer, checksY As Integer, col1R As Byte, col1G As Byte, col1B As Byte, col1A As Byte, col2R As Byte, col2G As Byte, col2B As Byte, col2A As Byte) As Image
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenImageWhiteNoise(width As Integer, height As Integer, factor As Single) As Image
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenImagePerlinNoise(width As Integer, height As Integer, offsetX As Integer, offsetY As Integer, scale As Single) As Image
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenImageCellular(width As Integer, height As Integer, tileSize As Integer) As Image
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ImageCopy(image As Image) As Image
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ImageFromImage(image As Image, rec As Rectangle) As Image
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ImageFromChannel(image As Image, selectedChannel As Integer) As Image
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetImageAlphaBorder(image As Image, threshold As Single) As Rectangle
    End Function

    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetImageColor(image As Image, x As Integer, y As Integer) As Color
    End Function

    ''' <summary>Loads all pixel colors from an image into a caller buffer (caller must pre-size outColors to image.width*image.height); returns that pixel count</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadImageColors(image As Image, outColors As Color()) As Integer
    End Function

    ''' <summary>Loads an image's color palette into a caller buffer (caller must pre-size outColors to maxPaletteSize); returns the number of distinct colors found, capped at maxPaletteSize</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadImagePalette(image As Image, maxPaletteSize As Integer, outColors As Color()) As Integer
    End Function
#End Region

#Region "Raylib Image mutators (Batch 3c-i)"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageFormat(ByRef img As Image, newFormat As Integer)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageToPOT(ByRef img As Image, fillR As Byte, fillG As Byte, fillB As Byte, fillA As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageCrop(ByRef img As Image, crop As Rectangle)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageAlphaCrop(ByRef img As Image, threshold As Single)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageAlphaClear(ByRef img As Image, r As Byte, g As Byte, b As Byte, a As Byte, threshold As Single)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageAlphaMask(ByRef img As Image, alphaMask As Image)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageAlphaPremultiply(ByRef img As Image)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageBlurGaussian(ByRef img As Image, blurSize As Integer)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageKernelConvolution(ByRef img As Image, kernel As Single(), kernelSize As Integer)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageResizeNN(ByRef img As Image, newWidth As Integer, newHeight As Integer)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageResizeCanvas(ByRef img As Image, newWidth As Integer, newHeight As Integer, offsetX As Integer, offsetY As Integer, fillR As Byte, fillG As Byte, fillB As Byte, fillA As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageMipmaps(ByRef img As Image)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDither(ByRef img As Image, rBpp As Integer, gBpp As Integer, bBpp As Integer, aBpp As Integer)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageFlipHorizontal(ByRef img As Image)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageRotate(ByRef img As Image, degrees As Integer)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageRotateCW(ByRef img As Image)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageRotateCCW(ByRef img As Image)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageColorTint(ByRef img As Image, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageColorGrayscale(ByRef img As Image)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageColorContrast(ByRef img As Image, contrast As Single)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageColorBrightness(ByRef img As Image, brightness As Integer)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageColorReplace(ByRef img As Image, colorR As Byte, colorG As Byte, colorB As Byte, colorA As Byte, replaceR As Byte, replaceG As Byte, replaceB As Byte, replaceA As Byte)
    End Sub
#End Region

#Region "Raylib Image software drawing (Batch 3c-ii)"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageClearBackground(ByRef dst As Image, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDrawPixel(ByRef dst As Image, posX As Integer, posY As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDrawPixelV(ByRef dst As Image, position As Vector2, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDrawLine(ByRef dst As Image, startPosX As Integer, startPosY As Integer, endPosX As Integer, endPosY As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDrawLineV(ByRef dst As Image, start As Vector2, endPos As Vector2, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDrawLineEx(ByRef dst As Image, start As Vector2, endPos As Vector2, thick As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDrawCircle(ByRef dst As Image, centerX As Integer, centerY As Integer, radius As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDrawCircleV(ByRef dst As Image, center As Vector2, radius As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDrawCircleLines(ByRef dst As Image, centerX As Integer, centerY As Integer, radius As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDrawCircleLinesV(ByRef dst As Image, center As Vector2, radius As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDrawRectangle(ByRef dst As Image, posX As Integer, posY As Integer, width As Integer, height As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDrawRectangleV(ByRef dst As Image, position As Vector2, size As Vector2, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDrawRectangleRec(ByRef dst As Image, rec As Rectangle, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDrawRectangleLines(ByRef dst As Image, rec As Rectangle, thick As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDrawTriangle(ByRef dst As Image, v1 As Vector2, v2 As Vector2, v3 As Vector2, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDrawTriangleEx(ByRef dst As Image, v1 As Vector2, v2 As Vector2, v3 As Vector2, c1R As Byte, c1G As Byte, c1B As Byte, c1A As Byte, c2R As Byte, c2G As Byte, c2B As Byte, c2A As Byte, c3R As Byte, c3G As Byte, c3B As Byte, c3A As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDrawTriangleLines(ByRef dst As Image, v1 As Vector2, v2 As Vector2, v3 As Vector2, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDrawTriangleFan(ByRef dst As Image, points As Vector2(), pointCount As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDrawTriangleStrip(ByRef dst As Image, points As Vector2(), pointCount As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ImageDraw(ByRef dst As Image, src As Image, srcRec As Rectangle, dstRec As Rectangle, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
#End Region

#Region "Raylib Texture GPU + font-image (Batch 3d)"
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadTextureFromImage(image As Image) As Texture2D
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadTextureCubemap(image As Image, layout As Integer) As TextureCubemap
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadImageFromTexture(texture As Texture2D) As Image
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadImageFromScreen() As Image
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_ImageText(text As String, fontSize As Integer, r As Byte, g As Byte, b As Byte, a As Byte) As Image
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_ImageTextEx(font As Font, text As String, fontSize As Single, spacing As Single, r As Byte, g As Byte, b As Byte, a As Byte) As Image
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_ImageDrawText(ByRef dst As Image, text As String, posX As Integer, posY As Integer, fontSize As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_ImageDrawTextEx(ByRef dst As Image, font As Font, text As String, position As Vector2, fontSize As Single, spacing As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_GenImageText(width As Integer, height As Integer, text As String) As Image
    End Function
#End Region

#Region "Raylib file-I/O / memory (ExportImageToMemory + MemFree)"
    ' Encodes an in-RAM Image to bytes in memory. raylib's ExportImageToMemory is PNG-ONLY — pass ".png";
    ' any other fileType returns a null IntPtr with fileSize 0. Returns raylib's malloc'd buffer as IntPtr
    ' with the byte length via ByRef fileSize; copy it out (Marshal.Copy) then release it with Framework_MemFree.
    ' MemFree is raylib's real rmem free — a mismatched allocator would be UB.
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_ExportImageToMemory(image As Image, fileType As String, ByRef fileSize As Integer) As IntPtr
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_MemFree(ptr As IntPtr)
    End Sub
#End Region

#Region "Raylib raudio — device + Wave (Batch audio-A1)"
    ' Raw raylib raudio passthroughs, coexisting with the custom Framework_Audio_*/…H layer.
    ' Wave is pure PCM data in RAM (headless-testable); WaveCrop/WaveFormat mutate it in place (ByRef).
    ' C bool returns use <MarshalAs(UnmanagedType.I1)> (1-byte) — .NET's default Boolean is a 4-byte BOOL.
    ' SetMasterVolume/GetMasterVolume are already bound elsewhere — not repeated here.
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_InitAudioDevice()
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_CloseAudioDevice()
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsAudioDeviceReady() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadWave(fileName As String) As Wave
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadWaveFromMemory(fileType As String, fileData As Byte(), dataSize As Integer) As Wave
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsWaveValid(wave As Wave) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadWave(wave As Wave)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_ExportWave(wave As Wave, fileName As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_ExportWaveAsCode(wave As Wave, fileName As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_WaveCopy(wave As Wave) As Wave
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_WaveCrop(ByRef wave As Wave, initFrame As Integer, finalFrame As Integer)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_WaveFormat(ByRef wave As Wave, sampleRate As Integer, sampleSize As Integer, channels As Integer)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadWaveSamples(wave As Wave) As IntPtr
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadWaveSamples(samples As IntPtr)
    End Sub
#End Region

#Region "Raylib raudio — Sound (Batch audio-A2)"
    ' Raw raylib Sound API (struct BY VALUE), coexisting with the handle-based Framework_*SoundH layer.
    ' Sound embeds an AudioStream; both are blittable structs in Utiliy.vb. C bool returns use I1.
    ' NAMING: the legacy "Sound Convenience Functions" region above already exposes handle-based (As Integer)
    ' helpers named Framework_LoadSound/PlaySound/StopSound/SetSoundVolume, so those four raw struct bindings take a
    ' "Raw" suffix and bind their raw engine export via EntryPoint. The other 11 keep raylib's exact names. (The raw
    ' engine C-ABI export names in framework.h are unsuffixed — the suffix is a VB-only disambiguator.)
    ' Framework_PlaySound is raylib's raudio call (distinct from the Win32 PlaySound macro; resolved engine-side).
    <DllImport(ENGINE_DLL, EntryPoint:="Framework_LoadSound", CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadSoundRaw(fileName As String) As Sound
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadSoundFromWave(wave As Wave) As Sound
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadSoundAlias(source As Sound) As Sound
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsSoundValid(sound As Sound) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UpdateSound(sound As Sound, data As IntPtr, sampleCount As Integer)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadSound(sound As Sound)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadSoundAlias(aliasSound As Sound)
    End Sub
    <DllImport(ENGINE_DLL, EntryPoint:="Framework_PlaySound", CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_PlaySoundRaw(sound As Sound)
    End Sub
    <DllImport(ENGINE_DLL, EntryPoint:="Framework_StopSound", CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_StopSoundRaw(sound As Sound)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_PauseSound(sound As Sound)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ResumeSound(sound As Sound)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsSoundPlaying(sound As Sound) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, EntryPoint:="Framework_SetSoundVolume", CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetSoundVolumeRaw(sound As Sound, volume As Single)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetSoundPitch(sound As Sound, pitch As Single)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetSoundPan(sound As Sound, pan As Single)
    End Sub
#End Region

#Region "Raylib raudio — Music (Batch audio-A3)"
    ' Raw raylib Music streaming API (struct BY VALUE), coexisting with the handle-based Framework_*MusicH layer.
    ' Music embeds an AudioStream and adds a `looping` C bool (I1) + an opaque context tail; the struct is in Utiliy.vb.
    ' NAMING: unlike A2, raylib's raw names carry a "Stream" suffix (LoadMusicStream/PlayMusicStream/StopMusicStream),
    ' so they do NOT collide with the legacy un-suffixed convenience helpers (Framework_LoadMusic/PlayMusic/StopMusic).
    ' All 16 keep raylib's exact spelling — no "Raw" suffix / EntryPoint aliasing needed. C bool returns use I1.
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadMusicStream(fileName As String) As Music
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadMusicStreamFromMemory(fileType As String, data As Byte(), dataSize As Integer) As Music
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsMusicValid(music As Music) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadMusicStream(music As Music)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_PlayMusicStream(music As Music)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsMusicStreamPlaying(music As Music) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UpdateMusicStream(music As Music)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_StopMusicStream(music As Music)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_PauseMusicStream(music As Music)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ResumeMusicStream(music As Music)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SeekMusicStream(music As Music, position As Single)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetMusicVolume(music As Music, volume As Single)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetMusicPitch(music As Music, pitch As Single)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetMusicPan(music As Music, pan As Single)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetMusicTimeLength(music As Music) As Single
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetMusicTimePlayed(music As Music) As Single
    End Function
#End Region

#Region "Raylib raudio — AudioStream (Batch audio-A4)"
    ' Raw raylib low-level AudioStream API (struct BY VALUE), reusing the AudioStream struct from A2. No wrapper
    ' collisions — none of these 14 names are squatted, so all bind plain with raylib's exact spelling. C bool returns
    ' use I1. const void* data (UpdateAudioStream) → IntPtr + frameCount (caller pins its own buffer). The 5
    ' AudioCallback fn-pointer fns are DEFERRED to a dedicated callbacks batch (delegate/GC-pinning design).
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadAudioStream(sampleRate As UInteger, sampleSize As UInteger, channels As UInteger) As AudioStream
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsAudioStreamValid(stream As AudioStream) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadAudioStream(stream As AudioStream)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UpdateAudioStream(stream As AudioStream, data As IntPtr, frameCount As Integer)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsAudioStreamProcessed(stream As AudioStream) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_PlayAudioStream(stream As AudioStream)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_PauseAudioStream(stream As AudioStream)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ResumeAudioStream(stream As AudioStream)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsAudioStreamPlaying(stream As AudioStream) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_StopAudioStream(stream As AudioStream)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetAudioStreamVolume(stream As AudioStream, volume As Single)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetAudioStreamPitch(stream As AudioStream, pitch As Single)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetAudioStreamPan(stream As AudioStream, pan As Single)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetAudioStreamBufferSizeDefault(size As Integer)
    End Sub
#End Region

#Region "Raylib rcore — Screen-space / camera math (Batch core-C5)"
    ' Raw raylib screen-space/view-matrix helpers (structs BY VALUE). No wrapper collisions — all 8 bind plain with
    ' raylib's exact spelling. `Camera` is a typedef of Camera3D, so it marshals as the Camera3D struct. The *Ex/*2D/
    ' *Matrix* variants are pure math (no window); the two non-Ex variants read the current screen size internally.
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetScreenToWorldRay(position As Vector2, camera As Camera3D) As Ray
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetScreenToWorldRayEx(position As Vector2, camera As Camera3D, width As Integer, height As Integer) As Ray
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetWorldToScreen(position As Vector3, camera As Camera3D) As Vector2
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetWorldToScreenEx(position As Vector3, camera As Camera3D, width As Integer, height As Integer) As Vector2
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetWorldToScreen2D(position As Vector2, camera As Camera2D) As Vector2
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetScreenToWorld2D(position As Vector2, camera As Camera2D) As Vector2
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetCameraMatrix(camera As Camera3D) As Matrix
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetCameraMatrix2D(camera As Camera2D) As Matrix
    End Function
#End Region

#Region "Raylib rcore — Compression / Encoding (Batch core-C10)"
    ' Raw raylib DEFLATE/Base64/hash helpers. No wrapper collisions — all 7 bind plain. The four heap-returning
    ' functions hand back a raylib-malloc'd buffer as IntPtr plus its length via ByRef; copy it out (Marshal.Copy)
    ' then release it with Framework_MemFree (already bound — raylib's rmem allocator; a mismatched free is UB).
    ' Binary inputs pass as Byte() + explicit length. ⚠ DecodeDataBase64 scans its input until a NUL byte (no length
    ' param), so that ONE input marshals as an Ansi String (guarantees the terminator), not Byte(). ComputeCRC32
    ' returns the value directly; ComputeMD5/ComputeSHA1 return a pointer to a STATIC int[4]/int[5] — read 16/20 bytes,
    ' do NOT MemFree.
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CompressData(data As Byte(), dataSize As Integer, ByRef compDataSize As Integer) As IntPtr
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_DecompressData(compData As Byte(), compDataSize As Integer, ByRef dataSize As Integer) As IntPtr
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_EncodeDataBase64(data As Byte(), dataSize As Integer, ByRef outputSize As Integer) As IntPtr
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_DecodeDataBase64(data As String, ByRef outputSize As Integer) As IntPtr
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ComputeCRC32(data As Byte(), dataSize As Integer) As UInteger
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ComputeMD5(data As Byte(), dataSize As Integer) As IntPtr
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_ComputeSHA1(data As Byte(), dataSize As Integer) As IntPtr
    End Function
#End Region

#Region "Raylib rcore — File data I/O (Batch core-C7)"
    ' Raw raylib file byte/text I/O. No wrapper collisions — all 7 bind plain. LoadFileData returns a raylib-malloc'd
    ' buffer as IntPtr + length via ByRef → Marshal.Copy then release with Framework_UnloadFileData (raylib's own free,
    ' NOT the caller's allocator). LoadFileText returns a NUL-terminated char* as IntPtr → PtrToStringAnsi then
    ' Framework_UnloadFileText (return As IntPtr, never As String — a String return would be freed with the wrong
    ' allocator). Save*/ExportDataAsCode return bool (I1). Path/text string inputs marshal as Ansi.
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadFileData(fileName As String, ByRef dataSize As Integer) As IntPtr
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadFileData(data As IntPtr)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_SaveFileData(fileName As String, data As Byte(), dataSize As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_ExportDataAsCode(data As Byte(), dataSize As Integer, fileName As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadFileText(fileName As String) As IntPtr
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadFileText(text As IntPtr)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_SaveFileText(fileName As String, text As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
#End Region

#Region "Raylib rcore — File-system path queries (Batch core-C8)"
    ' Raw raylib path/existence helpers. No wrapper collisions — all 15 bind plain. String inputs marshal as Ansi.
    ' bool returns use I1; int returns map straight. ⛔ All 7 const char* returns come back As IntPtr + PtrToStringAnsi
    ' at the call site (never As String — a String return would free the buffer with the wrong allocator; the buffer is
    ' not the caller's to free anyway). Buffer provenance differs: 5 getters return raylib's OWN static buffer, while
    ' GetFileName/GetFileExtension return an ENGINE static buffer (the .cpp forwarder copies raylib's input-relative
    ' pointer there so it survives P/Invoke input-marshaling — see framework.cpp). Either way: copy immediately, do not free.
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_FileExists(fileName As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_DirectoryExists(dirPath As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_IsFileExtension(fileName As String, ext As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_GetFileLength(fileName As String) As Integer
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_GetFileExtension(fileName As String) As IntPtr
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_GetFileName(filePath As String) As IntPtr
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_GetFileNameWithoutExt(filePath As String) As IntPtr
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_GetDirectoryPath(filePath As String) As IntPtr
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_GetPrevDirectoryPath(dirPath As String) As IntPtr
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetWorkingDirectory() As IntPtr
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetApplicationDirectory() As IntPtr
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_MakeDirectory(dirPath As String) As Integer
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_ChangeDirectory(dir As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_IsPathFile(path As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_IsFileNameValid(fileName As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
#End Region

#Region "Raylib rcore — Window state & control (Batch core-C1)"
    ' Raw raylib window lifecycle/state/flag control, coexisting with the engine's MANAGED lifecycle
    ' (Framework_Initialize/ShouldClose/Shutdown). No wrapper collisions — all 24 bind plain (import name == export name).
    ' ⛔ Device-dependent: a real GL window must exist for the setters/state queries to be meaningful. bool returns are I1;
    ' the unsigned-int state flags map to UInteger; SetWindowOpacity takes a Single. SetWindowIcon takes an Image BY VALUE;
    ' SetWindowIcons takes the address of a pinned Image() (IntPtr) plus a count. GetWindowHandle returns the native OS
    ' window handle As IntPtr. InitWindow's title marshals as Ansi. ToggleFullscreen/ToggleBorderlessWindowed/SetWindowSize/
    ' SetWindowMinSize/SetWindowTitle are already bound elsewhere in this file and are intentionally NOT re-declared here.
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_InitWindow(width As Integer, height As Integer, title As String)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_CloseWindow()
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_WindowShouldClose() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsWindowReady() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsWindowFullscreen() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsWindowHidden() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsWindowMinimized() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsWindowMaximized() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsWindowFocused() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsWindowResized() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsWindowState(flag As UInteger) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetWindowState(flags As UInteger)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_ClearWindowState(flags As UInteger)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_MaximizeWindow()
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_MinimizeWindow()
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_RestoreWindow()
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetWindowIcon(image As Image)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetWindowIcons(images As IntPtr, count As Integer)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetWindowPosition(x As Integer, y As Integer)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetWindowMonitor(monitor As Integer)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetWindowMaxSize(width As Integer, height As Integer)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetWindowOpacity(opacity As Single)
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetWindowFocused()
    End Sub
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetWindowHandle() As IntPtr
    End Function
#End Region

#Region "Raylib rcore — Window/monitor query & clipboard (Batch core-C2)"
    ' Raw rcore query getters + clipboard. GetScreenWidth/Height, GetMonitor{Width,Height,Count,RefreshRate} and
    ' GetCurrentMonitor are already bound above (managed monitor region) and are NOT re-declared here. Vector2/Image
    ' returns marshal by value; const char* returns come back as IntPtr and are copied with PtrToStringAnsi (never an
    ' LPStr String return — that would free raylib-owned memory); SetClipboardText marshals its input Ansi.

    ''' <summary>Gets current render width (considers HiDPI)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetRenderWidth() As Integer
    End Function

    ''' <summary>Gets current render height (considers HiDPI)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetRenderHeight() As Integer
    End Function

    ''' <summary>Gets the specified monitor's position</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetMonitorPosition(monitor As Integer) As Vector2
    End Function

    ''' <summary>Gets the specified monitor's physical width in millimetres</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetMonitorPhysicalWidth(monitor As Integer) As Integer
    End Function

    ''' <summary>Gets the specified monitor's physical height in millimetres</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetMonitorPhysicalHeight(monitor As Integer) As Integer
    End Function

    ''' <summary>Gets the window position XY on the monitor</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetWindowPosition() As Vector2
    End Function

    ''' <summary>Gets the window DPI scale factor</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetWindowScaleDPI() As Vector2
    End Function

    ''' <summary>Raw const char* export for the monitor name (use GetMonitorName for a String)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetMonitorName(monitor As Integer) As IntPtr
    End Function

    ''' <summary>Gets the human-readable name of the specified monitor</summary>
    Public Function GetMonitorName(monitor As Integer) As String
        Dim ptr = Framework_GetMonitorName(monitor)
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function

    ''' <summary>Sets the clipboard text content</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_SetClipboardText(text As String)
    End Sub

    ''' <summary>Raw const char* export for the clipboard text (use GetClipboardText for a String)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetClipboardText() As IntPtr
    End Function

    ''' <summary>Gets the clipboard text content</summary>
    Public Function GetClipboardText() As String
        Dim ptr = Framework_GetClipboardText()
        If ptr = IntPtr.Zero Then Return ""
        Return Marshal.PtrToStringAnsi(ptr)
    End Function

    ''' <summary>Gets the clipboard image content (Image by value; free with UnloadImage)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetClipboardImage() As Image
    End Function

    ''' <summary>Enables waiting for events on EndDrawing (no automatic polling)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_EnableEventWaiting()
    End Sub

    ''' <summary>Disables waiting for events on EndDrawing (automatic polling)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DisableEventWaiting()
    End Sub
#End Region

#Region "Raylib rcore — Timing/frame + Random + Misc + input stragglers (Batch core-C6)"
    ' Raw rcore frame-control, RNG, misc, and the 2 input stragglers. SetTargetFPS/GetFrameTime/GetTime/GetFPS/
    ' TakeScreenshot/MemFree are already bound elsewhere and are NOT re-declared here. TraceLog is variadic in raylib;
    ' the engine exports a fixed 2-arg forwarder (routes text through "%s"), so this binds as (Integer, String) + Ansi.
    ' Random-sequence and Mem* returns are raylib-heap pointers: LoadRandomSequence -> IntPtr freed with
    ' UnloadRandomSequence (the managed LoadRandomSequence helper copies to Integer() then frees); MemAlloc/MemRealloc ->
    ' IntPtr freed with Framework_MemFree.

    ''' <summary>Swaps the back and front buffers (advanced manual frame control)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SwapScreenBuffer()
    End Sub

    ''' <summary>Registers all input events (advanced manual frame control)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_PollInputEvents()
    End Sub

    ''' <summary>Halts execution for the given number of seconds</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_WaitTime(seconds As Double)
    End Sub

    ''' <summary>Sets the seed for the random number generator</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetRandomSeed(seed As UInteger)
    End Sub

    ''' <summary>Gets a random value in [min, max] (both inclusive)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetRandomValue(min As Integer, max As Integer) As Integer
    End Function

    ''' <summary>Raw int* export for a no-repeat random sequence (use LoadRandomSequence for an Integer())</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadRandomSequence(count As UInteger, min As Integer, max As Integer) As IntPtr
    End Function

    ''' <summary>Frees a random sequence returned by Framework_LoadRandomSequence</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadRandomSequence(sequence As IntPtr)
    End Sub

    ''' <summary>Loads a sequence of 'count' non-repeating random values in [min, max]</summary>
    Public Function LoadRandomSequence(count As UInteger, min As Integer, max As Integer) As Integer()
        Dim ptr = Framework_LoadRandomSequence(count, min, max)
        If ptr = IntPtr.Zero Then Return Array.Empty(Of Integer)()
        Dim n = CInt(count)
        Dim result As Integer() = If(n > 0, New Integer(n - 1) {}, Array.Empty(Of Integer)())
        If n > 0 Then Marshal.Copy(ptr, result, 0, n)
        Framework_UnloadRandomSequence(ptr)
        Return result
    End Function

    ''' <summary>Sets the init configuration flags (call before window creation to take effect)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetConfigFlags(flags As UInteger)
    End Sub

    ''' <summary>Opens a URL in the default system browser</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_OpenURL(url As String)
    End Sub

    ''' <summary>Writes a trace-log message at the given level (text routed through "%s" engine-side)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Sub Framework_TraceLog(logLevel As Integer, text As String)
    End Sub

    ''' <summary>Sets the minimum trace-log level threshold</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetTraceLogLevel(logLevel As Integer)
    End Sub

    ''' <summary>Allocates 'size' bytes from raylib's internal allocator (free with Framework_MemFree)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_MemAlloc(size As UInteger) As IntPtr
    End Function

    ''' <summary>Reallocates a raylib-heap buffer to 'size' bytes (free with Framework_MemFree)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_MemRealloc(ptr As IntPtr, size As UInteger) As IntPtr
    End Function

    ''' <summary>Sets gamepad vibration for both motors (duration in seconds)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetGamepadVibration(gamepad As Integer, leftMotor As Single, rightMotor As Single, duration As Single)
    End Sub

    ''' <summary>Gets the touch position XY for a touch point index</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetTouchPosition(index As Integer) As Vector2
    End Function
#End Region

#Region "Raylib rcore — Directory listing & dropped files (Batch core-C9)"
    ' Raw rcore directory/dropped-file queries. FilePathList (Utiliy.vb) is returned BY VALUE and passed BY VALUE to its
    ' matching Unload. The managed String() helpers copy the char** paths out (Marshal.ReadIntPtr + PtrToStringAnsi) BEFORE
    ' calling Unload (which frees the strings), so the copy is taken while the buffer is alive. GetFileModTime returns C
    ' `long` = 32-bit on Win64 -> Integer. Directory listing is headless; dropped-file queries need a window.

    ''' <summary>Raw FilePathList export for a directory listing (use LoadDirectoryFiles for a String())</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadDirectoryFiles(dirPath As String) As FilePathList
    End Function

    ''' <summary>Raw FilePathList export for a filtered/recursive directory listing</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadDirectoryFilesEx(basePath As String, filter As String, <MarshalAs(UnmanagedType.I1)> scanSubdirs As Boolean) As FilePathList
    End Function

    ''' <summary>Frees a FilePathList returned by Framework_LoadDirectoryFiles(Ex)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadDirectoryFiles(files As FilePathList)
    End Sub

    ''' <summary>Checks whether a file has been dropped onto the window (needs a window)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsFileDropped() As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Raw FilePathList export for the dropped files (use LoadDroppedFiles for a String())</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadDroppedFiles() As FilePathList
    End Function

    ''' <summary>Frees/clears the dropped-files list</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadDroppedFiles(files As FilePathList)
    End Sub

    ''' <summary>Gets a file's last-write time (Unix seconds; raylib returns a 32-bit long)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_GetFileModTime(fileName As String) As Integer
    End Function

    ''' <summary>Copies the char** paths out of a FilePathList into a managed String() (no free)</summary>
    Private Function MarshalFilePathList(list As FilePathList) As String()
        Dim n = CInt(list.count)
        If n <= 0 OrElse list.paths = IntPtr.Zero Then Return Array.Empty(Of String)()
        Dim result(n - 1) As String
        For i = 0 To n - 1
            Dim entry = Marshal.ReadIntPtr(list.paths, i * IntPtr.Size)
            result(i) = If(entry = IntPtr.Zero, "", Marshal.PtrToStringAnsi(entry))
        Next
        Return result
    End Function

    ''' <summary>Lists the files in a directory as a managed String() (allocates then frees the native list)</summary>
    Public Function LoadDirectoryFiles(dirPath As String) As String()
        Dim list = Framework_LoadDirectoryFiles(dirPath)
        Try
            Return MarshalFilePathList(list)
        Finally
            Framework_UnloadDirectoryFiles(list)
        End Try
    End Function

    ''' <summary>Lists directory files with an extension filter and optional recursion as a managed String()</summary>
    Public Function LoadDirectoryFilesEx(basePath As String, filter As String, scanSubdirs As Boolean) As String()
        Dim list = Framework_LoadDirectoryFilesEx(basePath, filter, scanSubdirs)
        Try
            Return MarshalFilePathList(list)
        Finally
            Framework_UnloadDirectoryFiles(list)
        End Try
    End Function

    ''' <summary>Returns the dropped file paths as a managed String() (consumes and clears the drop buffer)</summary>
    Public Function LoadDroppedFiles() As String()
        Dim list = Framework_LoadDroppedFiles()
        Try
            Return MarshalFilePathList(list)
        Finally
            Framework_UnloadDroppedFiles(list)
        End Try
    End Function
#End Region

#Region "Raylib rcore — Shader management (Batch core-C4)"
    ' Raw raylib shader API (parity). Shader (Utiliy.vb) = {Integer id, IntPtr locs} returned/passed BY VALUE. GetShaderLocation
    ' and UnloadShader are already bound in the "Shaders" region above as raw passthroughs, so C4 adds the remaining 8:
    ' LoadShader, LoadShaderFromMemory, IsShaderValid, GetShaderLocationAttrib, SetShaderValue(V), SetShaderValueMatrix,
    ' SetShaderValueTexture. SetShaderValue(V) take a const void* -> IntPtr (the caller pins/marshals the payload) plus a
    ' uniformType enum (ShaderUniformDataType). Loading/using shaders needs a GL context (a window).

    ''' <summary>Loads a shader from vertex/fragment shader files (Nothing = raylib default stage)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadShader(vsFileName As String, fsFileName As String) As Shader
    End Function

    ''' <summary>Loads a shader from vertex/fragment shader code strings (Nothing = raylib default stage)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadShaderFromMemory(vsCode As String, fsCode As String) As Shader
    End Function

    ''' <summary>Checks whether a shader is valid (loaded on GPU)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsShaderValid(shader As Shader) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Gets a shader attribute location by name</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_GetShaderLocationAttrib(shader As Shader, attribName As String) As Integer
    End Function

    ''' <summary>Sets a shader uniform value; value points to the payload, uniformType is a ShaderUniformDataType</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetShaderValue(shader As Shader, locIndex As Integer, value As IntPtr, uniformType As Integer)
    End Sub

    ''' <summary>Sets a shader uniform value vector (count elements)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetShaderValueV(shader As Shader, locIndex As Integer, value As IntPtr, uniformType As Integer, count As Integer)
    End Sub

    ''' <summary>Sets a shader uniform value (4x4 matrix, by value)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetShaderValueMatrix(shader As Shader, locIndex As Integer, mat As Matrix)
    End Sub

    ''' <summary>Sets a shader uniform value for a texture sampler2d (by value)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetShaderValueTexture(shader As Shader, locIndex As Integer, texture As Texture2D)
    End Sub
#End Region

#Region "Raylib rcore — Drawing modes & VR simulator (Batch core-C3)"
    ' Raw rcore drawing-mode + VR-simulator functions (BeginMode2D/EndMode2D, BeginTextureMode/EndTextureMode,
    ' BeginShaderMode/EndShaderMode are already bound above). BeginMode3D takes Camera3D by value; BeginBlendMode/
    ' BeginScissorMode take ints. The VR half marshals VrDeviceInfo/VrStereoConfig (Utiliy.vb) — structs with NESTED
    ' fixed-size arrays — BY VALUE. LoadVrStereoConfig RETURNS the non-blittable VrStereoConfig by value (raylib zeroes it
    ' with no GL context; a live window fills it). Begin*Mode calls need a live context.

    ''' <summary>Begins 3D mode with a custom camera (Camera3D by value)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_BeginMode3D(camera As Camera3D)
    End Sub

    ''' <summary>Ends 3D mode and returns to default 2D orthographic mode</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_EndMode3D()
    End Sub

    ''' <summary>Begins a blending mode (alpha, additive, multiplied, subtract, custom)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_BeginBlendMode(mode As Integer)
    End Sub

    ''' <summary>Ends the blending mode (reset to default alpha blending)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_EndBlendMode()
    End Sub

    ''' <summary>Begins scissor mode (defines a screen area for following drawing)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_BeginScissorMode(x As Integer, y As Integer, width As Integer, height As Integer)
    End Sub

    ''' <summary>Ends scissor mode</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_EndScissorMode()
    End Sub

    ''' <summary>Begins stereo rendering (requires the VR simulator; VrStereoConfig by value)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_BeginVrStereoMode(config As VrStereoConfig)
    End Sub

    ''' <summary>Ends stereo rendering (requires the VR simulator)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_EndVrStereoMode()
    End Sub

    ''' <summary>Loads a VR stereo config for VR simulator device parameters (VrDeviceInfo in, VrStereoConfig out, both by value)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadVrStereoConfig(device As VrDeviceInfo) As VrStereoConfig
    End Function

    ''' <summary>Unloads a VR stereo config (VrStereoConfig by value)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadVrStereoConfig(config As VrStereoConfig)
    End Sub
#End Region

#Region "Raylib rcore — Automation events (Batch core-C11)"
    ' Raw rcore automation-event functions. AutomationEventList (Utiliy.vb) = {UInteger,UInteger,IntPtr} blittable, returned
    ' BY VALUE by Load and passed BY VALUE to Unload/Export. AutomationEvent = {UInteger,UInteger, ByValArray SizeConst:=4
    ' Integer()} passed BY VALUE to PlayAutomationEvent. ⛔ SetAutomationEventList takes a POINTER that raylib RETAINS while
    ' recording, so it binds As IntPtr — the caller must pin/allocate the AutomationEventList at a stable address and keep it
    ' alive for the whole recording session. List management + export are headless; recording/replay need the input/frame system.

    ''' <summary>Loads an automation event list from a file (Nothing = new empty list, capacity = MAX_AUTOMATION_EVENTS)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadAutomationEventList(fileName As String) As AutomationEventList
    End Function

    ''' <summary>Unloads an automation event list (frees the raylib-owned events array)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadAutomationEventList(list As AutomationEventList)
    End Sub

    ''' <summary>Exports an automation event list as a text file</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_ExportAutomationEventList(list As AutomationEventList, fileName As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Sets the automation event list to record into. raylib RETAINS this pointer while recording — pass a pinned/
    ''' unmanaged AutomationEventList address and keep it alive until StopAutomationEventRecording.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetAutomationEventList(list As IntPtr)
    End Sub

    ''' <summary>Sets the automation event internal base frame to start recording</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetAutomationEventBaseFrame(frame As Integer)
    End Sub

    ''' <summary>Starts recording automation events (an event list must be set first)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_StartAutomationEventRecording()
    End Sub

    ''' <summary>Stops recording automation events</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_StopAutomationEventRecording()
    End Sub

    ''' <summary>Plays a recorded automation event (AutomationEvent by value; 'evt' avoids the VB Event keyword)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_PlayAutomationEvent(evt As AutomationEvent)
    End Sub
#End Region

#Region "Raylib rcore/raudio — Callbacks (deferred fn-pointers, Batch callbacks)"
    ' Raw raylib callback setters (5 rcore + 5 raudio). Each binding takes an <UnmanagedFunctionPointer(Cdecl)> delegate,
    ' which the marshaler converts to a native function pointer. ⛔ raylib RETAINS the pointer, so the CALLER must keep the
    ' delegate object alive (GC.KeepAlive / a field) for as long as raylib may invoke it — a collected delegate frees the
    ' thunk and the next callback crashes (same lifetime rule as SetAutomationEventList). Pass Nothing to reset a callback
    ' to raylib's default. All const char*/char*/void* callback args are IntPtr (use PtrToStringAnsi for text); C bool
    ' returns are <MarshalAs(I1)> Boolean. TraceLogCallback's args is a va_list (opaque IntPtr on Win64; when the logged
    ' message has no format specifiers, text is the literal message).

    ''' <summary>Custom trace-log callback. text is a const char* (format string); args is a va_list (opaque on Win64).</summary>
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub TraceLogCallback(logLevel As Integer, text As IntPtr, args As IntPtr)

    ''' <summary>Custom binary-file loader. Returns an unsigned char* buffer and writes the size via dataSize. ⛔ raylib later
    ''' frees the buffer with RL_FREE, so a managed callback must return RL_MALLOC-compatible memory (e.g. via Framework_MemAlloc),
    ''' NOT Marshal.AllocHGlobal — a heap mismatch corrupts the heap.</summary>
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Function LoadFileDataCallback(fileName As IntPtr, ByRef dataSize As Integer) As IntPtr

    ''' <summary>Custom binary-file saver. data is a void* of dataSize bytes; returns success.</summary>
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Function SaveFileDataCallback(fileName As IntPtr, data As IntPtr, dataSize As Integer) As <MarshalAs(UnmanagedType.I1)> Boolean

    ''' <summary>Custom text-file loader. Returns a char* string. ⛔ raylib later frees it with RL_FREE, so return
    ''' RL_MALLOC-compatible memory (e.g. via Framework_MemAlloc), NOT Marshal.AllocHGlobal — a heap mismatch corrupts the heap.</summary>
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Function LoadFileTextCallback(fileName As IntPtr) As IntPtr

    ''' <summary>Custom text-file saver. text is a char*; returns success.</summary>
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Function SaveFileTextCallback(fileName As IntPtr, text As IntPtr) As <MarshalAs(UnmanagedType.I1)> Boolean

    ''' <summary>Audio thread callback / processor. bufferData points to 'frames' samples (float for processors).</summary>
    <UnmanagedFunctionPointer(CallingConvention.Cdecl)>
    Public Delegate Sub AudioCallback(bufferData As IntPtr, frames As UInteger)

    ''' <summary>Sets a custom trace-log message callback (Nothing = raylib default). Keep the delegate alive.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetTraceLogCallback(callback As TraceLogCallback)
    End Sub

    ''' <summary>Sets a custom binary-file data loader (Nothing = raylib default). Keep the delegate alive.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetLoadFileDataCallback(callback As LoadFileDataCallback)
    End Sub

    ''' <summary>Sets a custom binary-file data saver (Nothing = raylib default). Keep the delegate alive.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetSaveFileDataCallback(callback As SaveFileDataCallback)
    End Sub

    ''' <summary>Sets a custom text-file loader (Nothing = raylib default). Keep the delegate alive.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetLoadFileTextCallback(callback As LoadFileTextCallback)
    End Sub

    ''' <summary>Sets a custom text-file saver (Nothing = raylib default). Keep the delegate alive.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetSaveFileTextCallback(callback As SaveFileTextCallback)
    End Sub

    ''' <summary>Sets the audio-thread callback for a stream (AudioStream by value). Keep the delegate alive.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetAudioStreamCallback(stream As AudioStream, callback As AudioCallback)
    End Sub

    ''' <summary>Attaches an audio-stream processor (receives samples as float). Keep the delegate alive.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AttachAudioStreamProcessor(stream As AudioStream, processor As AudioCallback)
    End Sub

    ''' <summary>Detaches an audio-stream processor (pass the same delegate used to attach).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DetachAudioStreamProcessor(stream As AudioStream, processor As AudioCallback)
    End Sub

    ''' <summary>Attaches a processor to the whole audio pipeline (receives mixed samples as float). Keep the delegate alive.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_AttachAudioMixedProcessor(processor As AudioCallback)
    End Sub

    ''' <summary>Detaches a whole-pipeline processor (pass the same delegate used to attach).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DetachAudioMixedProcessor(processor As AudioCallback)
    End Sub
#End Region

#Region "Raylib rgestures — Gestures & touch handling (Batch rgestures)"
    ' Raw rgestures functions. flags/gesture are bit-flag UIntegers (GESTURE_TAP=1, GESTURE_DRAG=8, ...). Gesture state is
    ' updated by PollInputEvents under a window; the getters are pure reads so they return zero/default headless.
    ' GetGestureDragVector/GetGesturePinchVector return Vector2 BY VALUE (the raw-Vector2-return idiom from Batch C2).

    ''' <summary>Enables a set of gestures using bit flags (GESTURE_* values OR'd together)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetGesturesEnabled(flags As UInteger)
    End Sub

    ''' <summary>Checks whether a specific gesture has been detected</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsGestureDetected(gesture As UInteger) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Gets the latest detected gesture (GESTURE_* value; GESTURE_NONE = 0)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetGestureDetected() As Integer
    End Function

    ''' <summary>Gets the gesture hold time in seconds</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetGestureHoldDuration() As Single
    End Function

    ''' <summary>Gets the gesture drag vector (Vector2 by value)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetGestureDragVector() As Vector2
    End Function

    ''' <summary>Gets the gesture drag angle</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetGestureDragAngle() As Single
    End Function

    ''' <summary>Gets the gesture pinch delta (Vector2 by value)</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetGesturePinchVector() As Vector2
    End Function

    ''' <summary>Gets the gesture pinch angle</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetGesturePinchAngle() As Single
    End Function
#End Region

#Region "Raylib rcamera — Camera system update (Batch rcamera)"
    ' Raw rcamera functions. raylib's Camera is a typedef of Camera3D, passed as Camera* and MUTATED IN PLACE — so it binds
    ' ByRef Camera3D (Camera3D is blittable, so the marshaler pins it and the mutation propagates back to the caller).
    ' UpdateCamera reads input for the built-in modes (headless / CAMERA_CUSTOM = no-op); UpdateCameraPro applies the
    ' movement/rotation/zoom args directly via raymath (no input, no GL) so it is deterministic headless. movement/rotation
    ' are Vector3 BY VALUE, mode is an Integer, zoom is a Single. No new struct (Camera3D/Vector3 already defined).

    ''' <summary>Updates the camera position/orientation for the selected mode (Camera3D mutated in place).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UpdateCamera(ByRef camera As Camera3D, mode As Integer)
    End Sub

    ''' <summary>Updates the camera with explicit movement/rotation/zoom (Camera3D mutated in place; Vector3 args by value).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UpdateCameraPro(ByRef camera As Camera3D, movement As Vector3, rotation As Vector3, zoom As Single)
    End Sub
#End Region

#Region "Raylib rmodels — 3D collision detection (Batch models-collision)"
    ' The geometric-collision half of rmodels: pure raymath, no GL/device — deterministic headless. New structs BoundingBox
    ' (2 Vector3) and RayCollision (I1 hit + Single distance + 2 Vector3) live in Utiliy.vb, passed/returned BY VALUE.
    ' The Check* predicates return C bool -> <MarshalAs(I1)> Boolean. GetRayCollisionMesh is deferred to the mesh sub-batch
    ' (it needs the Mesh struct); everything here uses only Vector3/Ray/BoundingBox/RayCollision.

    ''' <summary>Checks collision between two spheres.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CheckCollisionSpheres(center1 As Vector3, radius1 As Single, center2 As Vector3, radius2 As Single) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Checks collision between two bounding boxes.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CheckCollisionBoxes(box1 As BoundingBox, box2 As BoundingBox) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Checks collision between a bounding box and a sphere.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_CheckCollisionBoxSphere(box As BoundingBox, center As Vector3, radius As Single) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Gets collision info between a ray and a sphere (RayCollision returned by value).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetRayCollisionSphere(ray As Ray, center As Vector3, radius As Single) As RayCollision
    End Function

    ''' <summary>Gets collision info between a ray and a bounding box (RayCollision returned by value).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetRayCollisionBox(ray As Ray, box As BoundingBox) As RayCollision
    End Function

    ''' <summary>Gets collision info between a ray and a triangle (RayCollision returned by value).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetRayCollisionTriangle(ray As Ray, p1 As Vector3, p2 As Vector3, p3 As Vector3) As RayCollision
    End Function

    ''' <summary>Gets collision info between a ray and a quad (RayCollision returned by value).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetRayCollisionQuad(ray As Ray, p1 As Vector3, p2 As Vector3, p3 As Vector3, p4 As Vector3) As RayCollision
    End Function
#End Region

#Region "Raylib rmodels — Basic 3D shapes drawing (Batch models-shapes)"
    ' The 20 basic-3d-shapes draws (DrawGrid already bound elsewhere). Color is expanded to r,g,b,a Bytes (the 2D-shapes
    ' convention, matching Framework_DrawLineStrip/ClearBackground); Vector3/Vector2/Ray by value; DrawTriangleStrip3D takes
    ' a Vector3() array (const Vector3* passthrough). All Subs (void). These DRAW via rlgl -> a live GL context is required,
    ' so correctness lives in an [Integration] test; the parity guard is headless.

    ''' <summary>Draws a line in 3D world space.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawLine3D(startPos As Vector3, endPos As Vector3, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a point in 3D space (a small line).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawPoint3D(position As Vector3, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a circle in 3D world space.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawCircle3D(center As Vector3, radius As Single, rotationAxis As Vector3, rotationAngle As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a color-filled triangle (counter-clockwise winding).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTriangle3D(v1 As Vector3, v2 As Vector3, v3 As Vector3, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a triangle strip defined by an array of points (const Vector3*).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawTriangleStrip3D(points As Vector3(), pointCount As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a cube.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawCube(position As Vector3, width As Single, height As Single, length As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a cube (Vector3 size version).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawCubeV(position As Vector3, size As Vector3, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws cube wires.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawCubeWires(position As Vector3, width As Single, height As Single, length As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws cube wires (Vector3 size version).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawCubeWiresV(position As Vector3, size As Vector3, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a sphere.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawSphere(centerPos As Vector3, radius As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a sphere with extended parameters (rings/slices).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawSphereEx(centerPos As Vector3, radius As Single, rings As Integer, slices As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws sphere wires (rings/slices).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawSphereWires(centerPos As Vector3, radius As Single, rings As Integer, slices As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a cylinder/cone.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawCylinder(position As Vector3, radiusTop As Single, radiusBottom As Single, height As Single, slices As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a cylinder with base at startPos and top at endPos.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawCylinderEx(startPos As Vector3, endPos As Vector3, startRadius As Single, endRadius As Single, sides As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws cylinder/cone wires.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawCylinderWires(position As Vector3, radiusTop As Single, radiusBottom As Single, height As Single, slices As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws cylinder wires with base at startPos and top at endPos.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawCylinderWiresEx(startPos As Vector3, endPos As Vector3, startRadius As Single, endRadius As Single, sides As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a capsule with the centers of its sphere caps at startPos and endPos.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawCapsule(startPos As Vector3, endPos As Vector3, radius As Single, slices As Integer, rings As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws capsule wireframe with the centers of its sphere caps at startPos and endPos.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawCapsuleWires(startPos As Vector3, endPos As Vector3, radius As Single, slices As Integer, rings As Integer, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a plane in the XZ axis.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawPlane(centerPos As Vector3, size As Vector2, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a ray line.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawRay(ray As Ray, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
#End Region

#Region "Raylib rmodels — Mesh generation & management (Batch models-mesh)"
    ' The mesh half of rmodels: 11 GenMesh* generators + 7 mesh-management fns + GetRayCollisionMesh (deferred here from the
    ' collision batch — it needs Mesh). New struct Mesh (Utiliy.vb) is a big blittable struct (int counts + raylib-owned
    ' array pointers as IntPtr + GL ids); passed/returned BY VALUE, mutated in place via ByRef for UploadMesh/GenMeshTangents.
    ' GenMesh* upload to GPU internally (live GL context required → correctness = Integration); GetMeshBoundingBox and
    ' GetRayCollisionMesh are pure math (headless oracles on a hand-built Mesh). C bool -> <MarshalAs(I1)> Boolean; file-path
    ' char* -> CharSet.Ansi String. DrawMesh/DrawMeshInstanced are deferred to the materials batch (they take a Material).

    ''' <summary>Generates a polygonal mesh.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenMeshPoly(sides As Integer, radius As Single) As Mesh
    End Function

    ''' <summary>Generates a plane mesh (with subdivisions).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenMeshPlane(width As Single, length As Single, resX As Integer, resZ As Integer) As Mesh
    End Function

    ''' <summary>Generates a cuboid mesh.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenMeshCube(width As Single, height As Single, length As Single) As Mesh
    End Function

    ''' <summary>Generates a standard sphere mesh.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenMeshSphere(radius As Single, rings As Integer, slices As Integer) As Mesh
    End Function

    ''' <summary>Generates a half-sphere mesh (no bottom cap).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenMeshHemiSphere(radius As Single, rings As Integer, slices As Integer) As Mesh
    End Function

    ''' <summary>Generates a cylinder mesh.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenMeshCylinder(radius As Single, height As Single, slices As Integer) As Mesh
    End Function

    ''' <summary>Generates a cone/pyramid mesh.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenMeshCone(radius As Single, height As Single, slices As Integer) As Mesh
    End Function

    ''' <summary>Generates a torus mesh.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenMeshTorus(radius As Single, size As Single, radSeg As Integer, sides As Integer) As Mesh
    End Function

    ''' <summary>Generates a trefoil-knot mesh.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenMeshKnot(radius As Single, size As Single, radSeg As Integer, sides As Integer) As Mesh
    End Function

    ''' <summary>Generates a heightmap mesh from image data.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenMeshHeightmap(heightmap As Image, size As Vector3) As Mesh
    End Function

    ''' <summary>Generates a cubes-based map mesh from image data.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GenMeshCubicmap(cubicmap As Image, cubeSize As Vector3) As Mesh
    End Function

    ''' <summary>Uploads mesh vertex data to the GPU and fills in VAO/VBO ids (mutates the mesh in place).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UploadMesh(ByRef mesh As Mesh, <MarshalAs(UnmanagedType.I1)> dynamic As Boolean)
    End Sub

    ''' <summary>Updates mesh vertex data in the GPU for a specific buffer index.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UpdateMeshBuffer(mesh As Mesh, index As Integer, data As IntPtr, dataSize As Integer, offset As Integer)
    End Sub

    ''' <summary>Unloads mesh data from CPU and GPU.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadMesh(mesh As Mesh)
    End Sub

    ''' <summary>Computes mesh bounding-box limits (BoundingBox returned by value).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetMeshBoundingBox(mesh As Mesh) As BoundingBox
    End Function

    ''' <summary>Computes mesh tangents (mutates the mesh in place, allocating the tangents array).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_GenMeshTangents(ByRef mesh As Mesh)
    End Sub

    ''' <summary>Exports mesh data to a file; returns True on success.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_ExportMesh(mesh As Mesh, fileName As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Exports mesh as a code file (.h) of vertex-attribute arrays; returns True on success.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_ExportMeshAsCode(mesh As Mesh, fileName As String) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Gets collision info between a ray and a mesh under a transform (RayCollision returned by value).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetRayCollisionMesh(ray As Ray, mesh As Mesh, transform As Matrix) As RayCollision
    End Function
#End Region

#Region "Raylib rmodels — Model loading & drawing (Batch models-model)"
    ' 5 model-management fns + 10 model/billboard draws. New struct Model (Utiliy.vb): embedded Matrix + int counts +
    ' raylib-owned pointers as IntPtr, fully blittable (120 B), passed/returned BY VALUE (LoadModel/LoadModelFromMesh return
    ' it via hidden-sret). Draw fns expand Color -> r,g,b,a Bytes (the models-draw convention); Camera3D/Texture2D/Rectangle/
    ' Vector3/Vector2 by value. ⚠ IsModelValid derefs model.meshes[i] for meshCount iterations with no null-guard (raylib 5.5),
    ' so only a zeroed/empty model (meshCount 0 -> False) is headless-safe; a real True needs a GPU-loaded model. The draws +
    ' LoadModel/LoadModelFromMesh need a live GL context (Integration). LoadModel path -> CharSet.Ansi String.

    ''' <summary>Loads a model from files (meshes and materials); Model returned by value.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadModel(fileName As String) As Model
    End Function

    ''' <summary>Loads a model from a generated mesh (default material); Model returned by value.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadModelFromMesh(mesh As Mesh) As Model
    End Function

    ''' <summary>Checks whether a model is valid (meshes/materials loaded).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsModelValid(model As Model) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Unloads a model (including its meshes) from RAM/VRAM.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadModel(model As Model)
    End Sub

    ''' <summary>Computes a model's bounding box (all meshes); BoundingBox returned by value.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_GetModelBoundingBox(model As Model) As BoundingBox
    End Function

    ''' <summary>Draws a model (with texture if set).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawModel(model As Model, position As Vector3, scale As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a model with extended parameters.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawModelEx(model As Model, position As Vector3, rotationAxis As Vector3, rotationAngle As Single, scale As Vector3, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a model as wireframe.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawModelWires(model As Model, position As Vector3, scale As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a model as wireframe with extended parameters.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawModelWiresEx(model As Model, position As Vector3, rotationAxis As Vector3, rotationAngle As Single, scale As Vector3, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a model as points.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawModelPoints(model As Model, position As Vector3, scale As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a model as points with extended parameters.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawModelPointsEx(model As Model, position As Vector3, rotationAxis As Vector3, rotationAngle As Single, scale As Vector3, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a bounding box (wires).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawBoundingBox(box As BoundingBox, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a billboard texture.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawBillboard(camera As Camera3D, texture As Texture2D, position As Vector3, scale As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a billboard texture defined by a source rectangle.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawBillboardRec(camera As Camera3D, texture As Texture2D, source As Rectangle, position As Vector3, size As Vector2, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub

    ''' <summary>Draws a billboard texture defined by a source rectangle and rotation.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawBillboardPro(camera As Camera3D, texture As Texture2D, source As Rectangle, position As Vector3, up As Vector3, size As Vector2, origin As Vector2, rotation As Single, r As Byte, g As Byte, b As Byte, a As Byte)
    End Sub
#End Region

#Region "Raylib rmodels — Materials + material-drawn meshes (Batch models-materials)"
    ' 6 material fns + DrawMesh/DrawMeshInstanced (relocated from the mesh sub-batch — they take a Material BY VALUE, and
    ' LoadMaterialDefault finally provides a valid one to draw with). New structs Material (40 B) + MaterialMap (28 B) in
    ' Utiliy.vb, both blittable and passed/returned BY VALUE where raylib does. LoadMaterials returns the raylib-owned
    ' Material* array as IntPtr and writes the element count through ByRef materialCount (no per-element marshaling — the array
    ' stays engine-owned). SetMaterialTexture/SetModelMeshMaterial mutate a Material/Model through a ByRef pointer.
    ' DrawMeshInstanced takes a const Matrix* transforms array -> Matrix() LPArray. IsMaterialValid is headless-safe on a
    ' zeroed Material (checks the shader id, no deref); LoadMaterialDefault + the two draws need a live GL context (Integration).
    ' LoadMaterials path -> CharSet.Ansi String.

    ''' <summary>Loads materials from a model file; returns the raylib-owned Material* array as IntPtr and the count via ByRef.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadMaterials(fileName As String, ByRef materialCount As Integer) As IntPtr
    End Function

    ''' <summary>Loads the default material (DIFFUSE/SPECULAR/NORMAL maps); Material returned by value.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_LoadMaterialDefault() As Material
    End Function

    ''' <summary>Checks whether a material is valid (shader assigned, map textures loaded).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsMaterialValid(material As Material) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function

    ''' <summary>Unloads a material from GPU memory (VRAM).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadMaterial(material As Material)
    End Sub

    ''' <summary>Sets the texture for a material map type (MATERIAL_MAP_DIFFUSE, ...); mutates the material in place.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetMaterialTexture(ByRef material As Material, mapType As Integer, texture As Texture2D)
    End Sub

    ''' <summary>Sets the material index used by a model's mesh; mutates the model in place.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_SetModelMeshMaterial(ByRef model As Model, meshId As Integer, materialId As Integer)
    End Sub

    ''' <summary>Draws a 3D mesh with a material and transform.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawMesh(mesh As Mesh, material As Material, transform As Matrix)
    End Sub

    ''' <summary>Draws multiple mesh instances with a material and per-instance transforms.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_DrawMeshInstanced(mesh As Mesh, material As Material, transforms As Matrix(), instances As Integer)
    End Sub
#End Region

#Region "Raylib rmodels — Model animations (Batch models-animations, CLOSES rmodels)"
    ' 6 fns closing the rmodels module. New struct ModelAnimation (56 B) in Utiliy.vb, passed BY VALUE to Update*/Unload
    ' (single)/IsValid; its bones/framePoses stay raylib-owned pointers (IntPtr). LoadModelAnimations returns the raylib-owned
    ' ModelAnimation* array as IntPtr + writes the count through ByRef animCount (CharSet.Ansi path); UnloadModelAnimations
    ' takes that array pointer + count back. Model by value on Update*/IsValid; IsModelAnimationValid -> <MarshalAs(I1)>
    ' Boolean. BoneInfo/Transform (also new in Utiliy.vb) appear only behind ModelAnimation's/Model's pointers. Update* need a
    ' real animated model asset; the load/unload/validate paths have deref-free empty cases (see the tests).

    ''' <summary>Loads model animations from a file; returns the raylib-owned ModelAnimation* array as IntPtr and the count via ByRef.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl, CharSet:=CharSet.Ansi)>
    Public Function Framework_LoadModelAnimations(fileName As String, ByRef animCount As Integer) As IntPtr
    End Function

    ''' <summary>Updates a model's animation pose on the CPU for the given frame.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UpdateModelAnimation(model As Model, anim As ModelAnimation, frame As Integer)
    End Sub

    ''' <summary>Updates a model's animation bone matrices for the given frame (GPU skinning).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UpdateModelAnimationBones(model As Model, anim As ModelAnimation, frame As Integer)
    End Sub

    ''' <summary>Unloads a single animation's data.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadModelAnimation(anim As ModelAnimation)
    End Sub

    ''' <summary>Unloads a raylib-owned ModelAnimation array (pass the IntPtr + count from LoadModelAnimations).</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Sub Framework_UnloadModelAnimations(animations As IntPtr, animCount As Integer)
    End Sub

    ''' <summary>Checks whether an animation's skeleton matches a model's.</summary>
    <DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>
    Public Function Framework_IsModelAnimationValid(model As Model, anim As ModelAnimation) As <MarshalAs(UnmanagedType.I1)> Boolean
    End Function
#End Region

End Module

