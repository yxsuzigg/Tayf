@echo off
rem Tayf'i derler ve bir ust klasore Tayf.exe olarak koyar. .NET 10 SDK gerekir.
cd /d "%~dp0"
if exist obj rmdir /s /q obj
if exist bin rmdir /s /q bin
dotnet build -c Release -nologo -v q || exit /b 1
dotnet publish -c Release -nologo -v q --no-build -o ..\ || exit /b 1
