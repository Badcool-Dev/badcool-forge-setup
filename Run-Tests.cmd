@echo off
rem Badcool Forge Setup self-tests. Change nothing on this PC.
dotnet run --project "%~dp0tests\Forge.Tests"
pause
