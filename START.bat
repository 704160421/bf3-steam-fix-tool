@echo off
rem BF3 Fix Tool launcher: compiles BF3FixTool.exe on first run, then starts it.
cd /d "%~dp0"
if exist BF3FixTool.exe (
  start "" BF3FixTool.exe
  exit /b 0
)
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo .NET Framework 4.x compiler not found. Please install .NET Framework 4.8.
  pause
  exit /b 1
)
echo First run: building BF3FixTool.exe ...
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /win32manifest:src\app.manifest /win32icon:src\app.ico /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /out:BF3FixTool.exe src\Program.cs
if errorlevel 1 (
  echo Build failed. Please send a screenshot of this window.
  pause
  exit /b 1
)
start "" BF3FixTool.exe
