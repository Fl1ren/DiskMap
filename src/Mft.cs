// Reads the file table of an NTFS disk directly, like WizTree does. Needs administrator rights. The disk is opened for reading only.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public class MftReader
{
    public const string Service = "[NTFS metadata]";
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateFileW(string p, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr t);
    [DllImport("kernel32", SetLastError = true)] private static extern bool ReadFile(IntPtr h, byte[] b, int n, out int got, IntPtr o);
    [DllImport("kernel32", SetLastError = true)] private static extern bool SetFilePointerEx(IntPtr h, long to, out long at, int how);
    [DllImport("kernel32")] private static extern bool CloseHandle(IntPtr h);

    private struct Run { public long Lcn, Len; }                             // in clusters
    private class Link { public uint Rec, Parent; public string Name; }
    private readonly Scanner s; private int recSize, cluster; private long total;
    private uint[] parent; private string[] name; private long[] size, real, born, mod; private byte[] flag;      // flag: 1 in use, 2 folder
    private readonly ConcurrentBag<Link> links = new ConcurrentBag<Link>();
    public MftReader(Scanner scanner) { s = scanner; }

    private static IntPtr Open(string root)
    {
        IntPtr h = CreateFileW(@"\\.\" + root.Substring(0, 2), 0x80000000, 7, IntPtr.Zero, 3, 0x08000000, IntPtr.Zero);
        if (h == new IntPtr(-1)) throw new Win32Exception(); return h;
    }
    private static void ReadAt(IntPtr h, long pos, byte[] b, int n)
    {
        long at; int got; if (!SetFilePointerEx(h, pos, out at, 0) || !ReadFile(h, b, n, out got, IntPtr.Zero)) throw new Win32Exception();
        if (got != n) throw new EndOfStreamException("short read");
    }

    public Node Read(string root)
    {
        s.Step = "Reading the file table"; List<Run> runs; IntPtr h = Open(root);
        try
        {
            var boot = new byte[4096]; ReadAt(h, 0, boot, 4096);
            if (Encoding.ASCII.GetString(boot, 3, 4) != "NTFS") throw new InvalidDataException("not NTFS");
            int sector = BitConverter.ToUInt16(boot, 11), spc = boot[13]; cluster = sector * (spc > 128 ? 1 << (256 - spc) : spc);
            sbyte r = (sbyte)boot[64]; recSize = r > 0 ? r * cluster : 1 << -r;
            runs = MftRuns(h, BitConverter.ToInt64(boot, 48));
        }
        finally { CloseHandle(h); }
        total = runs.Sum(x => x.Len) * cluster / recSize; if (total <= 0 || total > int.MaxValue / 2) throw new InvalidDataException("strange file table");
        parent = new uint[total]; name = new string[total]; size = new long[total]; real = new long[total]; born = new long[total]; mod = new long[total]; flag = new byte[total];

        var parts = new List<long[]>(); int step = Math.Max(4 << 20, cluster) / Math.Max(cluster, recSize) * Math.Max(cluster, recSize); long rec = 0;      // position, bytes, first record
        foreach (Run r in runs) { long len = r.Len * cluster; for (long o = 0; o < len; o += step) { long n = Math.Min(step, len - o); parts.Add(new[] { r.Lcn * cluster + o, n, rec }); rec += n / recSize; } }
        int next = -1, ready = 0; Exception bad = null; var ts = new List<Thread>();
        for (int i = 0; i < Math.Max(2, Math.Min(6, Environment.ProcessorCount / 2)); i++)
        {
            var t = new Thread(() =>
            {
                IntPtr mine = IntPtr.Zero;
                try
                {
                    mine = Open(root); var buf = new byte[step];
                    for (int p; !s.Stop && bad == null && (p = Interlocked.Increment(ref next)) < parts.Count;)
                    {
                        ReadAt(mine, parts[p][0], buf, (int)parts[p][1]);
                        for (int o = 0, k = 0; o + recSize <= parts[p][1]; o += recSize, k++) try { Record(buf, o, parts[p][2] + k); } catch (ArgumentException) { }
                        s.Percent = (int)(Interlocked.Increment(ref ready) * 90L / parts.Count);
                    }
                }
                catch (Exception ex) { bad = ex; }
                finally { if (mine != IntPtr.Zero) CloseHandle(mine); }
            }) { IsBackground = true };
            t.Start(); ts.Add(t);
        }
        foreach (var t in ts) t.Join();
        if (bad != null) throw bad; if (s.Stop) return null;
        s.Step = "Building the tree"; return Build(root);
    }

    // the table describes itself in its first record; a fragmented one goes on in other records
    private List<Run> MftRuns(IntPtr h, long lcn)
    {
        var b = new byte[Math.Max(recSize, 4096)]; ReadAt(h, lcn * cluster, b, b.Length);
        if (!Fix(b, 0)) throw new InvalidDataException("file table is unreadable");
        var runs = new List<Run>(); byte[] list = null;
        foreach (int a in Attributes(b, 0))
        {
            uint type = BitConverter.ToUInt32(b, a);
            if (type == 0x80 && b[a + 9] == 0) runs.AddRange(Runs(b, a));
            if (type == 0x20)
            {
                if (b[a + 8] == 0) { list = new byte[BitConverter.ToInt32(b, a + 16)]; Array.Copy(b, a + BitConverter.ToUInt16(b, a + 20), list, 0, list.Length); }
                else
                {
                    var m = new MemoryStream();
                    foreach (Run r in Runs(b, a)) { var c = new byte[r.Len * cluster]; ReadAt(h, r.Lcn * cluster, c, c.Length); m.Write(c, 0, c.Length); }
                    list = m.ToArray(); Array.Resize(ref list, (int)BitConverter.ToInt64(b, a + 48));
                }
            }
        }
        if (list == null) return runs;
        for (int o = 0; o + 26 <= list.Length;)                              // sorted by position, so what is needed is always already known
        {
            int len = BitConverter.ToUInt16(list, o + 4); if (len < 26) break;
            long where = (long)(BitConverter.ToUInt64(list, o + 16) & 0xFFFFFFFFFFFF);
            if (BitConverter.ToUInt32(list, o) == 0x80 && list[o + 6] == 0 && where != 0)
            {
                long left = where * recSize, pos = -1; foreach (Run r in runs) { if (left < r.Len * cluster) { pos = r.Lcn * cluster + left; break; } left -= r.Len * cluster; }
                if (pos < 0) throw new InvalidDataException("file table is torn");
                long page = pos / 4096 * 4096; var e = new byte[4096 + recSize]; ReadAt(h, page, e, (int)((pos - page + recSize + 4095) / 4096 * 4096) > e.Length ? 4096 : (int)((pos - page + recSize + 4095) / 4096 * 4096));
                int at = (int)(pos - page); if (!Fix(e, at)) throw new InvalidDataException("file table is torn");
                foreach (int a in Attributes(e, at)) if (BitConverter.ToUInt32(e, a) == 0x80 && e[a + 9] == 0) runs.AddRange(Runs(e, a));
            }
            o += len;
        }
        return runs;
    }

    private static IEnumerable<Run> Runs(byte[] b, int a)
    {
        int p = a + BitConverter.ToUInt16(b, a + 32); long lcn = 0;
        while (b[p] != 0)
        {
            int nl = b[p] & 15, no = b[p] >> 4; p++; long len = 0, off = 0;
            for (int i = 0; i < nl; i++) len |= (long)b[p + i] << (8 * i); p += nl;
            for (int i = 0; i < no; i++) off |= (long)b[p + i] << (8 * i); if (no > 0 && no < 8 && (b[p + no - 1] & 0x80) != 0) off -= 1L << (8 * no); p += no;
            if (no == 0) continue;
            lcn += off; yield return new Run { Lcn = lcn, Len = len };
        }
    }

    private bool Fix(byte[] b, int o)                                        // the last two bytes of every sector are kept apart
    {
        if (BitConverter.ToUInt32(b, o) != 0x454C4946) return false;         // "FILE"
        int u = o + BitConverter.ToUInt16(b, o + 4), n = BitConverter.ToUInt16(b, o + 6);
        for (int i = 1; i < n; i++) { int e = o + i * 512 - 2; if (b[e] != b[u] || b[e + 1] != b[u + 1]) return false; b[e] = b[u + i * 2]; b[e + 1] = b[u + i * 2 + 1]; }
        return true;
    }
    private IEnumerable<int> Attributes(byte[] b, int o)
    {
        int a = o + BitConverter.ToUInt16(b, o + 20), end = o + recSize;
        while (a + 24 <= end && BitConverter.ToUInt32(b, a) != 0xFFFFFFFF) { int len = BitConverter.ToInt32(b, a + 4); if (len < 24 || a + len > end) yield break; yield return a; a += len; }
    }

    private void Record(byte[] b, int o, long index)
    {
        if (!Fix(b, o)) return; int f = BitConverter.ToUInt16(b, o + 22); if ((f & 1) == 0) return;
        long bas = (long)(BitConverter.ToUInt64(b, o + 32) & 0xFFFFFFFFFFFF); long me = bas == 0 ? index : bas; if (me >= total) return;
        if (bas == 0) flag[me] = (byte)(f & 3);
        int a = o + BitConverter.ToUInt16(b, o + 20), end = o + recSize;
        while (a + 24 <= end)
        {
            uint type = BitConverter.ToUInt32(b, a); if (type == 0xFFFFFFFF) break;
            int len = BitConverter.ToInt32(b, a + 4); if (len < 24 || a + len > end) break;
            bool far = b[a + 8] != 0; int named = b[a + 9], v = far ? 0 : a + BitConverter.ToUInt16(b, a + 20);
            if (type == 0x10) { born[me] = BitConverter.ToInt64(b, v); mod[me] = BitConverter.ToInt64(b, v + 8); }
            else if (type == 0x30 && b[v + 65] != 2)                         // 2 = the short DOS name
            {
                string n = Encoding.Unicode.GetString(b, v + 66, b[v + 64] * 2); uint p = BitConverter.ToUInt32(b, v);
                if (Interlocked.CompareExchange(ref name[me], n, null) == null) parent[me] = p; else links.Add(new Link { Rec = (uint)me, Parent = p, Name = n });
            }
            else if (far && BitConverter.ToInt64(b, a + 16) == 0)            // the first piece knows the sizes of the whole stream
            {
                bool holes = (BitConverter.ToUInt16(b, a + 12) & 0x8001) != 0;
                if (index != 8) Interlocked.Add(ref size[me], BitConverter.ToInt64(b, a + (holes && BitConverter.ToUInt16(b, a + 32) >= 72 ? 64 : 40)));
                if (type == 0x80 && named == 0) real[me] = BitConverter.ToInt64(b, a + 48);
            }
            else if (!far && type == 0x80 && named == 0) real[me] = BitConverter.ToUInt32(b, a + 16);
            a += len;
        }
    }

    private Node Build(string root)
    {
        var nodes = new Node[total]; int badly = 0;
        for (long i = 0; i < total; i++)
        {
            if ((flag[i] & 1) == 0 || name[i] == null) continue; bool dir = (flag[i] & 2) != 0;
            nodes[i] = new Node { Name = name[i], Folder = dir, Size = size[i], Real = dir ? 0 : real[i], Born = born[i], Mod = dir ? 0 : mod[i], Kids = dir ? new List<Node>() : null };
        }
        Node top = nodes[5]; if (top == null) throw new InvalidDataException("no root folder"); top.Name = root;
        // a file with several names lies where a person would look for it, not in the Windows store
        foreach (var g in links.GroupBy(l => l.Rec))
        {
            if (nodes[g.Key] == null || nodes[g.Key].Folder) continue;
            Link best = g.Concat(new[] { new Link { Rec = g.Key, Parent = parent[g.Key], Name = name[g.Key] } }).Select(l => new { l, p = Where(l) })
                .OrderBy(x => x.p.IndexOf("\\WinSxS\\", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0).ThenBy(x => x.p, StringComparer.OrdinalIgnoreCase).First().l;
            parent[g.Key] = best.Parent; nodes[g.Key].Name = best.Name;
        }
        var service = new Node { Name = Service, Folder = true, Kids = new List<Node>() }; Attach(service, top);
        for (long i = 0; i < total; i++)
        {
            Node n = nodes[i]; if (n == null || i == 5) continue;
            Node up = parent[i] < total ? nodes[parent[i]] : null;
            if (i < 24 || up == null || !up.Folder || up == n) { if (i >= 24) badly++; up = service; }
            Attach(n, up);
        }
        s.Denied = badly; s.Percent = 95; parent = null; name = null; size = real = born = mod = null; flag = null;
        return top;
    }
    private static void Attach(Node n, Node up) { n.Parent = up; up.Kids.Add(n); }
    private string Where(Link l)
    {
        var sb = new List<string> { l.Name }; uint p = l.Parent;
        for (int i = 0; i < 60 && p != 5 && p < total && name[p] != null; i++) { sb.Add(name[p]); p = parent[p]; }
        sb.Reverse(); return "\\" + string.Join("\\", sb);
    }
}
