# Changelog

## 0.6.0 · ELARA 2.0

**Fundação**

- Pesquisa global (Ctrl+K ou o botão Pesquisar): páginas, configurações, dispositivos e temas.
- O ELARA reabre na última página em que você estava.
- Home nova: saudação com o seu nome, seção Este PC e o link **Personalizar a Home** para esconder e reordenar seções.
- **Monitor do sistema**: CPU (modelo, uso, frequência, histórico), GPU, memória, discos e sistema, com intervalo de 1 a 10 s. Só mede com a página aberta e não inventa temperatura da CPU.

**Deskspace**

- **Setup Studio**: salve a área de trabalho inteira (papel de parede, animado, cores, barra de tarefas, ícones e widgets) como setup. Editar, duplicar, aplicar com ponto de restauração, exportar e importar `.elarasetup`.
- **Papel de parede automático**: troca a cada 15 min até 1 dia, dos favoritos, da biblioteca ou de tudo, aleatório ou em sequência.

**Device Hub**

- Adaptadores com APIs do Windows: velocidade do ponteiro, aceleração, rolagem e botão principal do mouse; atraso e taxa de repetição do teclado.
- **Perfis por dispositivo**, aplicados sozinhos quando o aparelho conecta.
- **Histórico de conexões**.

**Automação**

- **Perfis** do ELARA: setup, plano de energia, overlay de FPS, troca de papel de parede e modo silencioso em um clique.
- **Automações**: quando um app abre ou fecha, um dispositivo conecta ou desconecta, num horário, na tomada ou na bateria, ou quando o ELARA inicia; com faixa de horário e dias; aplicam perfil, setup, plano de energia, trocam o papel de parede ou mostram uma notificação. Com histórico. Nunca executam programas ou comandos.

**Ecossistema**

- **Marketplace local**: pacotes `.elarapkg` de setups e perfis, com permissões mostradas antes de instalar e SHA-256 de cada arquivo. Pacotes que fazem mais do que declaram são recusados.
- **Backup** `.elarabackup` com verificação de integridade e restauração só das partes escolhidas.
- **Diagnóstico** com evidência, gravidade, atalho para corrigir e relatório sem dados pessoais.

**English**

- Global search (Ctrl+K), last page memory, customizable Home and a live System Monitor.
- Setup Studio for whole desktops with export/import, plus automatic wallpaper rotation.
- Windows mouse and keyboard adapters, per-device profiles applied on connect, connection history.
- ELARA profiles and automations (trigger, time and day conditions, action, history). Automations never run programs.
- Local marketplace with verified `.elarapkg` packages and declared permissions, verified backups with selective restore, and diagnostics with evidence.

## 0.5.2

**Resolução esticada**

- Nova seção em FPS e Jogos: enquanto o jogo escolhido (VALORANT, CS2, Fortnite, Apex, Rainbow Six ou Call of Duty) está aberto, o Windows muda para a resolução esticada que você escolher e volta ao normal quando o jogo fecha. Com o jogo em janela em tela cheia, o contador de FPS do ELARA aparece. O ELARA não mexe no jogo, nos arquivos nem na memória dele, e a mudança nunca fica gravada no Windows: se o PC reiniciar, a resolução normal volta.
- Botão para testar a resolução por 6 segundos.
- Caixas de seleção com visual novo, arredondado e escuro.

**English**

- Stretched resolution for games played in windowed fullscreen: Windows switches to it while the game runs and back when it closes, so the FPS counter shows. Nothing in the game is touched. Rounded dropdowns.

## 0.5.1

**Contador de FPS**

- A opção "Só em jogos" virou **Jogos e tela cheia**: o contador aparece em qualquer jogo e em qualquer app em tela cheia (vídeos, navegador e outros).
- Dica na tela FPS e Jogos: jogos em tela cheia exclusiva (como o VALORANT com resolução esticada) passam por cima de qualquer janela; use janela sem bordas ou janela em tela cheia no jogo para ver o contador.
- Duas cópias do ELARA abertas ao mesmo tempo não derrubam mais a medição de FPS uma da outra.

