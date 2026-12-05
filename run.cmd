@echo off
rem Builds the C# assembly and launches the desktop pet. Right-click the pet to quit.
rem Extra arguments go to the pet, e.g. in PowerShell:  .\run.cmd --pack packs\mychar
cd /d "%~dp0"
"C:\Program Files\dotnet\dotnet.exe" build LucioO.csproj -v q -nologo || (pause & exit /b 1)
start "" "%LOCALAPPDATA%\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path . -- %*
