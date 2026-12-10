@echo off
chcp 65001 >nul
cd /d "%~dp0"
if not exist "FM24Assistant\bin\Debug\net10.0-windows\FM24Assistant.exe" (
    echo 처음 실행이므로 빌드 중입니다...
    dotnet build FM24Assistant\FM24Assistant.csproj
)
start "" "FM24Assistant\bin\Debug\net10.0-windows\FM24Assistant.exe"
