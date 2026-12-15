using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using ShRePlay;

// Every language has every string, with the same {0} placeholders and line breaks as English; flags; Windows language → app language.
static class LangTest
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what);
        if (!ok) failures++;
    }

    static string Holes(string s)
    {
        return string.Join(",", Regex.Matches(s ?? "", @"\{\d\}").Cast<Match>().Select(m => m.Value).Distinct().OrderBy(x => x));
    }

    static int Main()
    {
        Console.WriteLine("Strings");
        Check(L.Codes.Length == L.Names.Length && L.Codes.Distinct().Count() == L.Codes.Length, L.Codes.Length + " languages, names, no duplicates");
        var keys = L.Keys.ToList();
        foreach (string code in L.Codes)
        {
            var missing = new List<string>();
            var holes = new List<string>();
            foreach (string k in keys)
            {
                string s = L.Raw(code, k), en = L.Raw("en", k);
                if (string.IsNullOrWhiteSpace(s)) { missing.Add(k); continue; }
                if (Holes(s) != Holes(en)) holes.Add(k + " (" + Holes(s) + " vs " + Holes(en) + ")");
                else if (s.Count(c => c == '\n') != en.Count(c => c == '\n')) holes.Add(k + " (line breaks)");
            }
            var unknown = L.ExtraKeys(code).Where(k => !keys.Contains(k)).ToList();
            Check(missing.Count == 0, code + ": all " + keys.Count + " strings" + (missing.Count > 0 ? " — missing " + string.Join(", ", missing) : ""));
            Check(holes.Count == 0, code + ": same {0} placeholders as English" + (holes.Count > 0 ? " — " + string.Join("; ", holes) : ""));
            Check(unknown.Count == 0, code + ": no unknown keys" + (unknown.Count > 0 ? " — " + string.Join(", ", unknown) : ""));
            L.Set(code);
            Check(L.Code == code && L.T("no.such.key") == "no.such.key" && L.F("monitor.n", 2).Contains("2") && L.Duration(90).Contains(L.T("unit.sec")), code + ": T / F / Duration");
        }
        L.Set("xx");
        Check(L.Code == "en", "unknown code → English");

        Console.WriteLine("Windows display language → app language");
        var map = new Dictionary<string, string> { { "ru", "ru" }, { "be", "ru" }, { "kk", "ru" }, { "en", "en" }, { "es", "es" }, { "de", "de" }, { "fr", "fr" },
                                                   { "it", "it" }, { "pt", "pt" }, { "uk", "uk" }, { "nb", "nb" }, { "nn", "nb" }, { "no", "nb" }, { "hi", "hi" }, { "ar", "en" },
                                                   { "ja", "en" }, { "", "en" }, { "DE", "de" } };
        foreach (var kv in map) Check(L.ForCulture(kv.Key) == kv.Value, "'" + kv.Key + "' → " + kv.Value);
        var st = new Settings();
        st.Parse(new[] { "language=uk" });
        st.Validate();
        Check(st.Language == "uk", "settings.ini keeps language=uk");

        Console.WriteLine("Flags");
        var seen = new HashSet<string>();
        foreach (string code in L.Codes)
            using (var bmp = Flags.Make(code, 30, 20))
            {
                var px = new List<string>();
                foreach (var p in new[] { new Point(5, 4), new Point(15, 10), new Point(25, 16), new Point(15, 3), new Point(4, 15) })
                    px.Add(bmp.GetPixel(p.X, p.Y).ToArgb().ToString("X8"));
                string sig = string.Join(" ", px);
                Check(seen.Add(sig), code + ": own flag (" + sig + ")");
            }

        Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
