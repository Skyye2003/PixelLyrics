@echo off
setlocal
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_CLI_HOME=%~dp0.tools\home"
set "RELEASE_EXE=%~dp0PixelLyrics.Probe\bin\Release\net10.0-windows10.0.19041.0\PixelLyrics.Probe.exe"
set "RELEASE_DLL=%~dp0PixelLyrics.Probe\bin\Release\net10.0-windows10.0.19041.0\PixelLyrics.Probe.dll"
if exist "%RELEASE_EXE%" (
    start "" "%RELEASE_EXE%" --gui
    exit /b 0
)
if exist "%RELEASE_DLL%" (
    if exist "%~dp0.tools\dotnet\dotnet.exe" (
        start "" "%~dp0.tools\dotnet\dotnet.exe" "%RELEASE_DLL%" --gui
    ) else (
        start "" dotnet "%RELEASE_DLL%" --gui
    )
    exit /b 0
)
if exist "%~dp0release\win-x64\PixelLyrics.exe" (
    start "" "%~dp0release\win-x64\PixelLyrics.exe"
    exit /b 0
)
echo PixelLyrics build not found. Build the Release configuration first.
pause
exit /b 1
endlocal
