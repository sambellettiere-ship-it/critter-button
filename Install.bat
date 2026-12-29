@echo off
rem  Builds Critter Button from CritterButton.cs, the file next to this one, using
rem  the C# compiler that comes with Windows. Then starts it.
title Critter Button
setlocal
set "SRC=%~dp0CritterButton.cs"
set "DIR=%LOCALAPPDATA%\CritterButton"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%SRC%" (
  echo CritterButton.cs is missing. If you opened this from inside the ZIP,
  echo right-click the ZIP, choose Extract All, and run Install.bat from there.
  pause
  exit /b 1
)
if not exist "%CSC%" (
  echo Could not find the .NET Framework 4 compiler that normally comes with Windows.
  pause
  exit /b 1
)
if not exist "%DIR%" mkdir "%DIR%"
if exist "%DIR%\CritterButton.exe" start "" /wait "%DIR%\CritterButton.exe" --quit
echo Building Critter Button...
"%CSC%" /nologo /optimize /target:winexe /out:"%DIR%\CritterButton.exe" "%SRC%"
if errorlevel 1 (
  echo.
  echo The build did not work. Please open an issue on GitHub with the text above.
  pause
  exit /b 1
)
start "" "%DIR%\CritterButton.exe"
echo Done. Critter Button is running.
