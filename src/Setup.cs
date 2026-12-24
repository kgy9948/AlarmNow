// 첫 실행 설정 마법사: 모양 → 시작 → 알람 → 폰 · 기기 → 실험실 → 끝.
// 처음 켤 때(설정 파일이 없을 때) 한 번 뜨고, 설정 › '처음 설정 다시'로 언제든 다시 연다.
// 각 단계는 '다음'(또는 '이전')을 눌러야 저장되고, '건너뛰기'는 그 단계에서 바꾼 것을 버린다.
// 아무것도 고르지 않으면 지금 값이 그대로 남는다 (기본값을 바꾸지 않음).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace AlarmNow
{
    public static class Setup
    {
        /// <summary>이번 실행에서 처음 설정을 보여 줘야 함 (새로 설치)</summary>
        public static bool Pending;
        /// <summary>테마 · 언어를 바꿔 창을 다시 만든 뒤 이어서 열 단계 (-1 = 없음)</summary>
        public static int ResumeStep = -1;
        static bool _wantPair, _running;

        /// <summary>앱 시작 때: 설정 파일이 없으면 새로 설치 → 마법사 대기. 있는데 표시가 없으면 이전 버전에서 업데이트 → 본 것으로</summary>
        public static void Detect()
        {
            bool fresh = !File.Exists(Path.Combine(Kit.DataDir, "settings.json"));
            var raw = Kit.GetRaw("setup.done");
            if (raw is bool b) { Pending = !b; return; }
            if (fresh) { Kit.Set("setup.done", false); Pending = true; }   // 숨겨진 채(--tray) 시작해 다른 설정이 먼저 저장돼도 잊지 않게
            else Kit.Set("setup.done", true);
        }

        /// <summary>마법사 열기 (중간에 닫아도 '본 것'으로 침)</summary>
        public static void Run(MainForm owner, int step = 0)
        {
            if (_running || owner == null || owner.IsDisposed) return;
            _running = true;
            Pending = false; ResumeStep = -1;
            if (!MainForm.IsDemo) Kit.Set("setup.done", true);
            bool restart;
            try
            {
                using (var f = new SetupForm(step, MainForm.IsDemo))
                {
                    f.ShowDialog(owner);
                    _wantPair |= f.WantPair;
                    restart = f.Restart;
                    if (restart) ResumeStep = f.Step;
                }
            }
            finally { _running = false; }
            if (restart) { Kit.RequestRebuild(); return; }   // 테마 · 언어가 바뀜 → 새 창에서 다음 단계부터 이어서
            if (owner.IsDisposed) return;
            if (_wantPair) { _wantPair = false; owner.StartPairing(); }
            else owner.RefreshPage();
        }

        // ── 개발 · 검수: 화면 밖에 띄워 단계마다 PNG (실제 설정은 바꾸지 않음) ──
        //   AlarmNow.exe --shot-setup <폴더> [--en] [--walk]
        //   --walk: (포터블 사본에서만 쓸 것) 다음 · 건너뛰기를 눌러 저장이 맞게 되는지 시험
        public static void Shots(string[] args)
        {
            string dir = args[1]; Directory.CreateDirectory(dir);
            DevShot.On = true;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            I18n.Init(args.Contains("--en") ? "en" : "ko");
            if (args.Contains("--walk")) { Walk(dir); return; }
            MainForm.Demo();
            string keep = Kit.Get("theme", "auto");
            try
            {
                foreach (var th in new[] { "light", "dark" })
                {
                    Kit.Set("theme", th); Kit.ApplyTheme();
                    for (int s = 0; s < SetupForm.Count; s++)
                        using (var f = new SetupForm(s, true) { StartPosition = FormStartPosition.Manual, Location = new Point(-5000, -5000), ShowInTaskbar = false })
                        {
                            f.Show(); Pump(500);
                            Capture(f, Path.Combine(dir, "setup-" + (s + 1) + "-" + th + (I18n.En ? "-en" : "") + ".png"));
                            f.Close();
                        }
                }
            }
            finally { Kit.Set("theme", keep); }
        }

        static void Walk(string dir)
        {
            Kit.ApplyTheme();
            var log = new List<string>();
            using (var f = new SetupForm(2, false) { StartPosition = FormStartPosition.Manual, Location = new Point(-5000, -5000), ShowInTaskbar = false })
            {
                f.Show(); Pump(300);
                // 알람 단계: 다시 알림 7분 → 다음 (저장)
                Find<TNumber>(f).First().Value = 7; f.Press("next"); Pump(200);
                log.Add("step after next = " + f.Step + ", snooze = " + Ringer.SnoozeMinutes);
                // 폰 · 기기 단계: 울릴 곳 '이 PC 만' → 건너뛰기 (버림)
                Find<TSegment>(f).First().SelectedIndex = 1; f.Press("skip"); Pump(200);
                log.Add("step after skip = " + f.Step + ", targets.mode = " + Ringer.Mode);
                // 실험실 단계: 계산 문제 켬 → 다음
                var math = Find<TCheck>(f).First(c => c.Text.Contains("계산"));
                math.Checked = true; f.Press("next"); Pump(200);
                log.Add("step after next = " + f.Step + ", lab.math = " + Labs.Math);
                f.Press("next"); Pump(200);
                log.Add("closed = " + f.IsDisposed + " / visible = " + (!f.IsDisposed && f.Visible));
            }
            File.WriteAllLines(Path.Combine(dir, "walk.txt"), log);
        }

        static IEnumerable<T> Find<T>(Control c) where T : Control
        {
            foreach (Control k in c.Controls)
            {
                if (k is T t) yield return t;
                foreach (var x in Find<T>(k)) yield return x;
            }
        }

        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
        static void Capture(Form f, string path)
        {
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    IntPtr hdc = g.GetHdc();
                    bool ok = PrintWindow(f.Handle, hdc, 2);
                    g.ReleaseHdc(hdc);
                    if (!ok) f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
                }
                bmp.Save(path, ImageFormat.Png);
            }
        }
        static void Pump(int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Application.DoEvents(); System.Threading.Thread.Sleep(15); } }
    }

    /// <summary>마법사 창. 단계마다 내용을 다시 만들고, '다음'에서 그 단계의 선택을 저장</summary>
    public sealed class SetupForm : ThemedForm
    {
        public const int Count = 6;
        static readonly string[] Names = { "모양", "시작", "알람", "폰 · 기기 연결", "실험실", "끝" };
        public int Step { get; private set; }
        public bool Restart, WantPair;
        readonly bool _demo;
        readonly Panel _content;
        readonly Label _stepText, _title;
        readonly TProgress _bar;
        readonly TButton _back, _skip, _next, _skipAll;
        Func<bool> _apply;   // 이 단계의 선택 저장 (false = 저장 못 함, 머무름)

        public SetupForm(int step, bool demo)
        {
            T.DpiScale = T.FormScale(this);
            var t = T.Cur;
            _demo = demo;
            Step = Math.Max(0, Math.Min(Count - 1, step));
            Text = I18n.T("처음 설정") + " — WakeMesh";
            ShowMinMax = false; MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterParent;
            try { Icon = Icon.ExtractAssociatedIcon(Kit.ExePath); } catch { }
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(T.Dpi(780), wa.Width - 40), Math.Min(T.Dpi(640), wa.Height - 40));
            MinimumSize = new Size(Math.Min(T.Dpi(600), wa.Width - 40), Math.Min(T.Dpi(480), wa.Height - 40));
            KeyPreview = true;

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = t.Window, Padding = Padding.Empty, Margin = Padding.Empty };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var head = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Dock = DockStyle.Fill, BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(10), T.Dpi(28), 0), Margin = Padding.Empty };
            _stepText = new Label { AutoSize = true, ForeColor = t.SubText, BackColor = Color.Transparent, Font = t.Small, Margin = new Padding(0, 0, 0, T.Dpi(2)) };
            _title = new Label { AutoSize = true, ForeColor = t.Text, BackColor = Color.Transparent, Font = t.Header, Margin = new Padding(0, 0, 0, T.Dpi(6)) };
            _bar = new TProgress(700) { Margin = new Padding(0, 0, 0, T.Dpi(4)) };
            head.Controls.Add(_stepText); head.Controls.Add(_title); head.Controls.Add(_bar);

            _content = new Panel { Dock = DockStyle.Fill, BackColor = t.Window, Margin = Padding.Empty };

            var foot = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(10), T.Dpi(22), T.Dpi(14)), Margin = Padding.Empty };
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _skipAll = new TButton("모두 건너뛰기", BtnKind.Ghost, "");
            _skipAll.Click += (s, e) => Close();
            var hint = L.Text("Enter 다음 · Alt+← 이전 · Esc 닫기", true);
            var left = L.Row(_skipAll, hint);
            var right = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Margin = Padding.Empty };
            _back = new TButton("이전", BtnKind.Normal, ""); _back.Click += (s, e) => Press("back");
            _skip = new TButton("건너뛰기", BtnKind.Normal, ""); _skip.Click += (s, e) => Press("skip");
            _next = new TButton("다음", BtnKind.Primary, ""); _next.Click += (s, e) => Press("next");
            right.Controls.Add(_back); right.Controls.Add(_skip); right.Controls.Add(_next);
            foot.Controls.Add(left, 0, 0); foot.Controls.Add(right, 1, 0);

            root.Controls.Add(head, 0, 0); root.Controls.Add(_content, 0, 1); root.Controls.Add(foot, 0, 2);
            Controls.Add(root);
            Resize += (s, e) => _bar.Width = Math.Max(T.Dpi(200), ClientSize.Width - T.Dpi(56));
            ShowStep();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter && !e.Alt && !(ActiveControl is TCombo)) { Press("next"); e.Handled = e.SuppressKeyPress = true; }
            else if (e.Alt && e.KeyCode == Keys.Left) { Press("back"); e.Handled = true; }
            else if (e.Alt && e.KeyCode == Keys.Right) { Press("skip"); e.Handled = true; }
            base.OnKeyDown(e);
        }

        /// <summary>back · skip · next</summary>
        public void Press(string what)
        {
            if (what == "back" && Step == 0) return;
            if (what != "skip" && _apply != null && !_apply()) return;
            if (Restart) { if (what != "back") Step = Math.Min(Count - 1, Step + 1); Close(); return; }
            if (what == "back") Step--;
            else if (Step >= Count - 1) { Close(); return; }
            else Step++;
            ShowStep();
        }

        void ShowStep()
        {
            _stepText.Text = I18n.F("{0} / {1} 단계", Step + 1, Count);
            _title.Text = I18n.T(Names[Step]);
            _bar.Value = (Step + 1) / (double)Count;
            _back.Visible = Step > 0;
            _skip.Visible = Step < Count - 1;
            _skipAll.Visible = Step < Count - 1;
            _next.Text = Step == Count - 1 ? "시작하기" : "다음";
            _apply = null;
            NoFlicker.Freeze(_content, () =>
            {
                _content.SuspendLayout();
                foreach (Control c in _content.Controls.Cast<Control>().ToList()) { _content.Controls.Remove(c); c.Dispose(); }
                var host = KitForm.CardHost(Build);
                host.Padding = new Padding(T.Dpi(28), T.Dpi(8), T.Dpi(20), T.Dpi(8));
                _content.Controls.Add(host);
                _content.ResumeLayout(true);
                if (host.Tag is Action relayout) relayout();
            });
            _next.Focus();
        }

        void Build(FlowLayoutPanel f)
        {
            switch (Step)
            {
                case 0: Look(f); break;
                case 1: Start(f); break;
                case 2: Alarm(f); break;
                case 3: Phone(f); break;
                case 4: LabsStep(f); break;
                default: Done(f); break;
            }
        }

        static Label Intro(FlowLayoutPanel f, string s)
        {
            var l = new Label { Text = s, AutoSize = true, ForeColor = T.Cur.SubText, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, T.Dpi(12)) };
            f.Controls.Add(l);
            return l;
        }

        // ① 모양: 테마 · 언어
        void Look(FlowLayoutPanel f)
        {
            Intro(f, "WakeMesh 에 오신 것을 환영합니다. 몇 가지만 고르면 바로 쓸 수 있습니다. 모든 단계는 건너뛸 수 있고, 나중에 설정에서 언제든 바꿀 수 있습니다.");
            var c = new TCard("화면");
            var themes = new[] { "auto", "light", "dark" };
            var th = new TSegment("자동", "심플 라이트", "심플 다크") { SelectedIndex = Math.Max(0, Array.IndexOf(themes, Kit.Get("theme", "auto"))) };
            KitForm.Row(c, "테마", th);
            var langs = new[] { "auto", "ko", "en" };
            var lg = new TSegment("자동", "한국어", "English") { SelectedIndex = Math.Max(0, Array.IndexOf(langs, Kit.Get("lang", "auto"))) };
            KitForm.Row(c, "언어", lg);
            KitForm.Full(c, KitForm.Sub("'자동'은 Windows 의 밝은/어두운 모드와 표시 언어를 따릅니다. '다음'을 누르면 바로 바뀝니다."));
            f.Controls.Add(c);
            _apply = () =>
            {
                if (_demo) return true;
                string nt = themes[Math.Max(0, th.SelectedIndex)], nl = langs[Math.Max(0, lg.SelectedIndex)];
                if (nt != Kit.Get("theme", "auto")) { Kit.Set("theme", nt); Restart = true; }
                if (nl != Kit.Get("lang", "auto")) { Kit.Set("lang", nl); Restart = true; }
                return true;
            };
        }

        // ② 시작: 로그인 때 자동 실행 · 업데이트
        void Start(FlowLayoutPanel f)
        {
            Intro(f, "알람은 WakeMesh 가 켜져 있어야 울립니다. 창을 닫아도 알림 영역(시계 옆)에서 계속 알람을 지킵니다.");
            var c = new TCard("시작");
            bool wasAuto = MainForm.AutoRun;
            var auto = new TCheck("Windows 에 로그인하면 알림 영역에서 시작 (알람을 놓치지 않게)") { Checked = wasAuto };
            KitForm.Full(c, auto);
            KitForm.Full(c, KitForm.Sub("관리자 권한은 필요 없습니다. 끝내려면 알림 영역 아이콘을 오른쪽 클릭 › 끝내기."));
            f.Controls.Add(c);
            var u = new TCard("업데이트", "GitHub 릴리스에서 새 버전을 확인합니다");
            var chk = new TCheck("자동으로 확인 (하루 한 번)") { Checked = Updater.AutoCheck };
            var inst = new TCheck("받아 둔 새 버전을 창을 닫을 때 자동 설치") { Checked = Updater.AutoInstall };
            KitForm.Full(u, chk); KitForm.Full(u, inst);
            f.Controls.Add(u);
            _apply = () =>
            {
                if (_demo) return true;
                if (auto.Checked != wasAuto) MainForm.AutoRun = auto.Checked;
                if (chk.Checked != Updater.AutoCheck) Kit.Set("update.auto", chk.Checked);
                if (inst.Checked != Updater.AutoInstall) Kit.Set("update.install", inst.Checked);
                return true;
            };
        }

        // ③ 알람: 다시 알림 · 최대 울림 · 소리 · 음량 · 점점 크게 · 이 PC 에서 울리기
        void Alarm(FlowLayoutPanel f)
        {
            Intro(f, "자주 바꾸는 알람 옵션입니다. 알람마다 다른 것(시각 · 반복 · 이름 · 울릴 곳)은 '알람' 탭에서 정합니다.");
            var c = new TCard("알람");
            var snooze = new TNumber(1, 60, 80) { Value = Ringer.SnoozeMinutes };
            KitForm.Row(c, "다시 알림", L.Row(snooze, L.Text("분 뒤")));
            var max = new TNumber(1, 60, 80) { Value = Ringer.MaxMinutes };
            KitForm.Row(c, "최대 울림", L.Row(max, L.Text("분 (안 끄면 저절로 멈춤)")));
            var sounds = Ringer.Sounds();
            var cur = Ringer.SoundFile() ?? "";
            if (cur.Length > 0 && !sounds.Contains(cur)) sounds.Insert(0, cur);
            var snd = new TCombo(260, sounds.Select(x => (object)Path.GetFileNameWithoutExtension(x)).ToArray());
            int curIdx = Math.Max(0, sounds.IndexOf(cur));
            if (sounds.Count > 0) snd.SelectedIndex = curIdx;
            var vol = new TSlider(0, 100, 220) { Value = Ringer.Volume };
            var play = new TButton("들어 보기", BtnKind.Normal, "");
            play.Click += (s, e) => { if (snd.SelectedIndex >= 0 && !_demo) Sound.Preview(sounds[snd.SelectedIndex], vol.Value); };
            KitForm.Row(c, "PC 소리", L.Stack(L.Row(snd, play), L.Text("내 소리 파일(MP3 · WAV · WMA)은 설정에서 고를 수 있습니다.", true)));
            KitForm.Row(c, "PC 음량", L.Row(vol, L.Text("이 앱의 소리만 (Windows 음량과 곱해짐)", true)));
            var fades = new[] { 0, 15, 30, 60, 120 };
            var fade = new TCombo(200, I18n.T("끔 (바로 크게)"), I18n.F("{0}초 동안", 15), I18n.F("{0}초 동안", 30), I18n.F("{0}분 동안", 1), I18n.F("{0}분 동안", 2));
            fade.SelectedIndex = Math.Max(0, Array.IndexOf(fades, Ringer.FadeSeconds));
            KitForm.Row(c, "점점 크게", L.Row(fade, L.Text("작게 시작해 점점 커집니다", true)));
            var pcOn = new TCheck("이 PC 에서 울리기 (끄면 폰 · 워치에서만 울림)") { Checked = !Ringer.PcMute };
            KitForm.Full(c, pcOn);
            f.Controls.Add(c);
            _apply = () =>
            {
                if (_demo) return true;
                if ((int)snooze.Value != Ringer.SnoozeMinutes) Ringer.SnoozeMinutes = (int)snooze.Value;
                if ((int)max.Value != Ringer.MaxMinutes) Ringer.MaxMinutes = (int)max.Value;
                if (snd.SelectedIndex >= 0 && snd.SelectedIndex != curIdx) Ringer.Sound = sounds[snd.SelectedIndex];
                if (vol.Value != Ringer.Volume) Ringer.Volume = vol.Value;
                if (fade.SelectedIndex >= 0 && fades[fade.SelectedIndex] != Ringer.FadeSeconds) Ringer.FadeSeconds = fades[fade.SelectedIndex];
                if (pcOn.Checked == Ringer.PcMute) Ringer.PcMute = !pcOn.Checked;
                return true;
            };
        }

        // ④ 폰 · 기기 연결 (암호화 중계, 페어링)
        void Phone(FlowLayoutPanel f)
        {
            Intro(f, "폰 · 태블릿에 WakeMesh 앱을 설치하고 QR 을 찍으면 연결됩니다. 어느 한 곳에서 알람이 울리면 연결된 모든 곳(이 PC · 폰 · 폰과 이어진 워치)이 같이 울리고, 어디서 꺼도 전부 멈춥니다.");
            var c = new TCard("폰 · 워치와 함께 울리기");
            int n = Link.Devices.Count(d => !string.IsNullOrEmpty(d.Name));
            KitForm.Full(c, L.Text(n == 0 ? I18n.T("아직 연결한 기기가 없습니다.") : I18n.F("연결한 기기: {0}대", n)));
            var modes = new[] { "all", "pc", "pick" };
            var seg = new TSegment("전부", "이 PC 만", "고른 것") { SelectedIndex = Math.Max(0, Array.IndexOf(modes, Ringer.Mode)) };
            KitForm.Row(c, "기본 울릴 곳", L.Stack(seg, L.Text("알람마다 따로 정하지 않았을 때. '고른 것'은 '기기' 탭에서 고릅니다.", true)));
            var pair = new TCheck(n == 0 ? "지금 폰 연결하기 (마치면 연결 QR 을 보여 줍니다)" : "기기 하나 더 연결하기 (마치면 연결 QR 을 보여 줍니다)") { Checked = WantPair };
            KitForm.Full(c, pair);
            var app = new TButton("앱 받기 (Android)", BtnKind.Normal, "");
            app.Click += (s, e) => { if (!_demo) Kit.Open("https://github.com/kgy9948/WakeMesh/releases/latest"); };
            KitForm.Full(c, app);
            KitForm.Full(c, KitForm.Sub("메시지는 기기마다 다른 키로 암호화되어 중계 서버(ntfy)를 거칩니다. 서버는 내용을 볼 수 없습니다. 포트를 열거나 공유기를 설정할 필요는 없습니다."));
            f.Controls.Add(c);
            _apply = () =>
            {
                WantPair = pair.Checked;
                if (_demo) return true;
                if (seg.SelectedIndex >= 0 && modes[seg.SelectedIndex] != Ringer.Mode) Ringer.Mode = modes[seg.SelectedIndex];
                return true;
            };
        }

        // ⑤ 실험실 (기본 꺼짐 · 시스템을 바꾸는 것은 원래의 경고를 그대로 거침)
        void LabsStep(FlowLayoutPanel f)
        {
            Intro(f, "아직 다듬는 중인 기능들입니다. 모두 기본으로 꺼져 있고, 켜지 않아도 됩니다. 나중에 '실험실' 탭에서 켜고 끌 수 있습니다.");
            var warn = new TCard(null);
            KitForm.Full(warn, L.Color_(I18n.T("⚠ 실험 기능은 불안정하거나 예고 없이 바뀌거나 빠질 수 있습니다. 문제가 생기면 끄세요."), Color.FromArgb(0xE0, 0x8A, 0x00), true));
            f.Controls.Add(warn);
            var defs = MainForm.LabDefs();
            var plain = new TCard("실험 기능");
            var sys = new TCard("시스템을 바꾸는 실험 기능");
            KitForm.Full(sys, L.Color_(I18n.T("⚠ 아래 기능은 Windows 설정을 바꿉니다. 켤 때 무엇을 바꾸는지 · 생길 수 있는 문제 · 되돌리는 법을 보여 드립니다. 끄거나 실험실 › 모두 되돌리기로 정확히 원래대로 되돌립니다."), Color.FromArgb(0xE0, 0x8A, 0x00), true));
            var picks = new List<(MainForm.LabDef d, TCheck cb)>();
            foreach (var d in defs)
            {
                var cb = new TCheck(d.Name) { Checked = d.Get() };
                bool busy = false;
                cb.CheckedChanged += (s, e) =>
                {
                    if (busy || _demo || !cb.Checked || d.Get()) return;
                    if (!MainForm.AskLabOn(this, d)) { busy = true; cb.Checked = false; busy = false; }
                };
                KitForm.Full(d.Sys ? sys : plain, L.Stack(cb, L.Text(d.Desc, true, 700)));
                picks.Add((d, cb));
            }
            f.Controls.Add(plain); f.Controls.Add(sys);
            _apply = () =>
            {
                if (_demo) return true;
                var errs = new List<string>();
                foreach (var (d, cb) in picks)
                {
                    if (cb.Checked == d.Get()) continue;
                    string err = d.Set(cb.Checked);
                    if (err != null) { errs.Add(I18n.T(d.Name) + ": " + err); cb.Checked = d.Get(); }
                }
                if (errs.Count > 0) { Dialogs.Error(this, string.Join("\n\n", errs)); return false; }
                return true;
            };
        }

        // ⑥ 끝: 요약
        void Done(FlowLayoutPanel f)
        {
            Intro(f, "준비가 끝났습니다. 지금 설정은 아래와 같습니다.");
            var c = new TCard("요약");
            string themeName = Kit.ThemeLabel(Kit.Get("theme", "auto"));
            string lang = Kit.Get("lang", "auto"); string langName = lang == "ko" ? "한국어" : lang == "en" ? "English" : I18n.T("자동 (Windows 언어)");
            KitForm.Row(c, "모양", L.Text(I18n.T(themeName) + " · " + langName));
            KitForm.Row(c, "시작", L.Text(I18n.T(MainForm.AutoRun ? "Windows 에 로그인하면 알림 영역에서 시작" : "직접 켤 때만 (로그인 때 자동 시작 안 함)")));
            string snd = Ringer.SoundFile(); snd = string.IsNullOrEmpty(snd) ? I18n.T("Windows 기본 알람 소리") : Path.GetFileNameWithoutExtension(snd);
            KitForm.Row(c, "알람", L.Text(I18n.F("다시 알림 {0}분 · 최대 {1}분", Ringer.SnoozeMinutes, Ringer.MaxMinutes) + " · " + snd + " · " + I18n.F("음량 {0}%", Ringer.Volume)
                + (Ringer.PcMute ? " · " + I18n.T("이 PC 에서는 울리지 않음") : "")));
            int n = Link.Devices.Count(d => !string.IsNullOrEmpty(d.Name));
            string mode = Ringer.Mode == "pc" ? I18n.T("이 PC 만") : Ringer.Mode == "pick" ? I18n.T("고른 것") : I18n.T("전부");
            KitForm.Row(c, "폰 · 기기", L.Text(I18n.F("기본 울릴 곳: {0}", mode) + " · " + (n == 0 ? I18n.T("연결한 기기 없음") : I18n.F("연결한 기기: {0}대", n))
                + (WantPair ? " · " + I18n.T("마치면 연결 QR 을 보여 줍니다") : "")));
            var on = MainForm.LabDefs().Where(d => d.Get()).Select(d => I18n.T(d.Name)).ToList();
            KitForm.Row(c, "실험실", L.Text(on.Count == 0 ? I18n.T("모두 꺼짐") : string.Join(", ", on)));
            f.Controls.Add(c);
            var tip = new TCard(null);
            KitForm.Full(tip, KitForm.Sub("모든 설정은 '설정'에서 언제든 바꿀 수 있고, 설정 › '처음 설정 다시'로 이 안내를 다시 볼 수 있습니다. 알람은 '알람' 탭에서 추가하세요."));
            f.Controls.Add(tip);
        }
    }
}
