using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ShRePlay;

// SaveVideo: normal save into the chosen folder, and the fallback when Windows (here: Unix permissions) blocks it.
static class SaveTest
{
    static int failures;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failures++; }

    static int Main(string[] args)
    {
        string src = args[0], allowed = args[1], blocked = args[2];
        var rec = new Recorder("ffmpeg");
        Type segT = typeof(Recorder).GetNestedType("Segment", BindingFlags.NonPublic);
        var list = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(segT));
        for (int i = 0; i < 5; i++)
        {
            object seg = Activator.CreateInstance(segT);
            segT.GetField("Index").SetValue(seg, i);
            segT.GetField("Path").SetValue(seg, Path.Combine(src, "seg_" + i.ToString("D8") + ".ts"));
            list.Add(seg);
        }
        MethodInfo save = typeof(Recorder).GetMethod("SaveVideo", BindingFlags.NonPublic | BindingFlags.Instance);

        object[] a = { list, allowed, "Desktop", "15.12.2026 - 16.30.00", false, false, null, null };
        string file = (string)save.Invoke(rec, a);
        Check(!(bool)a[7] && File.Exists(file) && file.StartsWith(allowed) && new FileInfo(file).Length > 100000, "saved into the chosen folder: " + file);
        Check(rec.BlockedFolder == null, "no notice while the folder works");

        a = new object[] { list, blocked, "Desktop", "15.12.2026 - 16.31.00", false, false, null, null };
        file = (string)save.Invoke(rec, a);
        Check((bool)a[7] && File.Exists(file) && file.StartsWith(Recorder.BackupRoot), "blocked folder → backup folder: " + file);
        Check(rec.BlockedFolder == blocked, "notice shows the blocked folder");

        a = new object[] { list, allowed, "Desktop", "15.12.2026 - 16.32.00", false, false, null, null };
        file = (string)save.Invoke(rec, a);
        Check(!(bool)a[7] && rec.BlockedFolder == null, "notice goes away once saving works again");

        string staging = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShRePlay", "saving");
        Check(Directory.GetFiles(staging).Length == 0, "nothing left in the staging folder");
        Console.WriteLine(failures == 0 ? "ALL OK" : failures + " FAILED");
        return failures;
    }
}
