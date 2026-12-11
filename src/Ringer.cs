// 울리기: 알람이 되면 고른 곳(이 PC · 기기들)에서 같이 울리고, 어디서든 '끄기' 나 '다시 알림'을 누르면 전부 멈춘다
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace AlarmNow
{
    public static class Ringer
    {
        /// <summary>기본 울릴 곳: all(전부) · pc(이 PC 만) · pick(고른 것: targets.list)</summary>
        public static string Mode { get => Kit.Get("targets.mode", "all"); set => Kit.Set("targets.mode", value); }
        public static List<string> Picked
        {
            get => Kit.Get("targets.list", "pc").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            set => Kit.Set("targets.list", string.Join(",", value));
        }
        public static int SnoozeMinutes { get => (int)Kit.GetNum("snooze", 5); set => Kit.Set("snooze", value); }
        public static int MaxMinutes { get => (int)Kit.GetNum("ring.max", 10); set => Kit.Set("ring.max", value); }
        public static string Sound { get => Kit.Get("sound", ""); set => Kit.Set("sound", value); }

        /// <summary>알람 하나가 울릴 곳 (pc = 이 PC, 나머지 = 기기 id)</summary>
        public static List<string> TargetsOf(Alarm a)
        {
            string t = string.IsNullOrEmpty(a?.Targets) ? (Mode == "pick" ? string.Join(",", Picked) : Mode) : a.Targets;
            var all = new List<string> { "pc" }; all.AddRange(Link.Devices.Select(d => d.Id));
            if (t == "all") return all;
            if (t == "pc") return new List<string> { "pc" };
            var list = t.Split(',').Where(all.Contains).ToList();
            return list.Count == 0 ? new List<string> { "pc" } : list;
        }

        public static string TargetsText(string targets)
        {
            if (string.IsNullOrEmpty(targets)) return I18n.T("기본") + " (" + TargetsText(Mode == "pick" ? string.Join(",", Picked) : Mode) + ")";
            if (targets == "all") return I18n.T("전부");
            if (targets == "pc") return I18n.T("이 PC");
            return string.Join(" · ", targets.Split(',').Select(id => id == "pc" ? I18n.T("이 PC") : Link.Devices.FirstOrDefault(d => d.Id == id)?.Name ?? "?"));
        }

        // ── 지금 울리는 것 ──
        sealed class Session { public string Id; public Alarm Alarm; public List<Device> Devices; public RingForm Form; public Timer Stop; }
        static Session _cur;
        static Control _ui;   // UI 스레드로 넘기기
        public static bool Ringing => _cur != null;

        public static void Init(Control ui)
        {
            _ui = ui;
            Link.Reply += (d, id, what) => _ui.BeginInvoke(new Action(() =>
            {
                if (_cur == null || id != _cur.Id) return;
                if (what == "dismiss") End(false, d.Name);
                else if (what == "snooze") End(true, d.Name);
            }));
        }

        public static void Ring(Alarm a)
        {
            if (_cur != null) End(false, null, silent: true);
            var targets = TargetsOf(a);
            var s = new Session { Id = a.Id + "-" + DateTime.Now.ToString("HHmmss"), Alarm = a, Devices = Link.Devices.Where(d => targets.Contains(d.Id)).ToList() };
            _cur = s;
            var msg = new Dictionary<string, object> { ["t"] = "ring", ["id"] = s.Id, ["label"] = a.Label ?? "", ["time"] = a.TimeText, ["max"] = (double)(MaxMinutes * 60), ["snooze"] = (double)SnoozeMinutes };
            foreach (var d in s.Devices) _ = Link.Send(d, new Dictionary<string, object>(msg));
            if (targets.Contains("pc")) { s.Form = new RingForm(a, () => End(false, null), () => End(true, null)); s.Form.Show(); }
            s.Stop = new Timer { Interval = Math.Max(1, MaxMinutes) * 60000 };
            s.Stop.Tick += (o, e) => { Kit.Log("알람이 " + MaxMinutes + "분 동안 꺼지지 않아 멈춤"); End(false, null); };
            s.Stop.Start();
            Kit.Log($"울림: {a.TimeText} {a.Label} → {string.Join(", ", targets.Select(t => t == "pc" ? "PC" : Link.Devices.FirstOrDefault(d => d.Id == t)?.Name ?? t))}");
        }

        /// <summary>끝내기 (어디서 눌렀든 전부). snooze = 다시 알림</summary>
        static void End(bool snooze, string by, bool silent = false)
        {
            var s = _cur; if (s == null) return;
            _cur = null;
            s.Stop?.Dispose();
            try { s.Form?.CloseQuiet(); } catch { }
            foreach (var d in s.Devices) _ = Link.Send(d, new Dictionary<string, object> { ["t"] = "stop", ["id"] = s.Id, ["by"] = by ?? Environment.MachineName });
            if (snooze && !silent) Alarms.Snooze(s.Alarm, SnoozeMinutes);
            if (!silent) Kit.Log((snooze ? "다시 알림" : "끔") + (by != null ? " (" + by + " 에서)" : " (PC 에서)"));
        }

        // ── 소리 ──
        public static List<string> Sounds()
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media");
            try { return Directory.GetFiles(dir, "Alarm*.wav").Concat(Directory.GetFiles(dir, "Ring*.wav")).OrderBy(x => x).ToList(); }
            catch { return new List<string>(); }
        }
        public static string SoundFile()
        {
            var s = Sound;
            if (!string.IsNullOrEmpty(s) && File.Exists(s)) return s;
            return Sounds().FirstOrDefault();
        }
    }

    /// <summary>PC 에서 울리는 창: 큰 시각 · 이름 · 끄기 · 다시 알림. 맨 위에 뜨고 소리를 되풀이</summary>
    public sealed class RingForm : ThemedForm
    {
        readonly SoundPlayer _sound;
        bool _quiet;
        public RingForm(Alarm a, Action dismiss, Action snooze)
        {
            T.DpiScale = T.FormScale(this);
            var t = T.Cur;
            Text = "AlarmNow"; TopMost = true; ShowInTaskbar = true; StartPosition = FormStartPosition.CenterScreen;
            MinimizeBox = MaximizeBox = false; ShowMinMax = false;
            try { Icon = Icon.ExtractAssociatedIcon(Kit.ExePath); } catch { }
            ClientSize = new Size(T.Dpi(440), T.Dpi(300));
            var root = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(20), T.Dpi(28), T.Dpi(16)) };
            var time = new Label { Text = DateTime.Now.ToString("HH:mm"), AutoSize = true, Font = new Font(t.Font.FontFamily, 44f, FontStyle.Bold), ForeColor = Kit.Meta.Brand, BackColor = Color.Transparent };
            var label = new Label { Text = string.IsNullOrEmpty(a.Label) ? I18n.T("알람") : a.Label, AutoSize = true, MaximumSize = new Size(T.Dpi(380), 0), Font = new Font(t.Font.FontFamily, 16f), ForeColor = t.Text, BackColor = Color.Transparent, Margin = new Padding(0, T.Dpi(2), 0, T.Dpi(18)) };
            var off = new TButton("끄기", BtnKind.Primary, "") { Width = T.Dpi(180), Height = T.Dpi(44) };
            var sn = new TButton(I18n.F("{0}분 뒤 다시", Ringer.SnoozeMinutes), BtnKind.Normal, "") { Width = T.Dpi(180), Height = T.Dpi(44) };
            off.Click += (s, e) => dismiss();
            sn.Click += (s, e) => snooze();
            root.Controls.Add(time); root.Controls.Add(label); root.Controls.Add(L.Row(off, sn));
            Controls.Add(root);
            FormClosing += (s, e) => { if (!_quiet) { _quiet = true; dismiss(); } };
            var f = Ringer.SoundFile();
            if (!DevShot.On) try { if (f != null) { _sound = new SoundPlayer(f); _sound.PlayLooping(); } else SystemSounds.Exclamation.Play(); } catch { }
            Shown += (s, e) => { Activate(); FlashWindow(); };
        }
        void FlashWindow() { try { FlashWindowEx(Handle); } catch { } }
        static void FlashWindowEx(IntPtr h) { var fi = new FLASHWINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(FLASHWINFO)), hwnd = h, dwFlags = 3 | 12, uCount = uint.MaxValue }; FlashWindowEx(ref fi); }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct FLASHWINFO { public uint cbSize; public IntPtr hwnd; public uint dwFlags, uCount, dwTimeout; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool FlashWindowEx(ref FLASHWINFO fi);

        public void CloseQuiet() { _quiet = true; try { _sound?.Stop(); _sound?.Dispose(); } catch { } Close(); }
        protected override void OnFormClosed(FormClosedEventArgs e) { try { _sound?.Stop(); } catch { } base.OnFormClosed(e); }
    }
}
