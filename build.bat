@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>nul
if errorlevel 1 (
    echo Install .NET 8 SDK x64 first.
    pause
    exit /b 1
)
dotnet publish "ScreenTranslator\ScreenTranslator.csproj" -c Release -r win-x64 --self-contained false -o "%CD%\publish" > build.log 2>&1
if errorlevel 1 goto failed
if not exist "publish\KainoTranslator.exe" goto failed
if not exist "publish\Python\easyocr_worker.py" goto failed
if not exist "publish\x64\tesseract50.dll" goto failed
echo KainoTranslator.exe is ready. Keep the entire publish folder.
explorer /select,"%CD%\publish\KainoTranslator.exe"
exit /b 0
:failed
type build.log
echo Publish failed. See build.log
pause
exit /b 1