**English**

- The FPS counter now shows over any game and any fullscreen app. Exclusive fullscreen games draw over every window, so use borderless or windowed fullscreen to see it there.
- Two running copies of ELARA no longer stop each other's frame measurement.

## 0.5.0

**Papel de parede animado (Windows)**

- Nova aba **Animados** em Papéis de parede: vídeos (MP4, WebM, MKV, MOV, WMV) e GIFs rodando atrás dos ícones da área de trabalho, um por monitor ou o mesmo em todos.
- **Galeria grátis** com timelapses e vídeos reais do Wikimedia Commons (céu, aurora, céu noturno, oceano, natureza, floresta, espaço e cidades), com crédito a quem fez. Um clique baixa, converte e aplica.
- Quem já tem o Wallpaper Engine pode importar os papéis de parede em vídeo que assinou na Steam.
- Pausa sozinho em tela cheia (jogos não perdem FPS) e na bateria; sem som por padrão; preencher ou ajustar; volta sozinho se o Explorer reiniciar e devolve o papel de parede normal ao desligar.

**Widgets**

- **Acesso rápido**: até 12 apps do Menu Iniciar, com ícone.
- **Clima**: cidade escolhida por você, agora e próximos dias (Open-Meteo, sem usar sua localização).
- **Player de música**: o que está tocando em qualquer app, com capa e controles.

**Visual**

- Interface mais arredondada: área principal flutuante, cantos arredondados do Windows 11 nas janelas, cards e menus mais suaves.
- A logo do ELARA gira devagar na barra lateral.

**Correções**

- Os textos não piscam mais em inglês ao clicar ou atualizar a tela.

**English**

- Animated wallpapers: video and GIF behind the desktop icons, per monitor, with a free Wikimedia Commons gallery and Wallpaper Engine video import. Pauses in fullscreen and on battery.
- New Quick Launch, Weather and Music Player widgets.
- Rounder interface, spinning logo, and no more English flashes when the page updates.

## 0.4.0

**Desempenho (Windows)**

- Nova aba **Otimização** com o WinUtil do Chris Titus Tech (`irm https://christitus.com/win`): escolha os ajustes (essenciais e avançados) ou uma predefinição (Mínimo, Padrão, Avançado, Gamer) e o ELARA roda o WinUtil com exatamente essa seleção, como administrador, com ponto de restauração antes. Também abre o WinUtil completo.
- **Contador de FPS na tela (overlay)**: mostra FPS, tempo de quadro, 1% low, CPU, GPU, temperatura da GPU, VRAM, RAM e relógio por cima dos jogos. Você escolhe o canto, o que aparece, se fica só nos jogos ou sempre, tamanho, linha ou coluna, opacidade e cores por valor; Ctrl + Alt + F esconde e mostra. O FPS é medido pelos eventos de quadro do Windows (o mesmo método do PresentMon e da Xbox Game Bar), sem mexer no jogo.
- Widgets de **FPS**, **GPU** e **VRAM** funcionando.
- Nova aba **FPS e Jogos**: perfil gamer em um clique, Modo de Jogo, gravação em segundo plano, otimizações para jogos em janela, aceleração do mouse, plano de energia (incluindo Desempenho Máximo), agendamento de GPU e contador de FPS. Tudo é salvo antes e pode ser restaurado.

**Performance (Windows)**

- New Optimization tab that runs Chris Titus Tech's WinUtil with the tweaks you pick, and a new FPS & Games tab with a one-click gaming profile and restorable game settings.
- Configurable in-game FPS overlay (FPS, frame time, 1% low, CPU, GPU, GPU temperature, VRAM, RAM, clock), measured from Windows' frame events like PresentMon. FPS, GPU and VRAM widgets now work.

