#!/bin/sh
# A Lite room has 6.25 ms of CPU time per 100 ms in our local tests.
# Spread over many cores, concurrent jobs can spend that budget in one burst
# and stall the socket writers until the next period. Start Unity and all
# its workers on one of the CPUs the runtime has already granted us.
set -eu
first=
while read -r key list rest; do
  [ "$key" = Cpus_allowed_list: ] || continue
  first=${list%%[-,]*}
  break
done < /proc/self/status
case "$first" in ''|*[!0-9]*) exit 1 ;; esac
if [ "$first" = "$list" ]; then
  exec "$@"
fi
exec /usr/bin/taskset --cpu-list "$first" "$@"
