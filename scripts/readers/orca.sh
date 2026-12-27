#!/usr/bin/env bash
# Use an isolated display, D-Bus session and Orca profile on the Linux runner.
set -eu
export LANG=en_US.UTF-8 MOZ_ENABLE_WAYLAND=0
unset NO_AT_BRIDGE
pulseaudio --start --exit-idle-time=-1
speech-dispatcher -d
profile=$(mktemp -d)
trap 'rm -rf "$profile"' EXIT
openbox >/dev/null 2>&1 &
gsettings set org.gnome.desktop.interface toolkit-accessibility true
gsettings set org.gnome.desktop.a11y.applications screen-reader-enabled true
orca --version
PYTHONUNBUFFERED=1 orca --replace --no-setup --user-prefs="$profile" --debug-file="$profile/speech.log" >"$profile/startup" 2>&1 &
reader=$!
sleep 4
if ! kill -0 "$reader"; then tail -25 "$profile/startup"; exit 1; fi
result=0
python scripts/readers/check.py site --orca || result=$?
# Read the complete trace after shutdown. Orca buffers file output.
kill -INT "$reader"
for attempt in {1..10}; do
  kill -0 "$reader" 2>/dev/null || break
  sleep 1
done
trace="$profile/speech.log"
tail -12 "$profile/startup"
tail -10 "$trace" | cut -c1-180
grep -iE "search api|focus.*entry|Traceback|exception|results? available" "$trace" | tail -12 | cut -c1-180
grep -i 'SPEECH OUTPUT' "$trace" | cut -c1-150 | tail -40
test "$result" -eq 0
grep -iE 'SPEECH OUTPUT.*Search A ?P ?I' "$trace" >/dev/null
grep -iE 'SPEECH OUTPUT.*results? available' "$trace" >/dev/null
echo 'PASS: Orca announced the search field and the result count.'
