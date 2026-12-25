// The controls: tree with columns, map of all files, lists with bars.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

public static class Ui
{
    public static readonly Color Back = Color.FromArgb(24, 26, 31), Panel = Color.FromArgb(33, 36, 43), Line = Color.FromArgb(52, 56, 66), Text = Color.FromArgb(232, 234, 238), Dim = Color.FromArgb(150, 156, 168), Pick = Color.FromArgb(56, 66, 90), Bar = Color.FromArgb(70, 104, 172);
    public static readonly Dictionary<Cat, KeyValuePair<string, Color>> Cats = new Dictionary<Cat, KeyValuePair<string, Color>>
    {
        { Cat.Games, P("Games", 0x5B8DEF) }, { Cat.Videos, P("Videos", 0xE5679B) }, { Cat.Downloads, P("Downloads", 0x3FB68B) }, { Cat.Desktop, P("Desktop", 0xE8A33D) },
        { Cat.Documents, P("Documents, pictures, music", 0xB8C24A) }, { Cat.Programs, P("Programs", 0x8F7BE8) }, { Cat.AppData, P("App data", 0x4FB3C9) }, { Cat.Temp, P("Temporary files", 0xE0634F) },
        { Cat.Dev, P("Developer caches", 0xB07D5B) }, { Cat.Windows, P("Windows", 0x6F86A6) }, { Cat.Paging, P("Page file and hibernation", 0x9C8AA5) }, { Cat.Recycle, P("Recycle Bin", 0xA3A35C) }, { Cat.Other, P("Other", 0x7D838F) }, { Cat.Ntfs, P("NTFS metadata", 0x565B66) }
    };
    private static KeyValuePair<string, Color> P(string n, int rgb) { return new KeyValuePair<string, Color>(n, Rgb(rgb)); }
    public static Color Rgb(int rgb) { return Color.FromArgb(255, Color.FromArgb(rgb)); }
    public static readonly Color Grey = Rgb(0x6A707C);
    public static readonly Color[] Types = new[] { 0x5B8DEF, 0xE5679B, 0x3FB68B, 0xE8A33D, 0x8F7BE8, 0xE0634F, 0x4FB3C9, 0xB8C24A, 0xB07D5B, 0xC46FD0, 0x7FC97A, 0xD9C36A }.Select(Rgb).ToArray();
    public static string Size(long b)
    {
        double a = Math.Abs((double)b); string s = b < 0 ? "-" : "";
        return a >= 1L << 30 ? s + (a / (1L << 30)).ToString("0.0") + " GB" : a >= 1 << 20 ? s + (a / (1 << 20)).ToString("0.0") + " MB" : a >= 1024 || a == 0 ? s + (a / 1024).ToString("0") + " KB" : s + a + " B";
    }
    public static string Date(long t) { if (t <= 0) return ""; try { return DateTime.FromFileTime(t).ToString("yyyy-MM-dd HH:mm"); } catch (ArgumentException) { return ""; } }
    public static void Write(Graphics g, string t, Font f, Rectangle r, Color c, TextFormatFlags x) { TextRenderer.DrawText(g, t, f, r, c, x | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine); }
}

public class Row { public string Name, Note, Right, Path, Key; public long Value; public Color Color; public Node Node; }

public class Bars : ListBox
{
    private long max = 1; public bool Two;
    public Bars() { DrawMode = DrawMode.OwnerDrawFixed; BorderStyle = BorderStyle.None; BackColor = Ui.Panel; ForeColor = Ui.Text; IntegralHeight = false; DoubleBuffered = true; }
    public void Fill(IEnumerable<Row> rows) { BeginUpdate(); Items.Clear(); Items.AddRange(rows.ToArray()); max = Math.Max(1, Items.Cast<Row>().Select(r => Math.Abs(r.Value)).DefaultIfEmpty(1).Max()); EndUpdate(); }
    public Row At(Point p) { int i = IndexFromPoint(p); return i >= 0 && i < Items.Count && GetItemRectangle(i).Contains(p) ? (Row)Items[i] : null; }
    public void Measure() { ItemHeight = Math.Min(255, Two ? Font.Height * 2 + 18 : Font.Height + 18); }
    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        var r = (Row)Items[e.Index]; Graphics g = e.Graphics; Rectangle b = e.Bounds; int pad = Font.Height / 2, h = Font.Height + 2, w = b.Width - pad * 2;
        using (var br = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Ui.Pick : Ui.Panel)) g.FillRectangle(br, b);
        int rw = TextRenderer.MeasureText(r.Right, Font).Width + 4, y = b.Y + 4;
        Ui.Write(g, r.Right, Font, new Rectangle(b.Right - rw - pad, y, rw, h), Ui.Text, TextFormatFlags.Right);
        Ui.Write(g, r.Name, Font, new Rectangle(b.X + pad, y, w - rw - pad, h), Ui.Text, TextFormatFlags.EndEllipsis); y += h;
        if (Two) { Ui.Write(g, r.Note ?? "", Font, new Rectangle(b.X + pad, y, w, h), Ui.Dim, TextFormatFlags.PathEllipsis); y += h; }
        using (var br = new SolidBrush(Ui.Line)) g.FillRectangle(br, b.X + pad, y + 2, w, 4);
        using (var br = new SolidBrush(r.Color)) g.FillRectangle(br, b.X + pad, y + 2, Math.Max(2, (int)(w * (double)Math.Abs(r.Value) / max)), 4);
    }
}

