namespace SingularityDesktop;

// Setup closes the process that downloaded it. A later launch can reclaim the payload.
// Only touch our own cache, never enumerate or recursively delete from system Temp.
internal static class UpdateCache
{
    static string Root => Path.Combine(Program.DataRoot, "Updates");
    const string Payload = "Singularity-Setup.exe";

    static bool DirectDirectory(string path) =>
        (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint))
        == FileAttributes.Directory;

    internal static string Create()
    {
        Directory.CreateDirectory(Root);
        if (!DirectDirectory(Root))
            throw new IOException("Unexpected update cache location.");
        string path = Path.Combine(Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        if (!DirectDirectory(path))
            throw new IOException("Unexpected update directory.");
        return path;
    }

    internal static void Sweep()
    {
        try
        {
            if (!Directory.Exists(Root) || !DirectDirectory(Root))
                return;
            var cutoff = DateTime.UtcNow.AddDays(-1);
            foreach (string path in Directory.EnumerateDirectories(Root))
            {
                if (Directory.GetLastWriteTimeUtc(path) < cutoff)
                    Remove(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Program.LogUnhandled("Update cache inspection", ex);
        }
    }

    internal static void Remove(string path)
    {
        try
        {
            if (
                !Guid.TryParseExact(Path.GetFileName(path), "N", out _)
                || Path.GetDirectoryName(path) != Root
                || !DirectDirectory(Root)
                || !DirectDirectory(path)
            )
                return;
            var payload = Path.Combine(path, Payload);
            if (
                File.Exists(payload)
                && (File.GetAttributes(payload) & FileAttributes.ReparsePoint) == 0
            )
                File.Delete(payload);
            if (!Directory.EnumerateFileSystemEntries(path).Any())
                Directory.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Program.LogUnhandled("Update cleanup deferred", ex);
        }
    }
}
