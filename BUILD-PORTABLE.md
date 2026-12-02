# Build GlideZones Portable

Use .NET SDK 10.0.404 with Bash, `curl`, `unzip` and `sha256sum`. From the extracted source directory run:

```bash
bash scripts/build-portable.sh 0.6.2026.1202 ./Bin/portable release
```

The output is `Bin/portable/GlideZones-Portable.exe`. Use the four-part version from the release tag when rebuilding a release. The script verifies the checksum of the .NET Framework 4.8 reference assembly package. To build offline, set `WINDOWGRID_NET48_PACKAGE` to a local copy of version 1.0.3 of that NuGet package.

Both profiles keep settings in `GlideZones-Portable` alongside the executable. The `release` profile supports startup with Windows and in-app updates. Use `preview` for a test build with startup and update checks disabled. Both profiles link to GitHub Releases for manual updates. The legal notices and [GPL license](LICENSE) apply to the build and its corresponding source.

To package a release from the current Git commit, install Git and `zip` in addition to the build tools and run:

```bash
bash scripts/package-portable.sh 0.6.2026.1202 ./Bin/release
(cd ./Bin/release && sha256sum -c SHA256SUMS.txt)
```

The packaging script builds the EXE from the exported source archive and writes the portable ZIP, source ZIP and `SHA256SUMS.txt`. Attach all three files to the release at the matching tag.

Run `python3 scripts/render-icon.py` to regenerate the app icon from its source.
