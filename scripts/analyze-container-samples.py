#!/usr/bin/env python3
"""Summarize Docker stats CSV produced by collect-container-samples.sh."""

from __future__ import annotations

import argparse
import csv
import math
import re
import sys
from pathlib import Path
from statistics import mean

REQUIRED_COLUMNS = {
    "timestamp_utc", "container", "cpu_percent", "memory_usage",
    "memory_percent", "network_io", "block_io", "pids",
}
SIZE_UNITS = {
    "B": 1,
    "kB": 1000,
    "KB": 1000,
    "MB": 1000**2,
    "GB": 1000**3,
    "TB": 1000**4,
    "KiB": 1024,
    "MiB": 1024**2,
    "GiB": 1024**3,
    "TiB": 1024**4,
}


def parse_size(value: str) -> int:
    """Parse a Docker human-readable byte quantity into bytes."""
    match = re.fullmatch(r"\s*([0-9]+(?:\.[0-9]+)?)\s*([A-Za-z]+)\s*", value)
    if not match:
        raise ValueError(f"invalid byte quantity: {value!r}")
    number, unit = match.groups()
    if unit not in SIZE_UNITS:
        raise ValueError(f"unsupported byte unit: {unit!r}")
    return int(float(number) * SIZE_UNITS[unit])


def parse_pair(value: str) -> tuple[int, int]:
    parts = value.split("/")
    if len(parts) != 2:
        raise ValueError(f"expected RX / TX pair, got: {value!r}")
    return parse_size(parts[0]), parse_size(parts[1])


def percentile(values: list[float], percentile_value: float) -> float:
    if not values:
        raise ValueError("cannot calculate percentile of empty data")
    ordered = sorted(values)
    rank = max(1, math.ceil(percentile_value / 100 * len(ordered)))
    return ordered[rank - 1]


def format_bytes(value: int) -> str:
    amount = float(value)
    for unit in ("B", "KiB", "MiB", "GiB", "TiB"):
        if amount < 1024 or unit == "TiB":
            return f"{amount:.2f} {unit}"
        amount /= 1024
    raise AssertionError("unreachable")


def analyze(path: Path, accounts: int | None) -> str:
    with path.open(newline="", encoding="utf-8") as handle:
        reader = csv.DictReader(handle)
        missing = REQUIRED_COLUMNS - set(reader.fieldnames or [])
        if missing:
            raise ValueError(f"CSV is missing columns: {', '.join(sorted(missing))}")
        rows = list(reader)

    if not rows:
        raise ValueError("CSV contains no samples")

    cpu = [float(row["cpu_percent"].strip().rstrip("%")) for row in rows]
    memory = [parse_size(row["memory_usage"].split("/", 1)[0]) for row in rows]
    memory_percent = [float(row["memory_percent"].strip().rstrip("%")) for row in rows]
    pids = [int(row["pids"]) for row in rows]
    network = [parse_pair(row["network_io"]) for row in rows]
    containers = sorted({row["container"] for row in rows})
    first = rows[0]["timestamp_utc"]
    last = rows[-1]["timestamp_utc"]

    lines = [
        "# Cloud SLBot container soak-test summary",
        "",
        f"- Samples: {len(rows)}",
        f"- Container(s): {', '.join(containers)}",
        f"- First sample (UTC): {first}",
        f"- Last sample (UTC): {last}",
    ]
    if accounts is not None:
        if accounts < 1:
            raise ValueError("accounts must be at least 1")
        lines.append(f"- Configured accounts on this shard: {accounts}")
        lines.append(f"- Peak resident memory per configured account: {format_bytes(max(memory) // accounts)}")
    lines.extend([
        "",
        "| Metric | Average | P95 | Maximum |",
        "|---|---:|---:|---:|",
        f"| CPU | {mean(cpu):.2f}% | {percentile(cpu, 95):.2f}% | {max(cpu):.2f}% |",
        f"| Memory used | — | — | {format_bytes(max(memory))} ({max(memory_percent):.2f}% of limit) |",
        f"| PIDs | {mean(pids):.1f} | {percentile([float(v) for v in pids], 95):.0f} | {max(pids)} |",
        "",
        f"- Maximum cumulative network RX: {format_bytes(max(pair[0] for pair in network))}",
        f"- Maximum cumulative network TX: {format_bytes(max(pair[1] for pair in network))}",
        "",
        "## Interpretation notes",
        "",
        "- Docker CPU percentage can exceed 100% when multiple CPU cores are used.",
        "- Network and block I/O values are cumulative container counters, not per-interval rates.",
        "- Per-account memory is a rough division of container memory by configured accounts; it is not an isolated per-session measurement.",
        "- Compare only runs with the same host class, image version, account count, shard layout, and sampling interval.",
        "- This report does not establish grid-side stability, successful logins, reconnect quality, or policy compliance; correlate it with sanitized runtime logs.",
        "",
    ])
    return "\n".join(lines)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("csv_file", type=Path)
    parser.add_argument("--accounts", type=int, help="number of configured accounts in this container/shard")
    parser.add_argument("--output", type=Path, help="write Markdown report to this path instead of stdout")
    args = parser.parse_args()
    try:
        report = analyze(args.csv_file, args.accounts)
    except (OSError, ValueError, csv.Error) as error:
        print(f"error: {error}", file=sys.stderr)
        return 2
    if args.output:
        args.output.write_text(report, encoding="utf-8")
        print(f"Wrote report: {args.output}")
    else:
        print(report)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
