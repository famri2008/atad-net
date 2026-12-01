@echo off
rem ATAD - create an extra administrator (password from ATAD_NEW_ADMIN_PASSWORD or printed once)
setlocal
if "%~1"=="" ( echo usage: create-admin.bat ^<username^> & exit /b 1 )
cd /d "%~dp0"
if exist "Atad.Web.exe" ( Atad.Web.exe create-admin %1 & goto :eof )
cd ..
dotnet run --project src\Atad.Web -- create-admin %1
