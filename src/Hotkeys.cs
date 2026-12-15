using System;
using System.Drawing;
using System.Windows.Forms;

namespace ShRePlay
{
    /// <summary>Invisible message-only window that owns the global hotkeys.</summary>
    internal sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        public const int ClipId = 0x5243, RecordId = 0x5244, PauseId = 0x5245, ShowId = 0x5246;
        readonly System.Collections.Generic.HashSet<int> registered = new System.Collections.Generic.HashSet<int>();

        public event Action<int> Pressed;

        public HotkeyWindow()
        {
            CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE
        }

        public bool Register(int id, uint mods, uint vk)
        {
            Unregister(id);
            if (vk == 0) return true;            // no hotkey set (removed with Backspace)
            bool ok = Native.RegisterHotKey(Handle, id, mods | Native.MOD_NOREPEAT, vk);
            if (ok) registered.Add(id);
            return ok;
        }

        public void Unregister(int id)
        {
            if (registered.Remove(id)) Native.UnregisterHotKey(Handle, id);
        }

        public void UnregisterAll()
        {
            foreach (int id in new System.Collections.Generic.List<int>(registered)) Unregister(id);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                var h = Pressed;
                if (h != null) h(m.WParam.ToInt32());
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            UnregisterAll();
            DestroyHandle();
        }
    }

    /// <summary>Click it, press a combination (e.g. Alt+F10) — that's the new hotkey.</summary>
    internal sealed class HotkeyBox : TextBox
    {
        public uint Mods { get; private set; }
        public uint Key { get; private set; }
        public event EventHandler Changed;

        public HotkeyBox()
        {
            ReadOnly = true;
            ShortcutsEnabled = false;
            TextAlign = HorizontalAlignment.Center;
            Cursor = Cursors.Hand;
        }

        public void SetHotkey(uint mods, uint key)
        {
            Mods = mods;
            Key = key;
            Text = Settings.HotkeyFormat(mods, key);
        }

        protected override void OnEnter(EventArgs e)
        {
            base.OnEnter(e);
            BackColor = Color.FromArgb(56, 62, 80);
        }

        protected override void OnLeave(EventArgs e)
        {
            base.OnLeave(e);
            BackColor = Theme.Input;
            Text = Settings.HotkeyFormat(Mods, Key);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            Keys mods = keyData & Keys.Modifiers;

            if (key == Keys.Tab && mods == Keys.None) return base.ProcessCmdKey(ref msg, keyData);
            if (key == Keys.Escape) { Text = Settings.HotkeyFormat(Mods, Key); return true; }
            if (key == Keys.Back && mods == Keys.None)
            {
                // Backspace removes the hotkey
                SetHotkey(0, 0);
                var ch = Changed;
                if (ch != null) ch(this, EventArgs.Empty);
                return true;
            }

            uint m = 0;
            if ((mods & Keys.Control) != 0) m |= Native.MOD_CONTROL;
            if ((mods & Keys.Alt) != 0) m |= Native.MOD_ALT;
            if ((mods & Keys.Shift) != 0) m |= Native.MOD_SHIFT;

            if (key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu || key == Keys.LWin || key == Keys.RWin
                || key == Keys.LControlKey || key == Keys.RControlKey || key == Keys.LShiftKey || key == Keys.RShiftKey
                || key == Keys.LMenu || key == Keys.RMenu)
            {
                // only modifiers so far: show "Alt+…"
                string partial = Settings.HotkeyFormat(m, 0);
                Text = partial.Substring(0, partial.LastIndexOf('+') + 1) + "…";
                return true;
            }

            SetHotkey(m, (uint)key);
            var h = Changed;
            if (h != null) h(this, EventArgs.Empty);
            return true;
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (!e.Alt && !e.Control && !e.Shift && Text.EndsWith("…")) Text = Settings.HotkeyFormat(Mods, Key);
        }
    }
}
