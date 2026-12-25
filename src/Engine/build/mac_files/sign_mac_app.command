#!/bin/bash
# Comes in the Apple Silicon zip built on Windows, next to the game's .app. On a Mac, extract that zip and double-click this file, which Finder
# runs in Terminal (or run it with bash from anywhere, since it finds the app next to itself)
# Apple Silicon Macs refuse to run unsigned native code, and Windows can't sign it. This restores the framework links a Windows build
# can't make, ad-hoc signs the app next to this script, verifies it, and zips it with the help guide folder, if any, as the upload ready "<exe name>_Mac_vX.Y.Z.zip"
# in the folder above. It's safe to run again on the same app
set -euo pipefail

script_dir="$(cd "$(dirname "$0")" && pwd)"
apps=("$script_dir"/*.app)
app="${apps[0]}"
if [ ${#apps[@]} -ne 1 ] || [ ! -d "$app/Contents/MacOS" ]; then
    echo "Expected one .app next to this script, in $script_dir" >&2
    exit 1
fi
# Filled in by build.ps1
output_zip="$(dirname "$script_dir")/__SIGNED_ZIP_NAME__.zip"
if [ -e "$output_zip" ]; then
    echo "Output already exists, remove it first: $output_zip" >&2
    exit 1
fi

# A framework is only a valid bundle with its standard links: Versions/Current -> A, and the binary and Resources at the top pointing into it
for framework in "$app"/Contents/MacOS/*.framework; do
    name="$(basename "$framework" .framework)"
    if [ ! -f "$framework/Versions/A/$name" ]; then
        echo "Unexpected framework layout, missing Versions/A/$name in $framework" >&2
        exit 1
    fi
    ln -sfn A "$framework/Versions/Current"
    ln -sfn "Versions/Current/$name" "$framework/$name"
    if [ -d "$framework/Versions/A/Resources" ]; then
        ln -sfn Versions/Current/Resources "$framework/Resources"
    fi
done

# The build adds a copy of vorbisenc under CSFML 2.6's typo'd name (see Royale2D.csproj). A link signs cleanly where an extra binary wouldn't
vorbisenc_dir="$app/Contents/MacOS/vorbisenc.framework/Versions/A"
if [ -f "$vorbisenc_dir/vorbisen" ] && [ ! -L "$vorbisenc_dir/vorbisen" ]; then
    ln -sf vorbisenc "$vorbisenc_dir/vorbisen"
fi

# Drop the downloaded-from-the-internet flag of this local copy, so it isn't carried into the zip
xattr -cr "$app"

codesign --force --deep --sign - "$app"
codesign --verify --deep --strict --verbose=2 "$app"

# Filled in by build.ps1
help_guide="$script_dir/__HELP_GUIDE_FOLDER_NAME__"

# ditto zips one folder, so stage the app and help guide (if the build included it) together and zip the staging folder's contents
staging="$(mktemp -d)"
trap 'rm -rf "$staging"' EXIT
ditto "$app" "$staging/$(basename "$app")"
if [ -d "$help_guide" ]; then
    ditto "$help_guide" "$staging/$(basename "$help_guide")"
fi
ditto -c -k "$staging" "$output_zip"
echo "Signed, ready to upload: $output_zip"
