#!/usr/bin/env bash
# Takes the Google Play screenshots of the app on a running Android emulator or device.
#
# Usage: store/screenshots.sh [languages...]      (default: fr de it)
#
# Needs: adb in PATH (or ADB=...), Python 3 (python3, or PYTHON=...), and a DEBUG build of the app
# installed on the device: the script uses "run-as", which only works with debuggable apps.
# The app data on the device is replaced by the demo courses of store/demo (fictional first names);
# it is not restored afterwards, so do not run this on a phone whose courses you want to keep.
#
# Output: store/screenshots/<language>/1-courses.png ... 7-section-claim.png, 1080 x 2160 pixels
# (Google Play refuses phone screenshots longer than twice their width).
set -euo pipefail

ADB=${ADB:-adb}
PY=${PYTHON:-python3}
PKG=ch.dustag.cascostsallocation
# Paths as the tools see them: on Windows (Git Bash), Python and adb need C:/... rather than /c/...
native() { if command -v cygpath >/dev/null; then cygpath -m "$1"; else echo "$1"; fi; }
HERE=$(native "$(cd "$(dirname "$0")" && pwd)")
# Seconds to wait after launching the app or opening a page (slower in CI, see the workflow).
WAIT=${WAIT:-2}
TMP=$(native "$(mktemp -d)")
trap 'rm -rf "$TMP"' EXIT
LANGS=("$@"); [ ${#LANGS[@]} -eq 0 ] && LANGS=(fr de it)

# Localised course titles and labels of the buttons and headings the script looks for.
declare -A WEISSMIES=([fr]="Traversée du Weissmies" [de]="Überschreitung Weissmies" [it]="Traversata del Weissmies")
declare -A CHASSERON=([fr]="Le Chasseron en raquettes" [de]="Chasseron mit Schneeschuhen" [it]="Chasseron con le ciaspole")
declare -A SETTLEMENT=([fr]="Décompte" [de]="Abrechnung" [it]="Conteggio")
# Headings used as scrolling anchors (Resources/Strings: People_Heading, Cars_Heading,
# Settlement_Balances, Settlement_SendHeading, Claim_Heading).
declare -A PEOPLE=([fr]="Participants et CdC" [de]="Teilnehmende und Tourenleitung" [it]="Partecipanti e capigita")
declare -A CARS=([fr]="Voitures" [de]="Autos" [it]="Auto")
declare -A BALANCES=([fr]="Par personne" [de]="Pro Person" [it]="Per persona")
declare -A SEND=([fr]="Envoyer le décompte" [de]="Abrechnung senden" [it]="Inviare il conteggio")
declare -A CLAIM=([fr]="Décompte CdC pour la section (DropTour)" [de]="Abrechnung Tourenleitung für die Sektion (DropTour)" [it]="Conteggio capogita per la sezione (DropTour)")
AROLLA="Pigne d'Arolla"

# --- Device helpers -----------------------------------------------------------------------------

# Dumps the accessibility tree of the screen to $TMP/ui.xml.
dump() {
  "$ADB" shell uiautomator dump /sdcard/ui.xml >/dev/null 2>&1
  "$ADB" shell cat /sdcard/ui.xml > "$TMP/ui.xml"
}

# Prints "x y top" for the n-th (default 1, or "last") node whose text is $1, or nothing.
find_text() {
  dump
  "$PY" - "$TMP/ui.xml" "$1" "${2:-1}" <<'PY'
import re, sys
xml = open(sys.argv[1], encoding="utf-8").read()
nodes = [n for n in re.findall(r"<node [^>]*>", xml) if 'text="%s"' % sys.argv[2] in n]
n = -1 if sys.argv[3] == "last" else int(sys.argv[3]) - 1
if nodes and n < len(nodes):
    x1, y1, x2, y2 = map(int, re.search(r'bounds="\[(\d+),(\d+)\]\[(\d+),(\d+)\]"', nodes[n]).groups())
    print((x1 + x2) // 2, (y1 + y2) // 2, y1)
PY
}

# Taps the n-th node whose text is $1; fails if there is none.
tap_text() {
  local pos; pos=$(find_text "$@")
  [ -n "$pos" ] || { echo "Not found on screen: $1" >&2; return 1; }
  "$ADB" shell input tap $(echo "$pos" | cut -d' ' -f1-2)
  sleep "$WAIT"
}

# Taps the last node whose text is $1 (the settlement button, rather than the page title).
tap_last() {
  if [ -n "$(find_text "$1" 2)" ]; then tap_text "$1" 2; else tap_text "$1"; fi
}

# Swipes up by $1 pixels (slowly, so that the list does not keep scrolling afterwards).
scroll() {
  "$ADB" shell input swipe 540 1700 540 $((1700 - $1)) 1200
  sleep 1.5
}

# Scrolls until the n-th ($3, default 1, or "last") node whose text is $1 starts at y = $2 (+/- 40 px).
# Several short corrections rather than one swipe: Android shortens or extends swipes a little
# (touch slop, inertia), and by a different amount on a slower emulator.
scroll_to() {
  local pos top d
  for _ in $(seq 10); do
    pos=$(find_text "$1" "${3:-1}")
    if [ -z "$pos" ]; then scroll 1200; continue; fi
    top=$(echo "$pos" | cut -d' ' -f3)
    d=$((top - $2))
    [ ${d#-} -le 40 ] && return 0
    # Never more than 1300 px at a time, and downwards (negative d) for an overshoot.
    [ $d -gt 1300 ] && d=1300
    [ $d -lt -1300 ] && d=-1300
    if [ $d -gt 0 ]; then scroll $d; else "$ADB" shell input swipe 540 500 540 $((500 - d)) 1200; sleep 1.5; fi
  done
  echo "Could not scroll to: $1" >&2; return 1
}

# Saves the screen as $1. The status bar is reset first: on a freshly booted emulator, SystemUI can
# ignore the demo commands sent at start-up (the real time then shows instead of 9:41).
shot() {
  status_bar
  sleep 1
  "$ADB" exec-out screencap -p > "$1"
}

# Copies $1 into the app's private folder $2 (run-as cannot read the computer's files directly).
push_private() {
  local name; name=$(basename "$1")
  "$ADB" push "$1" "/data/local/tmp/$name" >/dev/null
  "$ADB" shell run-as $PKG cp "/data/local/tmp/$name" "$2/$name"
  "$ADB" shell rm "/data/local/tmp/$name"
}

launch() {
  "$ADB" shell am force-stop $PKG
  "$ADB" shell monkey -p $PKG -c android.intent.category.LAUNCHER 1 >/dev/null 2>&1
  sleep $((WAIT * 3))
}

# --- Device set-up -------------------------------------------------------------------------------

# A first launch creates the app folders and the built-in sections.
launch
"$ADB" shell am force-stop $PKG
"$ADB" shell run-as $PKG mkdir -p files/courses shared_prefs
for f in $("$ADB" shell run-as $PKG ls files/courses | tr -d '\r'); do
  "$ADB" shell run-as $PKG rm "files/courses/$f"
done

# 2:1 screen and a clean status bar (fixed time, full battery, no notifications).
"$ADB" shell wm size 1080x2160
"$ADB" shell settings put global sysui_demo_allowed 1
demo() { "$ADB" shell am broadcast -a com.android.systemui.demo -e command "$@" >/dev/null; }
status_bar() {
  demo enter
  demo clock -e hhmm 0941
  demo battery -e level 100 -e plugged false
  demo network -e wifi show -e level 4 -e mobile hide
  demo notifications -e visible false
}
status_bar

# --- Screenshots, one language at a time ------------------------------------------------------------

for L in "${LANGS[@]}"; do
  out="$HERE/screenshots/$L"; mkdir -p "$out"
  "$ADB" shell am force-stop $PKG

  # Demo courses with the titles in this language. Their dates are moved forward by whole years (same season,
  # same order) so that every course is still to come: the list would otherwise put them under "Archives".
  mkdir -p "$TMP/demo"
  for f in "$HERE"/demo/*.json; do
    "$PY" - "$f" "$TMP/demo/$(basename "$f")" "${WEISSMIES[$L]}" "${CHASSERON[$L]}" <<'PY'
import datetime, glob, json, os, sys
src, dst, weissmies, chasseron = sys.argv[1:]
course = json.load(open(src, encoding="utf-8"))
if "Weissmies" in course["Title"]: course["Title"] = weissmies
if "Chasseron" in course["Title"]: course["Title"] = chasseron

def parse(value): return datetime.datetime.fromisoformat(value)
def shift(value, years):
    date = parse(value)
    try: return date.replace(year=date.year + years).isoformat()
    except ValueError: return date.replace(year=date.year + years, day=28).isoformat()  # 29 February

# Same shift for every demo course: the fewest years that put the earliest one today or later.
today = datetime.datetime.now()
earliest = min(parse(json.load(open(p, encoding="utf-8"))["Date"])
               for p in glob.glob(os.path.join(os.path.dirname(src), "*.json")))
years = 0
while parse(shift(earliest.isoformat(), years)) < today.replace(hour=0, minute=0, second=0, microsecond=0):
    years += 1
for key in ("Date", "EndDate", "CreatedAt", "UpdatedAt"):
    if course.get(key): course[key] = shift(course[key], years)
json.dump(course, open(dst, "w", encoding="utf-8"), ensure_ascii=False, indent=2)
PY
    push_private "$TMP/demo/$(basename "$f")" files/courses
  done

  # App language (the "language" preference of SettingsService); "tourSeen" keeps the guided tour off the screenshots.
  cat > "$TMP/${PKG}_preferences.xml" <<XML
<?xml version='1.0' encoding='utf-8' standalone='yes' ?>
<map>
    <int name="presetsVersion" value="1" />
    <boolean name="tourSeen" value="true" />
    <string name="language">$L</string>
</map>
XML
  push_private "$TMP/${PKG}_preferences.xml" shared_prefs

  launch
  shot "$out/1-courses.png"
  tap_text "$AROLLA"
  scroll_to "${PEOPLE[$L]}" 400;        shot "$out/2-people.png"
  # "last": in Italian, "Auto" is also the label of the people's car check boxes, above the heading.
  scroll_to "${CARS[$L]}" 420 last;     shot "$out/3-cars.png"
  tap_last "${SETTLEMENT[$L]}";         shot "$out/4-settlement.png"
  scroll_to "${BALANCES[$L]}" 650;      shot "$out/5-payments.png"
  scroll_to "${SEND[$L]}" 1000;         shot "$out/6-share.png"
  "$ADB" shell input keyevent KEYCODE_BACK; sleep "$WAIT"
  "$ADB" shell input keyevent KEYCODE_BACK; sleep "$WAIT"
  tap_text "${WEISSMIES[$L]}"
  tap_last "${SETTLEMENT[$L]}"
  scroll_to "${CLAIM[$L]}" 330; shot "$out/7-section-claim.png"
  echo "$L: $(ls "$out" | wc -l) screenshots in $out"
done

# Back to the real screen and status bar.
demo exit
"$ADB" shell wm size reset
