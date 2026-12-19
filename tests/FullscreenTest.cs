using System;
using ShRePlay;

// FullscreenWatch: the notice about the hidden mouse pointer comes with a game in exclusive fullscreen whose exe has
// "Disable fullscreen optimizations" ticked, stays through Alt+Tab (the sequence from the author's app.log,
// 19.12.2026), and goes once the game runs borderless for a while or without the tick.
static class FullscreenTest
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what);
        if (!ok) failures++;
    }

    static int Main()
    {
        // no Log.Init(): the watcher's lines would land in the real app.log and look like a game was there
        var w = new FullscreenWatch();
        DateTime t = new DateTime(2026, 12, 19, 1, 18, 21, DateTimeKind.Utc);
        const string game = "cs2.exe", path = @"C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe";

        Console.WriteLine("Exclusive fullscreen with \"Disable fullscreen optimizations\"");
        Check(!w.Update(t), "nothing seen yet: no notice");
        w.SetFront(true, true, true, game);
        Check(w.Seen(game, path) && w.Game == game && w.GamePath == path, "notice");
        Check(!w.Seen(game, path) && !w.Update(t = t.AddSeconds(1)), "the same again: no change");

        Console.WriteLine("Alt+Tab (as in the log: desktop, the game for a second without exclusive mode, exclusive again)");
        w.SetFront(true, false, false, "explorer.exe");
        bool changed = false;
        for (int i = 0; i < 30; i++) changed |= w.Update(t = t.AddSeconds(1));
        Check(!changed && w.Game == game, "30 s on the desktop: the notice stays");
        w.SetFront(true, false, false, game);
        changed = w.Update(t = t.AddSeconds(1));
        w.SetFront(true, true, true, game);
        changed |= w.Seen(game, path);
        changed |= w.Update(t = t.AddSeconds(1));
        Check(!changed && w.Game == game, "back in the game: the notice stays, no flicker");
        w.SetFront(false, false, false, "steamwebhelper.exe");
        changed = false;
        for (int i = 0; i < 30; i++) changed |= w.Update(t = t.AddSeconds(1));
        Check(!changed && w.Game == game, "another window on another monitor: the notice stays");
        w.SetFront(true, true, false, "GeometryDash.exe");
        changed = false;
        for (int i = 0; i < 30; i++) changed |= w.Update(t = t.AddSeconds(1));
        Check(!changed && w.Game == game, "another game in exclusive fullscreen: the notice stays");

        Console.WriteLine("Game switched to borderless");
        w.SetFront(true, false, false, "CS2.EXE");
        int clearedAfter = -1;
        for (int i = 1; i <= 15 && clearedAfter < 0; i++)
            if (w.Update(t = t.AddSeconds(1))) clearedAfter = i;
        Check(clearedAfter >= (int)FullscreenWatch.AwayBeforeClear.TotalSeconds && clearedAfter <= (int)FullscreenWatch.AwayBeforeClear.TotalSeconds + 1,
              "in front without exclusive mode: the notice goes after " + clearedAfter + " s");
        Check(w.Game == null && w.GamePath == null, "everything about the game is cleared");
        Check(!w.Update(t = t.AddSeconds(1)), "and stays cleared");

        Console.WriteLine("Tick removed, game restarted in exclusive fullscreen");
        w.SetFront(true, true, true, game);
        w.Seen(game, path);
        w.SetFront(true, true, false, game);
        Check(w.Update(t = t.AddSeconds(1)) && w.Game == null, "the notice goes at once");

        Console.WriteLine("Borderless interrupted by exclusive mode");
        w.SetFront(true, true, true, game);
        w.Seen(game, path);
        w.SetFront(true, false, false, game);
        for (int i = 0; i < 5; i++) w.Update(t = t.AddSeconds(1));
        w.SetFront(true, true, true, game);
        w.Seen(game, path);
        w.Update(t = t.AddSeconds(1));
        w.SetFront(true, false, false, game);
        changed = false;
        for (int i = 0; i < 8; i++) changed |= w.Update(t = t.AddSeconds(1));
        Check(!changed && w.Game == game, "the 10 s start again after exclusive mode came back");

        Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
