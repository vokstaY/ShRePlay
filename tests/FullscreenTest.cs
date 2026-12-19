using System;
using ShRePlay;

// FullscreenWatch: the notice about the hidden mouse pointer comes with a game in exclusive fullscreen, stays through
// Alt+Tab (the sequence from the author's app.log, 19.12.2026), and goes once the game runs borderless for a while.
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
        Log.Init();
        var w = new FullscreenWatch();
        DateTime t = new DateTime(2026, 12, 19, 1, 18, 21, DateTimeKind.Utc);
        const string game = "hl.exe", path = @"C:\Program Files (x86)\Steam\steamapps\common\Half-Life\hl.exe";

        Console.WriteLine("Exclusive fullscreen");
        Check(!w.Update(t), "nothing seen yet: no notice");
        w.SetFront(true, true, game);
        Check(w.Seen(game, path, false) && w.Game == game && w.GamePath == path && !w.OptimizationsOff, "game in exclusive fullscreen: notice");
        Check(!w.Seen(game, path, false), "the same again: no change");
        Check(w.Seen(game, path, true) && w.OptimizationsOff, "\"Disable fullscreen optimizations\" found: the other notice");

        Console.WriteLine("Alt+Tab (as in the log: desktop, the game for a second without exclusive mode, exclusive again)");
        w.SetFront(true, false, "explorer.exe");
        bool changed = false;
        for (int i = 0; i < 30; i++) changed |= w.Update(t = t.AddSeconds(1));
        Check(!changed && w.Game == game, "30 s on the desktop: the notice stays");
        w.SetFront(true, false, game);
        changed = w.Update(t = t.AddSeconds(1));
        w.SetFront(true, true, game);
        changed |= w.Seen(game, path, true);
        changed |= w.Update(t = t.AddSeconds(1));
        Check(!changed && w.Game == game, "back in the game: the notice stays, no flicker");
        w.SetFront(false, false, "steamwebhelper.exe");
        changed = false;
        for (int i = 0; i < 30; i++) changed |= w.Update(t = t.AddSeconds(1));
        Check(!changed && w.Game == game, "another window on another monitor: the notice stays");

        Console.WriteLine("Game switched to borderless");
        w.SetFront(true, false, "HL.EXE");
        changed = false;
        int clearedAfter = -1;
        for (int i = 1; i <= 15 && clearedAfter < 0; i++)
            if (w.Update(t = t.AddSeconds(1))) clearedAfter = i;
        Check(clearedAfter >= (int)FullscreenWatch.AwayBeforeClear.TotalSeconds && clearedAfter <= (int)FullscreenWatch.AwayBeforeClear.TotalSeconds + 1,
              "in front without exclusive mode: the notice goes after " + clearedAfter + " s");
        Check(w.Game == null && w.GamePath == null && !w.OptimizationsOff, "everything about the game is cleared");
        Check(!w.Update(t = t.AddSeconds(1)), "and stays cleared");

        Console.WriteLine("Borderless interrupted by exclusive mode");
        w.SetFront(true, true, game);
        w.Seen(game, path, false);
        w.SetFront(true, false, game);
        for (int i = 0; i < 5; i++) w.Update(t = t.AddSeconds(1));
        w.SetFront(true, true, game);
        w.Seen(game, path, false);
        w.Update(t = t.AddSeconds(1));
        w.SetFront(true, false, game);
        changed = false;
        for (int i = 0; i < 8; i++) changed |= w.Update(t = t.AddSeconds(1));
        Check(!changed && w.Game == game, "the 10 s start again after exclusive mode came back");

        Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
