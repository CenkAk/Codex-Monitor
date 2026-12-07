@echo off
cd /d "%~dp0"
if not exist .venv\Scripts\python.exe (
  echo Run setup.cmd first.
  pause
  exit /b 1
)
.venv\Scripts\python.exe -u monitor.py %*
echo Exit code: %errorlevel%
pause
