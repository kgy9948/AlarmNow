// 알람 목록 · 저장 · 시계 (1초마다 다음 알람을 확인)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NowKit;

namespace AlarmNow
{
    public sealed class Alarm
    {
        public string Id = Guid.NewGuid().ToString("N").Substring(0, 10);
        public int Hour = 7, Minute = 0;
        /// <summary>요일 비트 (1 = 월 … 64 = 일). 0 = 한 번만</summary>
        public int Days;
        public string Label = "";
        public bool Enabled = true;
        /// <summary>울릴 곳: "" = 설정의 기본 · "all" = 전부 · "pc" = 이 PC 만 · 그 밖 = 기기 id 들 (쉼표, "pc" 포함 가능)</summary>
        public string Targets = "";
        /// <summary>한 번만 알람이 마지막으로 울린 날 (다시 울리지 않게)</summary>
        public string FiredOn = "";
        /// <summary>빠른 알람(타이머) · 다시 알림: 이 시각에 한 번 (초까지). 있으면 Hour · Minute · Days 대신 씀</summary>
        public DateTime? At;
        /// <summary>울리고 나면 목록에서 지움 (빠른 알람 · 다시 알림)</summary>
        public bool Temp;
        /// <summary>'다음 한 번 건너뛰기': 이 회차(yyyy-MM-dd HH:mm)는 울리지 않음</summary>
        public string Skip = "";

        public static string Key(DateTime at) => at.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

        public string TimeText => Hour.ToString("00") + ":" + Minute.ToString("00");
        static readonly string[] DayKo = { "월", "화", "수", "목", "금", "토", "일" };
        static readonly string[] DayEn = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
        public string DaysText
        {
            get
            {
                if (Days == 0) return I18n.T("한 번");
                if (Days == 127) return I18n.T("매일");
                if (Days == 31) return I18n.T("평일");
                if (Days == 96) return I18n.T("주말");
                var d = I18n.En ? DayEn : DayKo;
                return string.Join(" ", Enumerable.Range(0, 7).Where(i => (Days & (1 << i)) != 0).Select(i => d[i]));
            }
        }
        static int Bit(DayOfWeek w) => 1 << (((int)w + 6) % 7);   // 월 = 0

        /// <summary>from 이후 처음 울릴 시각 (없으면 null)</summary>
        public DateTime? Next(DateTime from)
        {
            if (!Enabled) return null;
            if (At != null) return At.Value > from ? At : null;
            for (int i = 0; i < 16; i++)   // 건너뛴 회차가 있으면 그다음 주까지
            {
                var day = from.Date.AddDays(i);
                var at = day.AddHours(Hour).AddMinutes(Minute);
                if (at <= from) continue;
                if (Days == 0 || (Days & Bit(day.DayOfWeek)) != 0)
                {
                    if (Skip.Length > 0 && Key(at) == Skip) continue;
                    return at;
                }
            }
            return null;
        }

