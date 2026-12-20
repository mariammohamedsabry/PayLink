#!/usr/bin/env python3
"""Reads the Cobertura report written by `dotnet test` and fails if line coverage is below a threshold.

Usage: python3 scripts/check-coverage.py <results-dir> [threshold-percent]
Also writes a small table to the GitHub job summary when GITHUB_STEP_SUMMARY is set.
"""
import glob
import os
import sys
import xml.etree.ElementTree as ET

results_dir = sys.argv[1] if len(sys.argv) > 1 else "TestResults"
threshold = float(sys.argv[2]) if len(sys.argv) > 2 else 70.0

files = glob.glob(os.path.join(results_dir, "**", "coverage.cobertura.xml"), recursive=True)
if not files:
    print(f"No coverage.cobertura.xml found under {results_dir}")
    sys.exit(2)

covered = valid = 0
rows = []
for path in files:
    root = ET.parse(path).getroot()
    for package in root.iter("package"):
        pkg_valid = pkg_covered = 0
        for cls in package.iter("class"):
            for line in cls.iter("line"):
                pkg_valid += 1
                if int(line.get("hits", "0")) > 0:
                    pkg_covered += 1
        rows.append((package.get("name"), pkg_covered, pkg_valid))
        covered += pkg_covered
        valid += pkg_valid

percent = 100.0 * covered / valid if valid else 0.0
ok = percent >= threshold

lines_out = [f"Line coverage on domain logic: {percent:.1f}% ({covered}/{valid} lines), threshold {threshold:.0f}%"]
for name, c, v in sorted(rows):
    lines_out.append(f"  {name}: {100.0 * c / v if v else 0:.1f}% ({c}/{v})")
print("\n".join(lines_out))

summary = os.environ.get("GITHUB_STEP_SUMMARY")
if summary:
    with open(summary, "a", encoding="utf-8") as f:
        f.write(f"### Coverage (domain logic)\n\n**{percent:.1f}%** line coverage, threshold {threshold:.0f}% - {'PASS' if ok else 'FAIL'}\n\n")
        f.write("| Project | Covered | Total | Line coverage |\n|---|---:|---:|---:|\n")
        for name, c, v in sorted(rows):
            f.write(f"| {name} | {c} | {v} | {100.0 * c / v if v else 0:.1f}% |\n")

sys.exit(0 if ok else 1)
