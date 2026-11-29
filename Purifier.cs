using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace PurifierControl
{
    using Map = Dictionary<string, object>;

    internal sealed class DeviceState
    {
        public bool On;
        public int Mode, Level = -1;
        public DateTime Updated = DateTime.Now;
        public bool IsLevelMode;
        public string ModeName;
    }

    internal sealed class Purifier : IDisposable
    {
        private static readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        private static readonly string DevicePath = Path.Combine(Settings.DataFolder, "miot-device.json");
        private readonly HttpClient http = new HttpClient(new HttpClientHandler {
            AllowAutoRedirect = false, UseCookies = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        }) { Timeout = TimeSpan.FromSeconds(5) };
        private Map auth;
        internal bool HasSession { get { return MiAccount.Valid(auth); } }
        internal string Region { get { return MiAccount.Region(auth); } }
        internal DeviceProfile Selected { get; private set; }

        internal Purifier()
        {
            bool migrated;
            auth = MiAccount.Load(out migrated);
            LoadSelection();
            if (HasSession && migrated && Selected == null)
            {
                var cache = AppFiles.Read<Map>(Path.Combine(Profile, "AppData", "Local", "MiHome-Windows", "devices_cache.json"));
                var old = MiotJson.Records(cache, "devices").Where(d => MiotJson.String(d, "model") == DeviceProfile.LegacyModel).ToList();
                if (old.Count == 1)
                {
                    var device = Describe(old[0], "");
                    device.ApplyLegacySpecification();
                    if (device.Controllable) Select(device);
                }
            }
        }

        private void LoadSelection()
        {
            var saved = HasSession ? AppFiles.Read<DeviceProfile>(DevicePath) : null;
            Selected = saved != null && saved.Account == MiAccount.Identity(auth) && saved.Controllable ? saved : null;
        }

        internal void SignIn(Map session)
        {
            MiAccount.Save(session);
            auth = session;
            LoadSelection();
        }

        internal void Select(DeviceProfile device)
        {
            if (device == null || !device.Controllable || device.Account != MiAccount.Identity(auth))
                throw new InvalidOperationException("请选择一台支持米家云端开关的净化器。");
            AppFiles.WriteJson(DevicePath, device);
            Selected = device;
        }

        internal List<DeviceProfile> Discover(CancellationToken cancellation)
        {
            var found = new Dictionary<string, DeviceProfile>();
            var homes = Request("/v2/homeroom/gethome_merged", new Map {
                { "fg", true }, { "fetch_share", true }, { "fetch_share_dev", true }, { "fetch_cariot", true },
                { "limit", 300 }, { "app_ver", 7 }, { "plat_form", 0 }
            }, cancellation) as Map;
            foreach (var home in MiotJson.Records(homes, "homelist"))
            {
                long id, owner;
                if (!Int64.TryParse(MiotJson.String(home, "id"), out id) || !Int64.TryParse(MiotJson.String(home, "uid"), out owner)) continue;
                string cursor = "";
                var seen = new HashSet<string>();
                while (seen.Add(cursor))
                {
                    var page = Request("/home/home_device_list", new Map {
                        { "home_id", id }, { "home_owner", owner }, { "limit", 200 }, { "start_did", cursor },
                        { "get_split_device", true }, { "support_smart_home", true }, { "get_cariot_device", true }, { "get_third_device", true }
                    }, cancellation) as Map;
                    foreach (var item in MiotJson.Records(page, "device_info"))
                        AddDevice(found, item, MiotJson.String(home, "name"));
                    cursor = MiotJson.String(page, "max_did");
                    if (!Equals(MiotJson.Get(page, "has_more"), true) || cursor.Length == 0) break;
                }
            }
            try
            {
                var shared = Request("/v2/home/device_list_page", new Map {
                    { "ssid", "<unknown ssid>" }, { "bssid", "02:00:00:00:00:00" }, { "getVirtualModel", true },
                    { "get_split_device", true }, { "support_smart_home", true }, { "get_third_device", true }
                }, cancellation) as Map;
                foreach (var item in MiotJson.Records(shared, "list")) AddDevice(found, item, "共享设备");
            }
            catch (LoginRequiredException) { throw; }
            catch (InvalidOperationException) { if (homes == null) throw; }

            var specifications = new Dictionary<string, Map>();
            Map instances = null;
            foreach (var device in found.Values)
            {
                cancellation.ThrowIfCancellationRequested();
                var old = Selected != null && Selected.Id == device.Id ? Selected : null;
                if (old != null) device.LastLevel = old.LastLevel;
                if (device.Model == DeviceProfile.LegacyModel) device.ApplyLegacySpecification();
                else
                {
                    if (String.IsNullOrEmpty(device.SpecType))
                    {
                        if (instances == null) instances = ReadPublicJson("instances?status=all", cancellation) ?? new Map();
                        var model = MiotJson.Records(instances, "instances").FirstOrDefault(item =>
                            MiotJson.String(item, "model") == device.Model && IsPurifierSpec(MiotJson.String(item, "type")));
                        device.SpecType = MiotJson.String(model, "type");
                    }
                    if (String.IsNullOrEmpty(device.SpecType) && old != null) device.SpecType = old.SpecType;
                    Map spec;
                    if (String.IsNullOrEmpty(device.SpecType)) continue;
                    if (!specifications.TryGetValue(device.SpecType, out spec))
                    {
                        spec = ReadPublicJson("instance?type=" + Uri.EscapeDataString(device.SpecType), cancellation);
                        specifications[device.SpecType] = spec;
                    }
                    if (spec != null) device.ReadSpecification(spec);
                    else if (old != null && old.SpecType == device.SpecType)
                    {
                        device.Power = old.Power; device.Mode = old.Mode; device.Fan = old.Fan;
                        device.Levels = old.Levels; device.Modes = old.Modes; device.RequiredMode = old.RequiredMode;
                    }
                }
            }
            cancellation.ThrowIfCancellationRequested();
            return found.Values.OrderBy(d => d.Home).ThenBy(d => d.Name).ToList();
        }

        private static Map ReadPublicJson(string endpoint, CancellationToken cancellation)
        {
            using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) })
            {
                try
                {
                    using (var response = client.GetAsync("https://miot-spec.org/miot-spec-v2/" + endpoint, cancellation).GetAwaiter().GetResult())
                        return response.IsSuccessStatusCode ? AppFiles.Json.Deserialize<Map>(response.Content.ReadAsStringAsync().GetAwaiter().GetResult()) : null;
                }
                catch (HttpRequestException) { return null; }
                catch (OperationCanceledException) { cancellation.ThrowIfCancellationRequested(); return null; }
                catch (ArgumentException) { return null; }
                catch (InvalidOperationException) { return null; }
            }
        }

        private void AddDevice(Dictionary<string, DeviceProfile> devices, Map data, string home)
        {
            var device = Describe(data, home);
            if (String.IsNullOrEmpty(device.Id) || devices.ContainsKey(device.Id)) return;
            if (IsPurifierSpec(device.SpecType) || device.Model.IndexOf(".airp", StringComparison.OrdinalIgnoreCase) >= 0)
                devices.Add(device.Id, device);
        }

        private static bool IsPurifierSpec(string type)
        {
            return type.StartsWith("urn:miot-spec-v2:device:air-purifier:", StringComparison.OrdinalIgnoreCase);
        }

        private DeviceProfile Describe(Map data, string home)
        {
            string model = MiotJson.String(data, "model"), name = MiotJson.String(data, "name");
            return new DeviceProfile { Id = MiotJson.String(data, "did"), Name = name.Length == 0 ? model : name,
                Account = MiAccount.Identity(auth), Home = home, Model = model, SpecType = MiotJson.String(data, "spec_type"),
                Online = Equals(MiotJson.Get(data, "isOnline"), true) || Equals(MiotJson.Get(data, "online"), true) };
        }

        private static Map Property(DeviceProfile device, MiotProperty property)
        {
            return new Map { { "did", device.Id }, { "siid", property.Service }, { "piid", property.Property } };
        }

        public DeviceState Read(CancellationToken cancellation = default(CancellationToken))
        {
            return Read(RequireSelection(), cancellation);
        }

        private DeviceProfile RequireSelection()
        {
            if (!HasSession) throw new LoginRequiredException();
            if (Selected == null) throw new InvalidOperationException("请先选择一台空气净化器。");
            return Selected;
        }

        private DeviceState Read(DeviceProfile device, CancellationToken cancellation)
        {
            var properties = new[] { device.Power, device.Mode, device.Fan }.Where(p => p != null).Select(p => Property(device, p)).ToArray();
            var response = ResultItems(Request("/miotspec/prop/get", new Map {
                { "params", properties },
                { "datasource", 1 }
            }, cancellation));
            var power = Find(response, device.Power);
            if (power == null || MiotJson.Number(power, "code", -1) != 0 || !(MiotJson.Get(power, "value") is bool))
                throw new InvalidOperationException("无法读取设备电源，设备可能已离线。");
            int mode = OptionalValue(response, device.Mode);
            int level = OptionalValue(response, device.Fan);
            var modeValue = device.Modes == null ? null : device.Modes.FirstOrDefault(m => m.Value == mode);
            var state = new DeviceState {
                On = (bool)power["value"], Mode = mode, ModeName = modeValue == null ? "" : modeValue.Label,
                IsLevelMode = !device.RequiredMode.HasValue || device.RequiredMode.Value == mode,
                Level = device.LevelCount == 0 ? -1 : device.Levels.FindIndex(entry => entry.Value == level)
            };
            if (state.Level >= 0 && state.On && state.IsLevelMode && device.LastLevel != state.Level)
            {
                device.LastLevel = state.Level;
                try { AppFiles.WriteJson(DevicePath, device); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return state;
        }

        private static Map[] ResultItems(object result)
        {
            var entries = result as IList;
            if (entries == null) throw new InvalidOperationException("米家云端返回的设备数据格式有变化。");
            return entries.OfType<Map>().ToArray();
        }

        private static Map Find(Map[] response, MiotProperty property)
        {
            return property == null ? null : response.FirstOrDefault(m => MiotJson.Number(m, "siid", -1) == property.Service
                && MiotJson.Number(m, "piid", -1) == property.Property);
        }

        private static int OptionalValue(Map[] response, MiotProperty property)
        {
            var item = Find(response, property);
            return MiotJson.Number(item, "code", -1) == 0 ? MiotJson.Number(item, "value", Int32.MinValue) : Int32.MinValue;
        }

        private void Write(DeviceProfile device, MiotProperty property, object value, CancellationToken cancellation)
        {
            var change = Property(device, property);
            change["value"] = value;
            var item = Find(ResultItems(Request("/miotspec/prop/set", new Map { { "params", new[] { change } } }, cancellation)), property);
            int code = MiotJson.Number(item, "code", -1);
            if (code != 0 && code != 1)
                throw new InvalidOperationException("设备未接受控制指令（" + code + "）。");
        }

        public DeviceState Toggle(CancellationToken cancellation = default(CancellationToken))
        {
            bool target = !Read(cancellation).On;
            Write(Selected, Selected.Power, target, cancellation);
            return Confirm(Selected, s => s.On == target, cancellation);
        }

        internal void PowerOff(CancellationToken cancellation)
        {
            var device = RequireSelection();
            using (var firstAttempt = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            {
                firstAttempt.CancelAfter(1700);
                try
                {
                    Write(device, device.Power, false, firstAttempt.Token);
                    return;
                }
                catch (LoginRequiredException) { throw; }
                catch (OperationCanceledException) { cancellation.ThrowIfCancellationRequested(); }
                catch (InvalidOperationException) { cancellation.ThrowIfCancellationRequested(); }
            }
            if (cancellation.WaitHandle.WaitOne(150)) cancellation.ThrowIfCancellationRequested();
            Write(device, device.Power, false, cancellation);
        }

        internal DeviceState PowerOn(int? presetLevel, CancellationToken cancellation)
        {
            var device = RequireSelection();
            DeviceState current;
            try { current = Read(device, cancellation); }
            catch (LoginRequiredException) { throw; }
            catch (InvalidOperationException)
            {
                if (cancellation.WaitHandle.WaitOne(600)) cancellation.ThrowIfCancellationRequested();
                current = Read(device, cancellation);
            }
            int level = presetLevel ?? (current.Level >= 0 ? current.Level : device.LastLevel ?? -1);
            if (level >= 0 && level < device.LevelCount) return SetPreset(device, current, level, cancellation);
            if (current.On) return current;
            Write(device, device.Power, true, cancellation);
            return Confirm(device, s => s.On, cancellation);
        }

        public DeviceState SetPreset(DeviceState current, int level, CancellationToken cancellation = default(CancellationToken))
        {
            return SetPreset(RequireSelection(), current, level, cancellation);
        }

        private DeviceState SetPreset(DeviceProfile device, DeviceState current, int level, CancellationToken cancellation)
        {
            if (level < 0 || level >= device.LevelCount || device.Fan == null)
                throw new InvalidOperationException("设备上次保存的档位超出可用范围。");
            if (!current.On) Write(device, device.Power, true, cancellation);
            if (device.RequiredMode.HasValue && (!current.IsLevelMode || !current.On))
                Write(device, device.Mode, device.RequiredMode.Value, cancellation);
            if (current.Level != level || !current.IsLevelMode || !current.On)
                Write(device, device.Fan, device.Levels[level].Value, cancellation);
            return Confirm(device, s => s.On && s.IsLevelMode && s.Level == level, cancellation);
        }

        private DeviceState Confirm(DeviceProfile device, Func<DeviceState, bool> matches, CancellationToken cancellation)
        {
            var state = Read(device, cancellation);
            foreach (int delay in new[] { 250, 600, 1000 })
            {
                if (matches(state)) break;
                if (cancellation.WaitHandle.WaitOne(delay)) cancellation.ThrowIfCancellationRequested();
                state = Read(device, cancellation);
            }
            if (!matches(state))
                throw new InvalidOperationException("指令已发送，等待设备状态更新。");
            return state;
        }

        // Xiaomi cloud transport, using the protocol documented by mijiaAPI and micloud.
        private object Request(string path, Map request, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!HasSession) throw new LoginRequiredException();
            var json = AppFiles.Json;
            byte[] nonce = new byte[12];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(nonce);
            long minutes = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMinutes;
            for (int i = 0; i < 4; i++) nonce[11 - i] = (byte)(minutes >> (8 * i));
            string secret = (string)auth["ssecurity"];
            byte[] key;
            using (var hash = SHA256.Create()) key = hash.ComputeHash(Convert.FromBase64String(secret).Concat(nonce).ToArray());
            string body = json.Serialize(request);
            string first = Sign(path, key, "data=" + body);
            string encryptedBody = Convert.ToBase64String(Rc4(key, Encoding.UTF8.GetBytes(body)));
            string encryptedHash = Convert.ToBase64String(Rc4(key, Encoding.UTF8.GetBytes(first)));
            var form = new Dictionary<string, string> {
                { "data", encryptedBody }, { "rc4_hash__", encryptedHash },
                { "signature", Sign(path, key, "data=" + encryptedBody + "&rc4_hash__=" + encryptedHash) },
                { "ssecurity", secret }, { "_nonce", Convert.ToBase64String(nonce) }
            };
            try
            {
                using (var message = new HttpRequestMessage(HttpMethod.Post, MiAccount.ApiRoot(auth) + path))
                {
                    string token = (string)auth["serviceToken"];
                    message.Headers.TryAddWithoutValidation("User-Agent", (string)auth["ua"]);
                    message.Headers.TryAddWithoutValidation("miot-accept-encoding", "GZIP");
                    message.Headers.TryAddWithoutValidation("miot-encrypt-algorithm", "ENCRYPT-RC4");
                    message.Headers.TryAddWithoutValidation("x-xiaomi-protocal-flag-cli", "PROTOCAL-HTTP2");
                    message.Headers.TryAddWithoutValidation("Cookie", "cUserId=" + auth["cUserId"]
                        + ";yetAnotherServiceToken=" + token + ";serviceToken=" + token
                        + ";timezone_id=Asia/Hong_Kong;timezone=GMT+08:00;is_daylight=0;dst_offset=0"
                        + ";channel=MI_APP_STORE;countryCode=" + MiAccount.Region(auth).ToUpperInvariant()
                        + ";PassportDeviceId=" + auth["deviceId"] + ";locale=zh_CN");
                    message.Content = new FormUrlEncodedContent(form);
                    using (var response = http.SendAsync(message, cancellation).GetAwaiter().GetResult())
                    {
                        int status = (int)response.StatusCode;
                        if (status == 401 || status == 403)
                            throw new LoginRequiredException();
                        if (!response.IsSuccessStatusCode)
                            throw new InvalidOperationException("米家云端返回 HTTP " + status + "。");
                        string result = response.Content.ReadAsStringAsync().GetAwaiter().GetResult().Trim();
                        if (!result.StartsWith("{", StringComparison.Ordinal))
                            result = Decode(key, result);
                        var data = json.Deserialize<Map>(result);
                        int code = MiotJson.Number(data, "code", -1);
                        if (code == 3 || code == 401 || code == 403) throw new LoginRequiredException();
                        if (code != 0 || data == null || !data.ContainsKey("result"))
                            throw new InvalidOperationException("米家云端拒绝请求（" + code + "）。");
                        return data["result"];
                    }
                }
            }
            catch (OperationCanceledException)
            {
                if (cancellation.IsCancellationRequested) throw;
                throw new InvalidOperationException("连接米家云端超时。");
            }
            catch (HttpRequestException ex)
            {
                var cause = ex.InnerException as WebException;
                string detail = cause == null ? "" : "（" + cause.Status + "）";
                throw new InvalidOperationException("无法连接米家云端" + detail + "。");
            }
            catch (FormatException) { throw new InvalidOperationException("米家云端返回的数据无法解码，请检查登录。"); }
        }

        private static string Sign(string path, byte[] key, string fields)
        {
            using (var hash = SHA1.Create())
                return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(
                    "POST&" + path + "&" + fields + "&" + Convert.ToBase64String(key))));
        }

        internal static byte[] Rc4(byte[] key, byte[] bytes)
        {
            byte[] permutation = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
            int j = 0;
            for (int i = 0; i < 256; i++)
            {
                j = (j + permutation[i] + key[i % key.Length]) & 255;
                byte t = permutation[i]; permutation[i] = permutation[j]; permutation[j] = t;
            }
            byte[] result = new byte[bytes.Length];
            j = 0;
            for (int n = 0; n < 1024 + bytes.Length; n++)
            {
                int i = (n + 1) & 255;
                j = (j + permutation[i]) & 255;
                byte t = permutation[i]; permutation[i] = permutation[j]; permutation[j] = t;
                if (n >= 1024) result[n - 1024] = (byte)(bytes[n - 1024] ^ permutation[(permutation[i] + permutation[j]) & 255]);
            }
            return result;
        }

        private static string Decode(byte[] key, string data)
        {
            byte[] bytes = Rc4(key, Convert.FromBase64String(data));
            if (bytes.Length < 2 || bytes[0] != 31 || bytes[1] != 139)
                return Encoding.UTF8.GetString(bytes);
            using (var compressed = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress))
            using (var reader = new StreamReader(compressed, Encoding.UTF8))
                return reader.ReadToEnd();
        }

        public void Dispose() { http.Dispose(); }
    }

}
