using System.Runtime.InteropServices;

namespace Microtay.IO.Pub;

public enum PubBridgeStatus { Ok = 0, Unsupported = 1, ParseFailed = 2, InternalError = 3 }

/// <summary>P/Invoke wrapper for native/pubbridge (libmspub). See native/pubbridge/pubbridge.h.</summary>
public static partial class PubBridge
{
    const string Lib = "pubbridge";

    public static int Version => mtp_pub_bridge_version();

    /// <summary>Runs libmspub and returns its drawing events as JSON. With ParseFailed the JSON may hold a partial result.</summary>
    public static string? ToJson(ReadOnlySpan<byte> pubFile, out PubBridgeStatus status)
    {
        IntPtr p = mtp_pub_to_json(pubFile, (nuint)pubFile.Length, out int s);
        status = (PubBridgeStatus)s;
        if (p == IntPtr.Zero) return null;
        try { return Marshal.PtrToStringUTF8(p); }
        finally { mtp_pub_free(p); }
    }

    [LibraryImport(Lib)] private static partial int mtp_pub_bridge_version();
    [LibraryImport(Lib)] private static partial IntPtr mtp_pub_to_json(ReadOnlySpan<byte> data, nuint size, out int status);
    [LibraryImport(Lib)] private static partial void mtp_pub_free(IntPtr p);
}
