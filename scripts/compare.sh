#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
version=${1:?Supply runtime x.y.z}
[[ $version =~ ^(8|9|10|11)\.0\.[0-9]+$ ]] || exit 2
tfm="net${version%%.*}.0"
shift
dotnet --list-runtimes | grep -F "Microsoft.NETCore.App $version " >/dev/null || { echo "Missing runtime $version" >&2; exit 1; }
project="$PWD/src/HttpRetry.Runner"
mkdir -p results
cache="$PWD/results"
build_dir="$PWD"
# Select the .NET 11 SDK profile without changing the default .NET 10 build.
if [[ $tfm == net11.0 ]]; then build_dir="$PWD/scripts/net11"; fi
(cd "$build_dir" && dotnet build "$project" -c Release -p:ResearchFramework="$tfm" -p:UseAppHost=false -p:NuGetAudit=false -p:RestoreSources="$cache")
dotnet --fx-version "$version" "$project/bin/Release/$tfm/HttpRetry.Runner.dll" compare --runtime "$version" "$@"
