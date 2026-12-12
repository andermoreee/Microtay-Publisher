using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microtay.Document;

namespace Microtay.IO.Native;

/// <summary>
/// The native Microtay format (.mtp), ADR-0009. A zip package:
/// <list type="bullet">
/// <item><c>manifest.json</c>: format version, app, and SHA-256 of every other entry</item>
/// <item><c>document.json</c>: the publication model</item>
/// <item><c>assets/&lt;n&gt;</c>: images and fonts, byte-for-byte</item>
/// <item><c>foreign/&lt;n&gt;</c>: data from imported files kept unchanged, e.g. the original .pub (ADR-0004)</item>
/// </list>
/// Pre-release format: version 0.x files are not guaranteed to open in version 1.
/// </summary>
public static class MtpPackage
{
    public const int FormatMajor = 0;
    public const int FormatMinor = 1;
    public const string Extension = ".mtp";

    public static JsonSerializerOptions JsonOptions { get; } = CreateOptions();

    public static void Write(Publication doc, Stream output)
    {
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        var hashes = new JsonObject();
        void Add(string name, byte[] bytes, CompressionLevel level = CompressionLevel.Optimal)
        {
            var e = zip.CreateEntry(name, level);
            using (var s = e.Open()) s.Write(bytes);
            hashes[name] = Convert.ToHexString(SHA256.HashData(bytes));
        }

        Add("document.json", JsonSerializer.SerializeToUtf8Bytes(doc, JsonOptions));
        var assetIndex = new JsonObject();
        int n = 0;
        foreach (var (id, bytes) in doc.Assets.OrderBy(a => a.Key, StringComparer.Ordinal))
        {
            var entry = $"assets/{n++}";
            assetIndex[entry] = id;
            Add(entry, bytes, CompressionLevel.Fastest);
        }
        var foreignIndex = new JsonArray();
        n = 0;
        foreach (var f in doc.Foreign)
        {
            var entry = $"foreign/{n++}";
            foreignIndex.Add(new JsonObject { ["entry"] = entry, ["sourceFormat"] = f.SourceFormat, ["key"] = f.Key });
            Add(entry, f.Bytes, CompressionLevel.Fastest);
        }
        var manifest = new JsonObject
        {
            ["format"] = "microtay-publication",
            ["version"] = $"{FormatMajor}.{FormatMinor}",
            ["generator"] = "Microtay's Publisher",
            ["assets"] = assetIndex,
            ["foreign"] = foreignIndex,
            ["sha256"] = hashes,
        };
        var m = zip.CreateEntry("manifest.json");
        using var ms = m.Open();
        JsonSerializer.Serialize(ms, manifest, new JsonSerializerOptions { WriteIndented = true });
    }

