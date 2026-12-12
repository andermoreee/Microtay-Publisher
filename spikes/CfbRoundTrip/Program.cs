// Spike A: can we read every stream of a .pub compound file and write an equivalent file
// without losing any bytes? Checks, for each corpus file:
//   1. enumerate all storages/streams (names, sizes, CLSIDs);
//   2. copy the whole tree into a new compound file;
//   3. re-open the copy and compare every stream byte-for-byte and every storage CLSID.
using System.Security.Cryptography;
using OpenMcdf;

if (args.Length < 2) { Console.Error.WriteLine("usage: CfbRoundTrip <corpus-dir> <out-dir>"); return 2; }
Directory.CreateDirectory(args[1]);
int ok = 0, fail = 0, rejected = 0;
foreach (var path in Directory.GetFiles(args[0], "*.pub").Order())
{
    var name = Path.GetFileName(path);
    Dictionary<string, string> original;
    try { original = Snapshot(path); }
    catch (Exception e) { rejected++; Console.WriteLine($"REJECTED {name}: {e.GetType().Name}: {e.Message}"); continue; }

    var copyPath = Path.Combine(args[1], name);
    using (var src = RootStorage.OpenRead(path))
    using (var dst = RootStorage.Create(copyPath))
    {
        dst.CLSID = src.CLSID;
        CopyStorage(src, dst);
        dst.Flush();
    }
    var copy = Snapshot(copyPath);
    var diffs = original.Keys.Union(copy.Keys)
        .Where(k => !original.TryGetValue(k, out var a) || !copy.TryGetValue(k, out var b) || a != b).ToList();
    if (diffs.Count == 0) { ok++; Console.WriteLine($"OK       {name}: {original.Count} entries identical"); }
    else { fail++; Console.WriteLine($"DIFF     {name}: {string.Join(", ", diffs)}"); }
}
Console.WriteLine($"\nsummary: {ok} identical, {fail} different, {rejected} rejected");
return fail == 0 ? 0 : 1;

static void CopyStorage(Storage src, Storage dst)
{
    foreach (var e in src.EnumerateEntries())
    {
        if (e.Type == EntryType.Storage)
        {
            var s = src.OpenStorage(e.Name);
            var d = dst.CreateStorage(e.Name);
            d.CLSID = s.CLSID;
            CopyStorage(s, d);
        }
        else
        {
            using var sIn = src.OpenStream(e.Name);
            using var sOut = dst.CreateStream(e.Name);
            sIn.CopyTo(sOut);
        }
    }
}

// path -> "S:<clsid>" for storages, "F:<size>:<sha256>" for streams
static Dictionary<string, string> Snapshot(string file)
{
    var map = new Dictionary<string, string>();
    using var root = RootStorage.OpenRead(file);
    map["/"] = "S:" + root.CLSID;
    Walk(root, "", map);
    return map;
}

static void Walk(Storage st, string prefix, Dictionary<string, string> map)
{
    foreach (var e in st.EnumerateEntries())
    {
        var p = prefix + "/" + e.Name.Replace("\u0001", "\\x01").Replace("\u0005", "\\x05");
        if (e.Type == EntryType.Storage)
        {
            var s = st.OpenStorage(e.Name);
            map[p] = "S:" + s.CLSID;
            Walk(s, p, map);
        }
        else
        {
            using var s = st.OpenStream(e.Name);
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            map[p] = $"F:{ms.Length}:{Convert.ToHexString(SHA256.HashData(ms.ToArray()))[..16]}";
        }
    }
}
