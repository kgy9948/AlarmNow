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
            AddPage("labs", "실험실", "", BuildLabs);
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
            var quick = new ToolStripMenuItem(I18n.T("빠른 알람"));
            foreach (int mins in QuickMinutes) { int mm = mins; quick.DropDownItems.Add(QuickText(mm), null, (s, e) => AddQuick(mm)); }
            m.Items.Add(quick);
            var skip = new ToolStripMenuItem(I18n.T("다음 알람 건너뛰기"));
            skip.Click += (s, e) =>
            {
                var n = Alarms.Upcoming(DateTime.Now); if (n == null) return;
                n.Value.alarm.SkipNext(true); if (!_demo) Alarms.Save(); Current?.RefreshIf("alarms");
                _tray.ShowBalloonTip(3000, "AlarmNow", I18n.F("건너뜀: {0} {1}", n.Value.at.ToString("M/d HH:mm"), n.Value.alarm.Label), ToolTipIcon.Info);
            };
            m.Items.Add(skip);
            m.Opening += (s, e) =>
            {
                var n = Alarms.Upcoming(DateTime.Now);
                skip.Enabled = n != null;
                skip.Text = n == null ? I18n.T("다음 알람 건너뛰기") : I18n.F("다음 알람 건너뛰기 ({0} {1})", n.Value.at.ToString("HH:mm"), n.Value.alarm.Label).Replace("  ", " ").Replace(" )", ")");
            };
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(I18n.T("끝내기"), null, (s, e) => { _exit = true; _tray.Visible = false; foreach (Form f in Application.OpenForms.Cast<Form>().ToList()) f.Close(); });
            _tray.ContextMenuStrip = m;
            _tray.DoubleClick += (s, e) => ShowMain();
        }
        static void ShowMain() { var f = Current; if (f == null) return; f.Show(); f.WindowState = FormWindowState.Normal; f.Activate(); }

        /// <summary>알림 영역 말풍선 (누르면 onClick)</summary>
        static Action _balloonClick;
        public static void Balloon(string title, string text, Action onClick = null)
        {
            if (_tray == null || _demo) return;
            if (_balloonClick == null) { _tray.BalloonTipClicked += (s, e) => { var a = _balloonClick; _balloonClick = null; a?.Invoke(); }; _tray.BalloonTipClosed += (s, e) => _balloonClick = null; }
            _balloonClick = onClick ?? (() => { });
            _tray.ShowBalloonTip(10000, title, text, ToolTipIcon.Info);
        }

        // ── 빠른 알람 (타이머) ──
        static readonly int[] QuickMinutes = { 5, 10, 15, 30, 60 };
        static string QuickText(int mins) => mins % 60 == 0 ? I18n.F("{0}시간 뒤", mins / 60) : I18n.F("{0}분 뒤", mins);
        static void AddQuick(int mins, string label = null)
        {
            var a = Alarms.In(mins * 60, string.IsNullOrWhiteSpace(label) ? I18n.F("타이머 {0}분", mins) : label.Trim());
            Alarms.All.Add(a);
            if (!_demo) Alarms.Save();
            Current?.RefreshIf("alarms");
            _tray?.ShowBalloonTip(3000, "AlarmNow", I18n.F("{0} 에 울립니다: {1}", a.At.Value.ToString("HH:mm:ss"), a.Label), ToolTipIcon.Info);
        }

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
                a.Enabled = true; a.FiredOn = ""; a.At = null; a.Temp = false; a.Skip = "";
                if (_editing == null) Alarms.All.Add(a);
                _editing = null;
                if (!_demo) Alarms.Save();
                RefreshPage();
            };
            var btns = new List<Control> { save };
            if (_editing != null) { var cancel = new TButton("취소", BtnKind.Normal, ""); cancel.Click += (s, e) => { _editing = null; RefreshPage(); }; btns.Add(cancel); }
            Full(card, L.Row(btns.ToArray()));
            f.Controls.Add(card);

            // 빠른 알람 (타이머): 지금부터 N분 뒤 한 번, 울리면 목록에서 사라짐
            var qc = new TCard("빠른 알람", "지금부터 몇 분 뒤 한 번 울리고, 울리면 목록에서 사라집니다");
            var qBtns = QuickMinutes.Select(mins => { var b = new TButton(QuickText(mins), BtnKind.Normal, "") { Margin = new Padding(0, 0, T.Dpi(6), 0) }; b.Click += (s, e) => AddQuick(mins); return (Control)b; }).ToArray();
            Full(qc, L.Row(qBtns));
            var qMin = new TNumber(1, 1440, 80) { Value = Math.Max(1, Math.Min(1440, (int)Kit.GetNum("quick.last", 20))) };
            var qLabel = new TInput(220);
            var qGo = new TButton("울리기", BtnKind.Primary, "");
            qGo.Click += (s, e) => { if (!_demo) Kit.Set("quick.last", (int)qMin.Value); AddQuick((int)qMin.Value, qLabel.Text); };
            Row(qc, "직접", L.Row(qMin, L.Text("분 뒤"), qLabel, qGo));
            f.Controls.Add(qc);

            // 목록
            if (Alarms.All.Count == 0) { var empty = new TCard("알람 목록"); Full(empty, Sub("아직 알람이 없습니다. 위에서 추가하세요.")); f.Controls.Add(empty); return; }
            foreach (var a in Alarms.All.OrderBy(x => x.Hour * 60 + x.Minute).ToList())
            {
                var c = new TCard(null);
                var on = new TCheck("") { Checked = a.Enabled };
                on.CheckedChanged += (s, e) => { a.Enabled = on.Checked; if (on.Checked) a.FiredOn = ""; if (!_demo) Alarms.Save(); };
                var time = new Label { Text = a.TimeText, AutoSize = true, Font = new Font(t.Font.FontFamily, 22f, FontStyle.Bold), ForeColor = a.Enabled ? t.Text : t.SubText, BackColor = Color.Transparent, Margin = new Padding(T.Dpi(6), 0, T.Dpi(14), 0) };
                string when = a.At != null ? I18n.F("{0} 에 한 번", a.At.Value.ToString("M/d HH:mm:ss")) : a.DaysText;
                if (a.Skipped is DateTime sk) when += " · " + I18n.F("{0} 한 번 건너뜀", sk.ToString("M/d (ddd) HH:mm", I18n.En ? System.Globalization.CultureInfo.InvariantCulture : System.Globalization.CultureInfo.GetCultureInfo("ko-KR")));
                var info = L.Stack(L.Text((string.IsNullOrEmpty(a.Label) ? I18n.T("알람") : a.Label)), L.Text(when + " · " + Ringer.TargetsText(a.Targets), true));
                var test = new TButton("지금 울려 보기", BtnKind.Ghost, ""); test.Click += (s, e) => Ringer.Ring(a);
                var edit = new TButton("고치기", BtnKind.Ghost, ""); edit.Click += (s, e) => { _editing = a; RefreshPage(); };
                var del = new TButton("지우기", BtnKind.Ghost, ""); del.Click += (s, e) => { if (Dialogs.Confirm(this, I18n.F("{0} {1} 알람을 지울까요?", a.TimeText, a.Label), "지우기", "취소", true)) { Alarms.All.Remove(a); if (!_demo) Alarms.Save(); RefreshPage(); } };
                var row = new List<Control> { test, edit };
                if (a.Enabled && a.Days != 0 && a.At == null)
                {
                    bool skipped = a.Skipped != null;
                    var sk2 = new TButton(skipped ? "건너뛰기 취소" : "다음 한 번 건너뛰기", BtnKind.Ghost, "");
                    sk2.Click += (s, e) => { a.SkipNext(!skipped); if (!_demo) Alarms.Save(); RefreshPage(); };
                    row.Add(sk2);
                }
                row.Add(del);
                Full(c, L.Row(on, time, info));
                Full(c, L.Row(row.ToArray()));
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
            // 소리: Windows 알람 소리들 + 내 소리 파일 (WAV · MP3 · WMA …)
            var sounds = Ringer.Sounds();
            var cur = Ringer.SoundFile() ?? "";
            if (cur.Length > 0 && !sounds.Contains(cur)) sounds.Insert(0, cur);
            var snd = new TCombo(260, sounds.Select(x => (object)System.IO.Path.GetFileNameWithoutExtension(x)).ToArray());
            snd.SelectedIndex = Math.Max(0, sounds.IndexOf(cur));
            snd.SelectedIndexChanged += (s, e) => { if (!_demo && snd.SelectedIndex >= 0) Ringer.Sound = sounds[snd.SelectedIndex]; };
            var play = new TButton("들어 보기", BtnKind.Normal, ""); play.Click += (s, e) => { if (snd.SelectedIndex >= 0) Sound.Preview(sounds[snd.SelectedIndex], Ringer.Volume); };
            var pick = new TButton("내 소리 파일…", BtnKind.Normal, "");
            pick.Click += (s, e) =>
            {
                using (var d = new System.Windows.Forms.OpenFileDialog { Title = I18n.T("알람 소리 파일"), Filter = I18n.T("소리 파일") + "|" + Ringer.SoundFilter + "|" + I18n.T("모든 파일") + "|*.*" })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    using (var test = new Sound(d.FileName, false, 0))
                        if (!test.UsesMci && !d.FileName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) { Dialogs.Error(this, I18n.T("이 파일은 재생할 수 없습니다. WAV · MP3 · WMA 파일을 골라 주세요.")); return; }
                    if (!_demo) Ringer.Sound = d.FileName;
                    RefreshPage();
                }
            };
            Row(c, "PC 소리", L.Stack(L.Row(snd, play, pick), L.Text("내 소리 파일은 MP3 · WAV · WMA 등을 쓸 수 있습니다. 파일을 옮기거나 지우면 Windows 기본 알람 소리로 울립니다.", true)));
            var vol = new TSlider(0, 100, 220) { Value = Ringer.Volume };
            vol.ValueChanged += (s, e) => { if (!_demo) Ringer.Volume = vol.Value; };
            Row(c, "PC 음량", L.Row(vol, L.Text("이 앱의 소리만 (Windows 음량과 곱해짐)", true)));
            var fades = new[] { 0, 15, 30, 60, 120 };
            var fade = new TCombo(200, I18n.T("끔 (바로 크게)"), I18n.F("{0}초 동안", 15), I18n.F("{0}초 동안", 30), I18n.F("{0}분 동안", 1), I18n.F("{0}분 동안", 2));
            fade.SelectedIndex = Math.Max(0, Array.IndexOf(fades, Ringer.FadeSeconds));
            fade.SelectedIndexChanged += (s, e) => { if (!_demo && fade.SelectedIndex >= 0) Ringer.FadeSeconds = fades[fade.SelectedIndex]; };
            Row(c, "점점 크게", L.Row(fade, L.Text("작게 시작해 점점 커집니다", true)));
            var auto = new TCheck("Windows 에 로그인하면 알림 영역에서 시작 (알람을 놓치지 않게)") { Checked = AutoRun };
            auto.CheckedChanged += (s, e) => { if (!_demo) AutoRun = auto.Checked; };
            Full(c, auto);
            Full(c, Sub("PC 가 꺼져 있거나 절전 중이면 PC 알람은 울리지 않습니다 (절전에서 깨어나면 10분 안에 지난 알람은 늦게라도 울림)."));
            f.Controls.Add(c);
        }

        // ── 🧪 실험실 ──
        void BuildLabs(FlowLayoutPanel f)
        {
            Header(f, "실험실", "아직 다듬는 중인 기능들입니다. 모두 기본으로 꺼져 있습니다.");
            var warn = new TCard(null);
            Full(warn, L.Color_(I18n.T("⚠ 실험 기능은 불안정하거나 예고 없이 바뀌거나 빠질 수 있습니다. 문제가 생기면 끄세요."), Color.FromArgb(0xE0, 0x8A, 0x00), true));
            f.Controls.Add(warn);

            var c = new TCard("실험 기능");
            void Lab(string name, string desc, Func<bool> get, Action<bool> set, string confirm = null)
            {
                var cb = new TCheck(name) { Checked = get() };
                bool busy = false;
                cb.CheckedChanged += (s, e) =>
                {
                    if (busy) return;
                    if (cb.Checked && confirm != null && !Dialogs.Confirm(this, confirm, "켜기", "취소")) { busy = true; cb.Checked = false; busy = false; return; }
                    if (!_demo) set(cb.Checked);
                };
                Full(c, L.Stack(cb, L.Text(desc, true, 760)));
            }
            Lab("🧪 절전에서 깨워 울리기", "PC 가 절전 중이어도 다음 알람 1분 전에 깨워 PC 에서도 울립니다 (Windows 대기 타이머). 노트북 덮개를 닫아 가방에 넣어 두면 깨어날 수 있으니 주의하세요.",
                () => Labs.Wake, v => Labs.Wake = v,
                "알람 시각마다 이 PC 를 절전에서 깨웁니다. 가방 속 노트북도 깨어날 수 있습니다. 전원 옵션의 '절전 모드 해제 타이머 허용'이 꺼져 있으면 동작하지 않습니다. 켤까요?");
            Lab("🧪 끄려면 계산 문제 풀기", "PC 의 알람 창에서 '끄기' 전에 간단한 계산을 풀어야 합니다 (다시 알림은 그대로). 폰 · 다른 기기에서 끄면 그대로 꺼집니다.",
                () => Labs.Math, v => Labs.Math = v);
            Lab("🧪 알람 이름 읽어 주기", "PC 에서 울릴 때 시각과 알람 이름을 Windows 음성으로 읽어 줍니다 (30초마다). 한국어 음성이 없으면 다른 언어 음성으로 읽습니다.",
                () => Labs.Speak, v => Labs.Speak = v);
            Lab("🧪 10분 전 미리 알림", "알람 10분 전에 알림 영역에 말풍선을 띄웁니다. 말풍선을 누르면 이번 한 번만 건너뛸 수 있습니다.",
                () => Labs.Remind, v => Labs.Remind = v);
            if (Labs.Wake && Labs.WakeAt is DateTime w) Full(c, Sub(I18n.F("다음 깨우기: {0}", w.ToString("M/d HH:mm:ss"))));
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
