using System.Diagnostics;
using System.Text;

namespace SurfaceStudioPro.Core.Infrastructure;

public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr, bool TimedOut)
{
    public bool Success => !TimedOut && ExitCode == 0;
}

public static class ProcessRunner
{
    static ProcessRunner()
    {
        try { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); } catch { }
    }

    private static Encoding ConsoleEncoding()
    {
        try { return Encoding.GetEncoding((int)Native.GetOEMCP()); } catch { return Encoding.UTF8; }
    }

    /// <summary>Runs a Windows command-line tool without a window and captures its output.</summary>
    public static async Task<ProcessResult> RunAsync(string fileName, string arguments, int timeoutMs = 20000, CancellationToken ct = default)
    {
        var enc = ConsoleEncoding();
        var psi = new ProcessStartInfo(fileName, arguments)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = enc, StandardErrorEncoding = enc,
        };
        using var p = new Process { StartInfo = psi };
        try { p.Start(); }
        catch (Exception ex) { return new ProcessResult(-1, "", ex.Message, false); }

        var so = p.StandardOutput.ReadToEndAsync();
        var se = p.StandardError.ReadToEndAsync();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        try { await p.WaitForExitAsync(cts.Token).ConfigureAwait(false); }
        catch (OperationCanceledException)
        {
            try { p.Kill(true); } catch { }
            return new ProcessResult(-1, "", "cancelled", !ct.IsCancellationRequested);
        }
        return new ProcessResult(p.ExitCode, await so.ConfigureAwait(false), await se.ConfigureAwait(false), false);
    }
}
