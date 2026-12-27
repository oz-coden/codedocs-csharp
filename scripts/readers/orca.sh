#!/usr/bin/env bash
# Use an isolated display, D-Bus session and Orca profile on the Linux runner.
set -eu
export LANG=en_US.UTF-8 GTK_MODULES=gail:atk-bridge MOZ_ENABLE_WAYLAND=0
export NO_AT_BRIDGE=0
profile=$(mktemp -d)
trap 'rm -rf "$profile"' EXIT
openbox >/dev/null 2>&1 &
gsettings set org.gnome.desktop.interface toolkit-accessibility true
gsettings set org.gnome.desktop.a11y.applications screen-reader-enabled true
orca --version
orca --replace --no-setup --user-prefs="$profile" --debug-file="$profile/speech.log" >"$profile/startup" 2>&1 &
reader=$!
sleep 4
if ! kill -0 "$reader"; then tail -25 "$profile/startup"; exit 1; fi
python scripts/readers/check.py site "$profile/speech.log" || {
  tail -20 "$profile/startup"
  grep -iE 'SPEECH OUTPUT|Search API|Traceback' "$profile/speech.log" | tail -14 | cut -c1-200
  exit 1
}
