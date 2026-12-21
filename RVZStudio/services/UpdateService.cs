using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using RVZStudio.Models;
using Serilog;

namespace RVZStudio.services;

/// <summary>
/// Checks GitHub releases for newer versions, downloads and verifies update packages, stages
/// them safely and launches the detached helper that installs the update after the application exits.
/// </summary>
public partial class UpdateService : IDisposable
{
    private const string ChecksumsAssetName = "SHA256SUMS.txt";
    private const string UpdateManifestFileName = "update.json";
    private const int DownloadBufferSize = 81_920;
    private const long ProgressReportIntervalBytes = 1_048_576;
    private const long MaxChecksumFileBytes = 1_048_576;
    private static readonly TimeSpan UpdateCheckTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(30);

    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly HttpClient _httpClient;
    private readonly string _githubApiUrl;
    private readonly ILogger _logger;
    private readonly UpdateEnvironment _environment;
    private readonly Func<ProcessStartInfo, Process?> _startProcess;
    private readonly string _updatesRoot;

    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateService"/> class.
    /// </summary>
    /// <param name="githubApiUrl">The URL to the GitHub API for the latest release.</param>
    public UpdateService(string githubApiUrl)
        : this(githubApiUrl, new HttpClient(SharedHttpHandler.Instance, false), UpdateEnvironment.Detect(),
            static startInfo => Process.Start(startInfo), GetDefaultUpdatesRoot(), Log.Logger)
    {
    }

    /// <summary>
    /// Initializes a new instance with a custom <see cref="HttpMessageHandler"/> for testing.
    /// </summary>
    internal UpdateService(string githubApiUrl, HttpMessageHandler handler)
        : this(githubApiUrl, new HttpClient(handler, false), UpdateEnvironment.Detect(),
            static startInfo => Process.Start(startInfo), GetDefaultUpdatesRoot(), Log.Logger)
    {
    }

    /// <summary>
    /// Initializes a new instance with an explicit environment, process starter and cache root
    /// so tests can simulate platforms without touching the host installation.
    /// </summary>
    internal UpdateService(
        string githubApiUrl,
        HttpMessageHandler handler,
        UpdateEnvironment environment,
        Func<ProcessStartInfo, Process?> startProcess,
        string updatesRoot,
        ILogger? logger = null)
        : this(githubApiUrl, new HttpClient(handler, false), environment, startProcess, updatesRoot,
            logger ?? Log.Logger)
    {
    }