    public static Publication Read(Stream input)
    {
        using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        byte[] Entry(string name)
        {
            var e = zip.GetEntry(name) ?? throw new InvalidDataException($"הקובץ פגום: חסר הרכיב {name}.");
            using var s = e.Open();
            using var mem = new MemoryStream();
            s.CopyTo(mem);
            return mem.ToArray();
        }

        var manifest = JsonNode.Parse(Entry("manifest.json"))!.AsObject();
        if ((string?)manifest["format"] != "microtay-publication")
            throw new InvalidDataException("הקובץ אינו פרסום של Microtay.");
        var version = ((string?)manifest["version"] ?? "").Split('.');
        if (version.Length != 2 || !int.TryParse(version[0], out var major) || major != FormatMajor)
            throw new InvalidDataException($"הקובץ נשמר בגרסת תבנית {manifest["version"]}, שגרסה זו של התוכנה אינה יכולה לפתוח.");

        var hashes = manifest["sha256"]?.AsObject();
        byte[] Checked(string name)
        {
            var bytes = Entry(name);
            if ((string?)hashes?[name] is { } h && !h.Equals(Convert.ToHexString(SHA256.HashData(bytes)), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"הקובץ פגום: הרכיב {name} שונה מהצפוי.");
            return bytes;
        }

        var doc = JsonSerializer.Deserialize<Publication>(Checked("document.json"), JsonOptions)
                  ?? throw new InvalidDataException("הקובץ פגום: מסמך ריק.");
        foreach (var (entry, id) in manifest["assets"]?.AsObject() ?? new JsonObject())
            doc.Assets[(string)id!] = Checked(entry);
        foreach (var f in manifest["foreign"]?.AsArray() ?? new JsonArray())
            doc.Foreign.Add(new ForeignData((string)f!["sourceFormat"]!, (string)f["key"]!, Checked((string)f["entry"]!)));
        return doc;
    }

    public static Publication Load(string path)
    {
        using var f = File.OpenRead(path);
        return Read(f);
    }

    /// <summary>
    /// Saves atomically (ADR-0004): writes a temporary file next to the target, then replaces the target.
    /// The previous file is kept as a backup until the replacement has succeeded.
    /// </summary>
    public static void Save(Publication doc, string path)
    {
        var full = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(full)!;
        var tmp = Path.Combine(dir, $"~{Path.GetFileName(full)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write))
            {
                Write(doc, f);
                f.Flush(flushToDisk: true);
            }
            using (var check = File.OpenRead(tmp)) Read(check); // never replace a good file with one we can't read back
            if (File.Exists(full))
            {
                var bak = Path.Combine(dir, $"~{Path.GetFileName(full)}.bak");
                File.Replace(tmp, full, bak, ignoreMetadataErrors: true);
                File.Delete(bak);
            }
            else File.Move(tmp, full);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    static JsonSerializerOptions CreateOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            if (info.Type == typeof(Publication))
                foreach (var p in info.Properties.Where(p => p.Name is "Assets" or "Foreign").ToList())
                    info.Properties.Remove(p); // stored as separate zip entries
            if (info.Type == typeof(Shape))
                info.PolymorphismOptions = new JsonPolymorphismOptions
                {
                    TypeDiscriminatorPropertyName = "$type",
                    DerivedTypes =
                    {
                        new(typeof(TextFrame), "text"), new(typeof(PictureFrame), "picture"), new(typeof(AutoShape), "shape"),
                        new(typeof(GroupShape), "group"), new(typeof(TableShape), "table"),
                    },
                };
            if (info.Type == typeof(ColorRef))
                info.PolymorphismOptions = new JsonPolymorphismOptions
                {
                    TypeDiscriminatorPropertyName = "$type",
                    DerivedTypes = { new(typeof(RgbColor), "rgb"), new(typeof(SchemeColor), "scheme") },
                };
            if (info.Type == typeof(PictureFrame))
            {
                // (double,double,double,double) crop tuple: serialize as an array.
                var crop = info.Properties.Single(p => p.Name == "Crop");
                crop.CustomConverter = new CropConverter();
            }
        });
        var o = new JsonSerializerOptions
        {
            TypeInfoResolver = resolver,
            WriteIndented = false,
            Converters = { new JsonStringEnumConverter(), new EmuConverter(), new ObjectIdConverter(), new IdAllocatorConverter() },
        };
        o.MakeReadOnly();
        return o;
    }

    sealed class EmuConverter : JsonConverter<Emu>
    {
        public override Emu Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => new(r.GetInt64());
        public override void Write(Utf8JsonWriter w, Emu v, JsonSerializerOptions o) => w.WriteNumberValue(v.Value);
    }

    sealed class ObjectIdConverter : JsonConverter<ObjectId>
    {
        public override ObjectId Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => new(r.GetInt64());
        public override void Write(Utf8JsonWriter w, ObjectId v, JsonSerializerOptions o) => w.WriteNumberValue(v.Value);
        public override ObjectId ReadAsPropertyName(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => new(long.Parse(r.GetString()!));
        public override void WriteAsPropertyName(Utf8JsonWriter w, ObjectId v, JsonSerializerOptions o) => w.WritePropertyName(v.Value.ToString());
    }

    sealed class IdAllocatorConverter : JsonConverter<IdAllocator>
    {
        public override IdAllocator Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => new(r.GetInt64());
        public override void Write(Utf8JsonWriter w, IdAllocator v, JsonSerializerOptions o) => w.WriteNumberValue(v.NextValue);
    }

    sealed class CropConverter : JsonConverter<(double, double, double, double)>
    {
        public override (double, double, double, double) Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
        {
            var a = JsonSerializer.Deserialize<double[]>(ref r) ?? [0, 0, 0, 0];
            return (a[0], a[1], a[2], a[3]);
        }
        public override void Write(Utf8JsonWriter w, (double, double, double, double) v, JsonSerializerOptions o) =>
            JsonSerializer.Serialize(w, new[] { v.Item1, v.Item2, v.Item3, v.Item4 });
    }
}
