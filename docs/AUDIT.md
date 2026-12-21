# ELARA — auditoria técnica (base da evolução 2.0)

Estado do projeto na versão 0.5.2. Serve de mapa para a evolução em fases: o que já existe e funciona, o que falta e o que precisa melhorar.

## 1. Arquitetura geral

- Um único executável WPF (.NET 10, `net10.0-windows10.0.19041.0`), sem MVVM pesado: páginas montadas em código (`PageBase` + helpers `Ui`/`Blocks`), estilos centrais em `Themes/Styles.xaml`.
- Serviços estáticos por domínio em `Core/`, `Deskspace/`, `DeviceHub/` e `Widgets/`, consumidos pelas páginas em `Pages/`.
- Edição Linux separada em `src/Elara.Linux` (Avalonia), mesmo repositório, mesmas traduções.
- Instalador e desinstalador próprios dentro do mesmo exe (`Setup/`), modo portátil por pasta `data`.

## 2. Linguagens, frameworks e dependências

| Uso | Dependência |
|---|---|
| Interface | WPF |
| FPS (eventos de quadro) | Microsoft.Diagnostics.Tracing.TraceEvent |
| Contadores de GPU | System.Diagnostics.PerformanceCounter |
| Mídia, transcodificação, arquivos | WinRT (Windows SDK 19041) |
| Tudo o mais | Win32 por P/Invoke, registro, WMI/SetupAPI |

Reaproveitáveis em todo o 2.0: `SystemStats` (CPU, RAM, rede), `GpuMonitor`, `FrameMonitor`, `RemoteImages` (cache verificado), `RestoreEngine` (snapshots), `Notifications`, `Loc`, `Motion`.

## 3. Módulos e navegação

- Navegação: `MainWindow.Navigation` (grupos e itens com fábricas de página), barra lateral com indicador animado e trilha de navegação, páginas ocultas (página do dispositivo).
- Módulos: Visão geral, Deskspace (Área de trabalho, Widgets, Papéis de parede, Temas, Dock, Barra de tarefas, Menu Iniciar), Device Hub (Meus dispositivos, Bateria, Ajustes), Desempenho (Otimização, FPS e Jogos), Comunidade (Temas, Widgets, Papéis de parede), Configurações.

## 4. Persistência

- `AppSettings` serializado em JSON (`settings.json`), um arquivo, gravado a cada mudança.
- Snapshots de restauração em `backups/` (JSON), temas `.elara` em `themes/`, cache em `cache/`, papéis de parede em `wallpapers/`, logs diários em `logs/`.
- Não há banco de dados; para o volume atual JSON é suficiente.

## 5. Atualizações e instalação

- `UpdateManager`: GitHub Releases, SHA-256 conferido, troca no lugar com backup e volta automática. Funciona (atualização 0.4.0 → 0.5.0 confirmada no log de um usuário real).
- Instalador com inventário (`elara-install.json`), desinstalação normal ou completa.

## 6. Integrações com o Windows

Papel de parede (SPI), tema claro/escuro e cor de destaque (registro), barra de tarefas e Iniciar (registro + broadcast), ícones da área de trabalho, Modo de Jogo, Game DVR, aceleração do mouse, planos de energia (powercfg), resolução (ChangeDisplaySettingsEx sem gravar no registro), papel de parede animado dentro do Progman, overlay topmost sem foco, WinUtil (processo elevado com confirmação do UAC).

## 7. Detecção de dispositivos

`DeviceScanner` (SetupAPI/HID/Bluetooth/XInput) + `DeviceService` (debounce em WM_DEVICECHANGE e varredura periódica). Bateria só quando o dispositivo ou o Windows informa. Nenhum controle de DPI, RGB ou polling rate existe hoje: não há adaptadores de fabricante.

## 8. Wallpapers e widgets

- Coleção do Wikimedia Commons com crédito, biblioteca local, favoritos, histórico, busca, importação, ajuste de preenchimento; animados (vídeo/GIF) com galeria grátis, importação do Wallpaper Engine e pausa em tela cheia.
- Faltam: troca automática com intervalo, coleções escolhidas pelo usuário.
- Widgets: 16 tipos, 8 estilos, janelas reais na área de trabalho, posição salva. Faltam: redimensionar livre, layouts e coleções nomeados.

## 9. Recursos reais × limitações honestas

Tudo o que aparece na interface executa ação real. Limitações mostradas como tal: temperatura da CPU (exige driver), FPS em tela cheia exclusiva (o jogo cobre o overlay), recursos do Windows 10 marcados como *Parcial*.

## 10. Desempenho

- Amostradores só rodam com ouvintes (`SystemStats`, `GpuMonitor`, `FrameMonitor` com contagem de referências).
- Páginas são recriadas a cada navegação (leve, mas perde estado de rolagem).
- Imagens remotas com cache em disco e decodificação na largura exibida.
- Ponto de atenção: a galeria de animados faz uma busca por tema; o Commons limita buscas seguidas (tratado com novas tentativas).

## 11. O que falta para o 2.0 (por fase)

| Fase | Itens |
|---|---|
| 1 Fundação | lembrar a última página, pesquisa global, Home personalizável, abertura animada, bandeja |
| 2 Deskspace | Setup Studio, Theme Engine unificado, troca automática de papel de parede, layouts de widgets |
| 3 Hardware | perfis por dispositivo, arquitetura de adaptadores, histórico de conexão |
| 4 Inteligência | System Monitor, perfis centrais, automações (evento → condição → ação) |
| 5 Ecossistema | Marketplace local com pacote assinado e manifesto, Backup seletivo, Diagnostics |
| 6 Entrega | testes, documentação, compatibilidade |

Regra que vale em todas as fases: nada simulado. Controle sem integração real não aparece; dado indisponível é dito como indisponível.

## Situação após a 0.6.0

Todas as fases planejadas foram entregues na 0.6.0: pesquisa global, Home personalizável e Monitor do sistema; Setup Studio e troca automática de papel de parede; adaptadores de mouse e teclado, perfis por dispositivo e histórico de conexões; perfis do ELARA e automações; Marketplace local, Backup verificado e Diagnóstico. Limitações que continuam: DPI, RGB e macros dependem do protocolo de cada fabricante; temperatura da CPU exige driver de kernel; contador de FPS não aparece sobre jogos em tela cheia exclusiva.
