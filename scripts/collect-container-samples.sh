#!/usr/bin/env bash
set -euo pipefail

usage() {
  echo "Usage: bash scripts/collect-container-samples.sh <container-id-or-name> [duration-minutes] [interval-seconds] [output.csv]" >&2
}

if [[ $# -lt 1 || $# -gt 4 ]]; then
  usage
  exit 2
fi

container="$1"
duration_minutes="${2:-1440}"
interval_seconds="${3:-60}"
output="${4:-container-samples-$(date -u +%Y%m%dT%H%M%SZ).csv}"

if ! [[ "$duration_minutes" =~ ^[1-9][0-9]*$ ]] || ! [[ "$interval_seconds" =~ ^[1-9][0-9]*$ ]]; then
  echo "Duration and interval must be positive integers." >&2
  exit 2
fi
if ! command -v docker >/dev/null 2>&1; then
  echo "docker command not found." >&2
  exit 127
fi
if ! docker inspect "$container" >/dev/null 2>&1; then
  echo "Container not found or not accessible: $container" >&2
  exit 1
fi

printf 'timestamp_utc,container,cpu_percent,memory_usage,memory_percent,network_io,block_io,pids\n' > "$output"
echo "Sampling $container every $interval_seconds seconds for $duration_minutes minutes."
echo "CSV: $output"

start_seconds=$SECONDS
duration_seconds=$((duration_minutes * 60))
while (( SECONDS - start_seconds < duration_seconds )); do
  timestamp="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  stats="$(docker stats --no-stream --format '{{.Name}}|{{.CPUPerc}}|{{.MemUsage}}|{{.MemPerc}}|{{.NetIO}}|{{.BlockIO}}|{{.PIDs}}' "$container")"
  IFS='|' read -r name cpu memory memory_percent network block_io pids <<< "$stats"
  if [[ -z "${name:-}" ]]; then
    echo "No stats returned; container may have stopped." >&2
    exit 1
  fi
  printf '%s,"%s","%s","%s","%s","%s","%s","%s"\n' \
    "$timestamp" "$name" "$cpu" "$memory" "$memory_percent" "$network" "$block_io" "$pids" >> "$output"
  sleep "$interval_seconds"
done

echo "Sampling complete: $output"
