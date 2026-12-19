@echo off
setlocal

if not exist artifacts mkdir artifacts
dotnet restore WingetHelper.slnx > artifacts\build.log 2>&1
if errorlevel 1 goto failed
dotnet build WingetHelper.slnx --no-restore >> artifacts\build.log 2>&1
if errorlevel 1 goto failed
dotnet test WingetHelper.slnx --no-build --no-restore >> artifacts\build.log 2>&1
if errorlevel 1 goto failed

echo Restore, build, and tests completed successfully.
exit /b 0

:failed
echo Restore, build, or tests failed. See artifacts\build.log
exit /b 1
