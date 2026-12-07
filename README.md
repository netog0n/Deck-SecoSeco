# Deck SecoSeco

Gerenciador leve para rodar 4 contas isoladas de https://pokeidle.io/app em uma única janela.

## Como usar

Requisitos: Windows 10/11, .NET 10 SDK e o Microsoft Edge WebView2 Runtime.

Dê dois cliques em `Iniciar_DeckSecoSeco.bat` (compila e abre) ou rode `dotnet build -c Release`.

## Barra superior

- **Deck SecoSeco**, **n/4 online**, **sessão** (tempo rodando sem parar) e **quedas recuperadas 24h**.
- **Grade**: alterna entre 1 conta e as 4 em grade 2x2.
- **Seletor**: 1 tela, 4 telas (grade 2x2) ou Principal + 3.
- **Principal**: a conta ativa grande e as outras 3 em coluna lateral.
- **Tela cheia**: janela em tela cheia (F11 ou Esc para sair).
- **Todas**: recarrega as 4 contas.
- **Ajustes**: extensão /hunt, fotos, nomes, endereço, economia, prioridade de CPU, limpeza de RAM e modo AFK.

Os quadrados **C1..C4** à esquerda selecionam a conta (clique esquerdo). Com o **botão direito** você escolhe uma foto JPG/PNG para o quadrado ou remove a foto. O ponto verde/amarelo/vermelho mostra o status.
Em cada conta, **⤢** foca só ela (ou volta ao layout anterior) e **⟳** recarrega.

## Atalhos

| Tecla | Ação |
| --- | --- |
| Alt+1..4 | Seleciona a conta |
| F4 ou Alt+G | Grade / 1 tela |
| F11 | Tela cheia |
| Alt+M | Silenciar / ativar áudio |
| Alt+A | Modo AFK (bandeja) |

## Arquivos criados ao lado do executável

- `config.json`: suas preferências.
- `state.json`: início da sessão e quedas das últimas 24 h.
- `WebView2Data/`: logins, cookies e saves das 4 contas (não compartilhe esta pasta).

## Extensão /hunt

A pasta `Extensions/hunt` é a extensão **/hunt for PokeIdle** (feita por Liang), carregada nas 4 contas.
Ela mostra onde caçar (XP/h e ouro/h). Dá para desligar em Ajustes para economizar RAM.
