using System.Diagnostics;
using System.Text.Json;
using SurfaceStudioPro.Core.Advisor;
using SurfaceStudioPro.Core.Infrastructure;

namespace SurfaceStudioPro.Core;

/// <summary>Headless smoke test of every read-only service (nothing is changed or deleted). Run on Windows via
/// "SurfaceStudioPro.exe --selftest result.json". Each check records success/failure and timing.</summary>
public static class SelfTest
{
    public static async Task<int> RunAsync(string outFile)
    {
        var results = new List<object>();
        int failures = 0;
        var root = Path.Combine(Path.GetTempPath(), "SurfaceStudioPro-selftest-" + Guid.NewGuid().ToString("N"));
        var hub = new ServiceHub(new AppPaths(root));

        async Task Check(string name, Func<Task<string>> body)
        {
            var sw = Stopwatch.StartNew();
            try { var detail = await body(); results.Add(new { name, ok = true, ms = sw.ElapsedMilliseconds, detail }); }
            catch (Exception ex) { failures++; results.Add(new { name, ok = false, ms = sw.ElapsedMilliseconds, detail = ex.GetType().Name + ": " + ex.Message }); }
        }

        await Check("system-monitor", () => Task.Run(() =>
        {
            hub.Monitor.Sample(); Thread.Sleep(500);
            var s = hub.Monitor.Sample();
            return $"cpu={s.CpuName}; load={s.CpuPercent:0.#}%; ram={s.RamPercent:0.#}%; gpu={(s.GpuPercent?.ToString("0.#") ?? "n/a")}";
        }));
        await Check("battery", async () =>
        {
            var b = await hub.Battery.ReadWithFallbackAsync();
            return $"present={b.Present}; health={b.HealthPercent?.ToString() ?? "n/a"}; design={b.DesignCapacityMWh}; full={b.FullChargeCapacityMWh}; cycles={b.CycleCount}; source={b.Source}";
        });
        await Check("startup-list", () => Task.Run(() =>
        {
            var e = hub.Startup.GetEntries();
            return $"{e.Count} entries, {e.Count(x => x.IsProtected)} protected";
        }));
        await Check("storage-scan", async () =>
        {
            var cats = await hub.Storage.ScanAsync(true, null, CancellationToken.None);
            return string.Join("; ", cats.Select(c => $"{c.Id}={c.Bytes}B"));
        });
        await Check("boost-analyze", async () =>
        {
            var p = await hub.Boost.AnalyzeAsync();
            return $"{p.Changes.Count} proposals, {p.Findings.Count} findings";
        });
        await Check("diagnostics", async () =>
        {
            var s = await hub.Diagnostics.RunAsync(null, CancellationToken.None);
            return string.Join("; ", s.Select(x => $"{x.Id}:{x.Items.Count}"));
        });
        await Check("advisor", () => Task.FromResult(
            $"{AdvisorEngine.Evaluate(new AdvisorInput(10, 40, 8UL << 30, 50, 100L << 30, false, null, null, true, Array.Empty<(string, long)>(), 0, 2, 0, null)).Count} recommendations"));

        var proc = Process.GetCurrentProcess();
        var report = new { machine = Environment.MachineName.Length > 0, os = Environment.OSVersion.VersionString, failures, workingSetMB = proc.WorkingSet64 / 1048576.0, results };
        File.WriteAllText(outFile, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        try { Directory.Delete(root, true); } catch { }
        return failures == 0 ? 0 : 1;
    }
}
