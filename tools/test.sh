#!/bin/sh
# Reproducible regression checks without installing .NET on the host.
set -eu
ROOT=$(CDPATH= cd -- "$(dirname "$0")/.." && pwd)
mkdir -p "$ROOT/tests/RegressionTests/bin"
CHECK_DIR=$(mktemp -d "$ROOT/tests/RegressionTests/bin/check.XXXXXX")
trap 'rm -rf "$CHECK_DIR"' EXIT HUP INT TERM
docker run --rm -v "$ROOT":/src:ro -v "$CHECK_DIR":/work \
  -e DOTNET_CLI_TELEMETRY_OPTOUT=1 mcr.microsoft.com/dotnet/sdk:10.0 \
  dotnet build /src/tests/RegressionTests/RegressionTests.csproj -c Release \
  -p:BaseIntermediateOutputPath=/work/obj/ -o /work/bin -nologo -v:q
# An unprivileged process is necessary to exercise unreadable files reliably.
docker run --rm --network=none --user 65534:65534 \
  -v "$CHECK_DIR/bin":/tests:ro mcr.microsoft.com/dotnet/sdk:10.0 \
  dotnet /tests/RegressionTests.dll