    private UpdateService(
        string githubApiUrl,
        HttpClient httpClient,
        UpdateEnvironment environment,
        Func<ProcessStartInfo, Process?> startProcess,
        string updatesRoot,
        ILogger logger)
    {
        _githubApiUrl = githubApiUrl;
        _httpClient = httpClient;
        _httpClient.Timeout = Timeout.InfiniteTimeSpan;
        _httpClient.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("RVZStudio", GetCurrentVersion().ToString()));
        _logger = logger.ForContext<UpdateService>();
        _environment = environment;
        _startProcess = startProcess;
        _updatesRoot = updatesRoot;
    }

    /// <summary>Gets the folder used to stage downloaded updates.</summary>
    internal string UpdatesRoot => _updatesRoot;

    /// <summary>
    /// Checks for a new version of the application.
    /// </summary>
    /// <returns>
    /// A tuple containing a boolean indicating if an update is available
    /// and the <see cref="GitHubRelease"/> object if an update is found.
    /// </returns>
    public async Task<(bool IsUpdateAvailable, GitHubRelease? LatestRelease)> CheckForUpdatesAsync()
    {
        try
        {
            using var timeoutCts = new CancellationTokenSource(UpdateCheckTimeout);
            using var response = await _httpClient.GetAsync(_githubApiUrl, timeoutCts.Token);
            response.EnsureSuccessStatusCode();
            var latestRelease = await response.Content.ReadFromJsonAsync<GitHubRelease>(timeoutCts.Token);

            if (latestRelease?.Draft != false || latestRelease.Prerelease)
            {
                return (false, null);
            }

            var currentVersion = NormalizeVersion(GetCurrentVersion());
            var latestVersion = NormalizeVersion(ParseVersionFromTag(latestRelease.TagName));

            if (latestVersion != null && latestVersion > currentVersion)
            {
                return (true, latestRelease);
            }
        }
        catch (Exception ex)
        {
            _logger.Debug(ex, "Unexpected error in UpdateService: {Message}", ex.Message);
            throw;
        }

        return (false, null);
    }

    /// <summary>
    /// Returns true when the release can be installed automatically on the running platform
    /// and installation layout.
    /// </summary>
    /// <param name="update">Available release.</param>
    /// <param name="reason">Reason automatic updating is unsupported, or <c>null</c> when available.</param>
    /// <returns><c>true</c> when an installation plan can be selected; otherwise, <c>false</c>.</returns>
    public bool CanAutoUpdate(GitHubRelease update, out string? reason)
    {
        var plan = CreateInstallPlan(update, out reason);
        return plan is not null;
    }

    /// <summary>
    /// Downloads and verifies the selected update package, stages it and starts the detached
    /// helper process that applies it after the application exits.
    /// </summary>
    /// <param name="update">Available release to install.</param>
    /// <param name="progress">Optional progress receiver.</param>
    /// <param name="cancellationToken">Token that cancels download and preparation.</param>
    public async Task DownloadAndLaunchInstallerAsync(GitHubRelease update, IProgress<UpdateProgress>? progress,
        CancellationToken cancellationToken)
    {
        var plan = CreateInstallPlan(update, out var reason);
        if (plan is null)
        {
            throw new UpdateException(reason ?? "Automatic updates are not available for this installation.");
        }

        var prepared = await PrepareUpdateAsync(plan, progress, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        StartInstaller(prepared);
    }

    /// <summary>
    /// Selects the release asset and installation strategy for the current environment.
    /// </summary>
    /// <param name="update">Available release to inspect.</param>
    /// <param name="reason">Reason automatic updating is unsupported, or <c>null</c> when a plan exists.</param>
    /// <returns>The selected installation plan, or <c>null</c> when automatic updating is not available.</returns>
    internal UpdateInstallPlan? CreateInstallPlan(GitHubRelease update, out string? reason)
    {
        reason = null;
        if (!_environment.IsSingleFileInstall || !UpdateEnvironment.IsAppHostProcess(_environment.ProcessPath))
        {
            reason = "Automatic updates are available only for published RVZStudio builds.";
            return null;
        }

        var checksumsAsset = FindTrustedAsset(update.Assets, ChecksumsAssetName);
        if (checksumsAsset is null)
        {
            reason = "The release does not publish a trusted SHA256SUMS.txt checksum file.";
            return null;
        }

        if (!TryGetRid(_environment.Platform, _environment.Architecture, out var rid))
        {
            reason = "Automatic updates are not available for this platform and architecture.";
            return null;
        }

        var version = GetReleaseVersionString(update.TagName);
        if (string.IsNullOrEmpty(version))
        {
            reason = "The release version is not valid.";
            return null;
        }

        return _environment.Platform switch
        {
            UpdatePlatform.Windows => CreateWindowsPlan(update, version, rid, checksumsAsset, out reason),
            UpdatePlatform.Linux => CreateLinuxPlan(update, version, rid, checksumsAsset, out reason),
            UpdatePlatform.MacOs => CreateMacPlan(update, version, rid, checksumsAsset, out reason),
            _ => Unsupported(out reason)
        };
    }

    /// <summary>
    /// Downloads the checksum file and package, verifies SHA-256 and size, extracts or stages the
    /// payload and copies the running executable as the detached updater helper.
    /// </summary>
    /// <param name="plan">Selected installation plan.</param>
    /// <param name="progress">Optional progress receiver.</param>
    /// <param name="cancellationToken">Token that cancels download and preparation.</param>
    /// <returns>The staged update ready for <see cref="StartInstaller"/>.</returns>
    internal async Task<PreparedUpdate> PrepareUpdateAsync(UpdateInstallPlan plan,
        IProgress<UpdateProgress>? progress, CancellationToken cancellationToken)
    {
        var workDirectory = Path.Combine(_updatesRoot, $"v{plan.Version}-{Guid.NewGuid():N}");
        string? appImageNewPath = null;
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(DownloadTimeout);
        var downloadToken = timeoutCts.Token;

        try
        {
            Directory.CreateDirectory(workDirectory);
            CleanupOldUpdateDirectories(cancellationToken);

            progress?.Report(new UpdateProgress($"Reading checksums for RVZStudio {plan.Version}..."));

            var checksumText = await DownloadStringAsync(plan.ChecksumsAsset, downloadToken)
                .ConfigureAwait(false);
            var checksumMap = ParseChecksums(checksumText);
            if (!checksumMap.TryGetValue(plan.PackageAsset.Name!, out var expectedHash))
            {
                throw new UpdateException(
                    $"The release checksum file does not contain an entry for '{plan.PackageAsset.Name}'.");
            }

            var packageDirectory = Path.Combine(workDirectory, "package");
            Directory.CreateDirectory(packageDirectory);
            var packagePath = Path.Combine(packageDirectory, Path.GetFileName(plan.PackageAsset.Name!));

            progress?.Report(new UpdateProgress($"Downloading RVZStudio {plan.Version}...", 0,
                plan.PackageAsset.Size > 0 ? plan.PackageAsset.Size : null));
            await DownloadFileAsync(plan.PackageAsset, packagePath, expectedHash, plan.Version, progress,
                downloadToken).ConfigureAwait(false);

            progress?.Report(new UpdateProgress($"Preparing RVZStudio {plan.Version}...",
                plan.PackageAsset.Size, plan.PackageAsset.Size > 0 ? plan.PackageAsset.Size : null));

            var payloadPath = plan.Kind switch
            {
                UpdatePackageKind.WindowsPortableZip => StageWindowsZip(packagePath, workDirectory),
                UpdatePackageKind.WindowsSetup => packagePath,
                UpdatePackageKind.LinuxAppImage => appImageNewPath = StageAppImage(packagePath, plan.TargetPath),
                UpdatePackageKind.LinuxTarGz => StageLinuxTarGz(packagePath, workDirectory),
                UpdatePackageKind.MacOsDmg => packagePath,
                _ => throw new UpdateException("The update package type is not supported.")
            };

            var manifest = new UpdateManifest
            {
                Kind = plan.Kind,
                ParentProcessId = _environment.ParentProcessId,
                Version = plan.Version,
                PayloadPath = payloadPath,
                TargetPath = plan.TargetPath,
                ExecutablePath = plan.ExecutablePath,
                UpdateDirectory = workDirectory
            };

            var manifestPath = Path.Combine(workDirectory, UpdateManifestFileName);
            var manifestJson = JsonSerializer.Serialize(manifest, ManifestJsonOptions);
            await File.WriteAllTextAsync(manifestPath, manifestJson, Encoding.UTF8, cancellationToken)
                .ConfigureAwait(false);

            var helperPath = Path.Combine(workDirectory,
                OperatingSystem.IsWindows() ? "RVZStudio.Updater.exe" : "RVZStudio.Updater");
            File.Copy(_environment.ProcessPath, helperPath, overwrite: false);
            if (!OperatingSystem.IsWindows()) MakeExecutable(helperPath);

            progress?.Report(new UpdateProgress($"Update {plan.Version} is ready to install.",
                plan.PackageAsset.Size, plan.PackageAsset.Size > 0 ? plan.PackageAsset.Size : null));

            return new PreparedUpdate(plan.Version, manifestPath, helperPath);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            CleanupFailedPreparation(workDirectory, appImageNewPath);
            _logger.Information(ex, "The update download timed out.");
            throw new UpdateException("The update download timed out. Please check your connection and try again.", ex);
        }
        catch (OperationCanceledException)
        {
            CleanupFailedPreparation(workDirectory, appImageNewPath);
            throw;
        }
        catch (UpdateException)
        {
            CleanupFailedPreparation(workDirectory, appImageNewPath);
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException
                                       or InvalidDataException or NotSupportedException or JsonException
                                       or ArgumentException or InvalidOperationException)
        {
            CleanupFailedPreparation(workDirectory, appImageNewPath);
            _logger.Information(ex, "Automatic update preparation failed.");
            throw new UpdateException($"The update could not be downloaded or prepared: {ex.Message}", ex);
        }
        catch
        {
            CleanupFailedPreparation(workDirectory, appImageNewPath);
            throw;
        }
    }

    /// <summary>
    /// Starts the copied update helper process in detached update mode.
    /// </summary>
    /// <param name="prepared">Verified update returned by <see cref="PrepareUpdateAsync"/>.</param>
    internal void StartInstaller(PreparedUpdate prepared)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = prepared.HelperPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(prepared.HelperPath) ?? _updatesRoot
        };
        startInfo.ArgumentList.Add(UpdateApplier.UpdateArgument);
        startInfo.ArgumentList.Add(prepared.ManifestPath);

        try
        {
            using var process = _startProcess(startInfo);
            if (process is null)
            {
                throw new UpdateException("The update helper could not be started.");
            }

            _logger.Information("Update helper started for RVZStudio {Version}.", prepared.Version);
        }
        catch (UpdateException)
        {
            throw;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException
                                       or UnauthorizedAccessException or InvalidOperationException)
        {
            _logger.Information(ex, "Could not start the update helper process.");
            throw new UpdateException("The update helper could not be started. Please try again.", ex);
        }
    }

    /// <summary>
    /// Parses a <c>sha256sum</c>-style checksum file into a file-name to hash map.
    /// </summary>
    /// <param name="content">Contents of <c>SHA256SUMS.txt</c>.</param>
    /// <returns>Map of file names to lowercase hexadecimal SHA-256 hashes.</returns>
    internal static IReadOnlyDictionary<string, string> ParseChecksums(string content)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawLine in content.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] == '#') continue;

            var separator = 0;
            while (separator < line.Length && !char.IsWhiteSpace(line[separator])) separator++;
            if (separator == 0 || separator == line.Length) continue;

            var hash = line[..separator].ToLowerInvariant();
            if (hash.Length != 64 || !hash.All(static character => char.IsAsciiHexDigit(character))) continue;

            var fileName = line[separator..].TrimStart();
            if (fileName.StartsWith('*')) fileName = fileName[1..];
            fileName = fileName.Trim();
            if (fileName.Length == 0) continue;

            result[fileName] = hash;
        }

        return result;
    }

    /// <summary>
    /// Returns true when a download URL is an HTTPS URL hosted on github.com.
    /// </summary>
    /// <param name="url">URL to validate.</param>
    /// <returns><c>true</c> when the URL is a trusted GitHub download URL.</returns>
    internal static bool IsTrustedDownloadUrl(string? url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
               uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
               uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Normalizes a version to always have 4 components (Major, Minor, Build, Revision).
    /// This ensures consistent comparisons between tags like "1.8.1" and assembly versions like "1.8.1.0".
    /// </summary>
    internal static Version? NormalizeVersion(Version? v)
    {
        if (v == null) return null;

        return new Version(
            v.Major,
            v.Minor,
            v.Build != -1 ? v.Build : 0,
            v.Revision != -1 ? v.Revision : 0
        );
    }

    /// <summary>
    /// Gets the current version of the executing assembly.
    /// </summary>
    private static Version GetCurrentVersion()
    {
        return Assembly.GetExecutingAssembly().GetName().Version ?? new Version("0.0.0.0");
    }

    /// <summary>
    /// Parses a <see cref="Version"/> object from a GitHub tag name.
    /// </summary>
    /// <param name="tagName">The tag name (e.g., "v1.2.3", "release-1.2.3", "v1.2", "v1.7.1-beta.1").</param>
    /// <returns>A <see cref="Version"/> object or null if parsing fails.</returns>
    internal static Version? ParseVersionFromTag(string tagName)
    {
        if (string.IsNullOrWhiteSpace(tagName))
            return null;

        // Trim whitespace and leading 'v'/'V' prefix commonly used in tags
        var tag = tagName.Trim();
        if (tag.Length > 0 && tag[0] is 'v' or 'V')
        {
            tag = tag[1..];
            // Check if tag became empty after removing prefix
            if (string.IsNullOrEmpty(tag))
                return null;
        }

        // Extract numeric version: supports 2, 3, or 4 segment versions
        // e.g., "1.2", "1.2.3", "1.2.3.4"
        var match = VersionCoreRegex().Match(tag);
        if (!match.Success || !Version.TryParse(match.Value, out var version))
            return null;

        // Strip pre-release suffixes (e.g., "-beta", "-rc1", "-alpha.2")
        // by parsing only the numeric core. This avoids Version.TryParse
        // misinterpreting "-beta" as part of the build number.
        return version;
    }

    /// <summary>
    /// Formats the numeric release version from a tag for use in release asset names.
    /// </summary>
    /// <param name="tagName">The release tag name.</param>
    /// <returns>The version string (for example "2.7.0"), or <c>null</c> when the tag is invalid.</returns>
    internal static string? GetReleaseVersionString(string tagName)
    {
        var version = ParseVersionFromTag(tagName);
        if (version is null) return null;

        if (version.Revision > 0) return version.ToString(4);
        return version.Build >= 0 ? version.ToString(3) : version.ToString(2);
    }

    [GeneratedRegex(@"\d+\.\d+(\.\d+)?(\.\d+)?", RegexOptions.NonBacktracking | RegexOptions.ExplicitCapture)]
    private static partial Regex VersionCoreRegex();

    /// <summary>Formats a byte count for progress messages.</summary>
    /// <param name="bytes">Number of bytes.</param>
    /// <returns>A human-readable size.</returns>
    internal static string FormatBytes(long bytes)
    {
        if (bytes >= 1024L * 1024 * 1024)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024 * 1024):0.##} GB");
        }

        if (bytes >= 1024L * 1024)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024):0.##} MB");
        }

        if (bytes >= 1024)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0:0.#} KB");
        }

        return string.Create(CultureInfo.InvariantCulture, $"{bytes} B");
    }

    /// <summary>
    /// Maps the running platform and architecture to a release RID.
    /// </summary>
    /// <param name="platform">Operating system family.</param>
    /// <param name="architecture">Process architecture.</param>
    /// <param name="rid">Receives the matching RID on success.</param>
    /// <returns><c>true</c> when a supported RID exists.</returns>
    private static bool TryGetRid(UpdatePlatform platform, Architecture architecture, out string rid)
    {
        rid = string.Empty;
        var arch = architecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "arm64",
            _ => null
        };
        if (arch is null) return false;

        rid = platform switch
        {
            UpdatePlatform.Windows => $"win-{arch}",
            UpdatePlatform.Linux => $"linux-{arch}",
            UpdatePlatform.MacOs when architecture == Architecture.Arm64 => "osx-arm64",
            _ => string.Empty
        };
        return rid.Length > 0;
    }

    /// <summary>Builds the plan for Windows portable ZIP or Setup installations.</summary>
    /// <param name="update">Available update.</param>
    /// <param name="version">Validated version string.</param>
    /// <param name="rid">Release RID.</param>
    /// <param name="checksumsAsset">Checksum file asset.</param>
    /// <param name="reason">Receives the unsupported reason on failure.</param>
    /// <returns>The plan, or <c>null</c> when unavailable.</returns>
    private UpdateInstallPlan? CreateWindowsPlan(GitHubRelease update, string version, string rid,
        GitHubReleaseAsset checksumsAsset, out string? reason)
    {
        var executablePath = Path.Combine(_environment.AppDirectory, "RVZStudio.exe");
        var installedBySetup = File.Exists(Path.Combine(_environment.AppDirectory, "unins000.exe"));
        if (!installedBySetup && _environment.IsAppDirectoryWritable)
        {
            var assetName = $"release_{version}_{rid}.zip";
            var asset = FindTrustedAsset(update.Assets, assetName);
            if (asset is null)
            {
                return Unsupported(out reason,
                    $"The release does not contain the expected package '{assetName}'.");
            }

            reason = null;
            return new UpdateInstallPlan(UpdatePackageKind.WindowsPortableZip, version, asset, checksumsAsset,
                _environment.AppDirectory, executablePath);
        }

        var setupName = $"RVZStudio_{version}_{rid}_Setup.exe";
        var setupAsset = FindTrustedAsset(update.Assets, setupName);
        if (setupAsset is null)
        {
            var message = _environment.IsAppDirectoryWritable
                ? $"The release does not contain '{setupName}'."
                : $"The application folder is not writable and the release does not contain '{setupName}'.";
            return Unsupported(out reason, message);
        }

        reason = null;
        return new UpdateInstallPlan(UpdatePackageKind.WindowsSetup, version, setupAsset, checksumsAsset,
            _environment.AppDirectory, executablePath);
    }

    /// <summary>Builds the plan for Linux AppImage or portable tar.gz installations.</summary>
    /// <param name="update">Available update.</param>
    /// <param name="version">Validated version string.</param>
    /// <param name="rid">Release RID.</param>
    /// <param name="checksumsAsset">Checksum file asset.</param>
    /// <param name="reason">Receives the unsupported reason on failure.</param>
    /// <returns>The plan, or <c>null</c> when unavailable.</returns>
    private UpdateInstallPlan? CreateLinuxPlan(GitHubRelease update, string version, string rid,
        GitHubReleaseAsset checksumsAsset, out string? reason)
    {
        if (!string.IsNullOrEmpty(_environment.AppImagePath))
        {
            if (!_environment.IsAppImageDirectoryWritable)
            {
                return Unsupported(out reason,
                    "The folder containing the AppImage is not writable by this user.");
            }

            var assetName = $"RVZStudio_{version}_{rid}.AppImage";
            var asset = FindTrustedAsset(update.Assets, assetName);
            if (asset is null)
            {
                return Unsupported(out reason, $"The release does not contain '{assetName}'.");
            }

            reason = null;
            return new UpdateInstallPlan(UpdatePackageKind.LinuxAppImage, version, asset, checksumsAsset,
                _environment.AppImagePath, _environment.AppImagePath);
        }

        if (!_environment.IsAppDirectoryWritable)
        {
            return Unsupported(out reason,
                "The application folder is not writable by this user. Installed Linux packages must be updated with the system package manager.");
        }

        var tarName = $"RVZStudio_{version}_{rid}.tar.gz";
        var tarAsset = FindTrustedAsset(update.Assets, tarName);
        if (tarAsset is null)
        {
            return Unsupported(out reason, $"The release does not contain '{tarName}'.");
        }

        reason = null;
        return new UpdateInstallPlan(UpdatePackageKind.LinuxTarGz, version, tarAsset, checksumsAsset,
            _environment.AppDirectory, Path.Combine(_environment.AppDirectory, "RVZStudio"));
    }

    /// <summary>Builds the plan for macOS application bundles.</summary>
    /// <param name="update">Available update.</param>
    /// <param name="version">Validated version string.</param>
    /// <param name="rid">Release RID.</param>
    /// <param name="checksumsAsset">Checksum file asset.</param>
    /// <param name="reason">Receives the unsupported reason on failure.</param>
    /// <returns>The plan, or <c>null</c> when unavailable.</returns>
    private UpdateInstallPlan? CreateMacPlan(GitHubRelease update, string version, string rid,
        GitHubReleaseAsset checksumsAsset, out string? reason)
    {
        if (string.IsNullOrEmpty(_environment.MacAppBundlePath))
        {
            return Unsupported(out reason,
                "Automatic updates require RVZStudio to run from its macOS .app bundle.");
        }

        if (!_environment.IsMacAppBundleParentWritable)
        {
            return Unsupported(out reason,
                "The folder containing RVZStudio.app is not writable by this user.");
        }

        var assetName = $"RVZStudio_{version}_{rid}.dmg";
        var asset = FindTrustedAsset(update.Assets, assetName);
        if (asset is null)
        {
            return Unsupported(out reason, $"The release does not contain '{assetName}'.");
        }

        reason = null;
        return new UpdateInstallPlan(UpdatePackageKind.MacOsDmg, version, asset, checksumsAsset,
            _environment.MacAppBundlePath, _environment.MacAppBundlePath);
    }

    /// <summary>Returns <c>null</c> with an unsupported reason.</summary>
    /// <param name="reason">Receives the reason.</param>
    /// <param name="message">Reason text.</param>
    /// <returns>Always <c>null</c>.</returns>
    private static UpdateInstallPlan? Unsupported(out string? reason, string message)
    {
        reason = message;
        return null;
    }

    /// <summary>Returns <c>null</c> with a generic unsupported reason.</summary>
    /// <param name="reason">Receives the reason.</param>
    /// <returns>Always <c>null</c>.</returns>
    private static UpdateInstallPlan? Unsupported(out string? reason)
    {
        reason = "Automatic updates are not supported on this platform.";
        return null;
    }

    /// <summary>Finds an asset by exact file name with a trusted HTTPS download URL.</summary>
    /// <param name="assets">Release assets.</param>
    /// <param name="fileName">Required file name.</param>
    /// <returns>The matching asset, or <c>null</c> when absent or untrusted.</returns>
    private static GitHubReleaseAsset? FindTrustedAsset(IReadOnlyList<GitHubReleaseAsset>? assets, string fileName)
    {
        if (assets is null) return null;
        foreach (var asset in assets)
        {
            if (asset.Name is null ||
                !string.Equals(asset.Name, fileName, StringComparison.OrdinalIgnoreCase)) continue;
            if (IsTrustedDownloadUrl(asset.BrowserDownloadUrl)) return asset;
        }

        return null;
    }

    /// <summary>Downloads a small text asset (the checksum file).</summary>
    /// <param name="asset">Asset to download.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The response body.</returns>
    private async Task<string> DownloadStringAsync(GitHubReleaseAsset asset, CancellationToken cancellationToken)
    {
        using var request = CreateDownloadRequest(asset);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(30));
        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
            timeoutCts.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        if (response.Content.Headers.ContentLength > MaxChecksumFileBytes)
        {
            throw new UpdateException("The release checksum file is unexpectedly large.");
        }

        var content = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
        if (content.Length > MaxChecksumFileBytes)
        {
            throw new UpdateException("The release checksum file is unexpectedly large.");
        }

        return content;
    }

    /// <summary>Downloads the update package while hashing it and reporting progress.</summary>
    /// <param name="asset">Package asset.</param>
    /// <param name="destinationPath">File that receives the downloaded package.</param>
    /// <param name="expectedHash">Expected lowercase SHA-256 hex digest.</param>
    /// <param name="version">Target version used in progress text.</param>
    /// <param name="progress">Optional progress receiver.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    private async Task DownloadFileAsync(GitHubReleaseAsset asset, string destinationPath, string expectedHash,
        string version, IProgress<UpdateProgress>? progress, CancellationToken cancellationToken)
    {
        using var request = CreateDownloadRequest(asset);
        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var expectedSize = asset.Size > 0 ? asset.Size : (long?)null;
        var contentLength = response.Content.Headers.ContentLength;
        if (expectedSize is > 0 && contentLength is > 0 && contentLength != expectedSize)
        {
            throw new UpdateException("The update download size does not match the release metadata.");
        }

        var totalBytes = contentLength ?? expectedSize;
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var output = new FileStream(destinationPath, FileMode.CreateNew, FileAccess.Write,
            FileShare.None, DownloadBufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);

        byte[] buffer = ArrayPool<byte>.Shared.Rent(DownloadBufferSize);
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long totalRead = 0;
        var lastPercent = -1;
        long lastReportedBytes = 0;

        try
        {
            while (true)
            {
                var read = await input.ReadAsync(buffer.AsMemory(0, DownloadBufferSize), cancellationToken)
                    .ConfigureAwait(false);
                if (read == 0) break;

                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                hasher.AppendData(buffer, 0, read);
                totalRead += read;
                if (expectedSize is > 0 && totalRead > expectedSize.Value)
                {
                    throw new UpdateException("The update download is larger than the release metadata reports.");
                }

                var percent = totalBytes is > 0
                    ? (int)Math.Clamp(totalRead * 100 / totalBytes.Value, 0, 100)
                    : -1;
                if (totalRead - lastReportedBytes >= ProgressReportIntervalBytes || percent != lastPercent)
                {
                    lastPercent = percent;
                    lastReportedBytes = totalRead;
                    var status = percent >= 0
                        ? $"Downloading RVZStudio {version}... {percent}%"
                        : $"Downloading RVZStudio {version}... {FormatBytes(totalRead)}";
                    progress?.Report(new UpdateProgress(status, totalRead, totalBytes));
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        var actualHash = Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant();
        if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new UpdateException("The downloaded update failed SHA-256 verification and was discarded.");
        }

        if (expectedSize is > 0 && totalRead != expectedSize.Value)
        {
            throw new UpdateException("The downloaded update is incomplete. Please try again.");
        }

        progress?.Report(new UpdateProgress($"Downloading RVZStudio {version}... 100%", totalRead, totalBytes));
    }

    /// <summary>Builds an HTTPS GET request with the standard application User-Agent header.</summary>
    /// <param name="asset">Asset whose download URL is requested.</param>
    /// <returns>The request message.</returns>
    private static HttpRequestMessage CreateDownloadRequest(GitHubReleaseAsset asset)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, asset.BrowserDownloadUrl);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("RVZStudio", GetCurrentVersion().ToString()));
        return request;
    }

    /// <summary>Extracts a Windows portable ZIP and validates its executable.</summary>
    /// <param name="packagePath">Downloaded ZIP path.</param>
    /// <param name="workDirectory">Update working directory.</param>
    /// <returns>The extracted payload folder.</returns>
    private static string StageWindowsZip(string packagePath, string workDirectory)
    {
        var payloadDirectory = Path.Combine(workDirectory, "payload");
        UpdatePackageExtractor.ExtractZip(packagePath, payloadDirectory);
        if (!File.Exists(Path.Combine(payloadDirectory, "RVZStudio.exe")))
        {
            throw new UpdateException("The downloaded update package does not contain RVZStudio.exe.");
        }

        return payloadDirectory;
    }

    /// <summary>Extracts a Linux portable tar.gz and validates its executable.</summary>
    /// <param name="packagePath">Downloaded tar.gz path.</param>
    /// <param name="workDirectory">Update working directory.</param>
    /// <returns>The folder whose contents replace the application folder.</returns>
    private static string StageLinuxTarGz(string packagePath, string workDirectory)
    {
        var payloadDirectory = Path.Combine(workDirectory, "payload");
        UpdatePackageExtractor.ExtractTarGz(packagePath, payloadDirectory);

        var topLevelDirectories = Directory.GetDirectories(payloadDirectory);
        var topLevelFiles = Directory.GetFiles(payloadDirectory);
        if (topLevelDirectories.Length == 1 && topLevelFiles.Length == 0 &&
            File.Exists(Path.Combine(topLevelDirectories[0], "RVZStudio")))
        {
            return topLevelDirectories[0];
        }

        if (File.Exists(Path.Combine(payloadDirectory, "RVZStudio")))
        {
            return payloadDirectory;
        }

        throw new UpdateException("The downloaded update package does not contain the RVZStudio executable.");
    }

    /// <summary>Copies a new AppImage beside the existing one and marks it executable.</summary>
    /// <param name="packagePath">Downloaded AppImage path.</param>
    /// <param name="targetPath">Existing AppImage path.</param>
    /// <returns>Path of the staged replacement file in the target directory.</returns>
    private static string StageAppImage(string packagePath, string targetPath)
    {
        var directory = Path.GetDirectoryName(targetPath);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
        {
            throw new UpdateException("The AppImage folder no longer exists.");
        }

        var newPath = Path.Combine(directory,
            $".{Path.GetFileName(targetPath)}.new-{Guid.NewGuid():N}");
        try
        {
            File.Copy(packagePath, newPath, overwrite: false);
            MakeExecutable(newPath);
            return newPath;
        }
        catch
        {
            try
            {
                if (File.Exists(newPath)) File.Delete(newPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best-effort cleanup; the outer handler reports the original failure.
            }

            throw;
        }
    }

    /// <summary>Marks a file executable on Unix hosts.</summary>
    /// <param name="path">File to make executable.</param>
    private static void MakeExecutable(string path)
    {
        if (OperatingSystem.IsWindows()) return;

        const UnixFileMode executableMode = UnixFileMode.UserRead | UnixFileMode.UserWrite |
                                            UnixFileMode.UserExecute | UnixFileMode.GroupRead |
                                            UnixFileMode.GroupExecute | UnixFileMode.OtherRead |
                                            UnixFileMode.OtherExecute;
        File.SetUnixFileMode(path, executableMode);
    }

    /// <summary>Deletes a failed preparation working directory and any staged AppImage copy.</summary>
    /// <param name="workDirectory">Working directory inside the update cache.</param>
    /// <param name="appImageNewPath">Staged AppImage path, if one was created.</param>
    private void CleanupFailedPreparation(string workDirectory, string? appImageNewPath)
    {
        if (!string.IsNullOrEmpty(appImageNewPath))
        {
            try
            {
                if (File.Exists(appImageNewPath)) File.Delete(appImageNewPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.Debug(ex, "Could not delete staged AppImage '{Path}'", appImageNewPath);
            }
        }

        try
        {
            if (Directory.Exists(workDirectory)) Directory.Delete(workDirectory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Debug(ex, "Could not delete update working directory '{Directory}'", workDirectory);
        }
    }

    /// <summary>Removes stale update working directories left by earlier runs.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    private void CleanupOldUpdateDirectories(CancellationToken cancellationToken)
    {
        try
        {
            if (!Directory.Exists(_updatesRoot)) return;
            var cutoff = DateTime.UtcNow.AddDays(-2);
            foreach (var directory in Directory.EnumerateDirectories(_updatesRoot))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    if (Directory.GetLastWriteTimeUtc(directory) >= cutoff) continue;
                    Directory.Delete(directory, recursive: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _logger.Debug(ex, "Could not delete old update directory '{Directory}'", directory);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Debug(ex, "Could not scan old update directories under '{Root}'", _updatesRoot);
        }
    }

    /// <summary>Returns the per-user folder used to stage downloaded updates.</summary>
    /// <returns>Full path of the updates cache folder.</returns>
    private static string GetDefaultUpdatesRoot()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData)) localAppData = Path.GetTempPath();
        return Path.Combine(localAppData, "RVZStudio", "updates");
    }

    /// <summary>
    /// Releases the HTTP client used by this service.
    /// </summary>
    public void Dispose()
    {
        _httpClient.Dispose();
        GC.SuppressFinalize(this);
    }
}
