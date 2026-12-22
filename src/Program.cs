using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using NowKit;

namespace AlarmNow
{
    static class Program
    {
        public static bool StartHidden;
        static Control _ui;
        static Timer _clock;
        static DateTime _alarmsStamp;

        [STAThread]
        static int Main(string[] args)
        {
            Kit.Meta = new AppMeta
            {
                Name = "AlarmNow", Repo = "kgy9948/AlarmNow", Brand = Color.FromArgb(0xF2, 0xA5, 0x05),
                DescKo = "PC 알람을 폰 · 워치 · 연결된 기기에서도 같이 울림", DescEn = "PC alarms that also ring on your phone, watch and devices",
                UpdateKo = "설치하는 몇 초 동안은 알람이 울리지 않습니다. 곧 울릴 알람이 있으면 울린 뒤에 업데이트하세요. 알람 목록은 그대로입니다.",
                UpdateEn = "Alarms cannot ring for the few seconds this takes. If one is about to go off, update after it. Your alarm list is kept.",
                NeedsAdmin = false, ExtraThemes = false, Cli = true,
            };
            if (Updater.HandleApplyUpdate(args)) return 0;
            // 🧪 실험실: 관리자 권한으로 다시 실행돼 전원 계획 값만 씀 · 제거할 때 바꾼 시스템 값 되돌리기
            if (args.Length == 4 && args[0] == "--lab-powerwrite") return PowerWrite(args);
            if (args.Length > 0 && args[0] == "--labs-revert") { string e = LabsSys.RevertAll(); if (e != null) Kit.Log("--labs-revert: " + e); return e == null ? 0 : 1; }
            if (args.Length >= 2 && args[0] == "--shot-setup") { Setup.Shots(args); return 0; }
            if (args.Length >= 2 && args[0] == "--shot") { DevShot.Run(args, () => { MainForm.Demo(); return new MainForm(); }); return 0; }
            if (args.Length > 0 && !args[0].StartsWith("--") || args.Length > 0 && (args[0] == "--help" || args[0] == "-h")) return CliMain(args);
            if (!Kit.SingleInstance()) return 0;
            StartHidden = args.Contains("--tray");
            try { Setup.Detect(); } catch (Exception ex) { Kit.Log("처음 설정 확인 실패: " + ex.Message); }
            Alarms.Load(); Link.Load();
            try { LabsSys.Recover(); } catch (Exception ex) { Kit.Log("실험실 되돌리기 실패: " + ex.Message); }
            _alarmsStamp = Stamp();
            Alarms.Changed += () => { _alarmsStamp = Stamp(); Link.MarkNextDirty(); };   // 창에서 바꾼 것은 다시 읽지 않음
            Link.Changed += Link.MarkNextDirty;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);   // 이 둘은 아래에서 컨트롤(_ui)을 먼저 만들기 때문에 여기서 (안 하면 시작하자마자 멈춤)
            // 시계 · 울림은 창과 따로 (테마를 바꿔 창을 다시 만들어도 멈추지 않게)
            _ui = new Control(); _ui.CreateControl(); var _ = _ui.Handle;
            Ringer.Init(_ui);
            Alarms.Due += a => _ui.BeginInvoke(new Action(() => Ringer.Ring(a)));
            _clock = new Timer { Interval = 1000 };
            _clock.Tick += (s, e) =>
            {
                // CLI(alarmnow add · remove)가 목록을 바꿨으면 다시 읽음
                var st = Stamp(); if (st != _alarmsStamp) { _alarmsStamp = st; Alarms.Load(); MainForm.Current?.RefreshIf("alarms"); }
                Alarms.Tick();
                _alarmsStamp = Stamp();
                try { Link.SyncNext(); Labs.Tick(); } catch (Exception ex) { Kit.Log("배경 작업 실패: " + ex.Message); }
            };
            _clock.Start();
            Link.ListenAll();
            Kit.RunGui(() => new MainForm());
            return 0;
        }