        public Dictionary<string, object> ToJson() => new Dictionary<string, object>
        {
            ["id"] = Id, ["h"] = (double)Hour, ["m"] = (double)Minute, ["days"] = (double)Days, ["label"] = Label,
            ["on"] = Enabled, ["targets"] = Targets, ["fired"] = FiredOn,
            ["at"] = At == null ? "" : At.Value.ToString("o"), ["temp"] = Temp, ["skip"] = Skip
        };
        public static Alarm FromJson(object o) => new Alarm
        {
            Id = MiniJson.Str(o, "id") ?? Guid.NewGuid().ToString("N").Substring(0, 10),
            Hour = (int)MiniJson.Num(o, 7, "h"), Minute = (int)MiniJson.Num(o, 0, "m"), Days = (int)MiniJson.Num(o, 0, "days"),
            Label = MiniJson.Str(o, "label") ?? "", Enabled = !(MiniJson.Get(o, "on") is bool b) || b,
            Targets = MiniJson.Str(o, "targets") ?? "", FiredOn = MiniJson.Str(o, "fired") ?? "",
            At = DateTime.TryParse(MiniJson.Str(o, "at") ?? "", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at : (DateTime?)null,
            Temp = MiniJson.Get(o, "temp") is bool tp && tp, Skip = MiniJson.Str(o, "skip") ?? ""
        };

        /// <summary>반복 알람의 다음 회차를 건너뛰거나(true) 되돌림(false). 한 번 알람은 끄기/켜기</summary>
        public void SkipNext(bool skip)
        {
            if (skip) Kit.Set("skip.last", Id);   // '마지막에 건너뛴 알람 되돌리기' 에 씀
            if (Days == 0 || At != null) { Enabled = !skip; if (!skip) FiredOn = ""; return; }
            if (!skip) { Skip = ""; return; }
            Skip = "";
            var n = Next(DateTime.Now);
            if (n != null) Skip = Key(n.Value);
        }
        /// <summary>건너뛰기로 한 회차 (지났으면 null)</summary>
        public DateTime? Skipped => Skip.Length > 0 && DateTime.TryParseExact(Skip, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d > DateTime.Now ? d : (DateTime?)null;
    }

    public static class Alarms
    {
        public static List<Alarm> All = new List<Alarm>();
        static string FilePath => Path.Combine(Kit.DataDir, "alarms.json");
        public static event Action Changed;

        public static void Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    All = (MiniJson.Arr(MiniJson.Parse(File.ReadAllText(FilePath, Encoding.UTF8))) ?? new List<object>()).Select(Alarm.FromJson).ToList();
                All.RemoveAll(a => a.Temp && !a.Enabled && a.At != null && a.At < DateTime.Now.AddHours(-12));   // 지난 빠른 알람 · 다시 알림 정리
            }
            catch (Exception ex) { Kit.Log("알람 목록 읽기 실패: " + ex.Message); }
        }

        public static void Save()
        {
            try
            {
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, MiniJson.Write(All.Select(a => (object)a.ToJson()).ToList()), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
            }
            catch (Exception ex) { Kit.Log("알람 목록 저장 실패: " + ex.Message); }
            Changed?.Invoke();
        }

        public static (Alarm alarm, DateTime at)? Upcoming(DateTime now)
        {
            (Alarm, DateTime)? best = null;
            foreach (var a in All)
            {
                var n = a.Next(now);
                if (n != null && (best == null || n.Value < best.Value.Item2)) best = (a, n.Value);
            }
            return best;
        }

        // ── 시계: 1초마다. 절전에서 깨어났을 때 10분 안에 지난 알람은 늦게라도 울린다 ──
        static DateTime _last = DateTime.Now;
        public static event Action<Alarm> Due;

        public static void Tick()
        {
            var now = DateTime.Now;
            var from = _last;
            _last = now;
            if (now < from || (now - from).TotalMinutes > 10) from = now.AddSeconds(-1);   // 시계를 되돌렸거나 오래 잠들었으면 지난 것은 건너뜀
            foreach (var a in All.ToList())
            {
                var n = a.Next(from.AddSeconds(-0.001));
                if (n == null || n.Value > now) continue;
                if (a.Days == 0 || a.At != null)
                {
                    string key = Alarm.Key(n.Value);
                    if (a.FiredOn == key) continue;
                    a.FiredOn = key; a.Enabled = false;
                    if (a.Temp) All.Remove(a);
                    Save();
                }
                Kit.Log($"알람: {a.TimeText} {a.Label}");
                Due?.Invoke(a);
            }
        }

        /// <summary>'다시 알림': 지금부터 minutes 분 뒤 한 번 (목록에는 '다시 알림' 표시, 울리면 지워짐)</summary>
        public static void Snooze(Alarm a, int minutes)
        {
            string label = (a?.Label ?? "").Replace(" (snooze)", "").Replace(" (다시 알림)", "") + (I18n.En ? " (snooze)" : " (다시 알림)");
            All.RemoveAll(x => x.Label == label && x.Days == 0 && (!x.Enabled || x.Temp));
            All.Add(In(minutes * 60, label, a?.Targets ?? ""));
            Save();
        }

        /// <summary>빠른 알람(타이머): 지금부터 seconds 초 뒤 한 번 울리고 목록에서 지워짐</summary>
        public static Alarm In(int seconds, string label, string targets = "")
        {
            var at = DateTime.Now.AddSeconds(Math.Max(1, seconds));
            return new Alarm { Hour = at.Hour, Minute = at.Minute, Days = 0, At = at, Temp = true, Label = label ?? "", Targets = targets ?? "" };
        }
    }
}
