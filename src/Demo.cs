// A made-up drive, so the program can be shown and tested without showing anybody's real files.
using System;
using System.Collections.Generic;

public static class Demo
{
    public const string Home = @"C:\Users\Alex";
    private static Random rnd; private static long now, size;

    public static Node Build(Scanner s)
    {
        rnd = new Random(7); now = DateTime.UtcNow.ToFileTimeUtc(); size = 0;
        var root = Dir("C:\\", null);
        Node users = Dir("Users", root), alex = Dir("Alex", users);
        Node videos = Dir("Videos", alex), caps = Dir("Captures", videos);
        for (int i = 0; i < 14; i++) { DateTime t = DateTime.Now.AddDays(-i * 3 - 0.3).AddMinutes(-rnd.Next(600)); File("Gameplay " + t.ToString("yyyy-MM-dd HH-mm") + ".mp4", caps, Gb(0.4, 9), false, t.ToFileTime()); }
        Node down = Dir("Downloads", alex);
        foreach (string n in new[] { "ubuntu-24.04-desktop-amd64.iso", "Blender-4.2-windows-x64.msi", "texture-pack-4k.zip", "dataset-images.zip", "setup.exe", "driver-552.22.exe", "OldBackup.rar" }) File(n, down, Gb(0.2, 6), rnd.Next(3) == 0);
        Files(down, "Photo_", ".jpg", 220, 2, 9);
        Node docs = Dir("Documents", alex), proj = Dir("Projects", docs);
        foreach (string p in new[] { "website", "mobile-app", "game-prototype" }) { Node d = Dir(p, proj); Node nm = Dir("node_modules", d); for (int k = 0; k < 30; k++) Files(Dir("package-" + k, nm), "index", ".js", 25, 0.01, 0.5); Files(Dir("src", d), "Module", ".cs", 60, 0.005, 0.08); Files(Dir("assets", d), "texture_", ".png", 80, 0.5, 12); }
        Files(Dir("Pictures", alex), "IMG_", ".jpg", 900, 2, 7);
        Files(Dir("Music", alex), "Track ", ".flac", 300, 18, 45);
        Node desk = Dir("Desktop", alex); File("Presentation final.pptx", desk, Mb(80), true); File("screen recording.mkv", desk, Gb(1, 3), true);
        Node app = Dir("AppData", alex), local = Dir("Local", app), temp = Dir("Temp", local);
        for (int k = 0; k < 6; k++) Files(Dir("tmp" + rnd.Next(1000, 9999), temp), "chunk", ".tmp", 40, 1, 60, true);
        Files(Dir("Cache", Dir("User Data", Dir("Chrome", Dir("Google", local)))), "f_", "", 1500, 0.02, 1.5);
        Files(Dir("Roaming", app), "settings", ".json", 50, 0.001, 0.2);
        Node games = Dir("Games", root);
        foreach (string g in new[] { "Racing Legends", "Space Frontier", "Castle Siege" }) { Node d = Dir(g, games); Files(Dir("Content", d), "pak", ".pak", rnd.Next(6, 20), 400, 3500); Files(Dir("Binaries", d), "module", ".dll", 40, 1, 40); Files(Dir("Movies", d), "intro", ".bk2", 5, 100, 900); }
        Node pf = Dir("Program Files", root);
        foreach (string p in new[] { "Office", "Adobe", "Mozilla Firefox", "7-Zip", "Steam" }) { Node d = Dir(p, pf); Files(d, "lib", ".dll", rnd.Next(30, 200), 0.1, 30); Files(d, "app", ".exe", 4, 1, 90); }
        Node win = Dir("Windows", root);
        Files(Dir("System32", win), "lib", ".dll", 3000, 0.02, 6); Files(Dir("DriverStore", Dir("System32", win)), "drv", ".sys", 400, 0.1, 40); Files(Dir("WinSxS", win), "pkg", ".dll", 2500, 0.02, 3);
        Files(Dir("Installer", win), "patch", ".msp", 30, 20, 300);
        File("pagefile.sys", root, Gb(12, 12), false); File("hiberfil.sys", root, Gb(6, 6), false);
        Files(Dir("$RECYCLE.BIN", root), "$R", ".dat", 20, 5, 900);
        s.Total = 512L << 30; s.Free = s.Total - size - (3L << 30);
        var meta = Dir(MftReader.Service, root); File("$MFT", meta, Gb(1.2, 1.2), false); File("$LogFile", meta, Mb(64), false);
        s.Free = s.Total - size; s.Mft = true;
        return root;
    }

    private static long Gb(double a, double b) { return (long)((a + rnd.NextDouble() * (b - a)) * (1L << 30)); }
    private static long Mb(double m) { return (long)(m * (1 << 20)); }
    private static Node Dir(string name, Node up)
    {
        if (up != null) foreach (Node k in up.Kids) if (k.Folder && k.Name == name) return k;
        var n = new Node { Name = name, Parent = up, Folder = true, Kids = new List<Node>() }; if (up != null) up.Kids.Add(n); return n;
    }
    private static void File(string name, Node up, long bytes, bool fresh, long at = 0)
    {
        long born = at != 0 ? at : now - (long)((fresh ? rnd.Next(1, 6) : rnd.Next(10, 900)) * 864000000000L);
        up.Kids.Add(new Node { Name = name, Parent = up, Size = (bytes + 4095) / 4096 * 4096, Real = bytes, Born = born, Mod = born }); size += (bytes + 4095) / 4096 * 4096;
    }
    private static void Files(Node up, string stem, string ext, int count, double minMb, double maxMb, bool fresh = false)
    {
        for (int i = 0; i < count; i++) File(stem + (i + 1).ToString("000") + ext, up, Mb(minMb + Math.Pow(rnd.NextDouble(), 3) * (maxMb - minMb)), fresh || rnd.Next(40) == 0);
    }
}
