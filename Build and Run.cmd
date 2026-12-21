@echo off
setlocal
pushd "%~dp0" || exit /b 1
dotnet publish BaWaMI.csproj -c Release -r win-x64 --self-contained true -o ".\publish"
if errorlevel 1 (
  echo Build failed. Check the error above and confirm the .NET 11 x64 SDK is installed.
  pause
  popd
  exit /b 1
)
start "" "%CD%\publish\BaWaMI.exe"
popd
