# Deck SecoSeco

[![Release](https://img.shields.io/github/v/release/netog0n/Deck-SecoSeco?label=vers%C3%A3o&color=2ebd6a)](https://github.com/netog0n/Deck-SecoSeco/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/netog0n/Deck-SecoSeco/total?label=downloads&color=2ebd6a)](https://github.com/netog0n/Deck-SecoSeco/releases)
[![Licença](https://img.shields.io/github/license/netog0n/Deck-SecoSeco?label=licen%C3%A7a&color=2ebd6a)](LICENSE)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-2ebd6a)

<img width="1919" height="1079" alt="image" src="https://github.com/user-attachments/assets/1602c5aa-a5cb-4008-a4df-1ba30e00998b" />

Gerenciador leve para jogar **4 contas do [PokeIdle](https://pokeidle.io/app) ao mesmo tempo, em uma única janela**.
Cada conta roda isolada, com login, cookies e saves próprios.

<!-- Adicione uma captura de tela em docs/screenshot.png e tire os marcadores desta linha e da próxima:
![Deck SecoSeco](docs/screenshot.png)
-->

> Projeto de fã, sem vínculo com o PokeIdle. Antes de usar várias contas, confira as regras do jogo.

## Download

Baixe na página de **[Releases](https://github.com/netog0n/Deck-SecoSeco/releases/latest)**:

| Arquivo | Para quem é |
| --- | --- |
| `DeckSecoSeco-vX.Y.Z-win-x64.zip` | **Recomendado.** Já vem com o .NET dentro, é só extrair e abrir. |
| `DeckSecoSeco-vX.Y.Z-win-x64-leve.zip` | Download bem menor, mas exige o [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). |

1. Extraia o zip numa pasta sua (por exemplo, `Documentos\DeckSecoSeco`). **Não rode de dentro do zip.**
2. Abra o `DeckSecoSeco.exe` e entre com cada conta nas 4 telas. Os logins ficam salvos.

> **Aviso do Windows:** como o programa não tem assinatura digital, o SmartScreen pode mostrar
> "O Windows protegeu seu computador". Clique em **Mais informações → Executar assim mesmo**.
> O código-fonte está aqui para quem quiser conferir ou compilar por conta própria.

Requisito: Windows 10 ou 11 (64 bits) com o [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)
(já vem no Windows 11 e na maioria dos Windows 10 atualizados).

## Recursos

- **4 contas isoladas**, cada uma com seu próprio perfil.
- **3 layouts:** 1 tela, grade 2x2 ou Principal + 3.
- **Indicadores:** contas online, tempo de sessão sem parar e quedas recuperadas nas últimas 24 h.
- **Reconexão automática** quando uma conta cai ou trava.
- **Fotos nos quadrados C1 a C4:** clique com o botão direito para escolher uma imagem JPG ou PNG.
- **Extensão /hunt incluída:** mostra onde caçar (XP/h e ouro/h). Pode ser desligada nos Ajustes.
- **Leve:** modo eco, opção sem imagens, bloqueio de rastreadores, limpeza de RAM e prioridade de CPU ajustável.
- **Modo AFK:** oculta a janela na bandeja e reduz o uso de CPU.

## Atalhos

| Tecla | Ação |
| --- | --- |
| Alt+1 a Alt+4 | Seleciona a conta |
| F4 ou Alt+G | Grade / 1 tela |
| F11 | Tela cheia (Esc sai) |
| Alt+M | Silenciar / ativar áudio |
| Alt+A | Modo AFK |

## Seus dados

Ficam na mesma pasta do `DeckSecoSeco.exe`:

- `config.json`: suas preferências
- `state.json`: início da sessão e quedas das últimas 24 h
- `AccountImages/`: as fotos dos quadrados
- `WebView2Data/`: **logins, cookies e saves das 4 contas. Não compartilhe nem publique esta pasta.**

Para atualizar, extraia o zip novo por cima e mantenha a `WebView2Data`.

## Compilar a partir do código-fonte

1. Instale o [.NET 10 SDK](https://dotnet.microsoft.com/download).
2. Clone ou baixe este repositório.
3. Dê dois cliques em `Iniciar_DeckSecoSeco.bat`, ou rode `dotnet build -c Release`.

Para gerar os pacotes de distribuição, use o `publicar.bat`. As releases são geradas automaticamente
pelo GitHub Actions (`.github/workflows/release.yml`) quando uma tag `vX.Y.Z` é criada.

## Créditos e licença

- Código do Deck SecoSeco: licença [MIT](LICENSE).
- Extensão **/hunt for PokeIdle**, de Liang, em `Extensions/hunt`: pertence ao seu autor e **não** é coberta pela licença acima.
- Interface web via [Microsoft WebView2](https://developer.microsoft.com/microsoft-edge/webview2/).
