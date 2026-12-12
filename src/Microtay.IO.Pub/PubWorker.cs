using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;

namespace Microtay.IO.Pub;

/// <summary>
/// Runs libmspub in a separate process, so that a file that crashes or hangs the native reader cannot take
/// the editor (and the user's unsaved work) down with it.
///
/// Protocol: the parent writes the .pub bytes to the worker's stdin and closes it. The worker writes a 4-byte
/// little-endian status, then the JSON (UTF-8) to stdout, and exits with 0. Exit code 3 = the native library
/// could not be loaded. Any other ending (crash, non-zero exit, no output) is a failure on this file.
/// </summary>
public static class PubWorker
{
    public const int ExitOk = 0, ExitNoLibrary = 3;

    /// <summary>The worker side: call from a process started with the worker command.</summary>
    public static int Serve(Stream stdin, Stream stdout)
    {
        using var ms = new MemoryStream();
        stdin.CopyTo(ms);
        string? json;
        PubBridgeStatus status;
        try { json = PubBridge.ToJson(ms.GetBuffer().AsSpan(0, (int)ms.Length), out status); }
        catch (DllNotFoundException) { return ExitNoLibrary; }
        Span<byte> head = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(head, json is null ? -1 - (int)status : (int)status);
        stdout.Write(head);
        if (json is not null) stdout.Write(Encoding.UTF8.GetBytes(json));
        stdout.Flush();
        return ExitOk;
    }
}

/// <summary>How to start the worker: a program and the arguments that put it in worker mode.</summary>
public sealed record PubWorkerCommand(string FileName, IReadOnlyList<string> Arguments, TimeSpan Timeout)
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(60);

    /// <summary>The parent side: runs the worker on the file. Throws <see cref="InvalidDataException"/> if it fails on this file.</summary>
    public string? ToJson(byte[] pubFile, out PubBridgeStatus status)
    {
        var psi = new ProcessStartInfo(FileName)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false, CreateNoWindow = true,
        };
        foreach (var a in Arguments) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new InvalidDataException("לא ניתן היה להפעיל את רכיב הקריאה של Publisher.");
        var output = new MemoryStream();
        var readOut = p.StandardOutput.BaseStream.CopyToAsync(output);
        var readErr = p.StandardError.ReadToEndAsync();
        // Written on another thread: a worker that stops reading must not block us past the timeout.
        var writeIn = Task.Run(() =>
        {
            try
            {
                p.StandardInput.BaseStream.Write(pubFile);
                p.StandardInput.Close();
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException) { /* the worker ended early; its exit code tells why */ }
        });

        if (!p.WaitForExit(Timeout))
        {
            try { p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            p.WaitForExit();
            throw new InvalidDataException($"קריאת הקובץ נעצרה אחרי {Timeout.TotalSeconds:0} שניות. הקובץ לא שונה.");
        }
        p.WaitForExit(); // drains the redirected streams
        try { Task.WaitAll([readOut, readErr, writeIn], TimeSpan.FromSeconds(10)); }
        catch (AggregateException) { /* the streams closed with the worker */ }

        if (p.ExitCode == PubWorker.ExitNoLibrary) throw new DllNotFoundException("pubbridge");
        var bytes = output.ToArray();
        if (p.ExitCode != PubWorker.ExitOk || bytes.Length < 4)
            throw new InvalidDataException($"רכיב הקריאה של Publisher נעצר על הקובץ הזה (קוד {p.ExitCode}). הקובץ לא שונה.");
        int code = BinaryPrimitives.ReadInt32LittleEndian(bytes);
        if (code < 0) { status = (PubBridgeStatus)(-1 - code); return null; }
        status = (PubBridgeStatus)code;
        return Encoding.UTF8.GetString(bytes, 4, bytes.Length - 4);
    }
}