        /// <summary>--lab-powerwrite &lt;계획 GUID&gt; &lt;AC&gt; &lt;DC&gt; : '절전 모드 해제 타이머 허용' 값만 씀 (0 사용 안 함 · 1 사용 · 2 중요한 것만)</summary>
        static int PowerWrite(string[] a)
        {
            if (!Guid.TryParse(a[1], out Guid s) || !uint.TryParse(a[2], out uint ac) || !uint.TryParse(a[3], out uint dc) || ac > 2 || dc > 2) return 2;
            int e = WakePlan.WriteDirect(s, ac, dc);
            Kit.Log($"--lab-powerwrite {s} AC {ac} DC {dc} → " + (e == 0 ? "OK" : "Win32 " + e));
            return e == 0 ? 0 : 1;
        }

        static DateTime Stamp() { try { var f = Path.Combine(Kit.DataDir, "alarms.json"); return File.Exists(f) ? File.GetLastWriteTimeUtc(f) : default; } catch { return default; } }

        // ── CLI ──
        static int CliMain(string[] argv)
        {
            Cli.Begin();
            var a = Cli.Parse(argv);
            string cmd = a.Count > 0 ? a[0].ToLowerInvariant() : "help"; if (a.Count > 0) a.RemoveAt(0);
            Alarms.Load(); Link.Load();
            try
            {
                switch (cmd)
                {
                    case "list":
                        foreach (var x in Alarms.All) Cli.Out($"{x.Id}  {(x.Enabled ? "●" : "○")} {x.TimeText}  {x.DaysText,-8} {x.Label}  → {Ringer.TargetsText(x.Targets)}");
                        if (Alarms.All.Count == 0) Cli.Out(I18n.T("알람이 없습니다"));
                        return 0;
                    case "next":
                        var n = Alarms.Upcoming(DateTime.Now);
                        Cli.Out(n == null ? I18n.T("예정된 알람이 없습니다") : $"{n.Value.at:yyyy-MM-dd HH:mm}  {n.Value.alarm.Label}");
                        return 0;
                    case "add":
                        if (a.Count == 0) { Cli.Err(I18n.T("시각을 주세요: alarmnow add 07:30 [이름] [--days 12345]")); return 2; }
                        var p = a[0].Split(':');
                        if (p.Length != 2 || !int.TryParse(p[0], out int h) || !int.TryParse(p[1], out int m) || h < 0 || h > 23 || m < 0 || m > 59) { Cli.Err(I18n.T("시각 형식: HH:MM")); return 2; }
                        int days = 0; int di = argv.ToList().IndexOf("--days");
                        if (di >= 0 && di + 1 < argv.Length) foreach (char c in argv[di + 1]) if (c >= '1' && c <= '7') days |= 1 << (c - '1');
                        var al = new Alarm { Hour = h, Minute = m, Days = days, Label = string.Join(" ", a.Skip(1).Where(x => !x.StartsWith("--") && x != (di >= 0 && di + 1 < argv.Length ? argv[di + 1] : null))) };
                        Alarms.All.Add(al); Alarms.Save();
                        Cli.Out(I18n.F("추가함: {0} {1} ({2})", al.TimeText, al.Label, al.DaysText) + "  id=" + al.Id);
                        return 0;
                    case "in":
                        if (a.Count == 0 || !int.TryParse(a[0], out int mins) || mins < 1 || mins > 24 * 60) { Cli.Err(I18n.T("분을 주세요: alarmnow in 10 [이름]")); return 2; }
                        var ti = Alarms.In(mins * 60, a.Count > 1 ? string.Join(" ", a.Skip(1)) : I18n.F("타이머 {0}분", mins));
                        Alarms.All.Add(ti); Alarms.Save();
                        Cli.Out(I18n.F("{0} 에 울립니다: {1}", ti.At.Value.ToString("HH:mm:ss"), ti.Label) + "  id=" + ti.Id);
                        return 0;
                    case "skip":
                    case "unskip":
                        var sk = a.Count == 0 ? Alarms.Upcoming(DateTime.Now)?.alarm : Alarms.All.FirstOrDefault(x => x.Id == a[0]);
                        if (sk == null) { Cli.Err(I18n.T("그 id 의 알람이 없습니다")); return 1; }
                        sk.SkipNext(cmd == "skip"); Alarms.Save();
                        var nx = sk.Next(DateTime.Now);
                        Cli.Out((cmd == "skip" ? I18n.T("건너뜀") : I18n.T("되돌림")) + $": {sk.TimeText} {sk.Label}  → " + (nx == null ? I18n.T("예정 없음") : I18n.F("다음 {0}", nx.Value.ToString("yyyy-MM-dd HH:mm"))));
                        return 0;
                    case "remove":
                        if (a.Count == 0) { Cli.Err("alarmnow remove <id>"); return 2; }
                        int r = Alarms.All.RemoveAll(x => x.Id == a[0]); Alarms.Save();
                        Cli.Out(r > 0 ? I18n.T("지웠습니다") : I18n.T("그 id 의 알람이 없습니다"));
                        return r > 0 ? 0 : 1;
                    case "devices":
                        foreach (var d in Link.Devices) Cli.Out($"{d.Id}  {(string.IsNullOrEmpty(d.Name) ? I18n.T("(연결 기다리는 중)") : d.Name)}  {(d.LastSeen == default ? "" : d.LastSeen.ToString("MM-dd HH:mm"))}");
                        if (Link.Devices.Count == 0) Cli.Out(I18n.T("연결한 기기가 없습니다"));
                        return 0;
                    case "labs":
                        if (a.Count > 0 && a[0].ToLowerInvariant() == "revert")
                        {
                            string le = LabsSys.RevertAll();
                            if (le != null) { Cli.Err(le); return 1; }
                            Cli.Out(I18n.T("실험실이 바꾼 시스템 값을 모두 되돌리고 실험 기능을 모두 껐습니다"));
                            return 0;
                        }
                        Cli.Out(WakePlan.Status());
                        Cli.Out(LabsSys.Pending() ?? I18n.T("실험실이 바꿔 둔 시스템 값이 없습니다"));
                        return 0;
                    case "version": Cli.Out("AlarmNow " + Kit.Version); return 0;
                    case "help": case "-h": case "--help": case "/?": Help(); return 0;
                    default: Cli.Err(I18n.F("알 수 없는 명령: {0}", cmd)); Help(); return 2;
                }
            }
            catch (Exception ex) { Cli.Err(ex.GetBaseException().Message); return 1; }
        }

        static void Help()
        {
            Cli.Out("AlarmNow " + Kit.Version + " — " + I18n.T("PC 알람을 폰 · 워치 · 연결된 기기에서도 같이 울림"));
            Cli.Out("");
            Cli.Out("  list                      " + I18n.T("알람 목록"));
            Cli.Out("  next                      " + I18n.T("다음 알람"));
            Cli.Out("  add HH:MM [" + I18n.T("이름") + "] [--days 12345]   " + I18n.T("알람 추가 (요일 1=월 … 7=일, 없으면 한 번)"));
            Cli.Out("  in <" + I18n.T("분") + "> [" + I18n.T("이름") + "]          " + I18n.T("빠른 알람 (지금부터 N분 뒤 한 번)"));
            Cli.Out("  skip [id] / unskip [id]   " + I18n.T("다음 한 번 건너뛰기 · 되돌리기 (id 없으면 가장 가까운 알람)"));
            Cli.Out("  remove <id>               " + I18n.T("알람 지우기"));
            Cli.Out("  devices                   " + I18n.T("연결한 기기"));
            Cli.Out("  labs [revert]             " + I18n.T("실험실이 바꾼 시스템 값 보기 · 모두 되돌리기"));
            Cli.Out("  version");
        }
    }
}
