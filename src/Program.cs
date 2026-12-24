using System;
using System.Collections.Generic;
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
                Name = "WakeMesh", OldNames = new[] { "AlarmNow" }, Repo = "kgy9948/WakeMesh", Brand = Color.FromArgb(0x8A, 0x35, 0xBF), BrandDark = Color.FromArgb(0xB8, 0x7F, 0xDB),
                DescKo = "PC 알람을 폰 · 워치 · 연결된 기기에서도 같이 울림", DescEn = "PC alarms that also ring on your phone, watch and devices",
                UpdateKo = "설치하는 몇 초 동안은 알람이 울리지 않습니다. 곧 울릴 알람이 있으면 울린 뒤에 업데이트하세요. 알람 목록은 그대로입니다.",
                UpdateEn = "Alarms cannot ring for the few seconds this takes. If one is about to go off, update after it. Your alarm list is kept.",
                NeedsAdmin = false, ExtraThemes = false, Cli = true, TrayArg = "--tray",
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
            NamuLabs.CmdPipe.Serve("WakeMesh", q => q.Length != 1 ? null : q[0] == "status" ? NamuLabs.CmdPipe.Ok("ringing", Ringer.Ringing)
                : q[0] != "stop" ? null : !Ringer.Ringing ? NamuLabs.CmdPipe.Fail("not-ringing", I18n.T("울리는 알람이 없습니다")) : StopRing(), Kit.Log);
            Kit.RunGui(() => new MainForm());
            NamuLabs.CmdPipe.Stop();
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

        static Dictionary<string, object> StopRing()
        {
            _ui.BeginInvoke(new Action(Ringer.Stop));
            for (int i = 0; i < 30 && Ringer.Ringing; i++) System.Threading.Thread.Sleep(100);
            return Ringer.Ringing ? NamuLabs.CmdPipe.Fail("failed", I18n.T("알람을 끄지 못했습니다")) : NamuLabs.CmdPipe.Ok("message", I18n.T("알람을 껐습니다"));
        }

        // ── CLI ──
        /// <summary>창(또는 알림 영역의 앱)이 켜져 있는지</summary>
        static bool IsOpen()
        {
            try { if (!System.Threading.Mutex.TryOpenExisting(@"Local\NAMU.LABS." + Kit.Meta.Name, System.Security.AccessControl.MutexRights.Synchronize, out var m)) return false; m.Dispose(); return true; }
            catch (UnauthorizedAccessException) { return true; }   // 관리자 권한으로 켜져 있음
        }
        /// <summary>안 됨: --json 이면 {"ok":false,…}, 아니면 글</summary>
        static int Fail(string code, string message, int exit = 1)
        {
            if (Cli.Json) Cli.JsonOut(MiniJson.O("ok", false, "error", code, "message", I18n.T(message))); else Cli.Err(message);
            return exit;
        }
        static Dictionary<string, object> NextJson() { var n = Alarms.Upcoming(DateTime.Now); return n == null ? null : MiniJson.O("at", n.Value.at.ToString("yyyy-MM-ddTHH:mm:sszzz"), "label", n.Value.alarm.Label, "id", n.Value.alarm.Id); }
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
                    case "status":
                    {
                        string live = NamuLabs.CmdPipe.Ask("WakeMesh", new[] { "status" }, 3000, out _, out _); bool ring = live != null && live.Contains("\"ringing\":true");
                        if (Cli.Json) { Cli.JsonOut(MiniJson.O("ok", true, "version", Kit.Version, "running", live != null || IsOpen(), "ringing", ring, "alarms", (double)Alarms.All.Count, "on", (double)Alarms.All.Count(x => x.Enabled), "devices", (double)Link.Devices.Count, "next", NextJson())); return 0; }
                        Cli.Out("WakeMesh " + Kit.Version + " · " + I18n.T(live != null || IsOpen() ? "켜져 있음" : "꺼져 있음") + (ring ? " · " + I18n.T("울리는 중") : ""));
                        Cli.Out(I18n.F("알람 {0}개 · 켠 것 {1}개", Alarms.All.Count, Alarms.All.Count(x => x.Enabled)));
                        return 0;
                    }
                    case "stop": return NamuLabs.CmdPipe.Run("WakeMesh", argv, Kit.Version, !I18n.En);
                    case "update": return Updater.Command(a);
                    case "list":
                        if (Cli.Json) { Cli.JsonOut(MiniJson.O("ok", true, "count", (double)Alarms.All.Count, "list", Alarms.All.Select(x => { var nx0 = x.Next(DateTime.Now); return (object)MiniJson.O("id", x.Id, "on", x.Enabled, "time", x.TimeText, "days", (double)x.Days, "label", x.Label, "next", nx0?.ToString("yyyy-MM-ddTHH:mm:sszzz"), "skipped", x.Skipped != null); }).ToList())); return 0; }
                        foreach (var x in Alarms.All) Cli.Out($"{x.Id}  {(x.Enabled ? "●" : "○")} {x.TimeText}  {x.DaysText,-8} {x.Label}  → {Ringer.TargetsText(x.Targets)}");
                        if (Alarms.All.Count == 0) Cli.Out(I18n.T("알람이 없습니다"));
                        return 0;
                    case "next":
                        var n = Alarms.Upcoming(DateTime.Now);
                        if (Cli.Json) { Cli.JsonOut(NextJson() is Dictionary<string, object> nj ? MiniJson.O("ok", true, "at", nj["at"], "label", nj["label"], "id", nj["id"]) : MiniJson.O("ok", true, "at", null)); return 0; }
                        Cli.Out(n == null ? I18n.T("예정된 알람이 없습니다") : $"{n.Value.at:yyyy-MM-dd HH:mm}  {n.Value.alarm.Label}");
                        return 0;
                    case "add":
                        if (a.Count == 0) { Cli.Err(I18n.T("시각을 주세요: wakemesh add 07:30 [이름] [--days 12345]")); return 2; }
                        var p = a[0].Split(':');
                        if (p.Length != 2 || !int.TryParse(p[0], out int h) || !int.TryParse(p[1], out int m) || h < 0 || h > 23 || m < 0 || m > 59) { Cli.Err(I18n.T("시각 형식: HH:MM")); return 2; }
                        int days = 0; int di = argv.ToList().IndexOf("--days");
                        if (di >= 0 && di + 1 < argv.Length) foreach (char c in argv[di + 1]) if (c >= '1' && c <= '7') days |= 1 << (c - '1');
                        var al = new Alarm { Hour = h, Minute = m, Days = days, Label = string.Join(" ", a.Skip(1).Where(x => !x.StartsWith("--") && x != (di >= 0 && di + 1 < argv.Length ? argv[di + 1] : null))) };
                        Alarms.All.Add(al); Alarms.Save();
                        if (Cli.Json) { Cli.JsonOut(MiniJson.O("ok", true, "id", al.Id, "at", al.Next(DateTime.Now)?.ToString("yyyy-MM-ddTHH:mm:sszzz"))); return 0; }
                        Cli.Out(I18n.F("추가함: {0} {1} ({2})", al.TimeText, al.Label, al.DaysText) + "  id=" + al.Id);
                        return 0;
                    case "in":
                        if (a.Count == 0 || !int.TryParse(a[0], out int mins) || mins < 1 || mins > 24 * 60) { Cli.Err(I18n.T("분을 주세요: wakemesh in 10 [이름]")); return 2; }
                        var ti = Alarms.In(mins * 60, a.Count > 1 ? string.Join(" ", a.Skip(1)) : I18n.F("타이머 {0}분", mins));
                        Alarms.All.Add(ti); Alarms.Save();
                        if (Cli.Json) { Cli.JsonOut(MiniJson.O("ok", true, "id", ti.Id, "at", ti.At.Value.ToString("yyyy-MM-ddTHH:mm:sszzz"))); return 0; }
                        Cli.Out(I18n.F("{0} 에 울립니다: {1}", ti.At.Value.ToString("HH:mm:ss"), ti.Label) + "  id=" + ti.Id);
                        return 0;
                    case "skip":
                    case "unskip":
                        // unskip 에 id 가 없으면 마지막에 건너뛴 알람
                        string lastSkip = Kit.Get("skip.last", "");
                        var sk = a.Count > 0 ? Alarms.All.FirstOrDefault(x => x.Id == a[0]) : cmd == "skip" ? Alarms.Upcoming(DateTime.Now)?.alarm
                            : Alarms.All.FirstOrDefault(x => x.Id == lastSkip && (x.Skipped != null || !x.Enabled)) ?? Alarms.All.FirstOrDefault(x => x.Skipped != null);
                        if (sk == null) return Fail("not-found", a.Count > 0 ? "그 id 의 알람이 없습니다" : cmd == "skip" ? "예정된 알람이 없습니다" : "건너뛴 알람이 없습니다");
                        sk.SkipNext(cmd == "skip"); Alarms.Save();
                        var nx = sk.Next(DateTime.Now);
                        if (Cli.Json) { Cli.JsonOut(MiniJson.O("ok", true, "id", sk.Id, "next", nx?.ToString("yyyy-MM-ddTHH:mm:sszzz"))); return 0; }
                        Cli.Out((cmd == "skip" ? I18n.T("건너뜀") : I18n.T("되돌림")) + $": {sk.TimeText} {sk.Label}  → " + (nx == null ? I18n.T("예정 없음") : I18n.F("다음 {0}", nx.Value.ToString("yyyy-MM-dd HH:mm"))));
                        return 0;
                    case "remove":
                        if (a.Count == 0) { Cli.Err("wakemesh remove <id>"); return 2; }
                        int r = Alarms.All.RemoveAll(x => x.Id == a[0]); Alarms.Save();
                        if (Cli.Json) { if (r == 0) return Fail("not-found", "그 id 의 알람이 없습니다"); Cli.JsonOut(MiniJson.O("ok", true)); return 0; }
                        Cli.Out(r > 0 ? I18n.T("지웠습니다") : I18n.T("그 id 의 알람이 없습니다"));
                        return r > 0 ? 0 : 1;
                    case "devices":
                        if (Cli.Json) { Cli.JsonOut(MiniJson.O("ok", true, "count", (double)Link.Devices.Count, "names", Link.Devices.Select(d => (object)d.Name).ToList())); return 0; }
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
                    case "version": if (Cli.Json) Cli.JsonOut(MiniJson.O("ok", true, "version", Kit.Version)); else Cli.Out("WakeMesh " + Kit.Version); return 0;
                    case "help": case "-h": case "--help": case "/?": Help(); return 0;
                    default: if (Cli.Json) return Fail("unknown-command", I18n.F("알 수 없는 명령: {0}", cmd), 2); Cli.Err(I18n.F("알 수 없는 명령: {0}", cmd)); Help(); return 2;
                }
            }
            catch (Exception ex) { return Fail("failed", ex.GetBaseException().Message); }
        }

        static void Help()
        {
            Cli.Out("WakeMesh " + Kit.Version + " — " + I18n.T("PC 알람을 폰 · 워치 · 연결된 기기에서도 같이 울림"));
            Cli.Out("");
            Cli.Out("  status                    " + I18n.T("켜져 있는지 · 울리는 중인지"));
            Cli.Out("  stop                      " + I18n.T("울리는 알람 끄기"));
            Cli.Out("  list                      " + I18n.T("알람 목록"));
            Cli.Out("  next                      " + I18n.T("다음 알람"));
            Cli.Out("  add HH:MM [" + I18n.T("이름") + "] [--days 12345]   " + I18n.T("알람 추가 (요일 1=월 … 7=일, 없으면 한 번)"));
            Cli.Out("  in <" + I18n.T("분") + "> [" + I18n.T("이름") + "]          " + I18n.T("빠른 알람 (지금부터 N분 뒤 한 번)"));
            Cli.Out("  skip [id] / unskip [id]   " + I18n.T("다음 한 번 건너뛰기 · 되돌리기 (id 없으면 가장 가까운 알람)"));
            Cli.Out("  remove <id>               " + I18n.T("알람 지우기"));
            Cli.Out("  devices                   " + I18n.T("연결한 기기"));
            Cli.Out("  labs [revert]             " + I18n.T("실험실이 바꾼 시스템 값 보기 · 모두 되돌리기"));
            Cli.Out("  update [--check]          " + I18n.T("새 버전 확인 · 설치"));
            Cli.Out("  version                   " + I18n.T("(명령마다 --json 을 붙이면 JSON 한 줄)"));
        }
    }
}
