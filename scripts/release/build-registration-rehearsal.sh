#!/usr/bin/env bash
set -euo pipefail
dotnet tool install --tool-path "$RUNNER_TEMP/ligacup-tools" dotnet-ef --version 10.0.12
dotnet restore LigaCup.API
"$RUNNER_TEMP/ligacup-tools/dotnet-ef" migrations bundle --self-contained --target-runtime linux-x64 \
  --project LigaCup.Infrastructure --startup-project LigaCup.API --context MySqlLigaCupContext \
  --output "$RUNNER_TEMP/ligacup-registration-migrate"
