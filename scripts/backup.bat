@echo off
rem ATAD - online backup to data\backups (or --out <directory>)
setlocal
cd /d "%~dp0"
if exist "Atad.Web.exe" ( Atad.Web.exe backup %* & goto :eof )
cd ..
dotnet run --project src\Atad.Web -- backup %*
