@echo off
rem Rebuild BF3FixTool.exe from src\Program.cs
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo .NET Framework 4.x compiler not found.
  if not defined CI pause
  exit /b 1
)
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /win32manifest:src\app.manifest /win32icon:src\app.ico /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /out:BF3FixTool.exe src\Program.cs
if errorlevel 1 (
  echo Build failed.
  if not defined CI pause
  exit /b 1
)
echo Build OK: BF3FixTool.exe
if not defined CI pause
