#!/usr/bin/env bash
# Two complete Bedroom / Gallery / Café journeys with the real project scenes and local Fusion runner.
set -eu
cd "$(dirname "$0")/.."
editor=${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/6000.3.23f1/Unity.app/Contents/MacOS/Unity}
mkdir -p Logs
run_dir=$(mktemp -d "$PWD/Logs/CT-exit-XXXXXXXX")
echo "Café route logs: $run_dir"
for answer in Follow Back; do
  echo "Checking Café exit: $answer"
  "$editor" -batchmode -projectPath "$PWD" -executeMethod VG_BedroomExitPlayCheck.RunBatch \
    -ctExit "$answer" -vgLog "$run_dir/$answer.txt" -logFile "$run_dir/$answer-editor.log"
  tail -n 1 "$run_dir/$answer.txt"
  grep -Eq '^RESULT: [1-9][0-9]* passed, 0 failed$' "$run_dir/$answer.txt"
done
