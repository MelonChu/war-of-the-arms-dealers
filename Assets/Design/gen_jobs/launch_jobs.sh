#!/bin/bash
# Launch all generation jobs listed in a TSV manifest.
# Usage: launch_jobs.sh <manifest.tsv> <batch_name>
set -u
MANIFEST="$1"
BATCH="$2"
PLUGIN_ROOT="C:/Users/user/AppData/Roaming/kimi-desktop/daimon-share/daimon/runtime/kimi-code/home/plugins/managed/image_generation"
PYTHONW="C:\\Users\\user\\AppData\\Roaming\\kimi-desktop\\daimon-bundle\\runtime\\python\\cpython-3.12\\pythonw.exe"
BASE="/d/UnityGames/WarOfTheArmsDealers/Assets/Design/gen_jobs"
GENDIR="$BASE/gen"
mkdir -p "$GENDIR" "$BASE/reports" "$BASE/logs"
INDEX="$BASE/${BATCH}_index.tsv"
: > "$INDEX"
while IFS='|' read -r name folder gensize target bg prompt; do
  [ -z "${name// }" ] && continue
  out="$GENDIR/${name}.png"
  report="$BASE/reports/${BATCH}_${name}_launch.txt"
  "$PYTHONW" -u "$PLUGIN_ROOT/scripts/image_generation_launch.py" generate \
    --description "$prompt" --size "$gensize" --background "$bg" \
    --output "$out" > "$report" 2>&1
  st=$?
  log=$(sed -n 's/^Job log: //p' "$report" | tr -d '\r' | tail -1)
  pid=$(sed -n 's/^Job PID file: //p' "$report" | tr -d '\r' | tail -1)
  echo "${name}|${st}|${log}|${pid}" >> "$INDEX"
  echo "launched ${name} status=${st} log=${log}"
done < "$MANIFEST"
echo "ALL_LAUNCHED ${BATCH}"
