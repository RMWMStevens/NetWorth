"""Reports the start times the app recorded and flags the starts over the 2 second target.

Usage: python scripts/report-start-times.py [path of start-times.txt]
Without an argument it reads %LOCALAPPDATA%/NetWorth/data/start-times.txt.
Prints the number of starts, the median and the slowest, one line per start over the target,
and exits 1 when any start is over it.
"""

import os
import pathlib
import statistics
import sys

TARGET_MS = 2000


def main() -> int:
    if len(sys.argv) > 1:
        path = pathlib.Path(sys.argv[1])
    else:
        local = os.environ.get("LOCALAPPDATA")
        if not local:
            print("LOCALAPPDATA is not set; pass the path of start-times.txt as the argument.")
            return 2
        path = pathlib.Path(local) / "NetWorth" / "data" / "start-times.txt"

    if not path.exists():
        print(f"no start times yet: {path}")
        return 0

    starts = []
    for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), start=1):
        stamp, separator, ms = line.partition(" ")
        if not separator or not ms.isdigit():
            print(f"line {number} is not a start time: {line!r}")
            return 2
        starts.append((stamp, int(ms)))

    if not starts:
        print(f"no start times yet: {path}")
        return 0

    values = [ms for _, ms in starts]
    count = len(values)
    print(f"{count} start{'s' if count != 1 else ''}, median {statistics.median(values):.0f} ms, slowest {max(values)} ms")
    over = [(stamp, ms) for stamp, ms in starts if ms > TARGET_MS]
    for stamp, ms in over:
        print(f"over {TARGET_MS} ms: {stamp} ({ms} ms)")
    return 1 if over else 0


if __name__ == "__main__":
    sys.exit(main())
