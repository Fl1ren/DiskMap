using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("DiskMap")]
[assembly: AssemblyVersion("2.0.0.0")]

public class MainForm : Form
{
    public Scanner Scan; public bool Walk, Fake; private string drive; private Dictionary<Cat, List<Node>> sections;
    private readonly TreeGrid tree = new TreeGrid(); private readonly MapView map = new MapView();
    private readonly Bars types = new Bars(), files = new Bars { Two = true }, cats = new Bars(), inside = new Bars { Two = true }, fresh = new Bars { Two = true }, diff = new Bars { Two = true };
    private readonly Panel body = new Panel(), top = new Panel(), pTree = new Panel(), pFiles = new Panel(), pCats = new Panel(), pUp = new Panel(), find = new Panel();
    private readonly Label head = new Label(), foot = new Label(), empty = new Label(), found = new Label(); private readonly TextBox ask = new TextBox();
    private readonly FlowLayoutPanel tabs = new FlowLayoutPanel(); private readonly ComboBox drives = new ComboBox(); private readonly Button again = new Button();
    private readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 100 }, wait = new System.Windows.Forms.Timer { Interval = 250 };
    private readonly List<Button> tabButtons = new List<Button>(); private string oldNote; private Exception failed; private bool ready; private volatile bool done; private DateTime started; private double took;
    private List<Row> diffRows, freshRows, typeRows; private Dictionary<string, Color> colors = new Dictionary<string, Color>();
    private const string Hint = "Right-click: show in Explorer. F5: rescan. DiskMap never deletes anything.";

    public MainForm(string d)
    {
        drive = d; Text = "DiskMap"; Font = new Font("Segoe UI", 9.75f); BackColor = Ui.Back; ForeColor = Ui.Text; StartPosition = FormStartPosition.CenterScreen; KeyPreview = true;
        int u = Font.Height; Rectangle scr = Screen.PrimaryScreen.WorkingArea; ClientSize = new Size(Math.Min(u * 76, scr.Width - 60), Math.Min(u * 46, scr.Height - 80)); MinimumSize = new Size(u * 48, u * 28);
        top.Dock = DockStyle.Top; top.Height = u * 3; top.BackColor = Ui.Panel;
        foreach (DriveInfo di in DriveInfo.GetDrives()) if (di.IsReady && (di.DriveType == DriveType.Fixed || di.DriveType == DriveType.Removable)) drives.Items.Add(di.Name);
        drives.DropDownStyle = ComboBoxStyle.DropDownList; drives.FlatStyle = FlatStyle.Flat; drives.BackColor = Ui.Back; drives.ForeColor = Ui.Text; drives.SetBounds(u / 2, u * 3 / 4, u * 4, u * 2); drives.SelectedItem = d;
        drives.SelectedIndexChanged += (s, e) => { if (ready) { drive = (string)drives.SelectedItem; Start(); } };
        Dress(again, "Rescan"); again.SetBounds(u * 5, u * 3 / 5, u * 6, u * 2 - 2); again.Click += (s, e) => Start();
        head.SetBounds(u * 12, 0, ClientSize.Width - u * 13, u * 3); head.TextAlign = ContentAlignment.MiddleLeft; head.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right; head.AutoEllipsis = true;
        top.Controls.AddRange(new Control[] { drives, again, head });
        foot.Dock = DockStyle.Bottom; foot.Height = u * 3 / 2; foot.ForeColor = Ui.Dim; foot.TextAlign = ContentAlignment.MiddleLeft; foot.AutoEllipsis = true; foot.UseMnemonic = false; foot.Padding = new Padding(u / 2, 0, 0, 0);
        tabs.Dock = DockStyle.Top; tabs.Height = u * 5 / 2; tabs.WrapContents = false; tabs.Padding = new Padding(u / 3, u / 3, 0, 0);
        string[] names = { "Tree and map", "Files and search", "Sections", "New in 7 days", "What changed" };
        for (int i = 0; i < names.Length; i++) { int k = i; var b = new Button(); Dress(b, names[i]); b.AutoSize = true; b.Height = u * 2 - 4; b.Click += (s, e) => PickTab(k); tabs.Controls.Add(b); tabButtons.Add(b); }

        // tree above, types beside it, the map of all files below
        types.Dock = DockStyle.Right; types.Width = u * 15; tree.Dock = DockStyle.Fill; pUp.Dock = DockStyle.Fill; pUp.Controls.Add(tree); pUp.Controls.Add(new Splitter { Dock = DockStyle.Right, Width = 5, BackColor = Ui.Back }); pUp.Controls.Add(types);
        map.Dock = DockStyle.Bottom; map.Height = u * 17; pTree.Controls.Add(pUp); pTree.Controls.Add(new Splitter { Dock = DockStyle.Bottom, Height = 6, BackColor = Ui.Back }); pTree.Controls.Add(map);
        find.Dock = DockStyle.Top; find.Height = u * 5 / 2; ask.BorderStyle = BorderStyle.FixedSingle; ask.BackColor = Ui.Panel; ask.ForeColor = Ui.Text; ask.SetBounds(u / 2, u / 3, u * 22, u * 2); found.SetBounds(u * 24, 0, u * 45, u * 5 / 2); found.TextAlign = ContentAlignment.MiddleLeft; found.ForeColor = Ui.Dim;
        find.Controls.AddRange(new Control[] { ask, found }); files.Dock = DockStyle.Fill; pFiles.Controls.Add(files); pFiles.Controls.Add(find);
        ask.TextChanged += (s, e) => { wait.Stop(); wait.Start(); }; wait.Tick += (s, e) => { wait.Stop(); Search(ask.Text.Trim()); };
        cats.Dock = DockStyle.Left; cats.Width = u * 18; inside.Dock = DockStyle.Fill; pCats.Controls.Add(inside); pCats.Controls.Add(new Splitter { Dock = DockStyle.Left, Width = 5, BackColor = Ui.Back }); pCats.Controls.Add(cats);
        cats.SelectedIndexChanged += (s, e) => { var r = cats.SelectedItem as Row; if (r != null) Inside(r); };
        types.MouseDoubleClick += (s, e) => { Row r = types.At(e.Location); if (r != null && r.Key != "") { ask.Text = "*" + r.Key; PickTab(1); } };
        empty.TextAlign = ContentAlignment.MiddleCenter; empty.ForeColor = Ui.Dim;
        foreach (Control c in new Control[] { pTree, pFiles, pCats, fresh, diff, empty }) { c.Dock = DockStyle.Fill; body.Controls.Add(c); }
        body.Dock = DockStyle.Fill; body.Controls.Add(tabs); Controls.Add(body); Controls.Add(foot); Controls.Add(top);
        foreach (Bars b in new[] { types, files, cats, inside, fresh, diff }) { b.Font = Font; b.Measure(); }
        foreach (Bars b in new[] { files, inside, fresh, diff })
        {
            Bars me = b;
            me.MouseDoubleClick += (s, e) => { Row r = me.At(e.Location); if (r != null) { if (r.Node != null) Jump(r.Node); else Reveal(r.Path); } };
            me.MouseUp += (s, e) => { if (e.Button != MouseButtons.Right) return; Row r = me.At(e.Location); if (r != null) { me.SelectedItem = r; ShowMenu(r.Path, me.PointToScreen(e.Location)); } };
        }
        tree.Picked += n => { map.Choose(n); foot.Text = n.Path; }; tree.Enter2 += n => Reveal(n.Path); tree.Menu += (n, p) => ShowMenu(n.Path, p);
        map.Picked += n => { tree.Show2(n); map.Choose(n); }; map.Menu += (n, p) => ShowMenu(n.Path, p); map.Hover += n => foot.Text = n == null ? Hint : n.Path + "   ·   " + Ui.Size(n.Size);
        tick.Tick += (s, e) => Progress(); KeyDown += (s, e) => { if (e.KeyCode == Keys.F5) Start(); };
        FormClosed += (s, e) => { if (Scan != null) Scan.Stop = true; };
    }
    private static void Dress(Button b, string t) { b.Text = t; b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = Ui.Line; b.BackColor = Ui.Panel; b.ForeColor = Ui.Text; b.UseMnemonic = false; b.TabStop = false; }
    protected override void OnShown(EventArgs e) { base.OnShown(e); if (Scan == null) Start(); }

    public void Start()
    {
        if (Scan != null && !ready && failed == null) return;
        ready = false; done = false; failed = null; started = DateTime.Now; Scan = new Scanner { Fake = Fake }; var s = Scan; string d = drive; again.Enabled = drives.Enabled = false; Only(empty); empty.Text = "Scanning…"; foot.Text = "";
        new Thread(() => { try { s.Run(d, Walk); if (!s.Stop) Prepare(); } catch (Exception ex) { failed = ex; } done = true; }) { IsBackground = true }.Start(); tick.Start();
    }
    private void Progress()
    {
        if (!done) { empty.Text = Scan.Step + ": drive " + drive + "\n\n" + Scan.Percent + " %"; return; }
        tick.Stop(); again.Enabled = drives.Enabled = true; if (failed != null) { empty.Text = "Could not read the drive:\n" + failed.Message; return; }
        Finish();
    }

    public void Prepare()                                                     // heavy part, off the window thread
    {
        sections = Scan.Sections(); var sum = new Dictionary<string, long[]>();
        foreach (Node f in Scan.All) { long[] v; string x = f.Ext; if (!sum.TryGetValue(x, out v)) sum[x] = v = new long[2]; v[0] += f.Size; v[1]++; }
        var order = sum.OrderByDescending(p => p.Value[0]).Take(300).ToList(); var col = new Dictionary<string, Color>(); typeRows = new List<Row>(); int c = 0;
        foreach (var p in order)
        {
            Color k = p.Key != "" && c < Ui.Types.Length ? Ui.Types[c++] : Ui.Grey; col[p.Key] = k;
            typeRows.Add(new Row { Name = (p.Key == "" ? "no extension" : p.Key) + "   " + p.Value[1].ToString("N0") + (p.Value[1] == 1 ? " file" : " files"), Key = p.Key, Right = Ui.Size(p.Value[0]), Value = p.Value[0], Color = k });
        }
        colors = col;
        freshRows = Scanner.Explain(Scan.Root, n => n.New, 100L << 20).Take(300).Select(p => Change(p.Key.Path, p.Value, p.Key)).ToList();
        Snapshot.Exact = Scan.Mft; string last = Snapshot.List(drive).FirstOrDefault(); diffRows = null;
        if (last != null) { diffRows = Snapshot.Compare(Scan, Snapshot.Load(last), 20L << 20).Take(300).Select(p => Change(p.Key, p.Value, null)).ToList(); oldNote = Snapshot.When(last).ToString("yyyy-MM-dd HH:mm"); }
        took = (DateTime.Now - started).TotalSeconds; Snapshot.Save(Scan);
    }
    private static Row Change(string path, long v, Node n)
    {
        int i = path.TrimEnd('\\').LastIndexOf('\\');
        return new Row { Name = i < 0 ? path + " (small files all over the drive)" : path.Substring(i + 1), Note = path, Path = path, Right = (v > 0 ? "+" : "") + Ui.Size(v), Value = v, Node = n, Color = v < 0 ? Ui.Cats[Cat.Downloads].Value : n != null ? Ui.Cats[n.Cat].Value : Ui.Cats[Cat.Temp].Value };
    }

    public void Finish()
    {
        head.Text = "Used " + Ui.Size(Scan.Total - Scan.Free) + " of " + Ui.Size(Scan.Total) + "   ·   free " + Ui.Size(Scan.Free) + "   ·   " + Scan.Count.ToString("N0") + " files in " + took.ToString("0.0") + " s" + (Scan.Mft ? "" : "   ·   approximate: run as administrator for exact numbers");
        head.ForeColor = Scan.Free < Scan.Total / 20 ? Color.FromArgb(255, 140, 120) : Ui.Text;
        map.Paint2 = n => { Color c; return colors.TryGetValue(n.Ext, out c) ? c : Ui.Grey; };
        tree.Load2(Scan.Root); types.Fill(typeRows); fresh.Fill(freshRows); diff.Fill(diffRows ?? new List<Row>());
        var rows = sections.Select(p => new Row { Name = Ui.Cats[p.Key].Key, Key = p.Key.ToString(), Value = p.Value.Sum(n => n.Own), Color = Ui.Cats[p.Key].Value }).OrderByDescending(r => r.Value).ToList();
        foreach (Row r in rows) r.Right = Ui.Size(r.Value); cats.Fill(rows); cats.SelectedIndex = 0;
        ready = true; PickTab(0); map.Show(Scan.Root); map.Choose(null); Search(ask.Text.Trim());
    }
    private void Inside(Row r)                                               // the biggest things of one section
    {
        var c = (Cat)Enum.Parse(typeof(Cat), r.Key); List<Node> l = sections[c]; if (l.Count <= 3) l = l.SelectMany(n => n.Folder ? n.Kids.Where(k => k.Cat == c) : new[] { n }).ToList();
        inside.Fill(l.OrderByDescending(n => n.Own).Take(500).Select(n => FileRow(n, n.Own, Ui.Cats[c].Value)));
    }
    private static Row FileRow(Node n, long v, Color c) { string p = n.Path; return new Row { Name = n.Name, Note = p + (n.Folder ? "" : "   ·   modified " + Ui.Date(n.Mod)), Path = p, Right = Ui.Size(v), Value = v, Color = c, Node = n }; }

    private int asked;
    private void Search(string t)
    {
        if (Scan == null || !ready) return; int me = ++asked; var all = Scan.All; string mask = t.StartsWith("*.") && t.IndexOf('*', 1) < 0 ? t.Substring(1) : null; found.Text = "Searching…";
        ThreadPool.QueueUserWorkItem(_ =>
        {
            var hit = Match(all, t, mask); long sum = hit.Sum(n => n.Size); var rows = hit.Take(1000).Select(n => { Color c; return FileRow(n, n.Size, colors.TryGetValue(n.Ext, out c) ? c : Ui.Grey); }).ToList();
            try { BeginInvoke((Action)(() => { if (me != asked) return; files.Fill(rows); found.Text = (t == "" ? "Type a name or *.mp4   ·   all files: " : "Found ") + hit.Count.ToString("N0") + ", " + Ui.Size(sum) + (hit.Count > 1000 ? "   ·   showing the 1000 biggest" : ""); })); } catch (InvalidOperationException) { }
        });
    }
    public static List<Node> Match(List<Node> all, string t, string mask) { return t == "" ? all : mask != null ? all.Where(n => n.Name.EndsWith(mask, StringComparison.OrdinalIgnoreCase)).ToList() : all.Where(n => n.Name.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0).ToList(); }

    public void PickTab(int k)
    {
        if (!ready) return; for (int i = 0; i < tabButtons.Count; i++) tabButtons[i].BackColor = i == k ? Ui.Pick : Ui.Panel;
        foot.Text = Hint;
        if (k == 0) Only(pTree); else if (k == 1) { Only(pFiles); ask.Focus(); } else if (k == 2) Only(pCats);
        else if (k == 3) { Only(freshRows.Count > 0 ? (Control)fresh : empty); empty.Text = "Nothing bigger than 100 MB appeared in the last 7 days."; foot.Text = "What appeared on the drive in the last 7 days. Double-click to show it in the tree."; }
        else if (diffRows == null) { Only(empty); empty.Text = "This is the first scan, there is nothing to compare with yet.\nIt has been saved: next time this tab shows which folders grew."; }
        else { Only(diffRows.Count > 0 ? (Control)diff : empty); empty.Text = "Nothing bigger than 20 MB changed since " + oldNote + "."; foot.Text = "Compared with the scan of " + oldNote + ". Plus: grew. Minus: shrank or was deleted."; }
    }
    private void Only(Control c) { foreach (Control x in new Control[] { pTree, pFiles, pCats, fresh, diff, empty }) x.Visible = x == c; }
    private void Jump(Node n) { PickTab(0); tree.Show2(n); map.Choose(n); foot.Text = n.Path; }
    private void ShowMenu(string path, Point p)
    {
        if (path == null || path.Contains(MftReader.Service)) return;
        var m = new ContextMenuStrip(); m.Items.Add("Show in Explorer", null, (s, e) => Reveal(path)); m.Items.Add("Copy path", null, (s, e) => { try { Clipboard.SetText(path); } catch (ExternalException) { } }); m.Show(p);
    }
    private static void Reveal(string path)
    {
        if (path == null || path.Contains(MftReader.Service)) return;
        if (!File.Exists(path) && !Directory.Exists(path)) { MessageBox.Show("This file or folder no longer exists:\n" + path, "DiskMap"); return; }
        Process.Start("explorer.exe", path.Length <= 3 ? path : "/select,\"" + path + "\"");
    }

    // pictures of the window and numbers, for checking
    public void Check(string dir)
    {
        ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Location = new Point(-4000, -4000); Scan = new Scanner { Fake = Fake }; started = DateTime.Now; Scan.Run(drive, Walk); double scan = (DateTime.Now - started).TotalSeconds; Prepare(); Show(); Finish();
        var b = new StringBuilder(); long used = new DriveInfo(drive).TotalSize - new DriveInfo(drive).TotalFreeSpace;
        b.AppendLine("mft " + Scan.Mft + " " + Scan.Why + ", scan " + scan.ToString("0.0") + " s, with lists " + took.ToString("0.0") + " s, memory " + Ui.Size(Process.GetCurrentProcess().WorkingSet64));
        long parts = 0; foreach (List<Node> l in sections.Values) foreach (Node n in l) parts += n.Own;
        b.AppendLine("used " + Ui.Size(used) + ", tree " + Ui.Size(Scan.Root.Size) + ", difference " + Ui.Size(Scan.Root.Size - used) + ", sections " + Ui.Size(parts) + ", files " + Scan.Count + ", folders " + Scan.Root.Folders + ", lost " + Scan.Denied + ", map tiles " + map.Tiles);
        foreach (Row r in cats.Items) b.AppendLine("  " + r.Right + "\t" + r.Name);
        var self = new List<Node>(); var stk = new Stack<Node>(); stk.Push(Scan.Root); while (stk.Count > 0) { Node x = stk.Pop(); self.Add(x); if (x.Folder) foreach (Node k in x.Kids) stk.Push(k); }
        var own = new Dictionary<Cat, long>(); foreach (Node x in self) { long v = x.Size; if (x.Folder) foreach (Node k in x.Kids) v -= k.Size; long o; own.TryGetValue(x.Cat, out o); own[x.Cat] = o + v; }
        foreach (var g in own) { long files = g.Value, sec = sections.ContainsKey(g.Key) ? sections[g.Key].Sum(n => n.Own) : 0; if (Math.Abs(files - sec) > (64 << 20)) b.AppendLine("  MISMATCH " + g.Key + ": files " + Ui.Size(files) + ", section " + Ui.Size(sec)); }
        var w = Stopwatch.StartNew(); var hit = Match(Scan.All, "*.mp4", ".mp4"); b.AppendLine("search *.mp4: " + hit.Count + ", " + Ui.Size(hit.Sum(n => n.Size)) + ", " + w.ElapsedMilliseconds + " ms");
        b.AppendLine("diff: " + (diffRows == null ? "first" : diffRows.Count + " rows")); if (diffRows != null) foreach (Row r in diffRows.Take(6)) b.AppendLine("  " + r.Right + "\t" + r.Note);
        Node big = Scan.All.FirstOrDefault(n => n.Cat == Cat.Videos) ?? Scan.All.FirstOrDefault() ?? Scan.Root; Jump(big); Shot(dir + "\\0-tree.png");
        for (int t = 1; t < 5; t++) { PickTab(t); for (int i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(20); } Shot(dir + "\\" + t + "-tab.png"); }
        PickTab(0); for (int i = 0; i < 7; i++) tree.SortBy(i); b.AppendLine("sorting ok, selected " + tree.Selected.Name);
        File.WriteAllText(dir + "\\report.txt", b.ToString());
    }
    private void Shot(string f) { Application.DoEvents(); using (var b = new Bitmap(Width, Height)) { DrawToBitmap(b, new Rectangle(0, 0, Width, Height)); b.Save(f); } }
}

public static class Program
{
    [STAThread]
    public static int Main(string[] a)
    {
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture; System.Threading.Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture; Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); string sys = Path.GetPathRoot(Environment.SystemDirectory);
        if (a.Length >= 2 && a[0] == "--check")                              // --check <folder> [walk|demo]
        {
            Directory.CreateDirectory(a[1]); Snapshot.Folder = a[1];
            try { using (var f = new MainForm(sys) { Walk = a.Length > 2 && a[2] == "walk", Fake = a.Length > 2 && a[2] == "demo" }) f.Check(a[1]); return 0; } catch (Exception ex) { File.WriteAllText(a[1] + "\\report.txt", ex.ToString()); return 1; }
        }
        if (a.Length == 1 && a[0] == "--demo") { Snapshot.Folder = Path.Combine(Path.GetTempPath(), "DiskMap-demo"); Application.Run(new MainForm(sys) { Fake = true }); return 0; }
        Application.Run(new MainForm(sys)); return 0;
    }
}
