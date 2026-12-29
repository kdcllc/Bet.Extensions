#!/usr/bin/env bash
# Measures per-library line coverage and enforces thresholds.
# Usage: build/coverage.sh [--no-threshold] [extra dotnet test args, e.g. --filter ...]
# Env: COVERAGE_TOTAL_MIN (default 70), COVERAGE_PACKAGE_MIN (default 50)
# Exit: 0 pass, 1 threshold failure, 2 build/test failure, 3 no coverage file
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."

enforce=1
args=()
for a in "$@"; do
  if [ "$a" = "--no-threshold" ]; then enforce=0; else args+=("$a"); fi
done

rm -rf TestResults/coverage

dotnet build Bet.Extensions.sln || exit 2

DOTNET_ROLL_FORWARD=Major dotnet test test/Bet.Extensions.UnitTest/Bet.Extensions.UnitTest.csproj \
  --no-build --settings test/coverage.runsettings --collect:"XPlat Code Coverage" \
  --results-directory TestResults/coverage ${args[@]+"${args[@]}"} || exit 2

file="$(find TestResults/coverage -name coverage.cobertura.xml -printf '%T@ %p\n' 2>/dev/null | sort -n | tail -1 | cut -d' ' -f2-)"
if [ -z "$file" ]; then
  echo "No coverage file found" >&2
  exit 3
fi

COVERAGE_FILE="$file" ENFORCE="$enforce" \
COVERAGE_TOTAL_MIN="${COVERAGE_TOTAL_MIN:-70}" COVERAGE_PACKAGE_MIN="${COVERAGE_PACKAGE_MIN:-50}" \
python3 -I - <<'PY'
import os, sys
import xml.etree.ElementTree as ET

expected = """Bet.Extensions Bet.Extensions.Options Bet.Extensions.Logging Bet.Extensions.Hosting
Bet.Extensions.DataProtection Bet.Extensions.HealthChecks Bet.Extensions.HealthChecks.AzureStorage
Bet.Extensions.HealthChecks.ML Bet.Extensions.AzureVault Bet.Extensions.AzureAppConfiguration
Bet.Extensions.AzureStorage Bet.Extensions.ML Bet.Extensions.ML.Spam Bet.Extensions.ML.Sentiment
Bet.Extensions.ML.Azure Bet.Extensions.LetsEncrypt Bet.Extensions.Testing""".split()

root = ET.parse(os.environ["COVERAGE_FILE"]).getroot()
stats = {}
for pkg in root.iter("package"):
    name = pkg.get("name")
    valid = covered = 0
    for line in pkg.iter("line"):
        valid += 1
        if int(line.get("hits", "0")) > 0:
            covered += 1
    c, v = stats.get(name, (0, 0))
    stats[name] = (c + covered, v + valid)

def pct(c, v):
    return 100.0 * c / v if v else 0.0

names = sorted(set(stats) | set(expected))
tc = tv = 0
failures = []
pmin = float(os.environ["COVERAGE_PACKAGE_MIN"])
tmin = float(os.environ["COVERAGE_TOTAL_MIN"])
for n in names:
    c, v = stats.get(n, (0, 0))
    if n in stats:
        tc += c
        tv += v
        print(f"{n}: {c}/{v} = {pct(c, v):.1f}%")
    elif n in expected:
        print(f"{n}: 0/0 = 0.0%")
    if n in expected and pct(c, v) < pmin:
        failures.append(f"FAIL: {n} {pct(c, v):.1f}% < {pmin:g}%")
print(f"TOTAL: {tc}/{tv} = {pct(tc, tv):.1f}%")
if pct(tc, tv) < tmin:
    failures.append(f"FAIL: TOTAL {pct(tc, tv):.1f}% < {tmin:g}%")
if os.environ["ENFORCE"] == "1" and failures:
    print("\n".join(failures))
    sys.exit(1)
PY
