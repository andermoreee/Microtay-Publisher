// UAX #9 bidi through the system ICU C API (ubidi_*).
// Windows 10 1903+ ships ICU as icu.dll with unversioned exports; Linux ships libicuuc.so.NN with
// version-suffixed exports (ubidi_open_74). Both expose the same functions.
using System.Runtime.InteropServices;

namespace Microtay.Text;

public readonly record struct BidiRun(int Start, int Length, bool Rtl);

/// <summary>UAX #9 via the system ICU library (ADR-0006).</summary>
public static unsafe class IcuBidi
{
    static readonly delegate* unmanaged<IntPtr> open;
    static readonly delegate* unmanaged<IntPtr, void> close;
    static readonly delegate* unmanaged<IntPtr, char*, int, byte, byte*, int*, void> setPara;
    static readonly delegate* unmanaged<IntPtr, int*, int> countRuns;
    static readonly delegate* unmanaged<IntPtr, int, int*, int*, int> getVisualRun;
    static readonly delegate* unmanaged<char*, int, int> getBaseDirection;
    public static string Library { get; }

    static IcuBidi()
    {
        var (lib, suffix, name) = Load();
        Library = name;
        IntPtr Sym(string s) => NativeLibrary.GetExport(lib, s + suffix);
        open = (delegate* unmanaged<IntPtr>)Sym("ubidi_open");
        close = (delegate* unmanaged<IntPtr, void>)Sym("ubidi_close");
        setPara = (delegate* unmanaged<IntPtr, char*, int, byte, byte*, int*, void>)Sym("ubidi_setPara");
        countRuns = (delegate* unmanaged<IntPtr, int*, int>)Sym("ubidi_countRuns");
        getVisualRun = (delegate* unmanaged<IntPtr, int, int*, int*, int>)Sym("ubidi_getVisualRun");
        getBaseDirection = (delegate* unmanaged<char*, int, int>)Sym("ubidi_getBaseDirection");
    }

    static (IntPtr lib, string suffix, string name) Load()
    {
        if (OperatingSystem.IsWindows() && NativeLibrary.TryLoad("icu.dll", out var win)) return (win, "", "icu.dll");
        for (int v = 90; v >= 50; v--)
        {
            var name = OperatingSystem.IsMacOS() ? $"libicuuc.{v}.dylib" : $"libicuuc.so.{v}";
            if (NativeLibrary.TryLoad(name, out var h))
                return (h, NativeLibrary.TryGetExport(h, "ubidi_open", out _) ? "" : "_" + v, name);
        }
        throw new DllNotFoundException("ICU (icu.dll / libicuuc) not found");
    }

    /// <summary>Visual runs of one paragraph. paragraphRtl: base direction (UAX #9 paragraph level 1 or 0).</summary>
    public static List<BidiRun> VisualRuns(string text, bool paragraphRtl)
    {
        var result = new List<BidiRun>();
        IntPtr bidi = open();
        try
        {
            int err = 0;
            fixed (char* p = text)
            {
                setPara(bidi, p, text.Length, paragraphRtl ? (byte)1 : (byte)0, null, &err);
                if (err > 0) throw new InvalidOperationException($"ubidi_setPara error {err}");
                int n = countRuns(bidi, &err);
                if (err > 0) throw new InvalidOperationException($"ubidi_countRuns error {err}");
                for (int i = 0; i < n; i++)
                {
                    int start, length;
                    int dir = getVisualRun(bidi, i, &start, &length);
                    result.Add(new BidiRun(start, length, dir == 1));
                }
            }
        }
        finally { close(bidi); }
        return result;
    }

    /// <summary>
    /// Direction of the first strong character (UAX #9 P2–P3): true = RTL, false = LTR, null = no strong
    /// character (digits, punctuation only).
    /// </summary>
    public static bool? FirstStrongIsRtl(string text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        fixed (char* p = text)
        {
            return getBaseDirection(p, text.Length) switch { 0 => false, 1 => true, _ => null };
        }
    }
}
