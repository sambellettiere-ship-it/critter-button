@echo off
rem  For people who want to build Critter Button themselves. Uses the C# compiler that
rem  comes with Windows and puts CritterButton.exe in this folder. Nothing else.
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
"%CSC%" /nologo /optimize /target:winexe /out:CritterButton.exe CritterButton.cs
if errorlevel 1 (
  echo The build did not work. If Critter Button is running, exit it first.
) else (
  echo Built CritterButton.exe. Double-click it to start.
)
pause
