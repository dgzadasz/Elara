<p align="center">
  <img src="src/Elara/Assets/logo.png" width="88" alt="ELARA">
</p>

<h1 align="center">ELARA</h1>
<p align="center"><b>YOUR WINDOWS. YOUR EXPERIENCE.</b></p>

<p align="center">
  <a href="#português">Português</a> · <a href="#english">English</a>
</p>

<p align="center">
  <img src="docs/screenshots/overview.png" alt="ELARA overview" width="920">
</p>

---

## Português

O ELARA reúne em um só programa a personalização do Windows, o controle dos seus periféricos e o desempenho nos jogos. Ele tem três módulos:

- **Deskspace**: temas, papéis de parede (inclusive animados), widgets, barra de tarefas e menu Iniciar.
- **Device Hub**: fones, mouses, teclados, controles, receptores e bateria.
- **Desempenho**: otimização com o WinUtil e contador de FPS por cima dos jogos.

Tudo o que o ELARA mostra é real. Ele não tem botão que não faz nada, não simula dispositivos e não inventa porcentagem de bateria. Quando o Windows não expõe uma informação, o ELARA diz isso claramente.

### Deskspace

| | |
|---|---|
| <img src="docs/screenshots/desktop.png" width="440"> | <img src="docs/screenshots/widgets.png" width="440"> |
| **Desktop Studio**: veja o seu desktop real e experimente um visual antes de aplicar. | **Widget Studio**: 16 widgets (relógio, calendário, CPU, GPU, FPS, clima, player de música, acesso rápido e outros), 8 estilos, prévia no seu papel de parede e widgets de verdade na área de trabalho. |
| <img src="docs/screenshots/wallpapers.png" width="440"> | <img src="docs/screenshots/themes.png" width="440"> |
| **Wallpaper Studio**: biblioteca em mosaico, favoritos, histórico, busca e importação. | **Temas**: 10 modos de um clique e pontos de restauração. |

#### Papéis de parede animados

<p align="center"><img src="docs/screenshots/wallpapers-animated.png" width="760"></p>

- Vídeos (MP4, WebM, MKV, MOV, WMV) e GIFs rodando **atrás dos ícones** da área de trabalho, o mesmo em todos os monitores ou um diferente em cada.
- **Galeria grátis**: timelapses e vídeos reais do Wikimedia Commons (céu, aurora, céu noturno, oceano, natureza, floresta, espaço e cidades), com crédito a quem filmou. Um clique baixa e aplica.
- **Wallpaper Engine**: quem já tem o programa pode importar os papéis de parede em vídeo que assinou na Steam.
- **Não custa FPS**: pausa sozinho quando um jogo ou app está em tela cheia, e também na bateria. Sem som por padrão.

- **10 One-Click Modes**: Clean White, Dark Minimal, Purple Future, Cyberpunk, Soft Beige, Productivity, Gaming, Glassmorphism, Monochrome e Ultra Clean.
- **Barra de tarefas e Iniciar**: alinhamento, pesquisa, Visão de Tarefas, transparência, cor de destaque e layout do Iniciar. Cada mudança aparece numa prévia ao vivo.
- **Restauração segura**: antes de qualquer mudança, o ELARA salva o estado atual. Você volta ao seu desktop com um clique.
- **Temas da comunidade**: exporte o seu visual em um arquivo `.elara` ou instale o de outra pessoa. Os pacotes têm só configurações e uma imagem, nunca código.

### Device Hub

| | |
|---|---|
| <img src="docs/screenshots/mydevices.png" width="440"> | <img src="docs/screenshots/device.png" width="440"> |
| **Meus dispositivos**: cada periférico aparece com o nome que ele mesmo informa. | **Página do dispositivo**: bateria, controles do Windows e app oficial do fabricante. |

- Detecta dispositivos USB, HID, Bluetooth, Bluetooth LE, receptores 2.4 GHz e controles XInput.
- **Bateria**: estados Carregando, Carregado, Conectado, Desconectado, Bateria fraca e Desconhecido. Avisos configuráveis em 50, 30, 20 e 10%.
- **App do fabricante ou hub leve**: quando a marca do aparelho é reconhecida (Logitech, Razer, Corsair, SteelSeries, HyperX e outras), você escolhe entre baixar o app oficial ou usar só o ELARA.
- **Hub básico**: aparelhos sem app oficial e sem dados de bateria ou DPI recebem um aviso honesto. Mesmo assim, você tem os atalhos certos do Windows para eles.
- **Foto do seu aparelho**: escolha um PNG transparente do seu modelo e ele substitui a ilustração padrão.

### Desempenho

| | |
|---|---|
| <img src="docs/screenshots/optimization.png" width="440"> | <img src="docs/screenshots/fps.png" width="440"> |
| **Otimização**: os ajustes do WinUtil escolhidos por você. | **FPS e Jogos**: contador de FPS com prévia ao vivo e ajustes de jogo. |

