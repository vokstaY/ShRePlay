using System;
using System.IO;
using System.Media;
using System.Reflection;

namespace ShRePlay
{
    /// <summary>Optional sound when a clip is saved (useful in exclusive fullscreen, where no window can be shown).</summary>
    internal static class Sounds
    {
        static byte[] saved;

        public static void PlaySaved()
        {
            try
            {
                if (saved == null)
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("ShRePlay.saved.wav"))
                    using (var ms = new MemoryStream())
                    {
                        if (s == null) return;
                        s.CopyTo(ms);
                        saved = ms.ToArray();
                    }
                new SoundPlayer(new MemoryStream(saved)).Play();   // asynchronous
            }
            catch (Exception ex) { Log.Error("sound", ex); }
        }
    }
}
