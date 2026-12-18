// 🧪 실험실 2차: 시스템을 건드려 알람을 더 확실하게 (모두 기본 꺼짐, 켤 때 경고 · 원래 값 백업 · 끄면 정확히 되돌림)
//   lab.wakeplan   전원 계획의 '절전 모드 해제 타이머 허용' (SUB_SLEEP\RTCWAKE) 을 AC · 배터리 모두 '사용'(1) 으로
//                  백업 lab.wakeplan.bak = "계획 GUID|AC 원래 값|DC 원래 값". 끄면 그 계획에 그 값 그대로. 관리자 권한이 필요하면 그때만 UAC
//   lab.unmute     PC 에서 울리는 동안 Windows 음소거 해제 · 마스터 음량 최소 50 %
//                  백업 lab.unmute.bak = "장치 id|음소거(0/1)|음량(0~1)". 알람이 끝나면 되돌림 (울리는 동안 직접 바꿨으면 그 값을 둠), 앱이 비정상 종료돼도 다음 시작 때 되돌림
//   lab.keepawake  알람 5분 전부터 울릴 때까지 PC 가 저절로 절전에 들어가지 않게 (SetThreadExecutionState, 시스템 값은 바꾸지 않음)
//   되돌리기 경로: 칸 끄기 · 실험실 › 모두 되돌리기 · CLI `alarmnow labs revert` · 제거 때 `--labs-revert` (setup.ini cleanup.exec)
using System;
using System.Globalization;
using System.Runtime.InteropServices;
using NowKit;

namespace AlarmNow
{
    // ── 전원 계획: 절전 모드 해제 타이머 허용 ──
    public interface IPowerBackend
    {
        Guid Active();
        /// <summary>값 읽기 (실패하면 예외)</summary>
        uint Read(Guid scheme, bool ac);
        /// <summary>Win32 오류 코드 (0 = 성공)</summary>
        int Write(Guid scheme, bool ac, uint value);
        int Activate(Guid scheme);
    }

