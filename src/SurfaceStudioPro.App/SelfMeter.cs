using System.IO;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;

namespace SurfaceStudioPro.App;

/// <summary>"SurfaceStudioPro.exe --selfmeter 30 out.json": runs the real UI, lets it settle, then records
/// startup time, memory and idle CPU for the given number of seconds and exits. Used for honest measurements.</summary>
public static class SelfMeter
{
    public static void Attach(MainWindow window, int seconds, string outFile)
    {
        var proc = Process.GetCurrentProcess();
        double startupMs = 0;
        window.ContentRendered += (_, _) =>
        {
            startupMs = (DateTime.Now - proc.StartTime).TotalMilliseconds;
            var settle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            settle.Tick += (_, _) =>
            {
                settle.Stop();
                proc.Refresh();
                var cpu0 = proc.TotalProcessorTime; var t0 = DateTime.UtcNow;
                var end = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
                end.Tick += (_, _) =>
                {
                    end.Stop();
                    proc.Refresh();
                    var cpuSec = (proc.TotalProcessorTime - cpu0).TotalSeconds;
                    var wall = (DateTime.UtcNow - t0).TotalSeconds;
                    var result = new
                    {
                        note = "Measured on the machine that ran this command; dashboard page visible, window not minimized.",
                        startupToFirstRenderMs = Math.Round(startupMs),
                        workingSetMB = Math.Round(proc.WorkingSet64 / 1048576.0, 1),
                        privateMB = Math.Round(proc.PrivateMemorySize64 / 1048576.0, 1),
                        measuredSeconds = Math.Round(wall, 1),
                        avgCpuPercentOfOneCore = Math.Round(cpuSec / wall * 100, 2),
                        logicalProcessors = Environment.ProcessorCount,
                    };
                    File.WriteAllText(outFile, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
                    Application.Current.Shutdown();
                };
                end.Start();
            };
            settle.Start();
        };
    }
}
