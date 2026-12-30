@echo off
cd /d "%~dp0"
dotnet run --project WindowsUiTests -c Release
if errorlevel 1 goto failed
pause
exit /b 0
:failed
pause
exit /b 1
