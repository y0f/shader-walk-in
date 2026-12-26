#!/bin/sh
# check.sh <set> [id ...]: convert one set to HLSL and compare every result with its original. With ids it also writes out/<set>/hlsl/shots/<id>.png:
# the original on SwiftShader, the original on WARP, the conversion, and the conversion with its wrong pixels in red. JOBS sets how many run at once. MODE=settings checks that the settings change nothing at their own values.
# The exit code is 1 when a result is wrong, in a set of language tests also when one is refused or its original fails.
cd "$(dirname "$0")" || exit 1
[ -n "$1" ] || { echo "usage: sh check.sh <set> [id ...]" >&2; exit 2; }
for p in src/Cli src/Check; do
  log=$(dotnet build $p -c Release -v q --nologo 2>&1) || { echo "$log" | grep error | sort -u | head >&2; exit 1; }
done
node prototype/reference.mjs "$@" || exit 1
dotnet src/Cli/bin/Release/net9.0/walkin.dll ${MODE:-hlsl} "corpus/$1" "out/$1/hlsl" > "out/$1/hlsl/convert.log" || exit 1
src/Check/bin/Release/net9.0/check.exe "$@"
