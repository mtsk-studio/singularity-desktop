using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SingularityDesktop;

internal sealed record ReleaseAsset(string Name, long Size, Uri Url, string? Digest);

internal sealed record AvailableRelease(
    Version Version,
    ReleaseAsset Installer,
    ReleaseAsset Checksums
);

internal sealed class UpdateController : IDisposable
{
    const string Repository = "mtsk-studio/singularity-desktop";
    const string InstallerName = "Singularity-Setup.exe",
        ChecksumName = "SHA256SUMS.txt";
    const long MaxInstaller = 1024L * 1024 * 1024;
    static readonly Uri Latest = new(
        "https://api.github.com/repos/" + Repository + "/releases/latest"
    );
    static readonly HttpClient DefaultHttp = new(
        new HttpClientHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
        }
    )
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };
    static readonly TimeSpan CheckInterval = TimeSpan.FromHours(1);
    readonly HttpClient http;
    readonly Button button;
    readonly Action<string> report;
    readonly Func<bool> canInstall;
    readonly bool disabled;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 60000 };
    readonly CancellationTokenSource lifetime = new();
    readonly Version current = NormalizeVersion(
        typeof(UpdateController).Assembly.GetName().Version ?? new Version(1, 0, 0)
    );
    AvailableRelease? available;
    internal event Action<Version?>? AvailabilityChanged;

    void SetAvailable(AvailableRelease? release)
    {
        if (disposed) return;
        var previous = available?.Version;
        available = release;
        if (previous != release?.Version)
            AvailabilityChanged?.Invoke(release?.Version);
    }
    DateTimeOffset nextCheck;
    bool busy,
        disposed,
        installing;
    Process? installerProcess;

    public UpdateController(
        Button button,
        Action<string> report,
        Func<bool> canInstall,
        bool disabled,
        HttpClient? client = null
    )
    {
        http = client ?? DefaultHttp;
        this.button = button;
        this.report = report;
        this.canInstall = canInstall;
        this.disabled = disabled;
        button.Enabled = !disabled;
        button.Click += Click;
        timer.Tick += Tick;
    }

    public void Start()
    {
        if (disposed || disabled)
            return;
        timer.Start();
        _ = Task.Run(UpdateCache.Sweep);
        _ = CheckAsync(false);
    }

    async void Tick(object? sender, EventArgs e)
    {
        if (disposed || busy || installing)
            return;
        if (DateTimeOffset.UtcNow >= nextCheck)
            await CheckAsync(false);
    }

    async void Click(object? sender, EventArgs e)
    {
        if (disposed || busy || installing)
            return;
        if (available != null)
            await DownloadAsync(available);
        else
            await CheckAsync(true);
    }

    void Status(string label, bool enabled, Color? color = null)
    {
        if (disposed || button.IsDisposed)
            return;
        button.Text = label;
        button.AccessibleName = label;
        button.ForeColor = color ?? Theme.Text;
        button.Enabled = enabled;
        button.Invalidate();
    }

    static Version NormalizeVersion(Version v) =>
        new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));

    internal static bool TryVersion(string? tag, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (
            tag == null
            || !Regex.IsMatch(
                tag,
                @"^v?[0-9]+\.[0-9]+(?:\.[0-9]+)?$",
                RegexOptions.CultureInvariant
            )
        )
            return false;
        if (!Version.TryParse(tag.TrimStart('v'), out var result))
            return false;
        version = NormalizeVersion(result);
        return true;
    }

    internal static AvailableRelease? ParseRelease(string json, Version installed)
    {
        using var doc = JsonDocument.Parse(json);
        var q = doc.RootElement;
        if (q.GetProperty("draft").GetBoolean() || q.GetProperty("prerelease").GetBoolean())
            return null;
        var tag = q.GetProperty("tag_name").GetString();
        if (!TryVersion(tag, out var v))
            throw new InvalidDataException("Invalid release version.");
        if (v <= NormalizeVersion(installed))
            return null;
        ReleaseAsset ReadAsset(string name)
        {
            var entries = q.GetProperty("assets")
                .EnumerateArray()
                .Where(a => a.GetProperty("name").GetString() == name)
                .ToArray();
            if (entries.Length != 1)
                throw new InvalidDataException("Release must contain exactly one " + name);
            var a = entries[0];
            var size = a.GetProperty("size").GetInt64();
            if (size <= 0 || size > (name == InstallerName ? MaxInstaller : 65536))
                throw new InvalidDataException("Unexpected release asset size.");
            var url = new Uri(a.GetProperty("browser_download_url").GetString()!, UriKind.Absolute);
            var expected =
                "https://github.com/" + Repository + "/releases/download/" + tag + "/" + name;
            if (!string.Equals(url.AbsoluteUri, expected, StringComparison.Ordinal))
                throw new InvalidDataException(
                    "Release asset is not from the official repository."
                );
            var digest =
                a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String
                    ? d.GetString()
                    : null;
            if (digest != null && !Regex.IsMatch(digest, @"^sha256:[a-fA-F0-9]{64}$"))
                throw new InvalidDataException("Invalid GitHub asset digest.");
            return new(name, size, url, digest);
        }
        return new(v, ReadAsset(InstallerName), ReadAsset(ChecksumName));
    }

    internal static string ParseChecksum(string text)
    {
        var matches = Regex.Matches(
            text,
            @"(?m)^([A-Fa-f0-9]{64})[ \t]+\*?Singularity-Setup\.exe[ \t]*\r?$"
        );
        if (matches.Count != 1)
            throw new InvalidDataException("Installer checksum missing or ambiguous.");
        return matches[0].Groups[1].Value.ToUpperInvariant();
    }

    static bool AllowedHost(Uri uri) =>
        uri.Scheme == "https"
        && uri.IsDefaultPort
        && string.IsNullOrEmpty(uri.UserInfo)
        && (
            uri.Host == "api.github.com"
            || uri.Host == "github.com"
            || uri.Host == "release-assets.githubusercontent.com"
            || uri.Host == "objects.githubusercontent.com"
        );

    internal static async Task<HttpResponseMessage> GetAsync(
        HttpClient http, Uri uri, CancellationToken token
    )
    {
        for (int i = 0; i < 6; i++)
        {
            if (!AllowedHost(uri))
                throw new InvalidDataException("Untrusted download redirect.");
            using var req = new HttpRequestMessage(HttpMethod.Get, uri);
            req.Headers.CacheControl = new() { NoCache = true, NoStore = true };
            req.Headers.UserAgent.ParseAdd("Singularity-Desktop-Updater/1.0");
            req.Headers.Accept.ParseAdd(
                uri.Host == "api.github.com"
                    ? "application/vnd.github+json"
                    : "application/octet-stream"
            );
            var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, token);
            if (
                (int)res.StatusCode >= 300
                && (int)res.StatusCode < 400
                && res.Headers.Location != null
            )
            {
                var next = new Uri(uri, res.Headers.Location);
                res.Dispose();
                uri = next;
                continue;
            }
            try
            {
                res.EnsureSuccessStatusCode();
                return res;
            }
            catch
            {
                res.Dispose();
                throw;
            }
        }
        throw new InvalidDataException("Too many download redirects.");
    }

    async Task<byte[]> ReadBoundedAsync(
        Uri uri,
        int max,
        CancellationToken token,
        long? exact = null
    )
    {
        using var res = await GetAsync(http, uri, token);
        if (
            res.Content.Headers.ContentLength is long n
            && (n > max || exact.HasValue && n != exact.Value)
        )
            throw new InvalidDataException("Unexpected response size.");
        using var input = await res.Content.ReadAsStreamAsync(token);
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        while (true)
        {
            int count = await input.ReadAsync(buffer, token);
            if (count == 0)
                break;
            if (output.Length + count > max)
                throw new InvalidDataException("Response exceeds size limit.");
            output.Write(buffer, 0, count);
        }
        if (exact.HasValue && output.Length != exact.Value)
            throw new InvalidDataException("Incomplete response.");
        return output.ToArray();
    }

    internal static void VerifyDigest(string actual, string? digest)
    {
        if (digest != null && !actual.Equals(digest[7..], StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("GitHub asset digest mismatch.");
    }

    async Task<AvailableRelease?> FetchLatestAsync(CancellationToken token)
    {
        var bytes = await ReadBoundedAsync(Latest, 2 * 1024 * 1024, token);
        return ParseRelease(System.Text.Encoding.UTF8.GetString(bytes), current);
    }

    internal static AvailableRelease ValidateSnapshot(
        AvailableRelease? fresh,
        AvailableRelease? downloaded = null
    )
    {
        if (fresh is null)
            throw new InvalidDataException("No newer stable release is currently available.");
        if (fresh.Installer.Digest is null || fresh.Checksums.Digest is null)
            throw new InvalidDataException("GitHub asset hashes are unavailable. Retry later.");
        if (downloaded != null && fresh != downloaded)
            throw new InvalidDataException(
                "Release assets changed during download. Retry to fetch the latest files."
            );
        return fresh;
    }

    async Task CheckAsync(bool manual)
    {
        if (busy || disposed || disabled)
            return;
        busy = true;
        Status("Checking for updates...", false);
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            deadline.CancelAfter(TimeSpan.FromSeconds(35));
            SetAvailable(await FetchLatestAsync(deadline.Token));
            if (disposed) return;
            nextCheck = DateTimeOffset.UtcNow + CheckInterval;
            if (available != null)
            {
                Status(
                    "Update available - " + available.Version.ToString(3),
                    true,
                    Color.FromArgb(242, 213, 156)
                );
                report("Update available - " + available.Version.ToString(3));
            }
            else
            {
                Status("Up to date", true, Color.FromArgb(120, 215, 150));
                report("GitHub update check: up to date.");
            }
        }
        catch (Exception ex)
        {
            if (disposed)
                return;
            nextCheck = DateTimeOffset.UtcNow + TimeSpan.FromMinutes(30);
            Status(
                available != null
                    ? "Update available - " + available.Version.ToString(3)
                    : "Check for updates - Retry",
                true
            );
            report("Update check failed: " + ex.Message);
        }
        finally
        {
            busy = false;
        }
    }

    internal async Task<(AvailableRelease Release, string Directory, string Path)> StageAsync(
        CancellationToken token
    )
    {
        string? directory = null;
        try
        {
            // A notification is only an invitation to check again. Never reuse its asset pins.
            Status("Refreshing release...", false);
            var fresh = await FetchLatestAsync(token);
            SetAvailable(fresh);
            var release = ValidateSnapshot(fresh);
            var check = await ReadBoundedAsync(
                release.Checksums.Url,
                65536,
                token,
                release.Checksums.Size
            );
            VerifyDigest(Convert.ToHexString(SHA256.HashData(check)), release.Checksums.Digest);
            var expected = ParseChecksum(System.Text.Encoding.UTF8.GetString(check));
            VerifyDigest(expected, release.Installer.Digest);
            directory = UpdateCache.Create();
            var path = Path.Combine(directory, InstallerName);
            using (var response = await GetAsync(http, release.Installer.Url, token))
            {
                if (
                    response.Content.Headers.ContentLength is long length
                    && length != release.Installer.Size
                )
                    throw new InvalidDataException("Installer size mismatch.");
                using var input = await response.Content.ReadAsStreamAsync(token);
                using var output = new FileStream(
                    path,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    131072,
                    true
                );
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[131072];
                long total = 0;
                int last = -1;
                while (true)
                {
                    int count = await input.ReadAsync(buffer, token);
                    if (count == 0)
                        break;
                    total += count;
                    if (total > release.Installer.Size)
                        throw new InvalidDataException("Installer exceeds expected size.");
                    hash.AppendData(buffer, 0, count);
                    await output.WriteAsync(buffer.AsMemory(0, count), token);
                    int percent = (int)(total * 100 / release.Installer.Size);
                    if (percent != last)
                    {
                        last = percent;
                        Status("Downloading update... " + percent + "%", false);
                    }
                }
                await output.FlushAsync(token);
                if (
                    total != release.Installer.Size
                    || !Convert
                        .ToHexString(hash.GetHashAndReset())
                        .Equals(expected, StringComparison.OrdinalIgnoreCase)
                )
                    throw new InvalidDataException("Installer SHA-256 verification failed.");
            }
            Status("Rechecking release...", false);
            var final = await FetchLatestAsync(token);
            SetAvailable(final);
            ValidateSnapshot(final, release);
            var info = FileVersionInfo.GetVersionInfo(path);
            if (
                !Version.TryParse(info.ProductVersion, out var rawFileVersion)
                || NormalizeVersion(rawFileVersion) != release.Version
                || NormalizeVersion(rawFileVersion) <= current
            )
                throw new InvalidDataException(
                    "Installer version does not match the newer release."
                );
            return (release, directory, path);
        }
        catch
        {
            if (directory != null)
                UpdateCache.Remove(directory);
            throw;
        }
    }

    async Task DownloadAsync(AvailableRelease release)
    {
        if (!canInstall())
        {
            Status("Update available - " + release.Version.ToString(3), true);
            report("Finish current desktop interactions or close Studio before updating.");
            MessageBox.Show(
                button.FindForm(),
                "Finish the current interaction and close Studio before updating.",
                "Singularity update",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information
            );
            return;
        }
        busy = true;
        Status("Preparing update...", false);
        string? directory = null;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            deadline.CancelAfter(TimeSpan.FromMinutes(30));
            var token = deadline.Token;
            var staged = await StageAsync(token);
            directory = staged.Directory;
            var path = staged.Path;
            release = staged.Release;
            token.ThrowIfCancellationRequested();
            if (!canInstall())
                throw new InvalidOperationException(
                    "Finish the current interaction before installing; retry the update."
                );
            Status("Installing update...", false);
            var installRoot = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
            var psi = new ProcessStartInfo(path)
            {
                UseShellExecute = false,
                WorkingDirectory = directory,
            };
            foreach (
                var arg in new[]
                {
                    "/SILENT",
                    "/NORESTART",
                    "/SP-",
                    InstalledCopy.ScopeArgument(installRoot),
                    "/DIR=" + installRoot,
                }
            )
                psi.ArgumentList.Add(arg);
            // Keep the exact verified bytes read-locked until Windows opens the image.
            using (
                var locked = new FileStream(
                    path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    131072,
                    true
                )
            )
            {
                if (locked.Length != release.Installer.Size)
                    throw new InvalidDataException("Staged installer size changed.");
                VerifyDigest(
                    Convert.ToHexString(await SHA256.HashDataAsync(locked, token)),
                    release.Installer.Digest
                );
                token.ThrowIfCancellationRequested();
                if (!canInstall())
                    throw new InvalidOperationException(
                        "Finish the current interaction before installing."
                    );
                installerProcess = Process.Start(psi)
                    ?? throw new IOException("Installer could not start.");
            }
            installing = true;
            report(
                "Verified update downloaded; installer launched: " + release.Version.ToString(3)
            );
            // Installer cooperatively closes this application, preserves settings and restarts it.
            await installerProcess.WaitForExitAsync(lifetime.Token);
            if (!disposed)
            {
                installing = false;
                throw new IOException(
                    "Installer exited while Singularity was still running (exit "
                        + installerProcess.ExitCode
                        + "). Retry or see setup log."
                );
            }
        }
        catch (Exception ex)
        {
            if (!disposed)
            {
                installing = false;
                Status(available == null ? "Check for updates" : "Update available - Retry", true, Color.FromArgb(242, 213, 156));
                report("Update failed: " + ex.Message);
                MessageBox.Show(
                    button.FindForm(),
                    ex.Message,
                    "Singularity update",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning
                );
            }
        }
        finally
        {
            busy = false;
            if (!installing && directory != null)
                UpdateCache.Remove(directory);
            installerProcess?.Dispose();
            installerProcess = null;
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        timer.Stop();
        timer.Dispose();
        button.Click -= Click;
        lifetime.Cancel();
        lifetime.Dispose();
    }
}
