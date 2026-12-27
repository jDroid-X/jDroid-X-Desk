' ============================================================================
' jDroid-X-Desk Legacy VBS Forwarder (Deprecated)
' Bypasses VBScript runtime & delegates immediately to Native PowerShell Supervisor
' Subsystem: GUI (wscript.exe) -> 100% Zero Command Prompt Windows, Zero WSH Errors
' ============================================================================
On Error Resume Next
Dim WshShell, fso, scriptDir, wsDir, args, i
Set WshShell = CreateObject("WScript.Shell")
Set fso = CreateObject("Scripting.FileSystemObject")

scriptDir = fso.GetParentFolderName(WScript.ScriptFullName)
wsDir = scriptDir

args = ""
If WScript.Arguments.Count > 0 Then
    For i = 0 To WScript.Arguments.Count - 1
        args = args & " " & WScript.Arguments(i)
    Next
End If

WshShell.Run "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File """ & wsDir & "\DeskBridge\scripts\run-services.ps1""" & args, 0, False
WScript.Quit 0
