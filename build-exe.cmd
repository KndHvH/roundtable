@echo off
rem Builds dist\Roundtable.exe: one file that runs on any 64-bit Windows 10 or 11 without installing anything.
dotnet publish "%~dp0src\Mesa.App" -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o "%~dp0dist" -v q --nologo
