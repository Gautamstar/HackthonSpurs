#!/bin/bash
# Private local readers or the database-only observation lane. Never start SPUR here.
set -u
lane=${1:-}
if [[ "$lane" != native && "$lane" != observations ]]; then
    echo "Expected a private worker lane." >&2
    exit 1
fi
export -n lane name

# Keep only settings needed by these lanes. Do not copy values onto argv or logs.
while IFS= read -r name; do
    case "$name" in
        PATH|HOME|LANG|LC_*|TZ|TMPDIR|DOTNET_*|ConnectionStrings__Documents|DATABASE_URL|DATABASE_URL_POOLED|PGPASSWORD)
            continue ;;
        Storage__Root|OriginalObjects__Enabled|OriginalObjects__Bucket|OriginalObjects__Region|OriginalObjects__Endpoint|OriginalObjects__AccessKey|OriginalObjects__SecretKey)
            [[ "$lane" == native ]] && continue ;;
    esac
    unset "$name"
done < <(compgen -e)

if [[ "$lane" == observations ]]; then
    Observations__Worker=true exec dotnet HackthonSpurs.Worker.dll
fi

# Both local processes share the same protected originals but claim distinct queues.
Observations__Disabled=true Workbook__Worker=true dotnet HackthonSpurs.Worker.dll &
workbook=$!
Pdf__Worker=true dotnet HackthonSpurs.Worker.dll &
pdf=$!

# Terminate and reap both child processes on shutdown or if either exits.
stop() {
    kill -TERM "$workbook" "$pdf" 2>/dev/null || true
    wait "$workbook" "$pdf" 2>/dev/null || true
}
trap 'stop; exit 0' TERM INT
wait -n "$workbook" "$pdf"
stop
exit 1
