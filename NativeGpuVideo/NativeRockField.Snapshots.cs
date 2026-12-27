using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Singularity.NativeGpuVideo
{
    internal sealed partial class NativeRockField
    {
        internal string Snapshot()
        {
            return JsonSerializer.Serialize(new SnapshotData
            {
                W = width,
                H = height,
                Clock = clock,
                Next = next,
                NextGraze = nextGraze,
                Serial = serial,
                Rng = rng,
                Items = items.GetRange(0, Math.Min(items.Count, SnapshotLimit))
            }, JsonOptions);
        }

        internal bool Restore(string json, int W, int H)
        {
            using JsonDocument? document = Parse(json);
            if (document == null)
                return false;

            JsonElement q = document.RootElement;
            JsonElement savedItems = Property(q, "items");
            double oldWidth = Number(Property(q, "W"));
            double oldHeight = Number(Property(q, "H"));
            if (savedItems.ValueKind != JsonValueKind.Array ||
                savedItems.GetArrayLength() > SnapshotLimit ||
                !(oldWidth > 0 && oldHeight > 0))
            {
                return false;
            }

            double sx = W / oldWidth;
            double sy = H / oldHeight;
            var restored = new List<Rock>(savedItems.GetArrayLength());

            foreach (JsonElement element in savedItems.EnumerateArray())
            {
                if (!IsFiniteNumber(Property(element, "x")) ||
                    !IsFiniteNumber(Property(element, "y")) ||
                    !IsFiniteNumber(Property(element, "a")) ||
                    !IsFiniteNumber(Property(element, "z")))
                {
                    continue;
                }

                Rock? o = DeserializeRock(element);
                if (o == null || (o.State != "entry" && o.State != "drift" && o.State != "capture"))
                    continue;

                o.X *= sx;
                o.Y *= sy;
                if (o.Entry is EntryData e)
                {
                    e.X *= sx;
                    e.Y *= sy;
                }

                if (o.Capture is CaptureData c)
                    c.R *= Math.Min(sx, sy);

                restored.Add(o);
            }

            width = W;
            height = H;
            clock = NumberOr(q, "clock", 0);
            next = NumberOr(q, "next", clock);
            nextGraze = NumberOr(q, "nextGraze", clock + 40);
            serial = unchecked((int)ToUInt32(Number(Property(q, "serial"))));
            rng = ToUInt32(Number(Property(q, "rng")));
            seeded = true;
            items.Clear();
            items.AddRange(restored);
            return true;
        }

        internal void Reform(int W, int H, RockSettings s, double disk, string previous)
        {
            var v = Geometry(W, H, s);
            items.Clear();
            seeded = true;
            width = W;
            height = H;
            next = clock + 5;
            nextGraze = clock + 45;

            using JsonDocument? document = Parse(previous);
            if (document == null)
                return;

            JsonElement savedItems = Property(document.RootElement, "items");
            if (savedItems.ValueKind != JsonValueKind.Array)
                return;

            int remaining = RockCount(s);
            foreach (JsonElement element in savedItems.EnumerateArray())
            {
                if (remaining-- == 0)
                    break;

                Rock? o = DeserializeRock(element);
                if (o == null)
                    continue;

                o.State = "drift";
                o.Scale = 1;
                o.Capture = null;
                o.Graze = null;
                o.Entry = null;
                o.Pinned = false;
                o.Size = SizeOf(o, W, H, s);
                o.X = v.Cx;
                o.Y = v.Cy;
                items.Add(o);
            }
        }

        internal void RestorePath(int W, int H, RockSettings s, double disk, double t, bool exit = false)
        {
            var v = Geometry(W, H, s);
            foreach (Rock o in items)
            {
                var dest = Orbit(o, W, H, s, disk);
                double dx = dest.X - v.Cx;
                double dy = dest.Y - v.Cy;
                double a = Math.Atan2(dy, dx);
                double n = Rnd(o.Id + 910.0);
                double m = Rnd(o.Id + 911.0);
                double z = Rnd(o.Id + 912.0);
                double u = Clamp((t - 2.35 - .1 - .36 * n) / (2.35 + .2 * m));
                double b = 1 - Math.Pow(1 - u, 3);
                double spread = a + Math.PI + (m - .5) * .65;
                double cos = Math.Cos(spread);
                double sin = Math.Sin(spread);
                double far = (exit ? 3.5 : 1) * Math.Min(
                    W * .47 / Math.Max(.035, Math.Abs(cos)),
                    H * .47 / Math.Max(.035, Math.Abs(sin))) * (.78 + .22 * z);

                double sx = cos * far * b;
                double sy = sin * far * b;
                double ex = W * .43;
                double ey = H * .43;
                double settle = exit ? 0 : Smooth(Clamp((t - 5.15 - .65 * z) / (14.15 - .65 * z)));
                double phase = Math.Atan2(sy / ey, sx / ex);
                double radius = Clamp(Hypot(sx / ex, sy / ey), .18, .95) * (.66 + .34 * z);
                double angle = phase + Tau * (.72 + .90 * n) * settle +
                    Math.Sin(Math.PI * settle) * (m - .5) * 1.35;
                double enter = Smooth(Clamp(settle / .12));
                double locked = Smooth(Clamp((settle - .12) / .88));

                o.X = v.Cx + (sx * (1 - enter) + Math.Cos(angle) * radius * ex * enter) *
                    (1 - locked) + dx * locked;
                o.Y = v.Cy + (sy * (1 - enter) + Math.Sin(angle) * radius * ey * enter) *
                    (1 - locked) + dy * locked;
                o.Scale = t >= 19.3 ? 1 : Smooth(Clamp(u / .12)) * (.24 + .76 * Smooth(u)) *
                    (exit ? 1 - Smooth(Clamp((t - 4.3) / 1.3)) : 1);

                if (t >= 19.3)
                {
                    o.X = dest.X;
                    o.Y = dest.Y;
                }
            }
        }

        private static JsonDocument? Parse(string? json)
        {
            if (json == null)
                return null;

            try
            {
                return JsonDocument.Parse(json);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static Rock? DeserializeRock(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object)
                return null;

            try
            {
                return element.Deserialize<Rock>(JsonOptions);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static JsonElement Property(JsonElement obj, string name)
        {
            return obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out JsonElement value)
                ? value
                : default;
        }

        private static bool IsFiniteNumber(JsonElement value)
        {
            return value.ValueKind == JsonValueKind.Number &&
                value.TryGetDouble(out double number) && double.IsFinite(number);
        }

        private static double NumberOr(JsonElement obj, string name, double fallback)
        {
            double value = Number(Property(obj, name));
            return value == 0 || double.IsNaN(value) ? fallback : value;
        }

        private static double Number(JsonElement value)
        {
            switch (value.ValueKind)
            {
                case JsonValueKind.Number:
                    return value.TryGetDouble(out double number) ? number : double.NaN;
                case JsonValueKind.True:
                    return 1;
                case JsonValueKind.False:
                case JsonValueKind.Null:
                    return 0;
                case JsonValueKind.String:
                    string text = value.GetString()!.Trim();
                    if (text.Length == 0)
                        return 0;

                    return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture,
                        out double parsed) ? parsed : double.NaN;
                default:
                    return double.NaN;
            }
        }

        private static uint ToUInt32(double value)
        {
            if (!double.IsFinite(value))
                return 0;

            double remainder = Math.Truncate(value) % UintRange;
            return (uint)(remainder < 0 ? remainder + UintRange : remainder);
        }

        private sealed class SnapshotData
        {
            [JsonPropertyName("W")]
            public int W;

            [JsonPropertyName("H")]
            public int H;

            public double Clock;
            public double Next;
            public double NextGraze;
            public int Serial;
            public uint Rng;
            public List<Rock> Items = new();
        }

        private sealed class JavaScriptDoubleConverter : JsonConverter<double>
        {
            public override double Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            {
                return reader.TokenType == JsonTokenType.Null ? 0 : reader.GetDouble();
            }

            public override void Write(Utf8JsonWriter writer, double value, JsonSerializerOptions options)
            {
                if (double.IsFinite(value))
                    writer.WriteNumberValue(value);
                else
                    writer.WriteNullValue();
            }
        }
    }
}