public class TreeGrid : Control
{
    private class Line { public Node N; public int Deep; public bool Open; }
    private static readonly string[] Heads = { "Name", "% of parent", "Size on disk", "Size", "Files", "Folders", "Modified" };
    private readonly List<Line> lines = new List<Line>(); private readonly VScrollBar bar = new VScrollBar(); private int pick = -1, sort = 2; private bool up;
    public event Action<Node> Picked, Enter2; public event Action<Node, Point> Menu;
    public TreeGrid() { DoubleBuffered = true; ResizeRedraw = true; SetStyle(ControlStyles.Selectable, true); BackColor = Ui.Panel; bar.Dock = DockStyle.Right; Controls.Add(bar); bar.ValueChanged += (s, e) => Invalidate(); }
    private int H { get { return Font.Height + 7; } }
    private int Rows { get { return Math.Max(1, (Height - H) / H); } }
    public Node Selected { get { return pick >= 0 && pick < lines.Count ? lines[pick].N : null; } }
    public void Load2(Node root) { lines.Clear(); lines.Add(new Line { N = root }); Toggle(0); pick = 0; bar.Value = 0; Fit(); Invalidate(); }

    private static long Share(Node n) { return n.Parent == null || n.Parent.Size == 0 ? 1000 : n.Size * 1000 / n.Parent.Size; }
    private IEnumerable<Node> Order(List<Node> k)
    {
        if ((sort == 2 || sort == 1) && !up) return k;
        Func<Node, long> v = n => sort == 3 ? n.Real : sort == 4 ? n.Files : sort == 5 ? n.Folders : sort == 6 ? n.Mod : n.Size;
        if (sort == 0) return up ? k.OrderByDescending(n => n.Name, StringComparer.CurrentCultureIgnoreCase) : k.OrderBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase);
        return up ? k.OrderBy(v) : k.OrderByDescending(v);
    }
    private void Toggle(int i)
    {
        Line l = lines[i]; if (!l.N.Folder) return;
        if (l.Open) { int j = i + 1; while (j < lines.Count && lines[j].Deep > l.Deep) j++; lines.RemoveRange(i + 1, j - i - 1); if (pick > i) pick = Math.Max(i, pick - (j - i - 1)); }
        else { var add = Order(l.N.Kids).Select(n => new Line { N = n, Deep = l.Deep + 1 }).ToList(); lines.InsertRange(i + 1, add); if (pick > i) pick += add.Count; }
        l.Open = !l.Open; Fit(); Invalidate();
    }
    public void SortBy(int c)
    {
        if (sort == c) up = !up; else { sort = c; up = false; }
        Node was = Selected; var open = new HashSet<Node>(lines.Where(l => l.Open).Select(l => l.N)); Node root = lines[0].N; lines.Clear();
        var st = new Stack<Line>(); st.Push(new Line { N = root });
        while (st.Count > 0) { Line l = st.Pop(); lines.Add(l); if (open.Contains(l.N)) { l.Open = true; foreach (Node k in Order(l.N.Kids).Reverse()) st.Push(new Line { N = k, Deep = l.Deep + 1 }); } }
        pick = lines.FindIndex(l => l.N == was); Fit(); Seen(); Invalidate();
    }
    // opens every folder on the way
    public void Show2(Node n)
    {
        var way = new Stack<Node>(); for (Node x = n; x != null; x = x.Parent) way.Push(x);
        int i = 0; if (lines.Count == 0 || lines[0].N != way.Pop()) return;
        while (way.Count > 0) { if (!lines[i].Open) Toggle(i); Node w = way.Pop(); int j = lines.FindIndex(i + 1, l => l.N == w); if (j < 0) return; i = j; }
        pick = i; bar.Value = Math.Max(0, Math.Min(Top2, i - Rows / 3)); Invalidate();
    }
    private int Top2 { get { return Math.Max(0, lines.Count - Rows); } }
    private void Fit() { bar.LargeChange = Rows; bar.Maximum = Math.Max(0, lines.Count - 1); bar.Enabled = lines.Count > Rows; if (bar.Value > Top2) bar.Value = Top2; }
    private void Seen() { if (pick < 0) return; if (pick < bar.Value) bar.Value = pick; else if (pick >= bar.Value + Rows) bar.Value = Math.Min(Top2, pick - Rows + 1); }
    protected override void OnResize(EventArgs e) { base.OnResize(e); Fit(); }

    private Rectangle[] Cols()
    {
        int u = Font.Height, w = Width - bar.Width; int[] ws = { 0, u * 6, u * 6, u * 5, u * 5, u * 5, u * 8 };
        ws[0] = Math.Max(u * 12, w - ws.Sum()); var r = new Rectangle[7]; int x = 0; for (int i = 0; i < 7; i++) { r[i] = new Rectangle(x, 0, ws[i], H); x += ws[i]; } return r;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; var c = Cols(); int u = Font.Height, pad = u / 3;
        using (var back = new SolidBrush(Ui.Back)) using (var sel = new SolidBrush(Ui.Pick)) using (var bb = new SolidBrush(Ui.Bar)) using (var line = new SolidBrush(Ui.Line)) using (var pen = new Pen(Ui.Dim, 1.6f))
        {
            g.FillRectangle(back, 0, 0, Width, H);
            for (int i = 0; i < 7; i++) Ui.Write(g, Heads[i] + (sort == i ? up ? " ▲" : " ▼" : ""), Font, new Rectangle(c[i].X + pad, 0, c[i].Width - pad * 2, H), Ui.Dim, i == 0 ? TextFormatFlags.Left : TextFormatFlags.Right);
            for (int k = 0; k <= Rows && bar.Value + k < lines.Count; k++)
            {
                Line l = lines[bar.Value + k]; Node n = l.N; int y = H + k * H, x = pad + l.Deep * u; if (bar.Value + k == pick) g.FillRectangle(sel, 0, y, Width, H);
                g.SmoothingMode = SmoothingMode.AntiAlias; int cy = y + H / 2, q = u / 4;
                if (n.Folder && n.Kids.Count > 0) g.DrawLines(pen, l.Open ? new[] { new Point(x, cy - q / 2), new Point(x + q, cy + q / 2), new Point(x + q * 2, cy - q / 2) } : new[] { new Point(x + q / 2, cy - q), new Point(x + q * 3 / 2, cy), new Point(x + q / 2, cy + q) });
                g.SmoothingMode = SmoothingMode.None;
                int nx = x + u * 3 / 4;
                using (var ic = new SolidBrush(n.Folder ? Color.FromArgb(222, 184, 96) : Ui.Grey)) { int s = u * 3 / 5; if (n.Folder) { g.FillRectangle(ic, nx, cy - s / 2, s / 2, 3); g.FillRectangle(ic, nx, cy - s / 2 + 2, s + 2, s - 2); } else g.FillRectangle(ic, nx + 2, cy - s / 2, s - 3, s); }
                Ui.Write(g, n.Name, Font, new Rectangle(nx + u, y, Math.Max(1, c[0].Width - nx - u - pad), H), Ui.Text, TextFormatFlags.EndEllipsis);
                long sh = Share(n); var pr = new Rectangle(c[1].X + pad, y + 4, c[1].Width - pad * 2, H - 8); g.FillRectangle(line, pr); g.FillRectangle(bb, pr.X, pr.Y, (int)(pr.Width * Math.Min(1000, sh) / 1000), pr.Height);
                Ui.Write(g, (sh / 10.0).ToString("0.0") + " %", Font, pr, Ui.Text, TextFormatFlags.Right);
                string[] t = { Ui.Size(n.Size), Ui.Size(n.Real), n.Folder ? n.Files.ToString("N0") : "", n.Folder ? n.Folders.ToString("N0") : "", Ui.Date(n.Mod) };
                for (int i = 0; i < 5; i++) Ui.Write(g, t[i], Font, new Rectangle(c[i + 2].X + pad, y, c[i + 2].Width - pad * 2, H), i == 0 ? Ui.Text : Ui.Dim, TextFormatFlags.Right);
            }
        }
    }
    private void Pick(int i, bool tell) { if (lines.Count == 0) return; pick = Math.Max(0, Math.Min(lines.Count - 1, i)); Seen(); Invalidate(); if (tell && Picked != null) Picked(Selected); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus(); if (lines.Count == 0) return;
        if (e.Y < H) { var c = Cols(); for (int i = 0; i < 7; i++) if (c[i].Contains(e.X, 1)) SortBy(i); return; }
        int k = bar.Value + (e.Y - H) / H; if (k >= lines.Count) return; int x = Font.Height / 3 + lines[k].Deep * Font.Height;
        bool arrow = e.X >= x - 4 && e.X < x + Font.Height * 3 / 4; Pick(k, true);
        if (e.Button == MouseButtons.Right) { if (Menu != null) Menu(Selected, PointToScreen(e.Location)); } else if (arrow && e.Clicks == 1 || !arrow && e.Clicks == 2 && lines[k].N.Folder) Toggle(k); else if (e.Clicks == 2 && !lines[k].N.Folder && Enter2 != null) Enter2(Selected);
    }
    protected override void OnMouseWheel(MouseEventArgs e) { bar.Value = Math.Max(0, Math.Min(Top2, bar.Value - Math.Sign(e.Delta) * 3)); }
    protected override bool IsInputKey(Keys k) { return true; }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (pick < 0 || pick >= lines.Count) return; Line l = lines[pick];
        if (e.KeyCode == Keys.Down) Pick(pick + 1, true); else if (e.KeyCode == Keys.Up) Pick(pick - 1, true); else if (e.KeyCode == Keys.PageDown) Pick(pick + Rows, true); else if (e.KeyCode == Keys.PageUp) Pick(pick - Rows, true);
        else if (e.KeyCode == Keys.Home) Pick(0, true); else if (e.KeyCode == Keys.End) Pick(lines.Count - 1, true);
        else if (e.KeyCode == Keys.Right) { if (l.N.Folder && !l.Open) Toggle(pick); else Pick(pick + 1, true); }
        else if (e.KeyCode == Keys.Left) { if (l.Open) Toggle(pick); else { int i = pick; while (i > 0 && lines[i].Deep >= l.Deep) i--; Pick(i, true); } }
        else if (e.KeyCode == Keys.Enter && Enter2 != null) Enter2(Selected); else { base.OnKeyDown(e); return; }
        e.Handled = true;
    }
}

