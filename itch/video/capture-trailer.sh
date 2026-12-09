#!/usr/bin/env bash
# Captures the launch trailer's pictures (the game saves them itself, from a DevShots build) and cuts the trailer.
#
#   itch/video/capture-trailer.sh rocket|mine|dogfight|highlights|lobby|editor   capture one part into video/capture/<part>/
#   itch/video/capture-trailer.sh capture                                 capture all six
#   itch/video/capture-trailer.sh cut                                     cut video/VectorRumble-trailer-2*.mp4 from them
#
# rocket and mine are scripted and come out the same every time. dogfight and highlights are real AI matches: a new
# capture plays out differently, so the moments chosen in make_trailer.py must then be picked again (the [KILL] lines in
# log.txt say where the action is). Keep video/capture/ for as long as the trailer may need cutting again.
# editor films the browser editor in headless Chrome (capture-editor.mjs, needs Node 22+), so it needs no game build.
# Game windows open while it runs, and the Mac's screen must stay unlocked: a locked screen draws nothing, and the
# capture waits until it times out. Needs ffmpeg and /usr/bin/python3 with Pillow.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
CAPTURE="${CAPTURE:-$ROOT/video/capture}"
GAME="Desktop/bin/Release/net10.0/VectorRumble.dll"
cd "$ROOT"

build() { dotnet build Desktop -c Release -p:DevShots=true -v q --nologo; }

# run <seconds before giving up> VAR=value...
run() {
  local limit="$1"; shift
  env VR_NOSKIP=1 VR_CLEANSETTINGS=1 VR_FIREWORKS=0 VR_SKY=0 "$@" perl -e 'alarm shift; exec @ARGV' "$limit" caffeinate -d -i dotnet "$GAME"
}

# the last capture of a part is set aside, not deleted: a match cannot be played the same way again, and a run can fail
fresh() {
  if [[ -d "$CAPTURE/$1" ]]; then
    rm -rf "${CAPTURE:?}/$1.previous"
    mv "$CAPTURE/$1" "$CAPTURE/$1.previous"
  fi
  mkdir -p "$CAPTURE/$1/frames"
}

stunt() {
  fresh "$1"
  run 500 VR_LOCK=1 VR_OPEN=pick VR_AUTOSTART=1 VR_AI=3 VR_ROCKS=0 VR_SEED=3 VR_SHIP=1 VR_COLOUR=1 VR_WIN=0,30,1920,1080 \
    VR_STUNT="$1" VR_STUNT_DIR="$CAPTURE/$1/frames" > "$CAPTURE/$1/log.txt" 2>&1
  grep -q "victim destroyed: True" "$CAPTURE/$1/log.txt" || { echo "$1: the stunt failed, see $CAPTURE/$1/log.txt" >&2; exit 1; }
}

# match <name> <arena> <seed> <pictures>: about four pictures a second of waiting
match() {
  fresh "$1"
  run 1200 VR_LOCK=1 VR_OPEN=pick VR_AUTOSTART=1 VR_ALLAI=1 VR_AI=3 VR_SHIP=1 VR_ROCKS=4 VR_SCORELIMIT=5 VR_SEED="$3" \
    VR_DEMOHOP=1 VR_TURTLES="$2" VR_WIN=0,30,1920,1080 VR_BURST="9,$4,0.016666" VR_BURST_DIR="$CAPTURE/$1/frames" > "$CAPTURE/$1/log.txt" 2>&1
}

# a host's waiting room as three others join, over the network of this machine
lobby() {
  fresh lobby
  local dir="$CAPTURE/lobby" pids=() i=0 spec name ship colour host
  run 90 VR_NAME=Leonardo VR_OPEN=host VR_SHIP=1 VR_COLOUR=6 VR_WIN=0,30,1920,1080 VR_BURST=9,64,0.25 VR_BURST_DIR="$dir/frames" > "$dir/log.txt" 2>&1 &
  host=$!
  for spec in "Donatello 2 7" "Raphael 4 5" "Michelangelo 0 0"; do
    read -r name ship colour <<< "$spec"
    run 60 VR_NAME="$name" VR_SHIP="$ship" VR_COLOUR="$colour" VR_OPEN=browse VR_GOFILE="$dir/go-$name" VR_WIN="$((i * 420)),700,640,360" > "$dir/$name.txt" 2>&1 &
    pids+=($!)
    i=$((i + 1))
  done
  sleep 13; touch "$dir/go-Donatello"
  sleep 3; touch "$dir/go-Raphael"
  sleep 3; touch "$dir/go-Michelangelo"
  wait "$host"
  # the others are left to run out their time limit
  wait "${pids[@]}" 2>/dev/null || true
}

part() {
  case "$1" in
    rocket|mine) stunt "$1" ;;
    dogfight) match dogfight Two 3 700 ;;
    highlights) match highlights One 7 1560 ;;
    lobby) lobby ;;
    editor) node itch/video/capture-editor.mjs "$CAPTURE/editor" ;;
  esac
}

cut() {
  local layout
  for layout in "" "-vertical"; do
    /usr/bin/python3 itch/video/make_trailer.py ${layout:+--vertical} \
      --rocket "$CAPTURE/rocket" --mine "$CAPTURE/mine" --open "$CAPTURE/highlights" --match "$CAPTURE/dogfight" \
      --lobby "$CAPTURE/lobby" --editor "$CAPTURE/editor" --out "video/VectorRumble-trailer-2$layout.mp4"
  done
}

case "${1:-}" in
  editor) part editor ;;
  rocket|mine|dogfight|highlights|lobby) build; part "$1" ;;
  capture) build; for p in rocket mine dogfight highlights lobby editor; do part "$p"; done ;;
  cut) cut ;;
  *) sed -n 2,13p "$0"; exit 1 ;;
esac
