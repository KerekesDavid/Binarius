#!/usr/bin/env bash
# Builds the command line Binarius (Binarius.Cli) for Linux. Needs the .NET 10 SDK and the dependency repositories
# (CoreExtensions, Darius, Endscript, Footman) cloned next to this one; see Readme.md.
#
#   ./build-linux.sh [output folder]     (default: Binarius.Cli/bin/publish)
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
out="${1:-$here/Binarius.Cli/bin/publish}"

dotnet publish "$here/Binarius.Cli/Binarius.Cli.csproj" -c Release -o "$out" --nologo
mkdir -p "$out/userkeys"

echo
echo "Built to $out. Run it with:"
echo "  \"$out/Binarius.Cli\" modder <launcher.end> <script.end>"
