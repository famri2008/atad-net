@echo off
rem ATAD - restore from a backup zip. Stop the app first; a pre-restore backup is taken automatically.
setlocal
if "%~1"=="" ( echo usage: restore.bat ^<backup.zip^> & exit /b 1 )
set "FILE=%~f1"
cd /d "%~dp0"
if exist "Atad.Web.exe" ( Atad.Web.exe restore "%FILE%" & goto :eof )
cd ..
dotnet run --project src\Atad.Web -- restore "%FILE%"
