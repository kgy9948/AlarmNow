// 🧪 실험실: 기본 꺼짐. 꺼져 있으면 아무것도 하지 않는다 (설정 키 lab.*)
//   lab.wake   절전에서 깨워 울리기 (Windows 대기 타이머, 다음 알람 1분 전)
//   lab.math   PC 에서 끄려면 계산 문제 풀기
//   lab.speak  알람 이름을 소리 내어 읽기 (Windows 음성)
//   lab.remind 울리기 10분 전 알림 영역 말풍선 (눌러서 이번 한 번 건너뛰기)
//   lab.keepawake 알람 5분 전부터 울릴 때까지 절전 막기 · 시스템을 건드리는 것(lab.wakeplan · lab.unmute)은 LabsSys.cs
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using NowKit;

namespace AlarmNow
{
    public static class Labs
    {
        public static bool Wake { get => Kit.GetBool("lab.wake", false); set { Kit.Set("lab.wake", value); if (!value) CancelWake(); Kick(); } }
        public static bool Math { get => Kit.GetBool("lab.math", false); set => Kit.Set("lab.math", value); }
        public static bool Speak { get => Kit.GetBool("lab.speak", false); set => Kit.Set("lab.speak", value); }
        public static bool Remind { get => Kit.GetBool("lab.remind", false); set => Kit.Set("lab.remind", value); }
        public static bool KeepAwake { get => Kit.GetBool("lab.keepawake", false); set { Kit.Set("lab.keepawake", value); Kick(); } }

        /// <summary>시계(1초마다, UI 스레드)에서 부름. 30초마다만 실제로 일함</summary>
        static DateTime _lastTick;
        /// <summary>설정을 바꾼 뒤 바로 한 번</summary>
        public static void Kick() => _lastTick = default;
        public static void Tick()
        {
            var now = DateTime.Now;
            if ((now - _lastTick).TotalSeconds < 30 && now >= _lastTick) return;
            _lastTick = now;
            if (Wake) UpdateWake(); else if (_wakeAt != null) CancelWake();
            if (Remind) CheckRemind(now);
            UpdateKeepAwake(now);
        }

        // ── 알람 직전 절전 막기 ──
        static bool _preHold, _ringHold, _ringDisplay;
        /// <summary>5분 안에 알람이 있으면 절전 막기 (30초마다 다시 봄)</summary>
        static void UpdateKeepAwake(DateTime now)
        {
            bool want = false;
            if (KeepAwake) { var n = Alarms.Upcoming(now); want = n != null && (n.Value.at - now).TotalMinutes <= 5; }
            if (want == _preHold) return;
            _preHold = want;
            Kit.Log(want ? "실험실: 알람 5분 전 → 절전 막기" : "실험실: 절전 막기 풀기");
            ApplyExec();
        }
        public static bool HoldingAwake => _preHold;
        static void ApplyExec()
        {
            uint f = ES_CONTINUOUS;
            if (_ringHold || _preHold) f |= ES_SYSTEM_REQUIRED;
            if (_ringHold && _ringDisplay) f |= ES_DISPLAY_REQUIRED;
            SetThreadExecutionState(f);
        }

        // ── 절전에서 깨우기 ──
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateWaitableTimer(IntPtr sa, bool manualReset, string name);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetWaitableTimer(IntPtr h, ref long due, int period, IntPtr cb, IntPtr arg, bool resume);
        [DllImport("kernel32.dll")] static extern bool CancelWaitableTimer(IntPtr h);
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
        const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 1, ES_DISPLAY_REQUIRED = 2;
        static IntPtr _timer;
        static DateTime? _wakeAt;
        public static DateTime? WakeAt => _wakeAt;

        static void UpdateWake()
        {
            var next = Alarms.Upcoming(DateTime.Now);
            var at = next?.at.AddSeconds(-60);
            if (at == null || at <= DateTime.Now) return;   // 1분 안이면 이미 깨어 있음
            if (_wakeAt == at) return;
            string err = SetWake(at.Value);
            if (err != null) Kit.Log("절전에서 깨우기 설정 실패: " + err);
            else Kit.Log("절전에서 깨우기: " + at.Value.ToString("M/d HH:mm:ss"));
        }

        /// <summary>at 에 PC 를 절전에서 깨우는 타이머 (null = 성공, 그 밖 = 오류). 다시 부르면 시각만 바꿈</summary>
        public static string SetWake(DateTime at)
        {
            if (_timer == IntPtr.Zero) _timer = CreateWaitableTimer(IntPtr.Zero, true, null);
            if (_timer == IntPtr.Zero) return "CreateWaitableTimer " + Marshal.GetLastWin32Error();
            long due = at.ToFileTimeUtc();
            if (!SetWaitableTimer(_timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, true)) return "SetWaitableTimer " + Marshal.GetLastWin32Error();
            int le = Marshal.GetLastWin32Error();
            _wakeAt = at;
            return le == 50 ? "이 PC 는 타이머로 깨우기를 지원하지 않음 (ERROR_NOT_SUPPORTED)" : null;
        }
        public static void CancelWake() { if (_timer != IntPtr.Zero) CancelWaitableTimer(_timer); _wakeAt = null; }

