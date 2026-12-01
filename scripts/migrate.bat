@echo off
rem ATAD - apply migrations / initialise database
setlocal
cd /d "%~dp0"
if exist "Atad.Web.exe" ( Atad.Web.exe migrate & goto :eof )
cd ..
dotnet run --project src\Atad.Web -- migrate
