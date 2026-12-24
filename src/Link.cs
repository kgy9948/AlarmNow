// 폰 · 웨어러블 연결: QR 로 페어링한 기기마다 비밀 키 + 토픽 두 개 (PC→기기 · 기기→PC)
// 메시지는 "an1." + base64url(iv16 | AES-256-CBC 암호문 | HMAC-SHA256 32) — 중계 서버(기본 ntfy.sh)는 암호문만 본다.
// (.NET Framework 에는 AES-GCM 이 없어 암호화 후 HMAC 방식. 폰 앱도 같은 방식)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NowKit;

namespace AlarmNow
{
    public sealed class Device
    {
        public string Id, Name = "", Key, Down, Up, Server;
        public DateTime Paired, LastSeen;
        /// <summary>이 기기에서는 울리지 않음 (PC 알람 · 다른 기기 알람 모두)</summary>
        public bool Mute;
        /// <summary>이 기기(폰 시계 앱)의 알람이 울리면 PC · 다른 기기도 같이 울림</summary>
        public bool Share = true;
        public Dictionary<string, object> ToJson() => new Dictionary<string, object>
        {
            ["id"] = Id, ["name"] = Name, ["key"] = Key, ["down"] = Down, ["up"] = Up, ["server"] = Server,
            ["paired"] = Paired.ToString("o"), ["seen"] = LastSeen == default ? "" : LastSeen.ToString("o"),
            ["mute"] = Mute, ["share"] = Share
        };
        public static Device FromJson(object o) => new Device
        {
            Id = MiniJson.Str(o, "id"), Name = MiniJson.Str(o, "name") ?? "", Key = MiniJson.Str(o, "key"), Down = MiniJson.Str(o, "down"),
            Up = MiniJson.Str(o, "up"), Server = MiniJson.Str(o, "server") ?? Link.DefaultServer,
            Paired = DateTime.TryParse(MiniJson.Str(o, "paired"), null, System.Globalization.DateTimeStyles.RoundtripKind, out var p) ? p : DateTime.Now,
            LastSeen = DateTime.TryParse(MiniJson.Str(o, "seen"), null, System.Globalization.DateTimeStyles.RoundtripKind, out var s) ? s : default,
            Mute = MiniJson.Get(o, "mute") is bool m && m, Share = !(MiniJson.Get(o, "share") is bool sh) || sh
        };
        public byte[] KeyBytes => Link.B64(Key);
    }

    public static class Link
    {
        public const string DefaultServer = "https://ntfy.sh";
        public static List<Device> Devices = new List<Device>();
        static string FilePath => Path.Combine(Kit.DataDir, "devices.json");
        public static event Action Changed;
        /// <summary>기기에서 온 응답: (기기, 알람 id, 동작 dismiss · snooze · ringing)</summary>
        public static event Action<Device, string, string> Reply;
        /// <summary>기기(폰 시계 앱)에서 알람이 울리기 시작함: (기기, 알람 id, 이름, 시각)</summary>
        public static event Action<Device, string, string, string> RemoteRing;
        static readonly HttpClient Http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };

        static Link()
        {
            // .NET Framework 는 서버마다 연결 2개가 기본이라, 기기 2대가 듣기 연결을 붙잡으면 보내기가 막힘 (끝내 시간 초과)
            System.Net.ServicePointManager.DefaultConnectionLimit = Math.Max(System.Net.ServicePointManager.DefaultConnectionLimit, 64);
            Http.DefaultRequestHeaders.UserAgent.ParseAdd("WakeMesh/" + Kit.Version);
        }

