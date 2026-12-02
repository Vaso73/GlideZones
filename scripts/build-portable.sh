#!/usr/bin/env bash
# SPDX-License-Identifier: GPL-3.0-or-later
set -euo pipefail

if [[ $# -lt 2 || $# -gt 3 || ! ${1:-} =~ ^[0-9]{1,5}(\.[0-9]{1,5}){3}$ || ! ${3:-preview} =~ ^(preview|release)$ ]]; then
    printf 'Usage: bash scripts/build-portable.sh <major.minor.year.date> <output-directory> [preview|release]\n' >&2
    exit 2
fi
version=$1
profile=${3:-preview}
defines=WINDOWGRID_PORTABLE
if [[ $profile == preview ]]; then defines+=,WINDOWGRID_PREVIEW; fi
mkdir -p -- "$2"
output=$(cd -- "$2" && pwd)
source_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)

sdk_version=10.0.404
sdk_directory=$(dotnet --list-sdks | awk -v version="$sdk_version" '
    $1 == version { sub(/^[^[]*\[/, ""); sub(/\]$/, ""); print }
')
if [[ -z "$sdk_directory" ]]; then
    printf '.NET SDK %s is required.\n' "$sdk_version" >&2
    exit 1
fi

scratch=$(mktemp -d)
trap 'rm -rf -- "$scratch"' EXIT
package=${WINDOWGRID_NET48_PACKAGE:-"$scratch/net48.nupkg"}
if [[ -z ${WINDOWGRID_NET48_PACKAGE:-} ]]; then
    curl -fsSL --retry 3 -o "$package" \
        'https://api.nuget.org/v3-flatcontainer/microsoft.netframework.referenceassemblies.net48/1.0.3/microsoft.netframework.referenceassemblies.net48.1.0.3.nupkg'
fi
expected=8a7e348538e7eb91351696911689f49e3d4f63f8bab517432bbe159b8b1104a2
actual=$(sha256sum -- "$package")
if [[ ${actual%% *} != "$expected" ]]; then
    printf 'Unexpected SHA-256 for the .NET Framework 4.8 reference package.\n' >&2
    exit 1
fi
unzip -q "$package" -d "$scratch/references"
refs="$scratch/references/build/.NETFramework/v4.8"
cat > "$scratch/PortableVersionInfo.cs" <<CS
[assembly: System.Reflection.AssemblyVersion("$version")]
[assembly: System.Reflection.AssemblyFileVersion("$version")]
[assembly: System.Reflection.AssemblyInformationalVersion("$version-portable-$profile")]
namespace WindowGrid { public static partial class AppInfo { public const string Version = "$version"; } }
CS

cd -- "$source_dir"
sources=()
for file in Quellcode/*.cs; do
    if [[ $file != Quellcode/VersionInfo.cs ]]; then
        sources+=("$file")
    fi
done
dotnet "$sdk_directory/$sdk_version/Roslyn/bincore/csc.dll" \
    /nologo /noconfig /nostdlib+ /langversion:5 /target:winexe /optimize+ /deterministic+ /codepage:65001 /warnaserror+ \
    "/out:$scratch/GlideZones-Portable.exe" /win32manifest:Quellcode/app.manifest /win32icon:Resources/GlideZones.ico \
    /resource:Resources/GlideZones.ico,GlideZones.ico \
    "/r:$refs/mscorlib.dll,$refs/System.dll,$refs/System.Core.dll,$refs/System.Drawing.dll,$refs/System.Windows.Forms.dll,$refs/System.Security.dll,$refs/System.IO.Compression.dll,$refs/System.Web.Extensions.dll" \
    "/define:$defines" \
    "${sources[@]}" "$scratch/PortableVersionInfo.cs"
cp -- "$scratch/GlideZones-Portable.exe" "$output/GlideZones-Portable.exe"
