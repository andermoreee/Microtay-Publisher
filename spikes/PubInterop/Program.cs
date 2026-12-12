// Spike B: call the native libmspub bridge from C# and summarise each corpus file.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

if (args.Length < 1) { Console.Error.WriteLine("usage: PubInterop <dir-with-pub-files> [dump-dir]"); return 2; }
Console.WriteLine($"bridge version {Native.mtp_pub_bridge_version()}");
int ok = 0, unsupported = 0, failed = 0;
foreach (var path in Directory.GetFiles(args[0], "*.pub").Order())
{
    var bytes = File.ReadAllBytes(path);
    var sw = Stopwatch.StartNew();
    var json = PubBridge.ToJson(bytes, out int status);
    sw.Stop();
    var name = Path.GetFileName(path);
    if (status == 1) { unsupported++; Console.WriteLine($"{name,-30} UNSUPPORTED"); continue; }
    if (json is null) { failed++; Console.WriteLine($"{name,-30} FAILED status={status}"); continue; }
    if (status == 2) { failed++; Console.Write("PARTIAL "); } else ok++;
    if (args.Length > 1) { Directory.CreateDirectory(args[1]); File.WriteAllText(Path.Combine(args[1], name + ".json"), json); }
    using var doc = JsonDocument.Parse(json);
    var ops = doc.RootElement.EnumerateArray().GroupBy(e => e.GetProperty("op").GetString()!).ToDictionary(g => g.Key, g => g.Count());
    int chars = doc.RootElement.EnumerateArray().Where(e => e.GetProperty("op").GetString() == "insertText")
        .Sum(e => e.GetProperty("text").GetString()!.Length);
    int n(string k) => ops.GetValueOrDefault(k);
    Console.WriteLine($"{name,-30} {sw.ElapsedMilliseconds,4} ms  pages={n("startPage")} masters={n("startMasterPage")} " +
        $"text={n("startTextObject")} chars={chars} paths={n("drawPath")} rects={n("drawRectangle")} ellipses={n("drawEllipse")} " +
        $"polys={n("drawPolygon") + n("drawPolyline")} images={n("drawGraphicObject")} tables={n("startTableObject")} " +
        $"groups={n("openGroup")} fonts={n("defineEmbeddedFont")} events={doc.RootElement.GetArrayLength()}");
}
Console.WriteLine($"\nsummary: {ok} imported, {unsupported} unsupported, {failed} failed or partial");
return failed == 0 ? 0 : 1;

static class PubBridge
{
    public static string? ToJson(byte[] data, out int status)
    {
        IntPtr p = Native.mtp_pub_to_json(data, (nuint)data.Length, out status);
        if (p == IntPtr.Zero) return null;
        try { return Marshal.PtrToStringUTF8(p); }
        finally { Native.mtp_pub_free(p); }
    }
}

static partial class Native
{
    const string Lib = "pubbridge";
    [LibraryImport(Lib)] public static partial int mtp_pub_bridge_version();
    [LibraryImport(Lib)] public static partial IntPtr mtp_pub_to_json(byte[] data, nuint size, out int status);
    [LibraryImport(Lib)] public static partial void mtp_pub_free(IntPtr p);
}
