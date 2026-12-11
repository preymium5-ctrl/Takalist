#!/bin/bash
# grab_audio.sh <name>: moves ElevenLabs clips (named like "Prompt_words__#1-123.mp3") downloaded since the last grab
# from D:/Downloads into Web/audio_raw as <name>.mp3 or <name>_1.mp3, <name>_2.mp3 ...
# Duplicate copies of the same clip are moved to Web/audio_raw/dupes (nothing is deleted).
RAW="/f/Jakartas Takalist/Web/audio_raw"; DL="/d/Downloads"; M="$RAW/.marker"
mkdir -p "$RAW/dupes"
mapfile -t files < <(find "$DL" -maxdepth 1 -name "${2:-}*_#[0-9]-*.mp3" -newer "$M" -printf '%T@ %p\n' | sort -n | cut -d' ' -f2-)
declare -A seen; keep=()
for f in "${files[@]}"; do h=$(md5sum "$f" | cut -d' ' -f1); if [ -z "${seen[$h]}" ]; then seen[$h]=1; keep+=("$f"); else mv "$f" "$RAW/dupes/"; fi; done
n=${#keep[@]}; i=1
for f in "${keep[@]}"; do if [ $n -eq 1 ]; then dst="$RAW/$1.mp3"; else dst="$RAW/${1}_$i.mp3"; fi; mv "$f" "$dst"; echo "-> $(basename "$dst")"; i=$((i+1)); done
[ $n -eq 0 ] && echo "nothing new"
[ -z "$2" ] && touch "$M"
