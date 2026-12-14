using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SingularityDesktop;

internal static class UpdateChecks
{
    sealed class Responses : HttpMessageHandler
    {
        public Queue<(string Url, byte[] Bytes)> Queue = new();

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken token
        )
        {
            var next = Queue.Dequeue();
            if (
                request.RequestUri?.AbsoluteUri != next.Url
                || request.Headers.CacheControl is not { NoCache: true, NoStore: true }
            )
                throw new Exception("Expected fresh request to " + next.Url);
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(next.Bytes),
                }
            );
        }
    }

    // Explicit opt-in only. Exercise the production HTTP and staging paths
    // with the previous public version, never the installer launch path.
    internal static void VerifyPublicDownload()
    {
        using var button = new Button();
        using var updater = new UpdateController(button, Console.WriteLine, () => false, true);
        typeof(UpdateController)
            .GetField(
                "current",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
            )!
            .SetValue(updater, new Version(1, 1, 0, 0));
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(8));
        var stage = updater.StageAsync(deadline.Token);
        while (!stage.IsCompleted)
        {
            Application.DoEvents();
            Thread.Sleep(2);
        }
        var result = stage.GetAwaiter().GetResult();
        try
        {
            Console.WriteLine(
                $"Verified without launch: {result.Release.Version} {new FileInfo(result.Path).Length} bytes {result.Release.Installer.Digest}"
            );
        }
        finally
        {
            UpdateCache.Remove(result.Directory);
        }
        if (Directory.Exists(result.Directory))
            throw new IOException("Staged download was not removed");
        Console.WriteLine("PASS: verified live GitHub update and removed test payload");
    }

    internal static void Run(string root, Action<bool, string> check)
    {
        const string latest =
            "https://api.github.com/repos/mtsk-studio/singularity-desktop/releases/latest";
        const string exe = "Singularity-Setup.exe",
            sums = "SHA256SUMS.txt";
        const string url =
            "https://github.com/mtsk-studio/singularity-desktop/releases/download/v99.0.0/";
        var mock = new Responses();
        using var client = new HttpClient(mock);
        using var button = new Button();
        using var updater = new UpdateController(button, _ => { }, () => true, true, client);
        static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data));
        byte[] Metadata(byte[] body, byte[] checkFile)
        {
            object Asset(string name, byte[] bytes) =>
                new
                {
                    name,
                    size = bytes.Length,
                    browser_download_url = url + name,
                    digest = "sha256:" + Hash(bytes),
                };
            return JsonSerializer.SerializeToUtf8Bytes(
                new
                {
                    tag_name = "v99.0.0",
                    draft = false,
                    prerelease = false,
                    assets = new[] { Asset(exe, body), Asset(sums, checkFile) },
                }
            );
        }
        var cache = Path.Combine(root, "Updates");
        var before = Directory.GetDirectories(cache).Order().ToArray();
        foreach (
            string problem in new[]
            {
                "checksum",
                "short",
                "tamper",
                "replaced",
                "version",
                "stable",
            }
        )
        {
            var body = problem switch
            {
                "stable" => File.ReadAllBytes(typeof(UpdateChecks).Assembly.Location),
                "version" => File.ReadAllBytes(typeof(UpdateController).Assembly.Location),
                _ => Encoding.ASCII.GetBytes("dummy installer " + problem),
            };
            var checkFile = Encoding.ASCII.GetBytes(Hash(body) + "  " + exe);
            var metadata = Metadata(body, checkFile);
            mock.Queue.Enqueue((latest, metadata));
            mock.Queue.Enqueue(
                (url + sums, problem == "checksum" ? new byte[checkFile.Length] : checkFile)
            );
            if (problem != "checksum")
                mock.Queue.Enqueue(
                    (
                        url + exe,
                        problem switch
                        {
                            "short" => body[..^1],
                            "tamper" => new byte[body.Length],
                            _ => body,
                        }
                    )
                );
            if (problem is "replaced" or "version" or "stable")
                mock.Queue.Enqueue(
                    (latest, problem == "replaced" ? Metadata(body[..^1], checkFile) : metadata)
                );
            var task = updater.StageAsync(CancellationToken.None);
            var deadline = Environment.TickCount64 + 10000;
            while (!task.IsCompleted && Environment.TickCount64 < deadline)
            {
                Application.DoEvents();
                Thread.Sleep(2);
            }
            if (!task.IsCompleted)
                throw new TimeoutException("Simulated update stalled.");
            if (problem == "stable")
            {
                var staged = task.GetAwaiter().GetResult();
                try
                {
                    check(
                        mock.Queue.Count == 0
                            && staged.Release.Version == new Version(99, 0, 0, 0)
                            && File.ReadAllBytes(staged.Path).SequenceEqual(body),
                        "stable retry stages verified versioned PE without launching it"
                    );
                }
                finally
                {
                    UpdateCache.Remove(staged.Directory);
                }
                check(
                    Directory.GetDirectories(cache).Order().SequenceEqual(before),
                    "verified installer fixture cleanup leaves existing downloads intact"
                );
                continue;
            }
            bool rejected = false;
            try
            {
                task.GetAwaiter().GetResult();
            }
            catch (InvalidDataException)
            {
                rejected = true;
            }
            check(
                rejected
                    && mock.Queue.Count == 0
                    && Directory.GetDirectories(cache).Order().SequenceEqual(before),
                "fresh metadata on retry and no partial installer left after " + problem
            );
        }
    }
}
