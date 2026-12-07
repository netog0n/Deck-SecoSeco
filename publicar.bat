@echo off
setlocal
cd /d "%~dp0"

echo Gerando o executavel (isso baixa pacotes na primeira vez)...
if exist publish rmdir /s /q publish
dotnet publish DeckSecoSeco.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o publish
if errorlevel 1 (
    echo.
    echo Falha ao publicar. Copie as mensagens de erro acima e envie para ajuste.
    pause
    exit /b 1
)

if exist DeckSecoSeco-win-x64.zip del DeckSecoSeco-win-x64.zip
powershell -NoProfile -Command "Compress-Archive -Path 'publish\*' -DestinationPath 'DeckSecoSeco-win-x64.zip'"

echo.
echo Pronto! Pasta: publish\   Pacote: DeckSecoSeco-win-x64.zip
pause
