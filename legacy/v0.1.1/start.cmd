@echo off
cd /d "%~dp0"
if not exist .venv\Scripts\python.exe (
  echo Run setup.cmd first.
  pause
  exit /b 1
)
start "Kesila Codex Monitor" /min "%~dp0.venv\Scripts\python.exe" -u "%~dp0monitor.py" %*
