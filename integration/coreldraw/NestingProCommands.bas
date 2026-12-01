Attribute VB_Name = "NestingProCommands"
Option Explicit

Private Const AppSettings As String = "NestingPro"
Private Const BridgeSection As String = "CorelDRAW 2021"

Public Sub TrueShapeNesting()
    Launch "--write true --interactive"
End Sub

Public Sub RectangleNesting()
    Launch "--write rectangle --interactive"
End Sub

Public Sub Multiply()
    Launch "--write multiply --interactive"
End Sub

Public Sub SmartDivide()
    AdvancedSmartDivide
End Sub

Public Sub QuickSmartDivide()
    Launch "--smart-divide --quick"
End Sub

Public Sub AdvancedSmartDivide()
    Launch "--smart-divide --apply"
End Sub

Public Sub AnalyzeSelection()
    Launch "--smart-divide"
End Sub

Public Sub RepairBrokenCurves()
    Launch "--smart-divide --repair --interactive"
End Sub

Public Sub CadTools()
    Launch "--write cad --interactive"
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
    Launch "--write validate"
End Sub

Public Sub Settings()
    Dim current As String
    Dim candidate As String
    current = GetSetting(AppSettings, BridgeSection, "Executable", "")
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

Private Sub Launch(ByVal arguments As String)
    On Error GoTo Failed
    If Application.VersionMajor <> 23 Or Application.Documents.Count = 0 Then
        MsgBox "Open a drawing in CorelDRAW 2021.", vbInformation, AppSettings
        Exit Sub
    End If
    If ActiveDocument.SelectionRange.Count = 0 Then
        MsgBox "Select the source vectors first.", vbInformation, AppSettings
        Exit Sub
    End If

    Dim executable As String
    executable = GetSetting(AppSettings, BridgeSection, "Executable", "")
    If Not BridgeExists(executable) Then
        Settings
        executable = GetSetting(AppSettings, BridgeSection, "Executable", "")
        If Not BridgeExists(executable) Then Exit Sub
    End If
    Dim process As Double
    process = Shell(Quote(executable) & " " & arguments & " --activate --context " & Quote(SelectionContext()), vbNormalFocus)
    Exit Sub
Failed:
    MsgBox Err.Description, vbExclamation, AppSettings
End Sub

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