public class MapView : Control
{
    private struct Tile { public RectangleF R; public Node N; }
    private Node root, chosen; private Bitmap pic; private readonly List<Tile> tiles = new List<Tile>(); private readonly Dictionary<Node, RectangleF> where = new Dictionary<Node, RectangleF>();
    public Func<Node, Color> Paint2 = n => Ui.Grey; public event Action<Node> Picked; public event Action<Node, Point> Menu; public event Action<Node> Hover;
    public int Tiles { get { return tiles.Count; } }
    public MapView() { DoubleBuffered = true; ResizeRedraw = true; BackColor = Ui.Back; }
    public void Show(Node r) { root = r; Draw(); }
    public void Choose(Node n) { chosen = n; Invalidate(); }
    protected override void OnResize(EventArgs e) { Draw(); base.OnResize(e); }

    private void Draw()
    {
        tiles.Clear(); where.Clear(); if (pic != null) { pic.Dispose(); pic = null; }
        if (root == null || Width < 10 || Height < 10) return;
        pic = new Bitmap(Width, Height); using (Graphics g = Graphics.FromImage(pic)) { g.Clear(Ui.Back); Put(g, root, new RectangleF(0, 0, Width, Height), 0); }
        Invalidate();
    }
    private void Put(Graphics g, Node n, RectangleF r, int deep)
    {
        where[n] = r;
        if (!n.Folder || n.Kids.Count == 0 || r.Width * r.Height < 12 || deep > 60) { Leaf(g, n, r); return; }
        if (r.Width > 30 && r.Height > 30) r.Inflate(-1, -1);
        double k = (double)r.Width * r.Height / Math.Max(1, n.Size); var v = new List<double>(); double rest = n.Size;
        foreach (Node c in n.Kids) { if (c.Size * k < 3) break; v.Add(c.Size); rest -= c.Size; }
        int real = v.Count; if (real == 0) { Leaf(g, n, r); return; } if (rest * k >= 1) v.Add(rest);
        var q = Squares(v, r); for (int i = 0; i < real; i++) Put(g, n.Kids[i], q[i], deep + 1);
        if (v.Count > real) Leaf(g, n, q[real]);
    }
    private void Leaf(Graphics g, Node n, RectangleF r)
    {
        tiles.Add(new Tile { R = r, N = n }); Color c = n.Folder ? Ui.Line : Paint2(n); if (r.Width < 1 || r.Height < 1) return;
        var i = new RectangleF(r.X, r.Y, Math.Max(1, r.Width - 1), Math.Max(1, r.Height - 1));
        if (i.Width < 6 || i.Height < 6) { using (var b = new SolidBrush(c)) g.FillRectangle(b, i); return; }
        using (var b = new LinearGradientBrush(new RectangleF(i.X - 1, i.Y - 1, i.Width + 2, i.Height + 2), ControlPaint.Light(c, 0.25f), Mix(c, Color.Black, 0.72), 50f)) g.FillRectangle(b, i);
        if (n.Folder || i.Width < Font.Height * 5 || i.Height < Font.Height * 2.4) return;
        var t = Rectangle.Round(i); t.Inflate(-4, -3); Color ink = c.GetBrightness() > 0.6 ? Color.FromArgb(18, 20, 24) : Color.White;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using (var b = new SolidBrush(ink)) using (var f = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter }) { g.DrawString(n.Name, Font, b, new RectangleF(t.X, t.Y, t.Width, Font.Height + 2), f); g.DrawString(Ui.Size(n.Size), Font, b, new RectangleF(t.X, t.Y + Font.Height, t.Width, Font.Height + 2), f); }
    }
    private static Color Mix(Color a, Color b, double k) { return Color.FromArgb((int)(a.R * k + b.R * (1 - k)), (int)(a.G * k + b.G * (1 - k)), (int)(a.B * k + b.B * (1 - k))); }

    public static RectangleF[] Squares(List<double> v, RectangleF area)       // squarified treemap: values in, rectangles out in the same order
    {
        var res = new RectangleF[v.Count]; double sum = v.Sum(); if (sum <= 0 || area.Width <= 0 || area.Height <= 0) return res;
        double k = (double)area.Width * area.Height / sum, x = area.X, y = area.Y, w = area.Width, h = area.Height; int i = 0;
        while (i < v.Count)
        {
            double side = Math.Max(0.01, Math.Min(w, h)), s = 0, worst = double.MaxValue, mn = double.MaxValue, mx = 0; int j = i;
            while (j < v.Count)
            {
                double a = Math.Max(1e-6, v[j] * k), s2 = s + a, mn2 = Math.Min(mn, a), mx2 = Math.Max(mx, a), q = Math.Max(side * side * mx2 / (s2 * s2), s2 * s2 / (side * side * mn2));
                if (q > worst) break; worst = q; s = s2; mn = mn2; mx = mx2; j++;
            }
            double thick = s / side, p = 0;
            for (int t = i; t < j; t++)
            {
                double len = Math.Max(1e-6, v[t] * k) / thick;
                res[t] = w >= h ? new RectangleF((float)x, (float)(y + p), (float)thick, (float)len) : new RectangleF((float)(x + p), (float)y, (float)len, (float)thick); p += len;
            }
            if (w >= h) { x += thick; w = Math.Max(0, w - thick); } else { y += thick; h = Math.Max(0, h - thick); }
            i = j;
        }
        return res;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (pic != null) e.Graphics.DrawImageUnscaled(pic, 0, 0);
        Node n = chosen; RectangleF r; while (n != null && !where.ContainsKey(n)) n = n.Parent;          // too small to draw: its folder
        if (n == null || n == root || !where.TryGetValue(n, out r)) return;
        using (var a = new Pen(Color.Black, 4)) using (var b = new Pen(Color.White, 2)) { e.Graphics.DrawRectangle(a, r.X + 1, r.Y + 1, Math.Max(2, r.Width - 3), Math.Max(2, r.Height - 3)); e.Graphics.DrawRectangle(b, r.X + 1, r.Y + 1, Math.Max(2, r.Width - 3), Math.Max(2, r.Height - 3)); }
    }
    private Node Hit(Point p) { foreach (Tile t in tiles) if (t.R.Contains(p)) return t.N; return null; }
    protected override void OnMouseMove(MouseEventArgs e) { if (Hover != null) Hover(Hit(e.Location)); }
    protected override void OnMouseDown(MouseEventArgs e) { Node n = Hit(e.Location); if (n == null) return; if (Picked != null) Picked(n); if (e.Button == MouseButtons.Right && Menu != null) Menu(n, PointToScreen(e.Location)); }
}
