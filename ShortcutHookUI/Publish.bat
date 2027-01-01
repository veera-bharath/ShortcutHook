@echo off
setlocal
pushd "%~dp0"

echo Stopping running instances...
taskkill /F /IM ShortcutHookDaemon.exe >nul 2>&1
taskkill /F /IM ShortcutHook.exe >nul 2>&1
taskkill /F /IM ShortcutHookUI.exe >nul 2>&1
timeout /t 1 /nobreak >nul 2>&1

echo Building ShortcutHookDaemon...
dotnet publish ..\ShortcutHookDaemon\ShortcutHookDaemon.csproj -c Release -v minimal || goto :err
if not exist Resources mkdir Resources
copy /Y "..\ShortcutHookDaemon\bin\Release\net8.0-windows\win-x64\publish\ShortcutHookDaemon.exe" "Resources\ShortcutHookDaemon.exe" >nul || goto :err

echo Building ShortcutHookUI...
dotnet publish -c Release -v minimal || goto :err
set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" (
    echo Inno Setup 6 compiler (ISCC.exe) is required to build the installer.
    goto :err
)

echo Building ShortcutHook setup installer...
"%ISCC%" /DAppVersion=2.1.0 "..\installer\ShortcutHook.iss" || goto :err

echo.
echo Published: %~dp0..\build\ShortcutHook-Setup-2.1.0.exe
popd
exit /b 0
:err
echo.
echo Publish failed.
popd
pause
exit /b 1
