@echo off
cd /d "%~dp0"
dotnet run --project DeflateBmsViewer.csproj -c Release
