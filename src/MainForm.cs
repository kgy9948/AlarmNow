using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;
using NowKit;
using NowKit.UI;

namespace AlarmNow
{
    public sealed class MainForm : KitForm
    {
        public static MainForm Current;
        static NotifyIcon _tray;
        static bool _exit, _demo;
        Alarm _editing;

        public MainForm() : base(980, 720)
        {
            Current = this;
            AddPage("alarms", "알람", "", BuildAlarms);
            AddPage("devices", "기기", "", BuildDevices);
            AddSettingsPage();
            ExtraSettings = BuildExtraSettings;
            Link.Changed += OnLinkChanged;
            FormClosed += (s, e) => { Link.Changed -= OnLinkChanged; if (Current == this) Current = null; };
            EnsureTray();
        }
        void OnLinkChanged() { if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => { if (Page == "devices" || Page == "alarms") RefreshPage(); })); }
        public void RefreshIf(string page) { if (Page == page && !IsDisposed) RefreshPage(); }

        /// <summary>--shot: 예시 알람 · 기기 (실제 설정은 건드리지 않음)</summary>
        public static void Demo()
        {
            _demo = true;
            Alarms.All = new List<Alarm>
            {
                new Alarm { Hour = 7, Minute = 0, Days = 31, Label = "출근 준비", Targets = "all" },
                new Alarm { Hour = 9, Minute = 30, Days = 96, Label = "주말 아침" },
                new Alarm { Hour = 14, Minute = 0, Days = 0, Label = "회의", Enabled = false },
            };
            Link.Devices = new List<Device> { new Device { Id = "demo1", Name = "Galaxy S24 Ultra", Key = "x", Down = "x", Up = "x", Server = Link.DefaultServer, Paired = DateTime.Now, LastSeen = DateTime.Now.AddMinutes(-3) } };
        }

        // ── 알림 영역 (알람은 창을 닫아도 계속) ──
        void EnsureTray()
        {
            if (_tray != null) return;
            _tray = new NotifyIcon { Icon = Icon, Text = "AlarmNow", Visible = !_demo };
            var m = new ContextMenuStrip();
            m.Items.Add(I18n.T("열기"), null, (s, e) => ShowMain());
            m.Items.Add(I18n.T("끝내기"), null, (s, e) => { _exit = true; _tray.Visible = false; foreach (Form f in Application.OpenForms.Cast<Form>().ToList()) f.Close(); });
            _tray.ContextMenuStrip = m;
            _tray.DoubleClick += (s, e) => ShowMain();
        }
        static void ShowMain() { var f = Current; if (f == null) return; f.Show(); f.WindowState = FormWindowState.Normal; f.Activate(); }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (Program.StartHidden && !DevShot.On) { Program.StartHidden = false; BeginInvoke(new Action(Hide)); }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_exit && !Rebuilding && !DevShot.On && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true; Hide();
                if (!Kit.GetBool("tray.told", false)) { Kit.Set("tray.told", true); _tray.ShowBalloonTip(4000, "AlarmNow", I18n.T("알림 영역에서 알람을 계속 지킵니다. 끝내려면 아이콘을 오른쪽 클릭하세요."), ToolTipIcon.Info); }
                return;
            }
            base.OnFormClosing(e);
        }

        // ── 알람 ──
        void BuildAlarms(FlowLayoutPanel f)
        {
            var t = T.Cur;
            var next = Alarms.Upcoming(DateTime.Now);
            string sub = next == null ? I18n.T("예정된 알람이 없습니다.") : I18n.F("다음 알람: {0} {1} · {2} 뒤", next.Value.at.ToString("M/d HH:mm"), next.Value.alarm.Label, Left(next.Value.at - DateTime.Now));
            Header(f, "알람", sub);

            // 추가 · 고치기
            var ed = _editing ?? new Alarm { Hour = DateTime.Now.AddHours(1).Hour, Minute = 0, Days = 0 };
            var card = new TCard(_editing == null ? "새 알람" : "알람 고치기");
            var hh = new TNumber(0, 23, 70) { Value = ed.Hour }; var mm = new TNumber(0, 59, 70) { Value = ed.Minute };
            Row(card, "시각", L.Row(hh, L.Text(":"), mm));
            var dayNames = I18n.En ? new[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" } : new[] { "월", "화", "수", "목", "금", "토", "일" };
            // 요일: 누르면 켜지고 꺼지는 작은 버튼 (스위치 7개는 한 줄에 안 들어감)
            int dayMask = ed.Days;
            var dayBoxes = dayNames.Select((n, i) => new TButton(n, (dayMask & (1 << i)) != 0 ? BtnKind.Primary : BtnKind.Normal, "") { Margin = new Padding(0, 0, T.Dpi(4), 0) }).ToArray();
            void Paint() { for (int i = 0; i < 7; i++) { dayBoxes[i].Kind = (dayMask & (1 << i)) != 0 ? BtnKind.Primary : BtnKind.Normal; dayBoxes[i].Invalidate(); } }
            for (int i = 0; i < 7; i++) { int bit = 1 << i; dayBoxes[i].Click += (s, e) => { dayMask ^= bit; Paint(); }; }
            var quick = new TCombo(150, I18n.T("직접 고르기"), I18n.T("한 번"), I18n.T("매일"), I18n.T("평일"), I18n.T("주말")) { SelectedIndex = 0 };
            quick.SelectedIndexChanged += (s, e) =>
            {
                int mask = new[] { -1, 0, 127, 31, 96 }[quick.SelectedIndex]; if (mask < 0) return;
                dayMask = mask; Paint();
            };
            Row(card, "반복", L.Stack(L.Row(dayBoxes), L.Row(quick, L.Text("아무 요일도 고르지 않으면 한 번만 울립니다.", true))));
            var label = new TInput(360) { Text = ed.Label };
            Row(card, "이름", label);
            var targetIds = new List<string> { "", "all", "pc" }; targetIds.AddRange(Link.Devices.Select(d => d.Id));
            var targetNames = new List<object> { Ringer.TargetsText(""), I18n.T("전부 (이 PC + 모든 기기)"), I18n.T("이 PC 만") };
            targetNames.AddRange(Link.Devices.Select(d => (object)(I18n.T("이 기기만: ") + (string.IsNullOrEmpty(d.Name) ? "?" : d.Name))));
            var target = new TCombo(360, targetNames.ToArray()) { SelectedIndex = Math.Max(0, targetIds.IndexOf(ed.Targets)) };
            Row(card, "울릴 곳", L.Stack(target, L.Text("여러 기기를 고르려면 '기기' 탭의 '기본 울릴 곳'에서 '고른 것'을 쓰세요.", true)));
            var save = new TButton(_editing == null ? "추가" : "저장", BtnKind.Primary, "");
            save.Click += (s, e) =>
            {
                int days = dayMask;
                var a = _editing ?? new Alarm();
                a.Hour = (int)hh.Value; a.Minute = (int)mm.Value; a.Days = days; a.Label = label.Text.Trim(); a.Targets = targetIds[Math.Max(0, target.SelectedIndex)];
                a.Enabled = true; a.FiredOn = "";
                if (_editing == null) Alarms.All.Add(a);
                _editing = null;
                if (!_demo) Alarms.Save();
                RefreshPage();
            };
            var btns = new List<Control> { save };
            if (_editing != null) { var cancel = new TButton("취소", BtnKind.Normal, ""); cancel.Click += (s, e) => { _editing = null; RefreshPage(); }; btns.Add(cancel); }
            Full(card, L.Row(btns.ToArray()));
            f.Controls.Add(card);

            // 목록
            if (Alarms.All.Count == 0) { var empty = new TCard("알람 목록"); Full(empty, Sub("아직 알람이 없습니다. 위에서 추가하세요.")); f.Controls.Add(empty); return; }
            foreach (var a in Alarms.All.OrderBy(x => x.Hour * 60 + x.Minute).ToList())
            {
                var c = new TCard(null);
                var on = new TCheck("") { Checked = a.Enabled };
                on.CheckedChanged += (s, e) => { a.Enabled = on.Checked; if (on.Checked) a.FiredOn = ""; if (!_demo) Alarms.Save(); };
                var time = new Label { Text = a.TimeText, AutoSize = true, Font = new Font(t.Font.FontFamily, 22f, FontStyle.Bold), ForeColor = a.Enabled ? t.Text : t.SubText, BackColor = Color.Transparent, Margin = new Padding(T.Dpi(6), 0, T.Dpi(14), 0) };
                var info = L.Stack(L.Text((string.IsNullOrEmpty(a.Label) ? I18n.T("알람") : a.Label)), L.Text(a.DaysText + " · " + Ringer.TargetsText(a.Targets), true));
                var test = new TButton("지금 울려 보기", BtnKind.Ghost, ""); test.Click += (s, e) => Ringer.Ring(a);
                var edit = new TButton("고치기", BtnKind.Ghost, ""); edit.Click += (s, e) => { _editing = a; RefreshPage(); };
                var del = new TButton("지우기", BtnKind.Ghost, ""); del.Click += (s, e) => { if (Dialogs.Confirm(this, I18n.F("{0} {1} 알람을 지울까요?", a.TimeText, a.Label), "지우기", "취소", true)) { Alarms.All.Remove(a); if (!_demo) Alarms.Save(); RefreshPage(); } };
                Full(c, L.Row(on, time, info));
                Full(c, L.Row(test, edit, del));
                f.Controls.Add(c);
            }
        }

        public override IEnumerable<KeyValuePair<string, Action>> DevDialogs(string page)
        {
            if (page == "alarms") yield return new KeyValuePair<string, Action>("ring", () => new RingForm(Alarms.All.First(), () => { }, () => { }).ShowDialog(this));
            foreach (var d in base.DevDialogs(page)) yield return d;
        }

        static string Left(TimeSpan d) => d.TotalHours >= 24 ? I18n.F("{0}일 {1}시간", (int)d.TotalDays, d.Hours) : d.TotalMinutes >= 60 ? I18n.F("{0}시간 {1}분", (int)d.TotalHours, d.Minutes) : I18n.F("{0}분", Math.Max(1, (int)Math.Ceiling(d.TotalMinutes)));

        // ── 기기 ──
        Device _pairing;
        void BuildDevices(FlowLayoutPanel f)
        {
            Header(f, "기기", "폰 · 태블릿에 AlarmNow 앱을 설치하고 QR 을 찍으면 연결됩니다. 어느 한 곳에서 알람이 울리면 연결된 모든 곳(이 PC · 폰 · 폰과 이어진 워치)이 같이 울리고, 어디서 꺼도 전부 멈춥니다.");

            // 기본 울릴 곳
            var tc = new TCard("기본 울릴 곳", "알람마다 따로 정하지 않았을 때");
            var seg = new TSegment(I18n.T("전부"), I18n.T("이 PC 만"), I18n.T("고른 것"));
            var modes = new[] { "all", "pc", "pick" };
            seg.SelectedIndex = Math.Max(0, Array.IndexOf(modes, Ringer.Mode));

            var picked = Ringer.Picked;
            var boxes = new List<(string id, TCheck cb)> { ("pc", new TCheck(I18n.T("이 PC")) { Checked = picked.Contains("pc") }) };
            boxes.AddRange(Link.Devices.Select(d => (d.Id, new TCheck(string.IsNullOrEmpty(d.Name) ? I18n.T("(연결 기다리는 중)") : d.Name) { Checked = picked.Contains(d.Id) })));
            var pickRow = L.Stack(boxes.Select(b => (Control)b.cb).ToArray());
            pickRow.Visible = Ringer.Mode == "pick";
            foreach (var b in boxes) b.cb.CheckedChanged += (s, e) => { if (!_demo) Ringer.Picked = boxes.Where(x => x.cb.Checked).Select(x => x.id).ToList(); };
            seg.SelectedIndexChanged += (s, e) => { if (!_demo) Ringer.Mode = modes[seg.SelectedIndex]; pickRow.Visible = seg.SelectedIndex == 2; };
            Row(tc, "울릴 곳", L.Stack(seg, pickRow));
            Full(tc, Sub("하나만 울리게 하려면 '고른 것'에서 하나만 체크하세요."));
            var pcOn = new TCheck(I18n.T("이 PC 에서 울리기 (끄면 폰 · 워치에서만 울림)")) { Checked = !Ringer.PcMute };
            pcOn.CheckedChanged += (s, e) => { if (!_demo) Ringer.PcMute = !pcOn.Checked; };
            Full(tc, pcOn);
            f.Controls.Add(tc);

            // 새 기기 연결
            var pc = new TCard("새 기기 연결");
            if (_pairing != null && Link.Devices.Contains(_pairing) && string.IsNullOrEmpty(_pairing.Name))
            {
                var code = Link.PairCode(_pairing);
                var pic = new PictureBox { Image = Qr(code, T.Dpi(220)), SizeMode = PictureBoxSizeMode.AutoSize, BackColor = Color.White, Margin = new Padding(0, 0, T.Dpi(18), 0) };
                var copy = new TButton("코드 복사", BtnKind.Normal, ""); copy.Click += (s, e) => { try { Clipboard.SetText(code); } catch { } };
                var cancel = new TButton("취소", BtnKind.Normal, ""); cancel.Click += (s, e) => { Link.Remove(_pairing); _pairing = null; RefreshPage(); };
                Full(pc, L.Row(pic, L.Stack(L.Text("1. 폰에 AlarmNow 앱을 설치합니다 (아래 '앱 받기')."), L.Text("2. 앱에서 [PC 연결] → QR 을 찍습니다."), L.Text("3. 연결되면 이 화면이 자동으로 바뀝니다."), L.Text("QR 에는 이 기기만의 비밀 키가 들어 있습니다. 다른 사람에게 보여 주지 마세요.", true), L.Row(copy, cancel))));
            }
            else
            {
                var add = new TButton("새 기기 연결 (QR)", BtnKind.Primary, "");
                add.Click += (s, e) => { if (_demo) return; _pairing = Link.NewPairing(); RefreshPage(); };
                var app = new TButton("앱 받기 (Android)", BtnKind.Normal, ""); app.Click += (s, e) => Kit.Open("https://github.com/kgy9948/AlarmNow/releases/latest");
                Full(pc, L.Row(add, app));
                Full(pc, Sub("메시지는 기기마다 다른 키로 암호화되어 중계 서버(ntfy)를 거칩니다. 서버는 내용을 볼 수 없습니다."));
            }
            f.Controls.Add(pc);

            // 연결한 기기
            var lc = new TCard("연결한 기기");
            var real = Link.Devices.Where(d => !string.IsNullOrEmpty(d.Name)).ToList();
            if (real.Count == 0) Full(lc, Sub("아직 연결한 기기가 없습니다."));
            else Full(lc, Sub("폰 알람을 함께 울리려면 폰 앱에서 '이 폰 알람을 다른 기기에도 알리기'를 켜고 알림 접근을 허용하세요 (폰 시계 앱의 알람이 울릴 때를 알아챕니다)."));
            foreach (var d in real)
            {
                var dd = d;
                var test = new TButton("시험 울림", BtnKind.Ghost, ""); test.Click += (s, e) => Ringer.Ring(new Alarm { Hour = DateTime.Now.Hour, Minute = DateTime.Now.Minute, Label = I18n.T("시험 울림"), Targets = dd.Id });
                var rm = new TButton("연결 끊기", BtnKind.Ghost, ""); rm.Click += (s, e) => { if (Dialogs.Confirm(this, I18n.F("{0} 와 연결을 끊을까요?", dd.Name), "끊기", "취소", true)) { if (!_demo) Link.Remove(dd); RefreshPage(); } };
                Row(lc, d.Name, L.Row(L.Text(d.LastSeen == default ? I18n.T("응답 기록 없음") : I18n.F("마지막 응답 {0}", d.LastSeen.ToString("M/d HH:mm")), true), test, rm));
                var ringHere = new TCheck(I18n.T("이 기기에서 울리기")) { Checked = !dd.Mute };
                ringHere.CheckedChanged += (s, e) => { dd.Mute = !ringHere.Checked; if (!_demo) Link.Save(); };
                var share = new TCheck(I18n.T("이 기기 알람이 울리면 다른 곳도 같이 울리기")) { Checked = dd.Share };
                share.CheckedChanged += (s, e) => { dd.Share = share.Checked; if (!_demo) Link.Save(); };
                Row(lc, "", L.Stack(ringHere, share));
            }
            f.Controls.Add(lc);
        }

        static Bitmap Qr(string text, int px)
        {
            using (var g = new QRCoder.QRCodeGenerator())
            using (var data = g.CreateQrCode(text, QRCoder.QRCodeGenerator.ECCLevel.M))
            using (var code = new QRCoder.QRCode(data))
            {
                var bmp = code.GetGraphic(8, Color.Black, Color.White, true);
                var outp = new Bitmap(px, px);
                using (var gr = Graphics.FromImage(outp)) { gr.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor; gr.DrawImage(bmp, 0, 0, px, px); }
                bmp.Dispose();
                return outp;
            }
        }

        // ── 설정 (공용 설정 페이지 위에) ──
        void BuildExtraSettings(FlowLayoutPanel f)
        {
            var c = new TCard("알람");
            var snooze = new TNumber(1, 60, 80) { Value = Ringer.SnoozeMinutes }; snooze.ValueChanged += (s, e) => { if (!_demo) Ringer.SnoozeMinutes = (int)snooze.Value; };
            Row(c, "다시 알림", L.Row(snooze, L.Text("분 뒤")));
            var max = new TNumber(1, 60, 80) { Value = Ringer.MaxMinutes }; max.ValueChanged += (s, e) => { if (!_demo) Ringer.MaxMinutes = (int)max.Value; };
            Row(c, "최대 울림", L.Row(max, L.Text("분 (안 끄면 저절로 멈춤)")));
            var sounds = Ringer.Sounds();
            var snd = new TCombo(300, sounds.Select(x => (object)System.IO.Path.GetFileNameWithoutExtension(x)).ToArray());
            snd.SelectedIndex = Math.Max(0, sounds.IndexOf(Ringer.SoundFile() ?? ""));
            snd.SelectedIndexChanged += (s, e) => { if (!_demo && snd.SelectedIndex >= 0) Ringer.Sound = sounds[snd.SelectedIndex]; };
            var play = new TButton("들어 보기", BtnKind.Normal, ""); play.Click += (s, e) => { try { if (snd.SelectedIndex >= 0) new System.Media.SoundPlayer(sounds[snd.SelectedIndex]).Play(); } catch { } };
            Row(c, "PC 소리", L.Row(snd, play));
            var auto = new TCheck("Windows 에 로그인하면 알림 영역에서 시작 (알람을 놓치지 않게)") { Checked = AutoRun };
            auto.CheckedChanged += (s, e) => { if (!_demo) AutoRun = auto.Checked; };
            Full(c, auto);
            Full(c, Sub("PC 가 꺼져 있거나 절전 중이면 PC 알람은 울리지 않습니다 (절전에서 깨어나면 10분 안에 지난 알람은 늦게라도 울림)."));
            f.Controls.Add(c);
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static bool AutoRun
        {
            get { try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k?.GetValue("AlarmNow") != null; } catch { return false; } }
            set { try { using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) { if (value) k.SetValue("AlarmNow", "\"" + Kit.ExePath + "\" --tray"); else k.DeleteValue("AlarmNow", false); } } catch (Exception ex) { Kit.Log("자동 실행 설정 실패: " + ex.Message); } }
        }
    }
}
