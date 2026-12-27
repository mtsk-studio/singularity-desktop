using System.Net;
using System.Text.Json;

namespace SingularityDesktop.Tests;

public class UpdateTests
{
    const string Installer = "Singularity-Setup.exe";
    const string Checksums = "SHA256SUMS.txt";
    static readonly string Hash = new('a', 64);
    static readonly Version Installed = new(1, 2, 1);

    static string Release(params string[] names) => JsonSerializer.Serialize(new
    {
        draft = false,
        prerelease = false,
        tag_name = "v1.2.2",
        assets = names.Select(name => new
        {
            name,
            size = 100,
            digest = "sha256:" + Hash,
            browser_download_url =
                "https://github.com/mtsk-studio/singularity-desktop/releases/download/v1.2.2/" + name
        })
    });

    [Fact]
    public void OnlyNewStableReleasesQualify()
    {
        var json = Release(Installer, Checksums);
        var release = UpdateController.ParseRelease(json, Installed);
        Assert.NotNull(release);
        Assert.Equal(new Version(1, 2, 2, 0), release.Version);
        Assert.Null(UpdateController.ParseRelease(json, new Version(1, 2, 2)));
        Assert.Null(UpdateController.ParseRelease(json.Replace("v1.2.2", "v1.2.0"), Installed));
        foreach (var flag in new[] { "draft", "prerelease" })
            Assert.Null(UpdateController.ParseRelease(
                json.Replace(flag + "\":false", flag + "\":true"), Installed));
    }

    [Fact]
    public void RejectsInvalidMetadataAndChangedSnapshots()
    {
        var json = Release(Installer, Checksums);
        foreach (var invalid in new[]
        {
            Release(Installer),
            Release(Installer, Checksums, Installer),
            json.Replace("v1.2.2", "v1.2.2-beta"),
            json.Replace("mtsk-studio", "other"),
            json.Replace(Hash, "abcd"),
            json.Replace("100", "0"),
            json.Replace("100", "65537")
        })
            Assert.Throws<InvalidDataException>(() => UpdateController.ParseRelease(invalid, Installed));

        var release = UpdateController.ParseRelease(json, Installed)!;
        var missing = release with { Installer = release.Installer with { Digest = null } };
        var changed = release with { Checksums = release.Checksums with { Size = 99 } };
        Assert.Throws<InvalidDataException>(() => UpdateController.ValidateSnapshot(missing));
        Assert.Throws<InvalidDataException>(() => UpdateController.ValidateSnapshot(changed, release));
    }

    [Fact]
    public void RequiresOneExactInstallerChecksumAndMatchingDigest()
    {
        var line = Hash + "  *" + Installer + "\r\n";
        var actual = UpdateController.ParseChecksum(line);
        Assert.Equal(Hash.ToUpperInvariant(), actual);
        UpdateController.VerifyDigest(actual, "sha256:" + Hash);
        Assert.Throws<InvalidDataException>(() =>
            UpdateController.VerifyDigest(actual, "sha256:" + new string('b', 64)));
        foreach (var invalid in new[] { line + line, line[1..], line.Replace(Installer, "../" + Installer) })
            Assert.Throws<InvalidDataException>(() => UpdateController.ParseChecksum(invalid));
    }

    sealed class Redirect(string target, bool loop = false) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            if (!loop && Requests.Count > 1)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect)
            {
                Headers = { Location = new Uri(target, UriKind.RelativeOrAbsolute) }
            });
        }
    }

    static readonly Uri Origin = new("https://github.com/download");

    [Theory]
    [InlineData("http://github.com/file")]
    [InlineData("https://github.com:444/file")]
    [InlineData("https://user@github.com/file")]
    [InlineData("//github.com.example.org/file")]
    public async Task RejectsUntrustedRedirectBeforeSending(string target)
    {
        var handler = new Redirect(target);
        using var client = new HttpClient(handler);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            UpdateController.GetAsync(client, Origin, default));
        Assert.Equal(Origin, Assert.Single(handler.Requests));
    }

    [Fact]
    public async Task AllowsReleaseCdnAndBoundsRedirectLoops()
    {
        const string target = "https://release-assets.githubusercontent.com/file";
        var handler = new Redirect(target);
        using var client = new HttpClient(handler);
        using var response = await UpdateController.GetAsync(client, Origin, default);
        Assert.Equal(new[] { Origin, new Uri(target) }, handler.Requests);

        var loop = new Redirect("/download", loop: true);
        using var loopingClient = new HttpClient(loop);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            UpdateController.GetAsync(loopingClient, Origin, default));
        Assert.Equal(6, loop.Requests.Count);
    }
}