## 0.3.0

**ELARA para Linux**

- O mesmo ELARA, agora também no Linux, no mesmo repositório e com o mesmo visual.
- Deskspace: papéis de parede (coleção com crédito, sua biblioteca, favoritos e histórico), dez temas com papel de parede combinando, modo escuro, cor de destaque, animações, luz noturna, botões das janelas, dock do Ubuntu/Dash to Dock, relógio da barra superior e apps fixados. Tudo que muda é registrado e pode ser restaurado.
- Device Hub: periféricos USB (sysfs), Bluetooth (BlueZ) e baterias (UPower), com as mesmas ilustrações e imagens próprias; bateria do notebook com saúde e modo de energia; ajustes de mouse, touchpad e teclado.
- Widgets de relógio, sistema e bateria.
- Integrações pelo Flathub: Extension Manager, Refine, Hidamari, Piper, EasyEffects, Mission Center e Login Manager Settings (instalar, abrir, desinstalar).
- Instalador por usuário, sem root (`install.sh` ou `elara --setup`), com desfazer em caso de erro, atualização com backup e desinstalação normal ou completa.
- AppImage e `.tar.gz`, testados automaticamente no Ubuntu a cada versão.
- Funciona melhor no GNOME; no KDE, Xfce, Cinnamon e MATE define papel de parede e modo escuro.

**Linux edition**

- Same ELARA on Linux: Deskspace, Device Hub, widgets, Flathub integrations, per-user installer, updates and uninstall. AppImage and tarball, tested on Ubuntu by CI.

## 0.2.0

**Instalador, desinstalador e novo visual**

- Instalador próprio do ELARA (`ELARA-Setup.exe`): boas-vindas, escolha de pasta, instalar só para você ou para todos, atalhos, iniciar com o Windows, verificação de requisitos e progresso animado. Se algo falhar, tudo o que foi feito é desfeito.
- Atualização no lugar: quando o ELARA já está instalado, o instalador e o atualizador só trocam o programa, guardam um backup da versão anterior e voltam para ela se algo der errado. As configurações nunca são apagadas, e versões mais antigas não substituem as mais novas.
- O atualizador confere cada download pelo SHA-256 publicado no release.
- Desinstalador com dois níveis: **normal** (mantém suas configurações) e **completo** (remove tudo o que o ELARA criou). A remoção segue o inventário gravado na instalação, e arquivos que não são do ELARA ficam onde estão.
- Wallpaper Studio com a **Coleção ELARA**: 155 fotografias reais do Wikimedia Commons em 12 categorias, com autor, licença e fonte em cada imagem.
- Visual reformulado: superfícies com profundidade em vez de contornos, configurações agrupadas, chips de filtro, transições e microinterações mais suaves.
- Integrações: instale, abra ou desinstale o TranslucentTB, o Windhawk, o Open-Shell, o StartAllBack, o ExplorerPatcher, o Rainmeter e o Lively direto do ELARA, pelo winget e com confirmação. O Wallpaper Engine abre na Steam. Cada ferramenta tem um atalho para a página do ELARA que faz o mesmo trabalho.
- Device Hub: os dispositivos com mais informação aparecem em destaque e o resto numa lista única. Modelos conhecidos são identificados pelo nome comercial (por exemplo, o DualShock 4 agora aparece como controle). Você também pode usar uma imagem a partir de um link.

**Installer, uninstaller and visual refresh**

- ELARA's own installer, in-place updates with backup and rollback, SHA-256 verified downloads.
- Normal and complete uninstall, driven by an install inventory.
- Wallpaper collection of real, credited photographs.
- Calmer, less boxy interface.
- Device Hub list redesign.
- Integrations: install, open or uninstall popular customization tools through winget, or configure the same thing with ELARA.

## 0.1.0

- First version: Deskspace, Device Hub, restore points, 75 languages, update checks.
