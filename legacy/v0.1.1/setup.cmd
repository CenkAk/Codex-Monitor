@echo off
cd /d "%~dp0"
where py >nul 2>nul
if errorlevel 1 (
  echo Install Python 3.11 or newer from python.org first.
  pause
  exit /b 1
)
py -3 -m venv .venv || goto fail
.venv\Scripts\python.exe -m pip install -r requirements.txt || goto fail
call "%~dp0start.cmd"
exit /b 0
:fail
echo Setup failed. See the error above.
pause
exit /b 1
