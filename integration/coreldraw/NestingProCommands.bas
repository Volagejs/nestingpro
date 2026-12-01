Attribute VB_Name = "NestingProCommands"
Option Explicit

Private Const AppSettings As String = "NestingPro"
Private Const BridgeSection As String = "CorelDRAW 2026"

Public Sub ShowWorkspace()
    On Error GoTo Failed
    Const panelId As String = "6811668b-89fc-4e51-b26e-7ef3eb0eddfd"
    Dim bridge As String, assembly As String
    bridge = InstalledBridge()
    If Len(bridge) = 0 Then Err.Raise 53, , "Install the Nesting Pro CorelDRAW integration."
    assembly = Left$(bridge, InStrRev(bridge, "\")) & "NestingPro.Workspace.dll"
    If Len(Dir$(assembly)) = 0 Then Err.Raise 53, , "Install the Nesting Pro CorelDRAW panel."
    With Application.FrameWork
        If Not .IsDockerVisible(panelId) Then
            On Error Resume Next
            .ShowDocker panelId
            Err.Clear
            On Error GoTo Failed
            If Not .IsDockerVisible(panelId) Then
                .AddDocker panelId, "NestingPro", assembly
                .ShowDocker panelId
            End If
        End If
    End With
    Exit Sub
Failed:
    MsgBox Err.Description, vbExclamation, AppSettings
End Sub

Public Sub TrueShapeNesting()
    Launch "--studio TrueShape", vbHide
End Sub

Public Sub RectangleNesting()
    Launch "--studio Rectangle", vbHide
End Sub

Public Sub Multiply()
    Launch "--studio Multiply", vbHide
End Sub

Public Sub SmartDivide()
    Launch "--smart-divide --letters", vbHide
End Sub

Public Sub QuickSmartDivide()
    Launch "--smart-divide --quick"
End Sub

Public Sub AdvancedSmartDivide()
    Launch "--studio SmartDivide", vbHide
End Sub

Public Sub AnalyzeSelection()
    Launch "--smart-divide"
End Sub

Public Sub RepairBrokenCurves()
    Launch "--smart-divide --repair --interactive"
End Sub

Public Sub CadTools()
    Launch "--studio CadTools", vbHide
End Sub

Public Sub DogBoneInner()
    RunCad "dogbone-inner"
End Sub

Public Sub DogBoneOuter()
    RunCad "dogbone-outer"
End Sub

Public Sub QuickExtendNodes()
    RunCad "extend"
End Sub

Public Sub TBoneCorners()
    RunCad "tbone"
End Sub

Public Sub Fillet()
    RunCad "fillet"
End Sub

Public Sub InvertedFillet()
    RunCad "inverted-fillet"
End Sub

Public Sub Chamfer()
    RunCad "chamfer"
End Sub

Public Sub KerfCompensation()
    RunCad "kerf"
End Sub

Public Sub StartEndNodeExtension()
    RunCad "lead"
End Sub

Public Sub GeometryValidation()
    Launch "--write validate --interactive", vbHide
End Sub

Public Sub Settings()
    Dim current As String
    Dim candidate As String
    current = InstalledBridge()
    If Len(current) > 0 Then
        MsgBox "Windows Installer manages the CorelDRAW bridge:" & vbCrLf & current, vbInformation, AppSettings
        Exit Sub
    End If
    current = BridgeExecutable()
    candidate = Trim$(InputBox("Full path to NestingPro.CorelBridge.exe", AppSettings, current))
    If Len(candidate) = 0 Then Exit Sub
    If Not BridgeExists(candidate) Then
        MsgBox "Choose the built NestingPro.CorelBridge.exe.", vbExclamation, AppSettings
        Exit Sub
    End If
    SaveSetting AppSettings, BridgeSection, "Executable", candidate
End Sub

Public Function BridgeVersion() As String
    BridgeVersion = "NestingPro/10"
End Function

Private Sub RunCad(ByVal operation As String)
    Launch "--write cad --interactive --operation " & operation
End Sub

Private Sub Launch(ByVal arguments As String, Optional ByVal windowStyle As VbAppWinStyle = vbNormalFocus)
    On Error GoTo Failed
    If Application.VersionMajor <> 27 Or Application.Documents.Count = 0 Then
        MsgBox "Open a drawing in CorelDRAW 2026.", vbInformation, AppSettings
        Exit Sub
    End If
    If ActiveDocument.SelectionRange.Count = 0 Then
        MsgBox "Select the source vectors first.", vbInformation, AppSettings
        Exit Sub
    End If

    Dim executable As String
    executable = BridgeExecutable()
    If Not BridgeExists(executable) Then
        Settings
        executable = BridgeExecutable()
        If Not BridgeExists(executable) Then Exit Sub
    End If
    Dim process As Double
    process = Shell(Quote(executable) & " " & arguments & " --activate --context " & Quote(SelectionContext()), windowStyle)
    Exit Sub
Failed:
    MsgBox Err.Description, vbExclamation, AppSettings
End Sub

Private Function BridgeExecutable() As String
    Dim candidate As String
    candidate = InstalledBridge()
    If Len(candidate) > 0 Then
        BridgeExecutable = candidate
        Exit Function
    End If
    candidate = GetSetting(AppSettings, BridgeSection, "Executable", "")
    If BridgeExists(candidate) Then BridgeExecutable = candidate
End Function

Private Function InstalledBridge() As String
    On Error GoTo MissingInstall
    Dim registry As Object
    Dim candidate As String
    Set registry = CreateObject("WScript.Shell")
    candidate = CStr(registry.RegRead("HKCU\Software\NestingPro\Installer\BridgePath"))
    If BridgeExists(candidate) Then InstalledBridge = candidate
MissingInstall:
End Function

Private Function SelectionContext() As String
    Dim doc As Document
    Dim selected As ShapeRange
    Dim index As Long
    Dim ids As String
    Dim identifier As Double
    Set doc = ActiveDocument
    Set selected = doc.SelectionRange
    For index = 1 To selected.Count
        If index > 1 Then ids = ids & ","
        identifier = CDbl(selected(index).StaticID)
        If identifier < 0 Then identifier = identifier + 4294967296#
        ids = ids & Format$(identifier, "0")
    Next index
    SelectionContext = CStr(doc.ActiveWindow.Handle) & ":" & CStr(doc.Index) & ":" & CStr(doc.ActivePage.Index) & ":" & ids
End Function

Private Function BridgeExists(ByVal executable As String) As Boolean
    On Error GoTo InvalidPath
    If Len(executable) = 0 Or InStr(executable, Chr$(34)) > 0 Then Exit Function
    If InStr(executable, "*") > 0 Or InStr(executable, "?") > 0 Then Exit Function
    If StrComp(Mid$(executable, InStrRev(executable, "\") + 1), "NestingPro.CorelBridge.exe", vbTextCompare) <> 0 Then Exit Function
    If Not (Mid$(executable, 2, 2) = ":\" Or Left$(executable, 2) = "\\") Then Exit Function
    BridgeExists = Len(Dir$(executable)) > 0
    Exit Function
InvalidPath:
    BridgeExists = False
End Function

Private Function Quote(ByVal text As String) As String
    Quote = Chr$(34) & text & Chr$(34)
End Function