        public static void Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    Devices = (MiniJson.Arr(MiniJson.Parse(File.ReadAllText(FilePath, Encoding.UTF8))) ?? new List<object>()).Select(Device.FromJson).Where(d => d.Key != null && d.Down != null).ToList();
            }
            catch (Exception ex) { Kit.Log("기기 목록 읽기 실패: " + ex.Message); }
        }

        public static void Save()
        {
            try { File.WriteAllText(FilePath, MiniJson.Write(Devices.Select(d => (object)d.ToJson()).ToList()), new UTF8Encoding(false)); }
            catch (Exception ex) { Kit.Log("기기 목록 저장 실패: " + ex.Message); }
            Changed?.Invoke();
        }

        // ── 페어링 ──
        static string Rand(int bytes) { var b = new byte[bytes]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return B64(b); }

        /// <summary>새 기기 자리 (QR 을 찍으면 그 기기가 이 자리를 씀). 폰이 첫 응답(hello)을 보내면 이름이 채워진다</summary>
        public static Device NewPairing()
        {
            var d = new Device { Id = Rand(6), Key = Rand(32), Down = "an-" + Rand(15), Up = "an-" + Rand(15), Server = Kit.Get("server", DefaultServer).TrimEnd('/'), Paired = DateTime.Now, Name = "" };
            Devices.Add(d); Save();
            Listen(d);
            return d;
        }

        /// <summary>폰 앱이 읽는 페어링 코드</summary>
        public static string PairCode(Device d) =>
            "alarmnow://pair?v=1&s=" + Uri.EscapeDataString(d.Server) + "&k=" + d.Key + "&d=" + d.Down + "&u=" + d.Up + "&i=" + d.Id + "&n=" + Uri.EscapeDataString(Environment.MachineName);

        public static void Remove(Device d)
        {
            _ = Send(d, new Dictionary<string, object> { ["t"] = "unpair" });
            StopListen(d);
            Devices.Remove(d); Save();
        }

        // ── 암호 ──
        public static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        public static byte[] B64(string s) { s = (s ?? "").Replace('-', '+').Replace('_', '/'); return Convert.FromBase64String(s + new string('=', (4 - s.Length % 4) % 4)); }
        static byte[] Derive(byte[] key, string what) { using (var h = new HMACSHA256(key)) return h.ComputeHash(Encoding.ASCII.GetBytes(what)); }

        public static string Seal(string json, byte[] key)
        {
            using (var aes = Aes.Create())
            {
                aes.Key = Derive(key, "enc"); aes.GenerateIV(); aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7;
                byte[] pt = Encoding.UTF8.GetBytes(json), ct;
                using (var e = aes.CreateEncryptor()) ct = e.TransformFinalBlock(pt, 0, pt.Length);
                byte[] body = aes.IV.Concat(ct).ToArray(), tag;
                using (var h = new HMACSHA256(Derive(key, "mac"))) tag = h.ComputeHash(Encoding.ASCII.GetBytes("an1").Concat(body).ToArray());
                return "an1." + B64(body.Concat(tag).ToArray());
            }
        }

        public static string Open(string msg, byte[] key)
        {
            if (msg == null || !msg.StartsWith("an1.")) return null;
            var all = B64(msg.Substring(4));
            if (all.Length < 16 + 16 + 32) return null;
            var body = all.Take(all.Length - 32).ToArray(); var tag = all.Skip(all.Length - 32).ToArray();
            byte[] want; using (var h = new HMACSHA256(Derive(key, "mac"))) want = h.ComputeHash(Encoding.ASCII.GetBytes("an1").Concat(body).ToArray());
            int diff = 0; for (int i = 0; i < 32; i++) diff |= want[i] ^ tag[i];
            if (diff != 0) return null;
            using (var aes = Aes.Create())
            {
                aes.Key = Derive(key, "enc"); aes.IV = body.Take(16).ToArray(); aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7;
                using (var d = aes.CreateDecryptor()) return Encoding.UTF8.GetString(d.TransformFinalBlock(body, 16, body.Length - 16));
            }
        }

        // ── 보내기 (PC → 기기) ──
        public static async Task<bool> Send(Device d, Dictionary<string, object> msg)
        {
            msg["ts"] = (double)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            try
            {
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
                using (var res = await Http.PostAsync(d.Server + "/" + d.Down, new StringContent(Seal(MiniJson.Write(msg), d.KeyBytes), Encoding.ASCII), cts.Token).ConfigureAwait(false))
                {
                    if (!res.IsSuccessStatusCode) Kit.Log($"보내기 실패 ({d.Name}): HTTP {(int)res.StatusCode}");
                    return res.IsSuccessStatusCode;
                }
            }
            catch (Exception ex) { Kit.Log($"보내기 실패 ({d.Name}): {ex.Message}"); return false; }
        }

        // ── 다음 알람을 기기에 알려 주기 (폰 앱이 'PC 다음 알람' 으로 보여 줌). 바뀔 때만 보냄 ──
        static readonly Dictionary<string, string> SentNext = new Dictionary<string, string>();
        static volatile bool _nextDirty = true;
        static DateTime _nextCheck;
        public static void MarkNextDirty() => _nextDirty = true;

        /// <summary>UI 스레드 시계에서 부름 (바뀐 것이 없으면 30초마다만 확인)</summary>
        public static void SyncNext()
        {
            var now = DateTime.Now;
            if (!_nextDirty && (now - _nextCheck).TotalSeconds < 30 && now >= _nextCheck) return;
            _nextDirty = false; _nextCheck = now;
            foreach (var d in Devices.Where(x => !string.IsNullOrEmpty(x.Name)).ToList())
            {
                Alarm best = null; DateTime bestAt = default; int count = 0;
                foreach (var a in Alarms.All)
                {
                    var n = a.Next(now);
                    if (n == null || !Ringer.TargetsOf(a).Contains(d.Id)) continue;
                    count++;
                    if (best == null || n.Value < bestAt) { best = a; bestAt = n.Value; }
                }
                string sig = best == null ? "none|" + count : best.Id + "@" + Alarm.Key(bestAt) + "|" + best.Label + "|" + count;
                lock (SentNext) { if (SentNext.TryGetValue(d.Id, out var old) && old == sig) continue; SentNext[d.Id] = sig; }
                _ = Send(d, new Dictionary<string, object>
                {
                    ["t"] = "next", ["at"] = best == null ? 0.0 : (double)new DateTimeOffset(bestAt).ToUnixTimeSeconds(),
                    ["label"] = best?.Label ?? "", ["time"] = best == null ? "" : bestAt.ToString("HH:mm"), ["n"] = (double)count
                });
            }
        }

        // ── 듣기 (기기 → PC): 기기마다 ntfy JSON 스트림 하나 ──
        static readonly Dictionary<string, CancellationTokenSource> Listeners = new Dictionary<string, CancellationTokenSource>();
        public static void ListenAll() { foreach (var d in Devices.ToList()) Listen(d); }
        static void StopListen(Device d) { lock (Listeners) if (Listeners.TryGetValue(d.Id, out var c)) { c.Cancel(); Listeners.Remove(d.Id); } }

        static void Listen(Device d)
        {
            var cts = new CancellationTokenSource();
            lock (Listeners) { if (Listeners.ContainsKey(d.Id)) return; Listeners[d.Id] = cts; }
            Task.Run(async () =>
            {
                string since = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
                int wait = 2000;
                while (!cts.IsCancellationRequested)
                {
                    try
                    {
                        using (var req = new HttpRequestMessage(HttpMethod.Get, $"{d.Server}/{d.Up}/json?since={since}"))
                        using (var res = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false))
                        using (var r = new StreamReader(await res.Content.ReadAsStreamAsync().ConfigureAwait(false)))
                        {
                            res.EnsureSuccessStatusCode();
                            wait = 2000;
                            string line;
                            while (!cts.IsCancellationRequested && (line = await ReadLine(r, cts.Token).ConfigureAwait(false)) != null)
                            {
                                if (line.Length == 0) continue;
                                var ev = MiniJson.Parse(line);
                                if (MiniJson.Str(ev, "event") != "message") continue;
                                since = MiniJson.Str(ev, "id") ?? since;
                                Handle(d, MiniJson.Str(ev, "message"));
                            }
                        }
                    }
                    catch (OperationCanceledException) { break; }
                    catch (Exception ex) { if (wait >= 32000) Kit.Log($"기기 연결 다시 시도 ({d.Name}): {ex.Message}"); }
                    try { await Task.Delay(wait, cts.Token).ConfigureAwait(false); } catch { break; }
                    wait = Math.Min(60000, wait * 2);
                }
            });
        }

        static async Task<string> ReadLine(StreamReader r, CancellationToken ct)
        {
            var t = r.ReadLineAsync();
            var done = await Task.WhenAny(t, Task.Delay(TimeSpan.FromSeconds(120), ct)).ConfigureAwait(false);
            if (done != t) throw new IOException("응답 없음");   // keepalive(45초)도 안 오면 다시 연결
            return await t.ConfigureAwait(false);
        }

        static void Handle(Device d, string sealedMsg)
        {
            string json; try { json = Open(sealedMsg, d.KeyBytes); } catch { return; }
            if (json == null) return;
            var o = MiniJson.Parse(json);
            string t = MiniJson.Str(o, "t");
            d.LastSeen = DateTime.Now;
            if (t == "hello")
            {
                lock (SentNext) SentNext.Remove(d.Id);   // 새로 연결한 폰에도 다음 알람을 알려 줌
                d.Name = MiniJson.Str(o, "name") ?? "Phone";
                Kit.Log("기기 연결됨: " + d.Name);
                Save();
                return;
            }
            if (t == "bye") { Kit.Log("기기가 연결을 끊음: " + d.Name); StopListen(d); Devices.Remove(d); Save(); return; }
            if (t == "ring") { RemoteRing?.Invoke(d, MiniJson.Str(o, "id"), MiniJson.Str(o, "label") ?? "", MiniJson.Str(o, "time") ?? DateTime.Now.ToString("HH:mm")); return; }
            Reply?.Invoke(d, MiniJson.Str(o, "id"), t);
        }
    }
}
