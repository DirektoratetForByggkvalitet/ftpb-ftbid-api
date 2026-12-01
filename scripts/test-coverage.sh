#!/bin/sh
set -eu

suite=${1:-unit}
if [ "$#" -gt 1 ] || { [ "$suite" != unit ] && [ "$suite" != all ]; }; then
    printf 'Bruk: %s [unit|all]\n' "$0" >&2
    exit 2
fi

cd "$(dirname "$0")/.."
dotnet tool restore

mkdir -p artifacts/coverage
run_dir=$(mktemp -d "artifacts/coverage/$suite.XXXXXX")

set -- --collect 'XPlat Code Coverage' --settings .config/coverage.runsettings --results-directory "$run_dir/results"
if [ "$suite" = unit ]; then
    set -- "$@" --filter 'FullyQualifiedName~Ftpb.Ftbid.Tests.Unit'
fi
dotnet test ftpb-ftbid-api.sln "$@"

dotnet tool run reportgenerator \
    "-reports:$run_dir/results/**/coverage.cobertura.xml" \
    "-targetdir:$run_dir/html" \
    -reporttypes:Html

printf '\nÅpne rapporten: %s/%s/html/index.html\n' "$PWD" "$run_dir"