- **Otimização:** usa o [WinUtil do Chris Titus Tech](https://github.com/ChrisTitusTech/winutil) (`irm https://christitus.com/win | iex`). Você escolhe os ajustes ou uma predefinição (Mínimo, Padrão, Avançado, Gamer) e o ELARA roda o WinUtil com essa seleção, como administrador e com ponto de restauração antes.
- **Contador de FPS:** overlay por cima dos jogos com FPS, tempo de quadro, 1% low, CPU, GPU, temperatura da GPU, VRAM e RAM. Você escolhe o canto, o que aparece e se fica só nos jogos ou sempre. Ctrl + Alt + F esconde e mostra.
- **FPS e Jogos:** perfil gamer em um clique, Modo de Jogo, gravação em segundo plano, otimizações para jogos em janela, aceleração do mouse e plano de energia. Tudo pode ser restaurado.

### Idiomas

O ELARA abre no idioma do Windows e, em **Configurações → Aparência**, você troca para qualquer um de **75 idiomas**. Português e inglês são completos. Os demais traduzem menus, estados e ações comuns e mostram o resto em inglês. Idiomas da direita para a esquerda (árabe, hebraico, persa, urdu) espelham a interface. Você pode corrigir ou adicionar traduções colocando um arquivo `.json` na pasta de idiomas.

### Atualizações

O ELARA consulta os Releases do GitHub e avisa quando há versão nova. Nada é baixado nem instalado sem a sua confirmação, e os downloads vêm só do github.com. Cada download é conferido pelo SHA-256 publicado no release antes de ser usado. Na versão instalada, a atualização troca só o programa: um backup da versão anterior é guardado e, se algo falhar, ela volta sozinha. Suas configurações nunca são apagadas.

### Compatibilidade

Cada recurso tem um selo: **Disponível**, **Parcial**, **Dependência externa** ou **Não suportado**. O ELARA nunca mostra um controle que não funciona no seu Windows.

- Windows 11 (22H2 ou mais novo): suporte completo.
- Windows 10 (build 19041 ou mais novo): alguns recursos ficam como *Parcial*.

### Instalação

1. Baixe o `ELARA-Setup.exe` da versão mais recente em **Releases**.
2. Execute e siga o instalador: escolha a pasta, para quem instalar (só você ou todos) e os atalhos. Só para você não precisa de administrador.
3. Para o modo **portátil**, use o `.zip`: as configurações ficam na pasta `data` ao lado do executável.

| | |
|---|---|
| <img src="docs/screenshots/setup-welcome.png" width="440"> | <img src="docs/screenshots/uninstall-review.png" width="440"> |

### Desinstalação

Pelo **Configurações do Windows → Aplicativos** ou por **Configurações → Geral** no ELARA. Duas opções:

- **Normal**: remove o programa, os atalhos e os registros, e mantém suas configurações para uma próxima instalação.
- **Completa**: remove tudo o que o ELARA instalou ou criou (programa, atalhos, inicialização, registro, configurações, logs, caches e imagens baixadas).

O instalador grava um inventário (`elara-install.json`) e o desinstalador remove só o que está nele. Arquivos que não pertencem ao ELARA são mantidos e listados no final.

### Créditos das imagens

Os papéis de parede da coleção e os vídeos da galeria de animados vêm do **Wikimedia Commons**, com licenças livres. O autor, a licença e o link da fonte aparecem junto de cada imagem e vídeo. O widget de clima usa o **Open-Meteo**, que recebe só o nome da cidade que você busca. Os periféricos aparecem com as ilustrações do ELARA, e você pode trocar pela imagem que quiser.

### Linux

O ELARA também roda no Linux, com o mesmo visual e os mesmos módulos, adaptados ao sistema: papéis de parede, temas, dock, barra superior e apps fixados (GNOME), Meus dispositivos e Bateria (USB pelo sysfs, Bluetooth pelo BlueZ, baterias pelo UPower), ajustes de mouse, touchpad e teclado, widgets, 75 idiomas e atualização pelo GitHub. As integrações usam apps do Flathub (Extension Manager, Refine, Hidamari, Piper, EasyEffects e outros).

- **AppImage:** baixe `ELARA-x86_64.AppImage` em [Releases](https://github.com/dgzadasz/Elara/releases), dê permissão de execução e abra.
- **Instalação:** baixe `elara-linux-x64.tar.gz`, extraia e rode `./install.sh`. Instala só para o seu usuário, sem root, com entrada no menu, comando `elara` e desinstalação normal ou completa.

Funciona melhor no GNOME (Ubuntu, Fedora, Debian, Pop!_OS). No KDE, Xfce, Cinnamon e MATE o ELARA define papel de parede e modo escuro e mostra o que não está disponível.

### Compilar a partir do código

```powershell
# requer o .NET SDK 10
.\build.ps1
```

O script gera `dist\ELARA-Setup.exe` e `dist\Elara-portable.zip`. A versão Linux é gerada com `tools/linux/package.sh` (num Linux com o .NET SDK 10) e é compilada e testada automaticamente no GitHub Actions.

### Licença

© 2026 dgzadasz. Todos os direitos reservados. Este código está publicado só para consulta. Não é permitido copiar, modificar, redistribuir nem usar comercialmente sem autorização por escrito. Veja [LICENSE](LICENSE).

---

## English

ELARA brings Windows customization, peripheral control and game performance together in one program. It has three modules:

- **Deskspace**: themes, wallpapers (animated too), widgets, taskbar and Start menu.
- **Device Hub**: headsets, mice, keyboards, controllers, receivers and battery.
- **Performance**: WinUtil optimization and an in-game FPS counter.

Everything ELARA shows is real. It has no dead buttons, no simulated devices and no invented battery percentages. When Windows doesn't expose something, ELARA says so.

### Deskspace

- **Desktop Studio**: your real desktop, rendered live. Try a look before applying it.
- **Widget Studio**: 16 widgets (clock, calendar, CPU, GPU, FPS, weather, music player, quick launch and more) and 8 styles, previewed on your wallpaper, then placed on the desktop as real widgets.
- **Wallpaper Studio**: masonry library, favorites, history, search, import and an immersive preview.
- **Animated wallpapers**: video and GIF behind the desktop icons, per monitor, with a free gallery of real timelapses from Wikimedia Commons and import of your Wallpaper Engine video wallpapers. Pauses in fullscreen and on battery, so games keep their FPS.
- **10 One-Click Modes**, plus taskbar and Start menu settings with a live preview.
- **Restore engine**: the current state is saved before every change, so going back takes one click.
- **Community themes**: `.elara` packages hold settings and one image, never code.

### Device Hub

- Detects USB, HID, Bluetooth, Bluetooth LE, 2.4 GHz receivers and XInput controllers, each named by what the device itself reports.
- **Battery** with clear states and configurable alerts.
- **Vendor app or lightweight hub**: when a brand is recognized, you choose between the official app and ELARA alone.
- **Basic hub**: devices with no official app and no battery or DPI data get an honest notice and the right Windows controls.
- **Your own device picture**: pick a transparent PNG of your model and it replaces the default illustration.

### Performance

| | |
|---|---|
| <img src="docs/screenshots/optimization.png" width="440"> | <img src="docs/screenshots/fps.png" width="440"> |
| **Optimization**: the WinUtil tweaks you pick. | **FPS & Games**: FPS counter with a live preview, plus game settings. |

- **Optimization:** runs [Chris Titus Tech's WinUtil](https://github.com/ChrisTitusTech/winutil) (`irm https://christitus.com/win | iex`) with the tweaks or preset (Minimal, Standard, Advanced, Gaming) you pick, as administrator, with a restore point first.
- **FPS counter:** in-game overlay with FPS, frame time, 1% low, CPU, GPU, GPU temperature, VRAM and RAM. Pick the corner, what it shows and whether it appears only in games. Ctrl + Alt + F toggles it.
- **FPS & Games:** one-click gaming profile, Game Mode, background recording, windowed game optimizations, mouse acceleration and power plan. Everything can be restored.

### Languages

ELARA starts in the Windows display language. You can switch to any of **75 languages** in **Settings → Appearance**. Portuguese and English are complete. The others translate menus, states and common actions and show the rest in English. Right-to-left languages mirror the interface. You can fix or add translations by dropping a `.json` file in the languages folder.

### Updates

ELARA checks GitHub Releases. Nothing is downloaded or installed until you confirm, downloads come from github.com only and each one is checked against the SHA-256 published with the release. Installed copies update in place: the previous version is backed up and restored automatically if anything fails, and your settings are never touched.

### Install and uninstall

Run `ELARA-Setup.exe` from **Releases** and pick the folder, scope (just you or everyone) and shortcuts. The uninstaller, available from Windows' Installed apps or **Settings → General**, offers a **normal** uninstall that keeps your settings and a **complete** one that removes everything ELARA created. Removal is driven by the install inventory (`elara-install.json`); files ELARA did not create are kept.

### Image credits

Collection wallpapers and the animated gallery come from **Wikimedia Commons** under free licenses; author, license and source are shown with every picture and video. The weather widget uses **Open-Meteo**, which only receives the city you search for. Devices use ELARA's own illustrations, and you can swap in any picture you like.

### Linux

ELARA also runs on Linux with the same look and modules, adapted to the system: wallpapers, themes, dock, top bar and pinned apps (GNOME), My Devices and Battery (USB via sysfs, Bluetooth via BlueZ, batteries via UPower), mouse/touchpad/keyboard settings, widgets, 75 languages and GitHub updates. Integrations install Flathub apps.

- **AppImage:** download `ELARA-x86_64.AppImage` from [Releases](https://github.com/dgzadasz/Elara/releases), make it executable and run it.
- **Install:** download `elara-linux-x64.tar.gz`, extract it and run `./install.sh` (per user, no root; normal or complete uninstall).

Best on GNOME (Ubuntu, Fedora, Debian, Pop!_OS). On KDE, Xfce, Cinnamon and MATE, ELARA sets the wallpaper and dark mode and marks what isn't available.

### Build

```powershell
# requires the .NET 10 SDK
.\build.ps1
```

### License

© 2026 dgzadasz. All rights reserved. The source is published for reference only. Copying, modifying, redistributing or using it commercially requires written permission. See [LICENSE](LICENSE).
