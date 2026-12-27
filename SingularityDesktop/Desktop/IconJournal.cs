using System.Text.Json;

namespace SingularityDesktop;

internal sealed record ParkRecord(
    string Path,
    int X,
    int Y,
    int ParkX = -5000,
    int ParkY = -5000
);

internal sealed class IconJournal(string fileName)
{
    internal static IconJournal Current => new(Path.Combine(Program.DataRoot, "parked-icon.json"));
    internal bool Exists => File.Exists(fileName);

    internal List<ParkRecord> Read()
    {
        if (!Exists)
            return [];
        var raw = File.ReadAllText(fileName);
        return raw.TrimStart().StartsWith("[")
            ? (JsonSerializer.Deserialize<List<ParkRecord>>(raw) ?? [])
            :
            [
                JsonSerializer.Deserialize<ParkRecord>(raw)
                    ?? throw new InvalidOperationException("Invalid recovery record."),
            ];
    }

    internal void Save(List<ParkRecord> records)
    {
        if (records.Count == 0)
        {
            if (Exists)
                File.Delete(fileName);
            return;
        }
        // Make the recovery record durable before changing any Explorer position.
        using (
            var stream = new FileStream(
                fileName + ".tmp",
                FileMode.Create,
                FileAccess.Write,
                FileShare.None
            )
        )
        {
            JsonSerializer.Serialize(stream, records);
            stream.Flush(true);
        }
        File.Move(fileName + ".tmp", fileName, true);
    }
}
