@echo off
setlocal

set "SCRIPT_DIR=%~dp0"
for %%I in ("%SCRIPT_DIR%..") do set "ROOT_DIR=%%~fI"

rem Use the development build only; never silently fall back to an old release.
set "BUILD_DIR=%ROOT_DIR%\src\InfobaseManager1C.Wpf\bin\Debug\net8.0-windows"
set "BUILD_EXE=%BUILD_DIR%\InfobaseManager1C.exe"
set "BUILD_DLL=%BUILD_DIR%\InfobaseManager1C.dll"

if exist "%BUILD_EXE%" (
  if /I "%~1"=="/check" (
    echo %BUILD_EXE%
    exit /b 0
  )
  pushd "%BUILD_DIR%"
  start "" "%BUILD_EXE%"
  popd
  exit /b 0
)

if exist "%BUILD_DLL%" (
  where dotnet >nul 2>nul
  if errorlevel 1 (
    echo dotnet was not found in PATH.
    echo Install .NET 8 Desktop Runtime or build the EXE first.
    if /I not "%~1"=="/check" pause
    exit /b 1
  )

  if /I "%~1"=="/check" (
    echo %BUILD_DLL%
    exit /b 0
  )
  pushd "%BUILD_DIR%"
  start "" dotnet "%BUILD_DLL%"
  popd
  exit /b 0
)

echo Application file was not found:
echo %BUILD_EXE%
echo %BUILD_DLL%
echo.
echo Build the project with: dotnet build -c Debug
if /I not "%~1"=="/check" pause
exit /b 1
