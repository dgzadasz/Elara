#!/usr/bin/env bash
# Real install / update / rollback / uninstall tests of the Linux build, in a throwaway HOME.
# usage: tools/linux/test.sh <current elara> <newer elara>
set -uo pipefail
NEW_OLD="$(readlink -f "$1")"; NEWER="$(readlink -f "$2")"
OLD_V=$("$NEW_OLD" --version | awk '{print $2}'); NEW_V=$("$NEWER" --version | awk '{print $2}')
echo "testing $OLD_V -> $NEW_V"
export HOME="$(mktemp -d)"; export XDG_CONFIG_HOME="$HOME/.config" XDG_DATA_HOME="$HOME/.local/share" XDG_CACHE_HOME="$HOME/.cache"
mkdir -p "$HOME/Desktop"
FAIL=0
ok()   { echo "PASS  $1"; }
bad()  { echo "FAIL  $1"; FAIL=$((FAIL+1)); }
check(){ if eval "$2"; then ok "$1"; else bad "$1"; fi; }
OPT="$HOME/.local/opt/elara"

# a failing install must leave nothing behind
ELARA_SETUP_FAIL=after-copy "$NEW_OLD" --setup --silent >/dev/null 2>&1; code=$?
check "failed install exits with an error" "[ $code -ne 0 ]"
check "failed install is rolled back" "[ ! -e $OPT/elara ] && [ ! -e $OPT/elara-install.json ]"

"$NEW_OLD" --setup --silent --autostart; code=$?
check "install exits 0" "[ $code -eq 0 ]"
check "program installed" "[ -x $OPT/elara ]"
check "launcher in ~/.local/bin" "[ -L $HOME/.local/bin/elara ] && $HOME/.local/bin/elara --version | grep -q 'ELARA $OLD_V'"
check "menu entry" "grep -q 'Name=ELARA' $XDG_DATA_HOME/applications/elara.desktop"
check "icon" "[ -s $XDG_DATA_HOME/icons/hicolor/256x256/apps/elara.png ]"
check "desktop shortcut" "[ -f $HOME/Desktop/elara.desktop ]"
check "autostart" "grep -q minimized $XDG_CONFIG_HOME/autostart/elara.desktop"
check "inventory lists the files" "grep -q elara.desktop $OPT/elara-install.json"
echo '{"Language":"pt-BR"}' > "$XDG_CONFIG_HOME/elara/settings.json"

"$NEWER" --setup --silent; code=$?
check "update exits 0" "[ $code -eq 0 ]"
check "updated to $NEW_V" "$OPT/elara --version | grep -q 'ELARA $NEW_V'"
check "backup of $OLD_V kept" "[ -x $OPT/backup/elara-$OLD_V ]"
check "settings kept by the update" "grep -q pt-BR $XDG_CONFIG_HOME/elara/settings.json"

"$NEW_OLD" --setup --silent >/dev/null 2>&1; code=$?
check "older version refuses to replace newer" "[ $code -ne 0 ] && $OPT/elara --version | grep -q $NEW_V"

"$OPT/elara" --uninstall --silent --mode normal >/dev/null; code=$?
check "normal uninstall exits 0" "[ $code -eq 0 ]"
check "program removed" "[ ! -e $OPT/elara ] && [ ! -e $HOME/.local/bin/elara ]"
check "menu entry, shortcut and autostart removed" "[ ! -e $XDG_DATA_HOME/applications/elara.desktop ] && [ ! -e $HOME/Desktop/elara.desktop ] && [ ! -e $XDG_CONFIG_HOME/autostart/elara.desktop ]"
check "normal uninstall keeps settings" "[ -f $XDG_CONFIG_HOME/elara/settings.json ]"

"$NEWER" --setup --silent --no-desktop >/dev/null
mkdir -p "$XDG_DATA_HOME/elara/wallpapers"; echo x > "$XDG_DATA_HOME/elara/wallpapers/a.jpg"
echo mine > "$XDG_DATA_HOME/elara/my-notes.txt"
"$OPT/elara" --uninstall --silent --mode complete; code=$?
check "complete uninstall exits 0" "[ $code -eq 0 ]"
check "settings removed" "[ ! -e $XDG_CONFIG_HOME/elara ]"
check "ELARA data removed" "[ ! -e $XDG_DATA_HOME/elara/wallpapers ]"
check "a file ELARA didn't create is kept" "[ -f $XDG_DATA_HOME/elara/my-notes.txt ]"
sleep 5
check "temporary uninstaller copy cleaned up" "[ -z \"\$(ls -d \${TMPDIR:-/tmp}/elara-uninstall-* 2>/dev/null)\" ]"
check "nothing of the program left" "[ ! -e $OPT ] || [ -z \"\$(ls -A $OPT)\" ]"

echo
[ $FAIL -eq 0 ] && echo "ALL PASSED" || echo "$FAIL FAILED"
exit $FAIL
