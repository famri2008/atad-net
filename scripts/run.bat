@echo off
rem ATAD - start the web app (portable / loopback). Usage: run.bat [--demo]
setlocal
cd /d "%~dp0"
if /i "%~1"=="--demo" set ATAD_Seed__DemoData=true
if exist "Atad.Web.exe" (
  start "" http://127.0.0.1:5080
  Atad.Web.exe
  goto :eof
)
cd ..
start "" http://127.0.0.1:5080
dotnet run --project src\Atad.Web
