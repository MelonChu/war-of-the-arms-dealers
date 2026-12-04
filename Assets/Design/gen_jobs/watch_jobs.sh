#!/bin/bash
# Watch all jobs from an index file in parallel; print per-job exit codes.
# Usage: watch_jobs.sh <index.tsv>
set -u
INDEX="$1"
PLUGIN_ROOT="C:/Users/user/AppData/Roaming/kimi-desktop/daimon-share/daimon/runtime/kimi-code/home/plugins/managed/image_generation"
PYTHONW="C:\\Users\\user\\AppData\\Roaming\\kimi-desktop\\daimon-bundle\\runtime\\python\\cpython-3.12\\pythonw.exe"
BASE="/d/UnityGames/WarOfTheArmsDealers/Assets/Design/gen_jobs"
pids=()
names=()
while IFS='|' read -r name st log pidfile; do
  [ -z "${name// }" ] && continue
  if [ -z "${log// }" ] || [ -z "${pidfile// }" ]; then
    echo "SKIP ${name} (no log/pid, launch status=${st})"
    continue
  fi
  wr="$BASE/reports/watch_${name}.txt"
  "$PYTHONW" -u "$PLUGIN_ROOT/scripts/image_generation_watch.py" \
    --log-file "$log" --pid-file "$pidfile" \
    --interval-seconds 15 > "$wr" 2>&1 &
  pids+=($!)
  names+=("$name")
done < "$INDEX"
rc=0
for i in "${!pids[@]}"; do
  if wait "${pids[$i]}"; then
    echo "OK ${names[$i]}"
  else
    echo "FAIL ${names[$i]}"
    rc=1
  fi
done
echo "WATCH_DONE rc=${rc}"
exit $rc
