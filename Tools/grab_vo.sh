#!/bin/bash
# grab_vo.sh id1 id2 ...: moves the ElevenLabs TTS downloads made since the last grab (oldest first) from D:/Downloads
# into Web/audio_raw/vo as id1.mp3, id2.mp3 ... Exact duplicate copies go to Web/audio_raw/dupes (nothing deleted).
RAW="/f/Jakartas Takalist/Web/audio_raw"; DL="/d/Downloads"; M="$RAW/.vomarker"
mkdir -p "$RAW/vo" "$RAW/dupes"; [ -f "$M" ] || touch -d '5 minutes ago' "$M"
mapfile -t files < <(find "$DL" -maxdepth 1 -name 'ElevenLabs_*.mp3' -newer "$M" | sort)
declare -A seen; keep=()
for f in "${files[@]}"; do h=$(md5sum "$f" | cut -d' ' -f1); if [ -z "${seen[$h]}" ]; then seen[$h]=1; keep+=("$f"); else mv "$f" "$RAW/dupes/"; fi; done
if [ ${#keep[@]} -ne $# ]; then echo "COUNT MISMATCH: ${#keep[@]} files for $# ids"; printf '%s\n' "${keep[@]}"; exit 1; fi
i=0; for id in "$@"; do mv "${keep[$i]}" "$RAW/vo/$id.mp3"; echo "$id $(ffprobe -v error -show_entries format=duration -of csv=p=0 "$RAW/vo/$id.mp3")"; i=$((i+1)); done
touch "$M"
