// The slow way, folder by folder: without administrator rights and for disks that are not NTFS.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Linq;
using System.Threading;

public class Walker
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Data
    {
        public uint Attr, C1, C2, A1, A2, W1, W2, SizeHigh, SizeLow, Tag, R1;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Alt;
    }
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr FindFirstFileExW(string p, int level, out Data d, int op, IntPtr f, int flags);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern bool FindNextFileW(IntPtr h, out Data d);
    [DllImport("kernel32")] private static extern bool FindClose(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern uint GetCompressedFileSizeW(string p, out uint high);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateFileW(string p, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr t);
    [DllImport("kernel32")] private static extern bool CloseHandle(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] private struct Std { public long Alloc, End; public uint Links; public byte Gone, Dir; }
    [StructLayout(LayoutKind.Sequential)] private struct Id { public ulong Volume; public long Low, High; }
    [DllImport("kernel32")] private static extern bool GetFileInformationByHandleEx(IntPtr h, int what, out Std s, int n);
    [DllImport("kernel32")] private static extern bool GetFileInformationByHandleEx(IntPtr h, int what, out Id s, int n);
    private class Twin { public string Key, Path; public Node File; }
    private readonly ConcurrentBag<Twin> twins = new ConcurrentBag<Twin>(); private string[] system;
    private readonly Scanner s; private readonly ConcurrentStack<Node> todo = new ConcurrentStack<Node>(); private int pending = 1; private long seen;
    public Walker(Scanner scanner) { s = scanner; }

    public Node Read(string root)
    {
        system = new[] { root + "Windows\\", root + "Program Files\\", root + "Program Files (x86)\\", root + "ProgramData\\" };
        s.Step = "Walking folders"; var top = new Node { Name = root, Folder = true, Kids = new List<Node>() }; todo.Push(top); var ts = new List<Thread>();
        for (int i = 0; i < Math.Max(2, Math.Min(6, Environment.ProcessorCount / 2)); i++) { var t = new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal }; t.Start(); ts.Add(t); }
        foreach (var t in ts) t.Join();
        // Windows gives one file several names (hard links): it takes its place once, under the name outside WinSxS
        foreach (var g in twins.GroupBy(t => t.Key))
            foreach (Twin t in g.OrderBy(t => t.Path.IndexOf("\\WinSxS\\", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0).ThenBy(t => t.Path, StringComparer.OrdinalIgnoreCase).Skip(1)) t.File.Size = 0;
        return top;
    }
    private void Work()
    {
        while (!s.Stop && Volatile.Read(ref pending) > 0)
        {
            Node n; if (!todo.TryPop(out n)) { Thread.Sleep(1); continue; }
            try { Dir(n); } finally { Interlocked.Decrement(ref pending); }
        }
    }
    // the space really taken (Windows compresses its own files without saying so) and the file number when it has several names
    private static string Look(string p, ref long size)
    {
        IntPtr h = CreateFileW(p, 0, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
        if (h == new IntPtr(-1)) return null;
        try
        {
            Std s; if (!GetFileInformationByHandleEx(h, 1, out s, 24)) return null;
            size = s.Alloc; Id i;
            return s.Links > 1 && GetFileInformationByHandleEx(h, 18, out i, 24) ? i.Volume + ":" + i.High + ":" + i.Low : null;
        }
        finally { CloseHandle(h); }
    }

    private void Dir(Node dir)
    {
        string path = dir.Path, raw = @"\\?\" + (path.EndsWith("\\") ? path : path + "\\"); Data d;
        IntPtr h = FindFirstFileExW(raw + "*", 1, out d, 0, IntPtr.Zero, 2);
        if (h == new IntPtr(-1)) { Interlocked.Increment(ref s.Denied); return; }
        long sum = 0; string bs = path.EndsWith("\\") ? path : path + "\\"; bool sys = system.Any(p => bs.StartsWith(p, StringComparison.OrdinalIgnoreCase));
        do
        {
            if (d.Name == "." || d.Name == ".." || (d.Attr & 0x400) != 0 && (d.Tag == 0xA0000003 || d.Tag == 0xA000000C)) continue;       // links lead elsewhere
            bool folder = (d.Attr & 0x10) != 0; long size = folder ? 0 : ((long)d.SizeHigh << 32) | d.SizeLow, real = size;
            if (!folder && (d.Attr & (0x200 | 0x400 | 0x800 | 0x1000 | 0x400000)) != 0) { uint hi, lo = GetCompressedFileSizeW(raw + d.Name, out hi); if (lo != 0xFFFFFFFF) size = ((long)hi << 32) | lo; }
            size = (size + 4095) / 4096 * 4096; string key = null;
            if (!folder && size > 0 && (sys || size >= 1 << 20)) key = Look(raw + d.Name, ref size);
            sum += size;
            var n = new Node { Name = d.Name, Parent = dir, Folder = folder, Size = size, Real = real, Born = ((long)d.C2 << 32) | d.C1, Mod = folder ? 0 : ((long)d.W2 << 32) | d.W1, Kids = folder ? new List<Node>() : null };
            dir.Kids.Add(n); if (key != null) twins.Add(new Twin { Key = key, Path = bs + d.Name, File = n });
        }
        while (FindNextFileW(h, out d));
        FindClose(h);
        foreach (Node k in dir.Kids) if (k.Folder) { Interlocked.Increment(ref pending); todo.Push(k); }
        s.Percent = (int)Math.Min(95, Interlocked.Add(ref seen, sum) * 95 / Math.Max(1, s.Total - s.Free));
    }
}
