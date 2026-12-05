@echo off
rem Builds dist\portable\BadcoolForgeSetup.exe: one file, .NET and the catalog built in (needs the .NET 10 SDK to build, nothing to run).
dotnet publish "%~dp0src\Forge.Setup" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o "%~dp0dist\portable"
pause
