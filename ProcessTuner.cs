using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DeckSecoSeco;

/// <summary>
/// Ajusta prioridade de CPU e reduz o Working Set (RAM física) do programa
/// e de todos os subprocessos do WebView2 que ele iniciou.
/// </summary>
internal static class ProcessTuner
{
    private const uint Th32csSnapProcess = 0x00000002;
    private static readonly IntPtr InvalidHandle = new(-1);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct ProcessEntry32
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool Process32First(IntPtr hSnapshot, ref ProcessEntry32 lppe);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool Process32Next(IntPtr hSnapshot, ref ProcessEntry32 lppe);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool EmptyWorkingSet(IntPtr hProcess);

    public static ProcessPriorityClass ToPriority(int setting) => setting switch
    {
        0 => ProcessPriorityClass.Normal,
        2 => ProcessPriorityClass.Idle,
        _ => ProcessPriorityClass.BelowNormal
    };

    /// <summary>Define a prioridade do processo atual e de todos os descendentes.</summary>
    public static void SetPriority(ProcessPriorityClass priority)
    {
        using var current = Process.GetCurrentProcess();
        TrySetPriority(current, priority);

        foreach (int pid in GetDescendants(current.Id))
        {
            try
            {
                using var child = Process.GetProcessById(pid);
                if (!child.HasExited) TrySetPriority(child, priority);
            }
            catch
            {
                // O processo pode ter terminado durante a enumeração.
            }
        }
    }

    /// <summary>Coleta de lixo + redução de Working Set. Retorna quantos processos foram otimizados.</summary>
    public static int TrimMemory()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();

        int count = 0;
        using var current = Process.GetCurrentProcess();
        if (TryEmpty(current)) count++;

        foreach (int pid in GetDescendants(current.Id))
        {
            try
            {
                using var child = Process.GetProcessById(pid);
                if (!child.HasExited && TryEmpty(child)) count++;
            }
            catch
            {
                // Ignora processos que sumiram.
            }
        }
        return count;
    }

    /// <summary>PIDs de todos os processos filhos (usado pelo monitor do painel).</summary>
    internal static List<int> Descendants(int rootPid) => GetDescendants(rootPid);

    private static void TrySetPriority(Process p, ProcessPriorityClass priority)
    {
        try
        {
            if (p.PriorityClass != priority) p.PriorityClass = priority;
        }
        catch
        {
            // Sem permissão: ignora.
        }
    }

    private static bool TryEmpty(Process p)
    {
        try { return EmptyWorkingSet(p.Handle); }
        catch { return false; }
    }

    private static List<int> GetDescendants(int rootPid)
    {
        var children = new Dictionary<int, List<int>>();
        IntPtr snap = CreateToolhelp32Snapshot(Th32csSnapProcess, 0);
        if (snap == InvalidHandle) return [];

        try
        {
            var entry = new ProcessEntry32 { dwSize = (uint)Marshal.SizeOf<ProcessEntry32>() };
            if (Process32First(snap, ref entry))
            {
                do
                {
                    int pid = (int)entry.th32ProcessID;
                    int ppid = (int)entry.th32ParentProcessID;
                    if (!children.TryGetValue(ppid, out var list))
                        children[ppid] = list = new List<int>();
                    list.Add(pid);
                }
                while (Process32Next(snap, ref entry));
            }
        }
        finally
        {
            CloseHandle(snap);
        }

        var result = new List<int>();
        var queue = new Queue<int>();
        queue.Enqueue(rootPid);
        while (queue.Count > 0)
        {
            if (!children.TryGetValue(queue.Dequeue(), out var kids)) continue;
            foreach (int kid in kids)
            {
                result.Add(kid);
                queue.Enqueue(kid);
            }
        }
        return result;
    }
}
