# Building

This page explains how to build, test and package RVZStudio from source.

## Prerequisites

- [.NET 11.0 SDK](https://dotnet.microsoft.com/download/dotnet/11.0)
- Git
- Optional: Visual Studio 2022+, JetBrains Rider or Visual Studio Code with the C# extension

The repository pins the SDK through `global.json` (`11.0.100`, rolling forward to the latest major).

## Clone and build

```bash
git clone https://github.com/purelogiccode/RVZStudio.git
cd RVZStudio
dotnet build RVZStudio.sln -c Release
```

The solution contains two projects:

| Project | Description |
|---------|-------------|
| `RVZStudio` | The Avalonia desktop application. |
| `RVZStudio.Tests` | xUnit test suite for models and services. |

## Run

```bash
dotnet run --project RVZStudio/RVZStudio.csproj
```

The optional fallback executables (`DolphinTool*`, `7za*`) are copied automatically to the output
directory by the build; `7za` binaries live in `tools/<rid>/` and only the one matching the target
runtime (or the host OS for RID-less builds) is copied. The application runs without them using the
built-in RVZSharp engine.

## Test

```bash
dotnet test RVZStudio.sln
```

Or run the test project directly with a detailed logger:

```bash
dotnet test RVZStudio.Tests/RVZStudio.Tests.csproj --logger "console;verbosity=normal"
```

The test suite is platform-aware and runs on Windows, Linux and macOS.

## Publishing

The release pipeline builds framework-dependent, single-file bundles and native packages:

| Platform | Architecture | Artifacts |
|----------|--------------|-----------|
| Windows | x64, ARM64 | `release_<version>_win-<arch>.zip`, `RVZStudio_<version>_win-<arch>_Setup.exe` |
| Linux | x64, ARM64 | `RVZStudio_<version>_linux-<arch>.deb`, `.rpm`, `.AppImage`, `.tar.gz` |
| macOS | Apple Silicon | `RVZStudio_<version>_osx-arm64.dmg` |

All artifacts are written to `RVZStudio/bin/Release/`. The staging tree is `publish/<rid>/` and
contains the single application binary, the helper executables (kept outside the single-file
bundle so they can be launched as child processes), `LICENSE.txt`, `LICENSE-7zip.txt`, `ReadMe.md`
and `WhatsNew.md`. The .NET 11 runtime must be installed on the target machine; the packaging
scripts currently produce framework-dependent builds.

### Windows

Prerequisites: Inno Setup 6 (`ISCC.exe`) for the installer.

```powershell
./publish.ps1 -Rids win-x64,win-arm64
./packaging/windows/package.ps1 -Rid win-x64
./packaging/windows/package.ps1 -Rid win-arm64
```

`publish.ps1` creates the portable `release_<version>_<rid>.zip` bundles. The packaging script
creates per-user Setup installers with Start Menu and optional desktop shortcuts. Pass
`-SelfContained` to `publish.ps1` to embed the .NET runtime in the Windows ZIP (the Setup script
packages whatever is in `publish/<rid>`).

Useful `publish.ps1` switches:

| Switch | Effect |
|--------|--------|
| `-Rids win-x64,win-arm64` | Publish only the listed runtime identifiers. |
| `-Configuration Debug` | Publish a debug build. |
| `-SelfContained` | Embed the .NET runtime (larger bundles, no runtime required). |
| `-OutputPath <dir>` | Write the bundles somewhere other than `RVZStudio/bin/Release`. |
| `-NoZip` | Skip ZIP creation (staging output in `publish/<rid>` only). |

### Linux

Prerequisites: `dpkg-deb`, `rpmbuild` and `curl`. On Ubuntu/Debian, install `rpm` for `rpmbuild`.

```bash
bash packaging/linux/build.sh linux-x64
bash packaging/linux/build.sh linux-arm64
```

The script publishes the application, then creates the `.tar.gz`, `.deb`, `.rpm` and `.AppImage`
artifacts. The `.deb`/`.rpm` packages install under `/opt/rvzstudio`, add a `rvzstudio` command and
a desktop entry. The AppImage is built with `appimagetool` 1.9.1 and does not bundle the .NET
runtime.

### macOS Apple Silicon

Prerequisites: Xcode command line tools (`sips`, `iconutil`, `hdiutil`, `codesign`).

```bash
bash packaging/macos/build.sh osx-arm64
```

The script creates a `RVZStudio.app` bundle, generates the `.icns`, applies an ad-hoc signature,
and produces a compressed DMG with an Applications shortcut.

### Manual publish

```bash
dotnet publish RVZStudio/RVZStudio.csproj \
    -c Release \
    -r linux-x64 \
    --self-contained false \
    -p:PublishSingleFile=true \
    -p:IncludeNativeLibrariesForSelfExtract=true
```

Supported runtime identifiers: `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64`,
`osx-arm64`. Release artifacts are produced for `win-x64`, `win-arm64`, `linux-x64`,
`linux-arm64` and `osx-arm64`; Intel macOS can still be built from source.

## Continuous integration

Three GitHub Actions workflows live in `.github/workflows`:

### `ci.yml` — build and test

Runs on every push to `master`/`main`, on pull requests, and manually.

1. **Build & Test** matrix on `windows-latest`, `ubuntu-latest` and `macos-latest`:
   restore, `dotnet build -c Release`, `dotnet test`, and upload of the TRX test results.
2. **Linux package smoke tests** on `ubuntu-24.04` (`linux-x64`) and `ubuntu-24.04-arm`
   (`linux-arm64`) build the `.deb`, `.rpm`, `.AppImage` and `.tar.gz`.
3. **Windows Setup smoke tests** build the ZIP and Inno Setup installer for `win-x64` and
   `win-arm64`.

### `release.yml` — publish and release

Triggered by pushing a tag that starts with `v` (for example `v2.8.0`) or manually from the
Actions tab. A manual run builds and uploads the artifacts without creating a release.

1. A five-entry matrix builds `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64` and
   `osx-arm64` on matching runners:
   - Windows: portable ZIP and `*_Setup.exe`;
   - Linux: `.deb`, `.rpm`, `.AppImage` and `.tar.gz`;
   - macOS: Apple Silicon `.dmg`.
2. A final job downloads all artifacts, writes `SHA256SUMS.txt` for every package and creates a
   GitHub Release with the matching `## Version <tag>` section from `docs/WhatsNew.md` and every
   package plus the checksum file attached. The release job only runs for tag builds; the
   automatic updater verifies downloaded packages against this checksum file.
3. After the release is created, the `docs.yml` workflow is called to publish the documentation
   site and the wiki.

### `docs.yml` — publish the documentation

Publishes the `docs/` folder to GitHub Pages and mirrors it into the repository wiki. It runs
manually from the Actions tab, when called by the Release workflow, and automatically on every
push to `master`/`main` that changes `docs/`, the screenshots, `LICENSE.txt` or the workflow
itself.

Prerequisites, configured once in the repository settings:

| Requirement | Where |
|-------------|-------|
| Pages enabled with **Source: GitHub Actions** | Settings → Pages |
| Wiki enabled and at least one page created (the wiki git repository only exists after that) | Settings → Features → Wikis |
| `WIKI_TOKEN` secret — a classic PAT with the `repo` scope (recommended; the default `GITHUB_TOKEN` may not be allowed to push to wikis) | Settings → Secrets and variables → Actions |

The Pages job builds the docs with Jekyll (`docs/_config.yml` enables the relative-link and
README-index plugins) and deploys the generated site; its side menu lives in
`docs/_layouts/default.html`. The wiki job copies `docs/*.md` into the wiki repository, maps
`README.md` to `Home`, rewrites relative links to wiki page names and uses the checked-in
`docs/_Sidebar.md` as the wiki side menu (a default sidebar is created if the file is ever
missing).

### Cutting a release

1. Update `AssemblyVersion`/`FileVersion` in `RVZStudio/RVZStudio.csproj` and
   `RVZStudio.Tests/RVZStudio.Tests.csproj`.
2. Commit the version bump.
3. Tag and push:

   ```bash
   git tag v2.8.0
   git push origin v2.8.0
   ```

4. The Release workflow builds and attaches the Windows ZIP + Setup, Linux `.deb`/`.rpm`/
   `.AppImage`/`.tar.gz`, the macOS DMG and `SHA256SUMS.txt`, then publishes the documentation to
   GitHub Pages and the wiki. Future clients can update automatically from releases that include
   the checksum file.

## Versioning

The application version is read from the assembly and compared against GitHub release tags
(`v1.2.3` style) by `UpdateService`. The publish script reads `FileVersion` from the project file
to name the archives.

## Related pages

- [Architecture](architecture.md) — how the code is organized.
- [Contributing](contributing.md) — development workflow and conventions.
