# Changelog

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
