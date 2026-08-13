@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0MutationTest.ps1" %*
exit /b %ERRORLEVEL%
