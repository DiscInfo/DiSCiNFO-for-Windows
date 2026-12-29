#!/usr/bin/env python3
"""Check real DVD/BD reports against recorded measurements; media stays external."""
import argparse
import json
import os
from pathlib import Path
import subprocess
import sys


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--discinfo", required=True, type=Path)
    parser.add_argument("--cases", type=Path, default=Path(__file__).with_name("real-disc-cases.json"))
    parser.add_argument("--require-all", action="store_true", help="Fail if any disc path is not configured")
    args = parser.parse_args()
    cases = json.loads(args.cases.read_text(encoding="utf-8"))
    passed = failed = skipped = 0
    for case in cases:
        path = os.environ.get(case["path_env"])
        if not path:
            print(f"SKIP {case['name']}: set {case['path_env']}")
            skipped += 1
            continue
        try:
            run = subprocess.run(
                [str(args.discinfo.resolve()), path, "--playlist", case["playlist"]],
                capture_output=True, text=True, timeout=300, check=False,
            )
            if run.returncode != 0 or run.stderr or "WARNING:" in run.stdout:
                raise ValueError(f"Scan failed: exit {run.returncode}; {run.stderr.strip()}")
            sections = run.stdout.split("QUICK SUMMARY:")
            if len(sections) != 2:
                raise ValueError("Expected exactly one quick summary")
            actual = {}
            for line in sections[1].splitlines():
                if ":" in line:
                    key, value = line.split(":", 1)
                    if key.strip() != "Disc Label":
                        actual.setdefault(key.strip(), []).append(value.strip())
            expected = case["summary"]
            if actual != expected:
                differences = {key: {"expected": expected.get(key), "actual": actual.get(key)}
                               for key in expected.keys() | actual.keys()
                               if expected.get(key) != actual.get(key)}
                raise ValueError(json.dumps(differences, ensure_ascii=False))
            print(f"PASS {case['name']}")
            passed += 1
        except (OSError, ValueError, subprocess.TimeoutExpired) as error:
            print(f"FAIL {case['name']}: {error}")
            failed += 1
    print(f"Passed: {passed}; failed: {failed}; skipped: {skipped}")
    return 1 if failed or passed == 0 or (args.require_all and skipped) else 0


if __name__ == "__main__":
    sys.exit(main())
