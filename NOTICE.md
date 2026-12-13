# Avisos de terceiros

O Verão é distribuído sob a GPL-3.0-or-later (veja [LICENSE](LICENSE)). Ele usa os componentes abaixo, todos com
licença compatível com a GPL-3.0.

## Bibliotecas (NuGet)

| Componente | Licença |
|---|---|
| Avalonia, Avalonia.Desktop, Avalonia.Skia, Avalonia.Headless, Avalonia.Themes.Fluent, Avalonia.Fonts.Inter, Avalonia.Controls.ColorPicker, Avalonia.Controls.WebView | MIT |
| CommunityToolkit.Mvvm | MIT |
| Microsoft.Data.Sqlite.Core | MIT |
| SQLitePCLRaw.bundle_e_sqlcipher (SQLCipher) | Apache-2.0 (SQLCipher: BSD-style, Zetetic) |
| Microsoft.Toolkit.Uwp.Notifications | MIT |
| QRCoder | MIT |
| System.Drawing.Common, System.Security.Cryptography.ProtectedData | MIT |
| Velopack | MIT |

`AvaloniaUI.DiagnosticsSupport` é usado só em compilações de depuração (ferramenta de desenvolvimento) e não entra
no aplicativo distribuído.

## Arquivos incluídos

- **Fontes** (`src/Verao.App/Assets/Fonts`): Lexend, Crimson Pro e IBM Plex Mono, sob a SIL Open Font License 1.1.
  As licenças estão ao lado dos arquivos.
- **Sons** (`src/Verao.App/Assets/Sons`): pacote "Interface Sounds" de Kenney (www.kenney.nl), domínio público
  (CC0). Os quatro arquivos `toggle_C_ligar`, `toggle_C_desligar`, `mencao2_A_arpejo` e `msg2_D_suave` foram gerados por síntese para o Verão (sem material de terceiros) e seguem a GPL-3.0-or-later como o resto do código.
- **Editor de documentos** (`src/Verao.App/Editor/Pagina`, gerado a partir de `editor-prova`): `@docx-editor.dev`
  (core, react e i18n) v2.37.0, Apache-2.0, com os avisos em `src/Verao.App/Assets/Licencas/editor-de-documentos`.
- **Fusos horários** (`src/Verao.App/Assets/fusos.csv`): coordenadas de referência de cada zona do banco de dados de
  fusos da IANA, domínio público.
- **Silhuetas das andorinhas** (`src/Verao.App/Assets/andorinhas.json`): geradas pelo Studio Pluma.

## Marca

O nome "Verão", o nome "Studio Pluma" e os logotipos (`logo-verao.svg`, ícones `verao*.ico`) **não** estão
cobertos pela GPL. Veja [MARCA.md](MARCA.md).
