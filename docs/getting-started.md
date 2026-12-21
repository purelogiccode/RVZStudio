# Getting Started

This page covers everything you need to install RVZStudio and convert your first disc image.

## System requirements

| Component | Requirement |
|-----------|-------------|
| Operating system | Windows 10 or later, a modern 64-bit Linux distribution, or macOS 11 or later on Apple Silicon |
| Architecture | Windows/Linux: x64 or ARM64; macOS: Apple Silicon (ARM64) |
| Runtime | [.NET 11.0 Runtime](https://dotnet.microsoft.com/download/dotnet/11.0) — required for the release builds (framework-dependent single-file) |
| Helper tools | Optional: `7za` (archive fallback, all platforms) and `DolphinTool` (fallback engine, Windows releases) |

> RVZStudio's primary engine is the built-in **RVZSharp** library (pure managed code). **DolphinTool**
> from the [Dolphin Emulator project](https://dolphin-emu.org/) is used as a fallback
> conversion/verification engine when available, and **7za** (7-Zip) is the fallback archive
> extractor. `7za` ships with every release package; `DolphinTool` ships with the Windows packages
> and can be added manually on Linux/macOS.

### Helper executable names

RVZStudio locates the helper tools next to the application binary. The expected file names are:

| Platform | x64 | ARM64 |
|----------|-----|-------|
| Windows | `DolphinTool.exe`, `7za.exe` | `DolphinTool_arm64.exe`, `7za_arm64.exe` |
| Linux / macOS | `7za` (optional `DolphinTool`) | `7za_arm64` (optional `DolphinTool_arm64`) |

## Installation

Download the package for your platform from the
[Releases page](https://github.com/purelogiccode/RVZStudio/releases). The latest version is
**2.8.0**:

| Platform | Architecture | Packages |
|----------|--------------|----------|
| Windows | x64, ARM64 | `release_<version>_win-<arch>.zip`, `RVZStudio_<version>_win-<arch>_Setup.exe` |
| Linux | x64, ARM64 | `RVZStudio_<version>_linux-<arch>.deb`, `.rpm`, `.AppImage`, `.tar.gz` |
| macOS | Apple Silicon | `RVZStudio_<version>_osx-arm64.dmg` |

Every package is a framework-dependent single-file build: install the
[.NET 11.0 Runtime](https://dotnet.microsoft.com/download/dotnet/11.0) once. Each package already
contains the `7za` archive fallback and, on Windows, the optional `DolphinTool` fallback engine.

### Windows

1. Download `RVZStudio_<version>_win-x64_Setup.exe` (or the ARM64 Setup) and run it, or download
   the portable `release_<version>_win-<arch>.zip` and extract it to a permanent folder.
2. Run `RVZStudio.exe`.

The installer creates Start Menu shortcuts and an optional desktop shortcut. It installs per
user and does not require administrator rights.

### Linux

Choose one package format for your distribution:

```bash
# Debian / Ubuntu
sudo apt install ./RVZStudio_2.8.0_linux-x64.deb

# Fedora / RHEL / openSUSE
sudo dnf install ./RVZStudio_2.8.0_linux-x64.rpm

# Portable AppImage
chmod +x RVZStudio_2.8.0_linux-x64.AppImage
./RVZStudio_2.8.0_linux-x64.AppImage

# Portable tarball
tar -xzf RVZStudio_2.8.0_linux-x64.tar.gz
cd RVZStudio
chmod +x RVZStudio 7za*
./RVZStudio
```

Replace `linux-x64` with `linux-arm64` on ARM64 systems. The `.deb` and `.rpm` packages install
`rvzstudio` under `/opt/rvzstudio` and add a desktop entry. They are updated through the system
package manager; portable AppImage and `.tar.gz` installs can update themselves in place.

### macOS

1. Download `RVZStudio_<version>_osx-arm64.dmg`.
2. Open the DMG and drag `RVZStudio.app` to **Applications**.
3. If Gatekeeper blocks the unsigned application, allow it in
   **System Settings → Privacy & Security** or remove the quarantine attribute:

   ```bash
   xattr -dr com.apple.quarantine /Applications/RVZStudio.app
   ```

> **Tip:** RVZStudio automatically adds the execute permission to the bundled helper tools when
> it can. If your extraction tool stripped permissions, run `chmod +x` on the helper binaries.

Portable Windows ZIP, AppImage and the macOS `RVZStudio.app` bundle can install verified automatic
updates in place when their folder is writable by the current user. Windows Setup installs use
the Setup package for updates; system-wide Linux `.deb`/`.rpm` installs fall back to the release
page so the package manager can update them.

## First launch

When RVZStudio starts it performs three checks:

1. **Dependencies** — it checks whether the platform-specific `DolphinTool` executable exists in
   the application folder and reports the result. DolphinTool is optional: when it is missing the
   native RVZSharp engine still handles conversion, extraction and verification, and the log notes
   that the fallback is unavailable.
2. **Update check** - the application queries GitHub for the latest release and logs whether a
   newer version is available. If automatic updating is supported for the installation, RVZStudio
   offers to download, verify and install the update, then restarts automatically. Otherwise it
   offers to open the release download page.
3. **Usage statistics** — an anonymous launch statistic is sent to the developer's stats service.
   Network failures are ignored silently.

Logs are written to:

| Platform | Location |
|----------|----------|
| Windows | `%LocalAppData%\RVZStudio\logs\log-YYYYMMDD.txt` |
| Linux | `~/.local/share/RVZStudio/logs/log-YYYYMMDD.txt` |
| macOS | `~/Library/Application Support/RVZStudio/logs/log-YYYYMMDD.txt` |

## Quick start: convert a folder of disc images

1. Open the **Convert to RVZ** tab.
2. Click **Browse…** next to *Input Folder* and select the folder containing your game files, or
   drag the folder onto the file list.
3. Click **Browse…** next to *Output Folder* and select an empty folder for the RVZ files.
   The output folder must be different from the input folder and cannot be nested inside it.
4. (Optional) Expand **Compression Settings** and choose the compression method, level and block
   size. The defaults — `zstd`, level `5`, block size `128 KB` — are a good balance of speed and
   size.
5. Ensure the files you want are checked in the list, then click **Start Conversion**.

Progress is shown in the status bar, the two progress bars and the statistics cards. When the
batch finishes, a summary dialog reports how many files succeeded and failed.

## Next steps

- Learn every screen in the [User Guide](user-guide.md).
- Tune output size and speed with the [Settings Reference](settings-reference.md).
- If something goes wrong, see [Troubleshooting](troubleshooting.md).