        /// <summary>울리는 동안 절전 · 화면 꺼짐 막기 (타이머로 깨어난 PC 가 다시 잠들지 않게) · 🧪 음소거 해제</summary>
        public static void RingStarted(bool onPc)
        {
            if (Wake) { _ringHold = true; _ringDisplay = onPc; }
            if (onPc && VolumeGuard.On) VolumeGuard.Begin();
            ApplyExec();
        }
        public static void RingEnded()
        {
            _ringHold = false; _ringDisplay = false;
            VolumeGuard.End();
            _preHold = false;   // 울렸으니 이번 것은 끝 (다음 Tick 에서 다시 봄)
            ApplyExec();
        }

        // ── 계산 문제 ──
        public sealed class MathQuiz
        {
            readonly int _answer;
            public readonly string Question;
            public MathQuiz()
            {
                var r = new Random();
                int a = r.Next(12, 49), b = r.Next(3, 9), c = r.Next(10, 99);
                Question = $"{a} × {b} + {c}"; _answer = a * b + c;
            }
            public bool Check(string s) => int.TryParse((s ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) && v == _answer;
        }

        // ── 읽어 주기 ──
        static System.Speech.Synthesis.SpeechSynthesizer _tts;
        public static string SpeechText(Alarm a, string from)
        {
            var now = DateTime.Now;
            string label = string.IsNullOrWhiteSpace(a?.Label) ? "" : a.Label;
            string s = I18n.En ? $"It's {now:h:mm tt}." : (now.Minute == 0 ? $"{now.Hour}시입니다." : $"{now.Hour}시 {now.Minute}분입니다.");
            if (label.Length > 0) s += " " + label + ".";
            if (from != null) s += " " + I18n.F("{0} 에서 울리는 알람", from) + ".";
            return s;
        }
        public static void Say(string text, Sound under)
        {
            try
            {
                if (_tts == null)
                {
                    _tts = new System.Speech.Synthesis.SpeechSynthesizer();
                    _tts.SetOutputToDefaultAudioDevice();
                    string want = I18n.En ? "en" : "ko";
                    var v = _tts.GetInstalledVoices().FirstOrDefault(x => x.Enabled && x.VoiceInfo.Culture.TwoLetterISOLanguageName == want);
                    if (v != null) _tts.SelectVoice(v.VoiceInfo.Name);
                }
                _tts.SpeakAsyncCancelAll();
                under?.Duck(25);
                var t = _tts;
                EventHandler<System.Speech.Synthesis.SpeakCompletedEventArgs> done = null;
                done = (s, e) => { t.SpeakCompleted -= done; try { under?.Duck(100); } catch { } };
                t.SpeakCompleted += done;
                t.SpeakAsync(text);
            }
            catch (Exception ex) { Kit.Log("읽어 주기 실패: " + ex.Message); }
        }
        public static void Hush() { try { _tts?.SpeakAsyncCancelAll(); } catch { } }

        // ── 10분 전 미리 알림 ──
        static readonly HashSet<string> _told = new HashSet<string>();
        static void CheckRemind(DateTime now)
        {
            var next = Alarms.Upcoming(now);
            if (next == null) return;
            var (a, at) = next.Value;
            if ((at - now).TotalMinutes > 10 || (at - now).TotalSeconds < 60) return;
            string key = a.Id + "@" + Alarm.Key(at);
            if (!_told.Add(key)) return;
            string name = string.IsNullOrEmpty(a.Label) ? I18n.T("알람") : a.Label;
            MainForm.Balloon(I18n.F("{0} 분 뒤 알람: {1} {2}", System.Math.Max(1, (int)System.Math.Round((at - now).TotalMinutes)), at.ToString("HH:mm"), name),
                I18n.T("눌러서 이번 한 번 건너뛰기"),
                () =>
                {
                    if (!Alarms.All.Contains(a) || a.Next(DateTime.Now) != at) return;
                    if (!Dialogs.Confirm(MainForm.Current, I18n.F("이번 {0} {1} 알람을 건너뛸까요?", at.ToString("HH:mm"), name), "건너뛰기", "취소")) return;
                    a.SkipNext(true); Alarms.Save(); MainForm.Current?.RefreshIf("alarms");
                });
        }
    }
}
