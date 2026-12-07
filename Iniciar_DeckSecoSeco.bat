@echo off
setlocal
cd /d "%~dp0"

echo Compilando Deck SecoSeco...
dotnet build -c Release -v q
if errorlevel 1 (
    echo.
    echo Falha ao compilar. Copie as mensagens de erro acima e envie para ajuste.
    pause
    exit /b 1
)

start "" "%~dp0bin\Release\net10.0-windows\DeckSecoSeco.exe"
