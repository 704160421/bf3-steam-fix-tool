@echo off
rem Rebuild BF3FixTool.exe locally with Windows' built-in compiler, then start it.
rem Use this if the prebuilt exe will not open (SmartScreen / antivirus / no reaction).
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo .NET Framework 4.x compiler not found. Please install .NET Framework 4.8.
  pause
  exit /b 1
)
echo Building BF3FixTool.exe locally...
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /win32manifest:src\app.manifest /win32icon:src\app.ico /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /out:BF3FixTool.exe src\Program.cs
if errorlevel 1 (
  echo.
  echo Build failed. Please screenshot this whole window and send it back.
  pause
  exit /b 1
)
echo Build OK, starting...
start "" BF3FixTool.exe
