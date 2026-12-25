// The tree of the disk. Only looks, never changes anything.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;

public enum Cat : byte { Other, Games, Videos, Downloads, Desktop, Documents, Programs, AppData, Temp, Dev, Windows, Paging, Recycle, Ntfs }

public class Node
{
    public string Name; public Node Parent; public List<Node> Kids;          // Kids == null: a file
    public Cat Cat; public bool Folder;
    public long Size, Real, Own, New, Born, Mod;                             // Size = taken on the disk, Real = length, Own = without other sections
    public int Files, Folders;
    public string Path
    {
        get
        {
            if (Parent == null) return Name;
            var p = new Stack<string>(); Node n = this; for (; n.Parent != null; n = n.Parent) p.Push(n.Name);
            return n.Name + string.Join("\\", p);
        }
    }
    public string Ext { get { int i = Folder ? -1 : Name.LastIndexOf('.'); return i <= 0 || Name.Length - i > 12 ? "" : Name.Substring(i).ToLowerInvariant(); } }
}

public class Scanner
{
    public Node Root; public long Total, Free; public int Count, Denied; public bool Stop, Mft; public string Why, Step = ""; public volatile int Percent;
    public List<Node> All = new List<Node>();                                // every file, the biggest first
    public long Newer = DateTime.UtcNow.AddDays(-7).ToFileTimeUtc();

    public bool Fake;
    public void Run(string root, bool walk)
    {
        if (Fake) { Root = Demo.Build(this); Finish(root); return; }
        var di = new DriveInfo(root); Total = di.TotalSize; Free = di.TotalFreeSpace;
        if (!walk && di.DriveFormat == "NTFS")
            try { Root = new MftReader(this).Read(root); Mft = true; } catch (Exception ex) { Why = ex.Message; Root = null; }
        else Why = di.DriveFormat;
        if (Stop) return;
        if (Root == null) Root = new Walker(this).Read(root);
        if (Stop) return;
        Finish(root);
    }
    private void Finish(string root)
    {
        Step = "Adding up";
        var t = new Thread(() => { Classify(Root, root); Sum(Root); }, 64 << 20); t.Start(); t.Join();
        var st = new Stack<Node>(); st.Push(Root);
        while (st.Count > 0) { Node n = st.Pop(); if (n.Folder) foreach (Node k in n.Kids) st.Push(k); else All.Add(n); }
        All.Sort((a, b) => b.Size.CompareTo(a.Size)); Count = All.Count;
    }

    private void Classify(Node rootNode, string root)
    {
        var rules = new Dictionary<string, Cat>(StringComparer.OrdinalIgnoreCase); Action<string, Cat> add = (p, c) => { if (!string.IsNullOrEmpty(p)) rules[p.TrimEnd('\\')] = c; };
        Action<Environment.SpecialFolder, Cat> sp = (f, c) => add(Fake ? Demo.Home + "\\" + (f == Environment.SpecialFolder.MyVideos ? "Videos" : f == Environment.SpecialFolder.DesktopDirectory ? "Desktop" : f == Environment.SpecialFolder.MyDocuments ? "Documents" : f == Environment.SpecialFolder.MyPictures ? "Pictures" : "Music") : Environment.GetFolderPath(f), c);
        string home = Fake ? Demo.Home : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), local = Fake ? Demo.Home + "\\AppData\\Local" : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (string d in new[] { "Windows", "Recovery", "System Volume Information", "Config.Msi" }) add(root + d, Cat.Windows);
        add(root + "Program Files", Cat.Programs); add(root + "Program Files (x86)", Cat.Programs); add(root + "ProgramData", Cat.AppData); add(root + "$RECYCLE.BIN", Cat.Recycle);
        foreach (string g in new[] { "Games", "Epic Games", "XboxGames", "Riot Games", "SteamLibrary", "LDPlayer", "GOG Games" }) { add(root + g, Cat.Games); add(home + "\\" + g, Cat.Games); }
        foreach (string p in new[] { "Program Files", "Program Files (x86)" }) foreach (string g in new[] { "Epic Games", "Steam", "Rockstar Games", "EA Games", "Ubisoft", "GOG Galaxy" }) add(root + p + "\\" + g, Cat.Games);
        sp(Environment.SpecialFolder.MyVideos, Cat.Videos); sp(Environment.SpecialFolder.DesktopDirectory, Cat.Desktop); sp(Environment.SpecialFolder.MyDocuments, Cat.Documents);
        sp(Environment.SpecialFolder.MyPictures, Cat.Documents); sp(Environment.SpecialFolder.MyMusic, Cat.Documents);
        add(home + "\\Downloads", Cat.Downloads); add(home + "\\AppData", Cat.AppData); add(local + "\\Temp", Cat.Temp); add(local + "\\CrashDumps", Cat.Temp); add(root + "Windows\\Temp", Cat.Temp); add(local + "\\Programs", Cat.Programs);
        foreach (string d in new[] { ".cache", ".nuget", ".gradle", ".cargo", ".rustup", ".vscode", ".npm", ".m2" }) add(home + "\\" + d, Cat.Dev);
        foreach (string d in new[] { "npm-cache", "pip", "NuGet" }) add(local + "\\" + d, Cat.Dev);
        foreach (string f in new[] { "pagefile.sys", "hiberfil.sys", "swapfile.sys" }) add(root + f, Cat.Paging);
        add(root + MftReader.Service, Cat.Ntfs);
        Mark(rootNode, root, rules, 0);
    }
    private static void Mark(Node n, string path, Dictionary<string, Cat> rules, int depth)
    {
        foreach (Node k in n.Kids)
        {
            k.Cat = n.Cat; string p = null; Cat c;
            if (depth < 7 && (k.Folder || depth == 0)) { p = path + k.Name; if (rules.TryGetValue(p, out c)) k.Cat = c; }
            if (k.Folder) Mark(k, p == null ? "" : p + "\\", rules, depth + 1);
        }
    }
    private void Sum(Node n)
    {
        n.Own = n.Size;                                                      // a folder starts with the size of its own index
        foreach (Node k in n.Kids)
        {
            if (k.Folder) { Sum(k); n.Folders += k.Folders + 1; n.Files += k.Files; }
            else { k.Own = k.Size; k.New = k.Born > Newer && k.Cat != Cat.Paging && k.Cat != Cat.Ntfs ? k.Size : 0; n.Files++; }
            n.Size += k.Size; n.Real += k.Real; n.New += k.New; if (k.Mod > n.Mod || n.Mod == 0) n.Mod = k.Mod; if (k.Cat == n.Cat) n.Own += k.Own;
        }
        n.Kids.Sort((a, b) => b.Size.CompareTo(a.Size)); n.Kids.TrimExcess();
    }

    // the highest folders of every section
    public Dictionary<Cat, List<Node>> Sections()
    {
        var all = new Dictionary<Cat, List<Node>>(); var st = new Stack<Node>(); st.Push(Root);
        while (st.Count > 0)
        {
            Node n = st.Pop();
            if (n.Parent == null || n.Parent.Cat != n.Cat) { List<Node> l; if (!all.TryGetValue(n.Cat, out l)) all[n.Cat] = l = new List<Node>(); l.Add(n); }
            if (n.Folder) foreach (Node k in n.Kids) if (k.Folder || k.Cat != n.Cat) st.Push(k);
        }
        return all;
    }

    // folders that explain where the bytes are
    public static List<KeyValuePair<Node, long>> Explain(Node root, Func<Node, long> value, long min)
    {
        var res = new List<KeyValuePair<Node, long>>(); var st = new Stack<Node>(); st.Push(root);
        while (st.Count > 0)
        {
            Node n = st.Pop(); long left = value(n);
            if (n.Folder) foreach (Node k in n.Kids) { long v = value(k); if (v >= min) { st.Push(k); left -= v; } }
            if (left >= min) res.Add(new KeyValuePair<Node, long>(n, left));
        }
        return res.OrderByDescending(p => p.Value).ToList();
    }
}

