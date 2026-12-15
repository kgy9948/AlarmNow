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
        /// <summary>이 PC 에서는 울리지 않음 (기기들만)</summary>
        public static bool PcMute { get => Kit.GetBool("pc.mute", false); set => Kit.Set("pc.mute", value); }

        /// <summary>알람 하나가 울릴 곳 (pc = 이 PC, 나머지 = 기기 id)</summary>
        public static List<string> TargetsOf(Alarm a)
        {
            string t = string.IsNullOrEmpty(a?.Targets) ? (Mode == "pick" ? string.Join(",", Picked) : Mode) : a.Targets;
            var all = new List<string> { "pc" }; all.AddRange(Link.Devices.Select(d => d.Id));
            List<string> list;
            if (t == "all") list = all;
            else if (t == "pc") list = new List<string> { "pc" };
            else { list = t.Split(',').Where(all.Contains).ToList(); if (list.Count == 0) list = new List<string> { "pc" }; }
            return list.Where(Rings).ToList();   // '울리지 않음'으로 둔 곳은 빼기
        }

        /// <summary>그곳에서 울려도 되나 (기기 · PC 의 '울리지 않음')</summary>
        public static bool Rings(string id) => id == "pc" ? !PcMute : Link.Devices.FirstOrDefault(d => d.Id == id) is Device d && !d.Mute;

        public static string TargetsText(string targets)
        {
            if (string.IsNullOrEmpty(targets)) return I18n.T("기본") + " (" + TargetsText(Mode == "pick" ? string.Join(",", Picked) : Mode) + ")";
            if (targets == "all") return I18n.T("전부");
            if (targets == "pc") return I18n.T("이 PC");
            return string.Join(" · ", targets.Split(',').Select(id => id == "pc" ? I18n.T("이 PC") : Link.Devices.FirstOrDefault(d => d.Id == id)?.Name ?? "?"));
        }

        // ── 지금 울리는 것 ──
        sealed class Session { public string Id; public Alarm Alarm; public List<Device> Devices; public Device Origin; public RingForm Form; public Timer Stop; }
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
            Link.RemoteRing += (d, id, label, time) => _ui.BeginInvoke(new Action(() => RingFrom(d, id, label, time)));
        }

        /// <summary>폰(시계 앱)에서 알람이 울림 → 이 PC 와 다른 기기도 같이 (그 폰은 이미 울리는 중)</summary>
        public static void RingFrom(Device origin, string id, string label, string time)
        {
            if (origin == null || string.IsNullOrEmpty(id)) return;
            if (!origin.Share) { Kit.Log($"{origin.Name} 의 알람은 함께 울리지 않도록 설정됨"); return; }
            if (_cur != null && _cur.Id == id) return;
            var a = new Alarm { Hour = DateTime.Now.Hour, Minute = DateTime.Now.Minute, Label = string.IsNullOrWhiteSpace(label) ? I18n.T("알람") : label, Days = 0 };
            var devs = Link.Devices.Where(d => d != origin && !d.Mute && !string.IsNullOrEmpty(d.Name)).ToList();
            Start(a, id, devs, !PcMute, origin, time);
        }

        public static void Ring(Alarm a)
        {
            var targets = TargetsOf(a);
            if (targets.Count == 0) { Kit.Log($"울릴 곳이 없음 (모두 '울리지 않음'): {a.TimeText} {a.Label}"); return; }
            Start(a, a.Id + "-" + DateTime.Now.ToString("HHmmss"), Link.Devices.Where(d => targets.Contains(d.Id)).ToList(), targets.Contains("pc"), null, a.TimeText);
        }

        static void Start(Alarm a, string id, List<Device> devices, bool onPc, Device origin, string time)
        {
            if (_cur != null) End(false, null, silent: true);
            var s = new Session { Id = id, Alarm = a, Devices = devices, Origin = origin };
            _cur = s;
            string from = origin?.Name ?? Environment.MachineName;
            var msg = new Dictionary<string, object> { ["t"] = "ring", ["id"] = s.Id, ["label"] = a.Label ?? "", ["time"] = time, ["from"] = from, ["max"] = (double)(MaxMinutes * 60), ["snooze"] = (double)SnoozeMinutes };
            foreach (var d in s.Devices) _ = Link.Send(d, new Dictionary<string, object>(msg));
            if (onPc) { s.Form = new RingForm(a, () => End(false, null), () => End(true, null), origin?.Name); s.Form.Show(); }
            s.Stop = new Timer { Interval = Math.Max(1, MaxMinutes) * 60000 };
            s.Stop.Tick += (o, e) => { Kit.Log("알람이 " + MaxMinutes + "분 동안 꺼지지 않아 멈춤"); End(false, null); };
            s.Stop.Start();
            var where = new List<string>(); if (onPc) where.Add("PC"); where.AddRange(devices.Select(d => d.Name));
            Kit.Log($"울림: {time} {a.Label}" + (origin != null ? $" ({origin.Name} 에서 울림)" : "") + $" → {(where.Count == 0 ? "-" : string.Join(", ", where))}");
        }

        /// <summary>끝내기 (어디서 눌렀든 전부). snooze = 다시 알림</summary>
        static void End(bool snooze, string by, bool silent = false)
        {
            var s = _cur; if (s == null) return;
            _cur = null;
            s.Stop?.Dispose();
            try { s.Form?.CloseQuiet(); } catch { }
            var stopTo = s.Devices.ToList(); if (s.Origin != null && by != s.Origin.Name) stopTo.Add(s.Origin);   // 폰 시계 앱 알람도 끄기 (또는 다시 알림)
            foreach (var d in stopTo) _ = Link.Send(d, new Dictionary<string, object> { ["t"] = "stop", ["id"] = s.Id, ["by"] = by ?? Environment.MachineName, ["snooze"] = snooze });
            if (snooze && !silent && s.Origin == null) Alarms.Snooze(s.Alarm, SnoozeMinutes);   // 폰 알람의 다시 알림은 폰 시계 앱이 맡음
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
        public RingForm(Alarm a, Action dismiss, Action snooze, string from = null)
        {
            T.DpiScale = T.FormScale(this);
            var t = T.Cur;
            Text = "AlarmNow"; TopMost = true; ShowInTaskbar = true; StartPosition = FormStartPosition.CenterScreen;
            MinimizeBox = MaximizeBox = false; ShowMinMax = false;
            try { Icon = Icon.ExtractAssociatedIcon(Kit.ExePath); } catch { }
            ClientSize = new Size(T.Dpi(440), T.Dpi(300));
            var root = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(20), T.Dpi(28), T.Dpi(16)) };
            var time = new Label { Text = DateTime.Now.ToString("HH:mm"), AutoSize = true, Font = new Font(t.Font.FontFamily, 44f, FontStyle.Bold), ForeColor = Kit.Meta.Brand, BackColor = Color.Transparent };
            var label = new Label { Text = (string.IsNullOrEmpty(a.Label) ? I18n.T("알람") : a.Label) + (from != null ? "\n" + I18n.F("{0} 에서 울리는 알람", from) : ""), AutoSize = true, MaximumSize = new Size(T.Dpi(380), 0), Font = new Font(t.Font.FontFamily, 16f), ForeColor = t.Text, BackColor = Color.Transparent, Margin = new Padding(0, T.Dpi(2), 0, T.Dpi(18)) };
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
