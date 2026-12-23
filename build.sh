#!/usr/bin/env bash
# Tests, compiles and packages the module. Needs the .NET SDK 8 or later and Python 3 with PyYAML. Works on Linux, macOS and Windows (Git Bash).
set -euo pipefail
cd "$(dirname "$0")"
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
dotnet test tests/BlueBillywig.Sitecore.Core.Tests -c Release
dotnet build src/BlueBillywig.Sitecore -c Release "$@"
python3 build/package.py src/BlueBillywig.Sitecore/bin/Release "$version" "artifacts/BlueBillywig.Sitecore-$version.zip"
