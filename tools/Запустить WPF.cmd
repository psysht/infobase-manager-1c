@echo off
setlocal

set "SCRIPT_DIR=%~dp0"
for %%I in ("%SCRIPT_DIR%..") do set "ROOT_DIR=%%~fI"

set "BUILD_DIR=%ROOT_DIR%\src\InfobaseManager1C.Wpf\bin\Release\net8.0-windows"
set "BUILD_EXE=%BUILD_DIR%\InfobaseManager1C.exe"
set "BUILD_DLL=%BUILD_DIR%\InfobaseManager1C.dll"

set "PUBLISH_DIR=%ROOT_DIR%\publish\win-x64"
set "PUBLISH_EXE=%PUBLISH_DIR%\InfobaseManager1C.exe"

if exist "%BUILD_EXE%" (
  pushd "%BUILD_DIR%"
  start "" "%BUILD_EXE%"
  popd
  exit /b 0
)

if exist "%PUBLISH_EXE%" (
  pushd "%PUBLISH_DIR%"
  start "" "%PUBLISH_EXE%"
  popd
  exit /b 0
)

if exist "%BUILD_DLL%" (
  where dotnet >nul 2>nul
  if errorlevel 1 (
    echo dotnet was not found in PATH.
    echo Install .NET 8 Desktop Runtime or build the EXE first.
    pause
    exit /b 1
  )

  pushd "%BUILD_DIR%"
  start "" dotnet "%BUILD_DLL%"
  popd
  exit /b 0
)

echo Application file was not found:
echo %BUILD_EXE%
echo %PUBLISH_EXE%
echo %BUILD_DLL%
echo.
echo Build or publish the project first.
pause
exit /b 1
