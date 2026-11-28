#!/bin/bash
# Both processes read the same private bucket, but claim disjoint database queues.
set -u
Workbook__Worker=false dotnet HackthonSpurs.Worker.dll &
ocr=$!
Workbook__Worker=true dotnet HackthonSpurs.Worker.dll &
workbook=$!
stop() {
    kill -TERM "$ocr" "$workbook" 2>/dev/null || true
    wait "$ocr" "$workbook" 2>/dev/null || true
}
trap 'stop; exit 0' TERM INT
wait -n "$ocr" "$workbook"
# Neither lane should exit on its own. Let Railway restart the entire pair.
stop
exit 1
