@echo off
cd /d "%~dp0"
if exist "publish\DeflateBmsViewer.exe" (
    start "" "publish\DeflateBmsViewer.exe"
) else if exist "bin\Release\net10.0\DeflateBmsViewer.exe" (
    start "" "bin\Release\net10.0\DeflateBmsViewer.exe"
) else (
    dotnet run --project "DeflateBmsViewer.csproj" -c Release
)
