@echo off
rem Builds dist\win-x64\BadcoolForgeSetup.exe (needs the .NET 10 SDK).
dotnet publish "%~dp0src\Forge.Setup" -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o "%~dp0dist\win-x64"
pause
