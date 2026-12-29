#!/usr/bin/env bash
# Measures per-library line coverage and enforces thresholds.
# Usage: build/coverage.sh [--no-threshold] [extra dotnet test args, e.g. --filter ...]
# Uses the Microsoft Testing Platform coverage extension (coverlet.MTP); no VSTest runsettings.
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

dotnet test --project test/Bet.Extensions.UnitTest/Bet.Extensions.UnitTest.csproj \
  --no-build --results-directory TestResults/coverage \
  --coverlet --coverlet-output-format cobertura \
  --coverlet-include "[Bet.Extensions*]*" \
  --coverlet-exclude "[Bet.Extensions.UnitTest]*" --coverlet-exclude "[Bet.Hosting.Sample]*" \
  --coverlet-exclude-by-attribute GeneratedCodeAttribute --coverlet-exclude-by-attribute ExcludeFromCodeCoverageAttribute \
  ${args[@]+"${args[@]}"} || exit 2

file="$(python3 -I -c 'import glob,os,sys; fs=glob.glob(sys.argv[1]+"/**/coverage.cobertura*.xml",recursive=True); print(max(fs,key=os.path.getmtime) if fs else "")' TestResults/coverage)"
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

try:
    root = ET.parse(os.environ["COVERAGE_FILE"]).getroot()
    lines_by_pkg = {}
    for pkg in root.iter("package"):
        d = lines_by_pkg.setdefault(pkg.get("name"), {})
        for cls in pkg.iter("class"):
            fn = cls.get("filename")
            ls = cls.find("lines")
            if ls is None:
                continue
            for line in ls.findall("line"):
                key = (fn, int(line.get("number")))
                d[key] = max(d.get(key, 0), int(line.get("hits", "0")))
    stats = {n: (sum(1 for h in d.values() if h > 0), len(d)) for n, d in lines_by_pkg.items()}
except Exception as e:
    print(f"Failed to parse coverage file: {e}", file=sys.stderr)
    sys.exit(3)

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
