@echo off
setlocal
cd /d "%~dp0"
dotnet run --project Tests -c Release
if errorlevel 1 goto fail
where python >nul 2>nul
if not errorlevel 1 (
    python Tests\worker_test.py
    if errorlevel 1 goto fail
)
pause
exit /b 0
:fail
pause
exit /b 1
