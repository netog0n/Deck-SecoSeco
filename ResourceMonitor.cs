using System.Diagnostics;

namespace DeckSecoSeco;

/// <summary>
/// Mede CPU e RAM do programa e dos processos do WebView2. Só é consultado enquanto o painel está aberto,
/// então não gasta nada no resto do tempo.
/// </summary>
internal sealed class ResourceMonitor
{
    private const int HistorySize = 60;

    private readonly Dictionary<int, TimeSpan> _cpuTimes = new();
    private readonly List<double> _history = new();
    private DateTime _lastSampleUtc = DateTime.MinValue;

    public int Cores { get; } = Math.Max(1, Environment.ProcessorCount);
    public bool HasCpu { get; private set; }
    public double Cpu { get; private set; }
    public long AppBytes { get; private set; }
    public long WebBytes { get; private set; }
    public long TotalBytes { get; } = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
    public long RamBytes => AppBytes + WebBytes;
    public IReadOnlyList<double> History => _history;

    /// <summary>Lê o uso atual. A CPU precisa de duas leituras para ser calculada.</summary>
    public void Sample()
    {
        var now = DateTime.UtcNow;
        int self = Environment.ProcessId;

        var pids = new List<int> { self };
        pids.AddRange(ProcessTuner.Descendants(self));

        double cpuSeconds = 0;
        long app = 0, web = 0;
        var alive = new HashSet<int>();

        foreach (int pid in pids)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                TimeSpan total = process.TotalProcessorTime;
                long workingSet = process.WorkingSet64;

                if (pid == self) app += workingSet;
                else web += workingSet;

                alive.Add(pid);
                if (_cpuTimes.TryGetValue(pid, out var previous))
                    cpuSeconds += Math.Max(0, (total - previous).TotalSeconds);
                _cpuTimes[pid] = total;
            }
            catch
            {
                // O processo terminou durante a leitura ou não permite acesso.
            }
        }

        foreach (int dead in _cpuTimes.Keys.Where(k => !alive.Contains(k)).ToList())
            _cpuTimes.Remove(dead);

        if (_lastSampleUtc != DateTime.MinValue)
        {
            double elapsed = (now - _lastSampleUtc).TotalSeconds;
            if (elapsed > 0.2)
            {
                Cpu = Math.Clamp(cpuSeconds / (elapsed * Cores) * 100.0, 0, 100);
                HasCpu = true;
                _history.Add(Cpu);
                if (_history.Count > HistorySize) _history.RemoveAt(0);
            }
        }

        _lastSampleUtc = now;
        AppBytes = app;
        WebBytes = web;
    }
}