// what the disk looked like before
public static class Snapshot
{
    public static string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiskMap");
    private const long Min = 5L << 20;
    public static bool Exact = true; private static string Prefix(string root) { return (Exact ? "disk-" : "walk-") + root[0] + "-"; }

    public static void Save(Scanner s)
    {
        Directory.CreateDirectory(Folder);
        using (var w = new StreamWriter(new GZipStream(File.Create(Path.Combine(Folder, Prefix(s.Root.Name) + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt.gz")), CompressionLevel.Optimal), new UTF8Encoding(false)))
        {
            var st = new Stack<Node>(); st.Push(s.Root);
            while (st.Count > 0) { Node n = st.Pop(); if (n.Size < Min) continue; w.WriteLine(n.Size + "\t" + n.Path); if (n.Folder) foreach (Node k in n.Kids) st.Push(k); }
        }
        foreach (string old in List(s.Root.Name).Skip(30)) File.Delete(old);         // only this program's own measurements
    }
    public static List<string> List(string root) { return Directory.Exists(Folder) ? Directory.GetFiles(Folder, Prefix(root) + "*.txt.gz").OrderByDescending(x => x).ToList() : new List<string>(); }
    public static DateTime When(string file) { return DateTime.ParseExact(Path.GetFileName(file).Substring(7, 15), "yyyyMMdd-HHmmss", null); }
    public static Dictionary<string, long> Load(string file)
    {
        var d = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        using (var r = new StreamReader(new GZipStream(File.OpenRead(file), CompressionMode.Decompress), Encoding.UTF8))
            for (string l; (l = r.ReadLine()) != null;) { int i = l.IndexOf('\t'); if (i > 0) d[l.Substring(i + 1)] = long.Parse(l.Substring(0, i)); }
        return d;
    }
    public static List<KeyValuePair<string, long>> Compare(Scanner s, Dictionary<string, long> old, long min)
    {
        var now = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase); var st = new Stack<KeyValuePair<Node, string>>(); st.Push(new KeyValuePair<Node, string>(s.Root, s.Root.Name));
        while (st.Count > 0)
        {
            var n = st.Pop(); if (n.Key.Size < Min && !old.ContainsKey(n.Value)) continue;
            now[n.Value] = n.Key.Size; string b = n.Value.EndsWith("\\") ? n.Value : n.Value + "\\";
            if (n.Key.Folder) foreach (Node k in n.Key.Kids) st.Push(new KeyValuePair<Node, string>(k, b + k.Name));
        }
        var diff = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (string p in now.Keys.Union(old.Keys, StringComparer.OrdinalIgnoreCase)) { long a, b; now.TryGetValue(p, out a); old.TryGetValue(p, out b); if (Math.Abs(a - b) >= min) diff[p] = a - b; }
        var left = new Dictionary<string, long>(diff, StringComparer.OrdinalIgnoreCase);
        foreach (var kv in diff) { string up = Up(kv.Key); if (up != null && left.ContainsKey(up)) left[up] -= kv.Value; }
        return left.Where(k => Math.Abs(k.Value) >= min).OrderByDescending(k => Math.Abs(k.Value)).ToList();
    }
    private static string Up(string p) { if (p.Length <= 3) return null; int i = p.LastIndexOf('\\'); return i <= 2 ? p.Substring(0, 3) : p.Substring(0, i); }
}