    public sealed class PowrProf : IPowerBackend
    {
        public static readonly Guid SubSleep = new Guid("238c9fa8-0aad-41ed-83f4-97be242c8f20");
        public static readonly Guid RtcWake = new Guid("bd3b718a-0680-4d9d-8ab2-e1d2b4ac806d");
        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr guid);
        [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
        [DllImport("powrprof.dll")] static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

        public Guid Active()
        {
            uint r = PowerGetActiveScheme(IntPtr.Zero, out IntPtr p);
            if (r != 0) throw new InvalidOperationException("PowerGetActiveScheme " + r);
            try { return Marshal.PtrToStructure<Guid>(p); } finally { LocalFree(p); }
        }
        public uint Read(Guid scheme, bool ac)
        {
            Guid sub = SubSleep, set = RtcWake;
            uint r = ac ? PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, out uint v) : PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, out v);
            if (r != 0) throw new InvalidOperationException((ac ? "PowerReadACValueIndex " : "PowerReadDCValueIndex ") + r);
            return v;
        }
        public int Write(Guid scheme, bool ac, uint value)
        {
            Guid sub = SubSleep, set = RtcWake;
            return (int)(ac ? PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, value) : PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, value));
        }
        public int Activate(Guid scheme) => (int)PowerSetActiveScheme(IntPtr.Zero, ref scheme);
    }

    public static class WakePlan
    {
        public const string Key = "lab.wakeplan", Bak = "lab.wakeplan.bak";
        public static IPowerBackend Backend = new PowrProf();
        /// <summary>권한이 없을 때: 관리자 권한으로 이 exe 를 다시 실행해 값만 씀 (UAC 취소 = false). 시험에서 바꿈</summary>
        public static Func<Guid, uint, uint, bool> Elevated = (s, ac, dc) => Kit.RelaunchElevated("--lab-powerwrite " + s.ToString("D") + " " + ac + " " + dc, true);

        public static bool On => Kit.GetBool(Key, false);
        public static bool HasBackup => Kit.Get(Bak, "") != "";

        public static string Name(uint v) => v == 0 ? I18n.T("사용 안 함") : v == 1 ? I18n.T("사용") : v == 2 ? I18n.T("중요한 타이머만") : v.ToString();
        /// <summary>지금 쓰는 전원 계획의 값 (AC · 배터리). 읽지 못하면 오류 글</summary>
        public static string Status()
        {
            try { var s = Backend.Active(); return I18n.F("지금 전원 계획: 전원 연결 {0} · 배터리 {1}", Name(Backend.Read(s, true)), Name(Backend.Read(s, false))); }
            catch (Exception ex) { return I18n.T("전원 계획을 읽지 못함") + ": " + ex.Message; }
        }

        /// <summary>켜기: 원래 값을 백업한 뒤 AC · DC 를 1(사용) 로. null = 성공</summary>
        public static string Enable()
        {
            try
            {
                var s = Backend.Active();
                uint ac = Backend.Read(s, true), dc = Backend.Read(s, false);
                bool fresh = !HasBackup;
                if (fresh) Kit.Set(Bak, s.ToString("D") + "|" + ac + "|" + dc);   // 처음 바꾸기 전의 값만 (다시 켜도 덮어쓰지 않음)
                string err = (ac == 1 && dc == 1) ? null : Write(s, 1, 1);
                if (err != null) { if (fresh) Kit.Set(Bak, null); return err; }
                Kit.Set(Key, true);
                Kit.Log($"실험실: 절전 모드 해제 타이머 허용 켬 ({s}, 원래 AC {ac} · DC {dc})");
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        /// <summary>끄기 · 되돌리기: 백업한 계획에 원래 값 그대로. null = 성공 (백업이 없으면 할 일 없음)</summary>
        public static string Restore()
        {
            string b = Kit.Get(Bak, "");
            if (b == "") { Kit.Set(Key, false); return null; }
            var p = b.Split('|');
            if (p.Length != 3 || !Guid.TryParse(p[0], out Guid s) || !uint.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint ac) || !uint.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out uint dc))
            { Kit.Set(Bak, null); Kit.Set(Key, false); return I18n.T("백업 값이 올바르지 않아 지웠습니다") + ": " + b; }
            try
            {
                try { Backend.Read(s, true); }
                catch { Kit.Set(Bak, null); Kit.Set(Key, false); Kit.Log("실험실: 백업한 전원 계획이 없어짐 → 되돌릴 것 없음 " + s); return null; }
                string err = Write(s, ac, dc);
                if (err != null) return err;
                Kit.Set(Bak, null); Kit.Set(Key, false);
                Kit.Log($"실험실: 절전 모드 해제 타이머 되돌림 ({s} → AC {ac} · DC {dc})");
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        /// <summary>AC · DC 쓰고 (지금 계획이면) 적용. 권한이 없으면 관리자 권한으로 다시. 쓴 뒤 다시 읽어 확인</summary>
        static string Write(Guid s, uint ac, uint dc)
        {
            int e = WriteDirect(s, ac, dc);
            if (e == 5)   // ERROR_ACCESS_DENIED
            {
                if (!Elevated(s, ac, dc)) return I18n.T("관리자 권한 요청(UAC)이 취소되었습니다");
            }
            else if (e != 0) return "Win32 " + e;
            uint a2 = Backend.Read(s, true), d2 = Backend.Read(s, false);
            return a2 == ac && d2 == dc ? null : I18n.F("값을 바꾸지 못했습니다 (지금 AC {0} · DC {1})", a2, d2);
        }

        /// <summary>권한 확인 없이 바로 씀 (관리자로 다시 실행된 프로세스도 이것만). 0 = 성공</summary>
        public static int WriteDirect(Guid s, uint ac, uint dc)
        {
            int e = Backend.Write(s, true, ac); if (e != 0) return e;
            e = Backend.Write(s, false, dc); if (e != 0) return e;
            try { if (Backend.Active() == s) { e = Backend.Activate(s); if (e != 0) return e; } } catch { }
            return 0;
        }
    }

    // ── 울리는 동안 음소거 해제 · 음량 보장 ──
    public interface IVolume
    {
        /// <summary>기본 출력 장치 id (없으면 null)</summary>
        string DefaultId();
        /// <summary>그 장치의 (음소거, 음량 0~1). 장치가 없으면 예외</summary>
        (bool mute, float level) Get(string id);
        void Set(string id, bool mute, float level);
    }

    public sealed class CoreAudio : IVolume
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCo { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice dev);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice dev);
        }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
            [PreserveSig] int OpenPropertyStore(int access, out IntPtr props);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr n);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr n);
            [PreserveSig] int GetChannelCount(out uint c);
            [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx);
            [PreserveSig] int SetMasterVolumeLevelScalar(float v, ref Guid ctx);
            [PreserveSig] int GetMasterVolumeLevel(out float db);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
            [PreserveSig] int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float v, ref Guid ctx);
            [PreserveSig] int GetChannelVolumeLevel(uint ch, out float db);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float v);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }
        static readonly Guid IidVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        const int eRender = 0, eMultimedia = 1, CLSCTX_ALL = 23;

        static IMMDeviceEnumerator Enum() => (IMMDeviceEnumerator)new MMDeviceEnumeratorCo();
        static IAudioEndpointVolume Ep(string id)
        {
            var en = Enum();
            int hr = id == null ? en.GetDefaultAudioEndpoint(eRender, eMultimedia, out IMMDevice d) : en.GetDevice(id, out d);
            if (hr != 0 || d == null) throw new InvalidOperationException("audio device 0x" + hr.ToString("X8"));
            Guid iid = IidVolume;
            Marshal.ThrowExceptionForHR(d.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out object o));
            return (IAudioEndpointVolume)o;
        }
        public string DefaultId()
        {
            try { if (Enum().GetDefaultAudioEndpoint(eRender, eMultimedia, out IMMDevice d) == 0 && d != null && d.GetId(out string id) == 0) return id; } catch { }
            return null;
        }
        public (bool mute, float level) Get(string id)
        {
            var v = Ep(id);
            Marshal.ThrowExceptionForHR(v.GetMute(out bool m));
            Marshal.ThrowExceptionForHR(v.GetMasterVolumeLevelScalar(out float l));
            return (m, l);
        }
        public void Set(string id, bool mute, float level)
        {
            var v = Ep(id); Guid ctx = Guid.Empty;
            Marshal.ThrowExceptionForHR(v.SetMasterVolumeLevelScalar(Math.Max(0f, Math.Min(1f, level)), ref ctx));
            Marshal.ThrowExceptionForHR(v.SetMute(mute, ref ctx));
        }
    }

    public static class VolumeGuard
    {
        public const string Key = "lab.unmute", Bak = "lab.unmute.bak";
        public const float Floor = 0.5f;
        public static IVolume Backend = new CoreAudio();
        public static bool On => Kit.GetBool(Key, false);
        static float _setLevel;

        /// <summary>울리기 시작: 음소거이거나 50 % 아래면 백업하고 올림. 무엇을 했는지 돌려줌 (null = 안 바꿈)</summary>
        public static string Begin()
        {
            try
            {
                if (Kit.Get(Bak, "") != "") RestoreNow(false);   // 지난번 것이 남아 있으면 먼저 되돌림
                string id = Backend.DefaultId();
                if (id == null) return null;
                var (m, l) = Backend.Get(id);
                if (!m && l >= Floor - 0.005f) return null;
                Kit.Set(Bak, id + "|" + (m ? 1 : 0) + "|" + l.ToString("R", CultureInfo.InvariantCulture));   // 바꾸기 전에 먼저 저장 (앱이 꺼져도 되돌릴 수 있게)
                _setLevel = Math.Max(l, Floor);
                Backend.Set(id, false, _setLevel);
                string what = $"음소거 {(m ? "해제" : "아님")} · 음량 {Math.Round(l * 100)} → {Math.Round(_setLevel * 100)} %";
                Kit.Log("실험실: 울리는 동안 " + what);
                return what;
            }
            catch (Exception ex) { Kit.Log("실험실: 음량 보장 실패: " + ex.Message); return null; }
        }

        /// <summary>울림이 끝남 → 원래대로 (울리는 동안 사용자가 직접 바꿨으면 그 값을 둠)</summary>
        public static void End() => RestoreNow(true);

        /// <summary>백업이 있으면 되돌림. userWins = false 면 지금 값과 상관없이 정확히 원래 값으로</summary>
        public static void RestoreNow(bool userWins)
        {
            string b = Kit.Get(Bak, "");
            if (b == "") return;
            var p = b.Split('|');
            try
            {
                if (p.Length < 3) throw new FormatException(b);
                string id = string.Join("|", p, 0, p.Length - 2);
                bool m = p[p.Length - 2] == "1";
                float l = float.Parse(p[p.Length - 1], CultureInfo.InvariantCulture);
                var (cm, cl) = Backend.Get(id);
                bool untouched = !cm && Math.Abs(cl - (_setLevel > 0 ? _setLevel : cl)) < 0.02f;
                if (!userWins || untouched) { Backend.Set(id, m, l); Kit.Log($"실험실: 음량 되돌림 (음소거 {(m ? "켬" : "끔")} · {Math.Round(l * 100)} %)"); }
                else Kit.Log("실험실: 울리는 동안 음량을 직접 바꿔서 그 값을 둠");
            }
            catch (Exception ex) { Kit.Log("실험실: 음량 되돌리기 실패(장치가 없어짐 등): " + ex.Message); }
            Kit.Set(Bak, null); _setLevel = 0;
        }
    }

    public static class LabsSys
    {
        /// <summary>앱 시작 때: 비정상 종료로 남은 일시 변경(음량) 되돌리기</summary>
        public static void Recover() { if (Kit.Get(VolumeGuard.Bak, "") != "") VolumeGuard.RestoreNow(false); }

        /// <summary>실험실 › 모두 되돌리기: 바꾼 시스템 값 전부 원래대로 + 실험 기능 모두 끔. 되돌리지 못한 것의 오류 (null = 전부 성공)</summary>
        public static string RevertAll()
        {
            string err = WakePlan.Restore();
            VolumeGuard.RestoreNow(false);
            foreach (var k in new[] { "lab.wake", "lab.math", "lab.speak", "lab.remind", WakePlan.Key, VolumeGuard.Key, "lab.keepawake" })
                if (k != WakePlan.Key || err == null) Kit.Set(k, false);
            Labs.CancelWake(); Labs.Kick();
            return err == null ? null : I18n.T("절전 모드 해제 타이머") + ": " + err;
        }

        /// <summary>바꾼 채로 남아 있는 시스템 값 (상태 보기용)</summary>
        public static string Pending()
        {
            var l = new System.Collections.Generic.List<string>();
            if (WakePlan.HasBackup) l.Add(I18n.T("전원 계획: 절전 모드 해제 타이머 허용") + " (" + Kit.Get(WakePlan.Bak, "") + ")");
            if (Kit.Get(VolumeGuard.Bak, "") != "") l.Add(I18n.T("울리는 동안 바꾼 음량") + " (" + Kit.Get(VolumeGuard.Bak, "") + ")");
            return l.Count == 0 ? null : string.Join("\n", l);
        }
    }
}
