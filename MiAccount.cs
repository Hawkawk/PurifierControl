using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PurifierControl
{
    using Map = Dictionary<string, object>;

    internal sealed class LoginRequiredException : InvalidOperationException
    {
        internal LoginRequiredException() : base("米家登入已失效，请重新扫码。") { }
    }

    internal static class MiAccount
    {
        internal static readonly string[] Regions = { "cn", "de", "us", "sg", "ru", "tw", "i2" };
        internal static readonly string[] RegionNames = { "中国大陆", "欧洲", "美国", "新加坡", "俄罗斯", "中国台湾", "印度" };
        internal static readonly string LegacyFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "mijia-api");
        private static readonly string SessionPath = Path.Combine(Settings.DataFolder, "mijia-session.dat");

        internal static string Region(Map auth)
        {
            string region = MiotJson.String(auth, "region");
            return Regions.Contains(region) ? region : "cn";
        }
        internal static string Identity(Map auth)
        {
            return Region(auth) + ":" + MiotJson.String(auth, "userId");
        }
        internal static string ApiRoot(Map auth)
        {
            string region = Region(auth);
            return region == "cn" ? "https://api.mijia.tech/app" : "https://" + region + ".api.io.mi.com/app";
        }
        internal static bool Valid(Map auth)
        {
            return new[] { "serviceToken", "ssecurity", "ua", "deviceId", "cUserId", "userId" }
                .All(key => !String.IsNullOrWhiteSpace(MiotJson.String(auth, key)));
        }

        internal static Map Load(out bool migrated)
        {
            migrated = false;
            try
            {
                if (File.Exists(SessionPath))
                {
                    byte[] bytes = ProtectedData.Unprotect(File.ReadAllBytes(SessionPath), null, DataProtectionScope.CurrentUser);
                    var auth = AppFiles.Json.Deserialize<Map>(Encoding.UTF8.GetString(bytes));
                    return Valid(auth) ? auth : null;
                }
                var legacy = AppFiles.Read<Map>(Path.Combine(LegacyFolder, "auth.json"));
                if (!Valid(legacy)) return null;
                Save(legacy);
                migrated = true;
                return legacy;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (CryptographicException) { return null; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        internal static void Save(Map auth)
        {
            if (!Valid(auth)) throw new InvalidOperationException("小米登入没有返回可用会话，请重新扫码。");
            var saved = new Map();
            foreach (string key in new[] { "serviceToken", "ssecurity", "ua", "deviceId", "cUserId", "userId", "region" })
                saved[key] = MiotJson.String(auth, key);
            byte[] bytes = ProtocolBytes(saved);
            AppFiles.Write(SessionPath, ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser));
        }

        private static byte[] ProtocolBytes(Map auth) { return Encoding.UTF8.GetBytes(AppFiles.Json.Serialize(auth)); }
    }

    internal sealed class MiQrSession : IDisposable
    {
        private static readonly Uri Account = new Uri("https://account.xiaomi.com");
        private readonly CookieContainer cookies = new CookieContainer();
        private readonly HttpClient http;
        private readonly string region, deviceId, agent;
        private Uri poll;
        private DateTime expiresUtc;

        internal MiQrSession(string selectedRegion)
        {
            region = MiAccount.Regions.Contains(selectedRegion) ? selectedRegion : "cn";
            deviceId = Guid.NewGuid().ToString("N").Substring(0, 16);
            string client = Guid.NewGuid().ToString("N").ToUpperInvariant();
            agent = "Android-15-11.0.701-Xiaomi-23046RP50C-OS2.0.212.0.VMYCNXM-" + client
                + "12345678-CN-" + client + "-" + client + "-SmartHome-MI_APP_STORE-" + client + "12345678|"
                + client + "12345678|" + deviceId + "-64";
            cookies.Add(Account, new Cookie("deviceId", deviceId));
            cookies.Add(Account, new Cookie("pass_o", deviceId));
            cookies.Add(Account, new Cookie("uLocale", "zh_CN"));
            http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = true,
                CookieContainer = cookies, AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate }) {
                Timeout = Timeout.InfiniteTimeSpan
            };
            http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", agent);
        }

        internal async Task<byte[]> Start(CancellationToken cancellation)
        {
            for (int attempt = 0; ; attempt++)
            {
                try { return await Create(cancellation).ConfigureAwait(false); }
                catch (HttpRequestException)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (attempt == 1) throw new InvalidOperationException("无法连接小米账号服务，请检查网络后刷新二维码。");
                }
                catch (OperationCanceledException)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (attempt == 1) throw new InvalidOperationException("获取二维码超时，请检查网络后刷新。");
                }
                await Task.Delay(600, cancellation).ConfigureAwait(false);
            }
        }

        private async Task<byte[]> Create(CancellationToken cancellation)
        {
            using (var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            {
                budget.CancelAfter(TimeSpan.FromSeconds(18));
                var signIn = await Json(Trusted("/pass/serviceLogin?_json=true&sid=mijia&_locale=zh_CN"), budget.Token).ConfigureAwait(false);
                var location = Trusted(MiotJson.String(signIn, "location"));
                if (String.IsNullOrEmpty(location.Query)) throw new InvalidOperationException("小米账号服务暂时无法生成二维码。");
                var qrInfo = await Json(Trusted("/longPolling/loginUrl" + location.Query
                    + "&theme=&bizDeviceType=&_hasLogo=false&_qrsize=288&_dc=" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()),
                    budget.Token).ConfigureAwait(false);
                if (MiotJson.Number(qrInfo, "code", -1) != 0) throw new InvalidOperationException("二维码暂不可用，请重新生成。");
                poll = Trusted(MiotJson.String(qrInfo, "lp"));
                expiresUtc = DateTime.UtcNow.AddSeconds(Math.Max(30, Math.Min(600, MiotJson.Number(qrInfo, "timeout", 180))));
                using (var response = await Get(Trusted(MiotJson.String(qrInfo, "qr")), budget.Token).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        throw new InvalidOperationException("小米账号服务未返回有效的二维码图片。");
                    var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    if (bytes.Length < 8 || bytes.Length > 1024 * 1024
                        || !bytes.Take(8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
                        throw new InvalidOperationException("二维码图片格式有误。");
                    return bytes;
                }
            }
        }

        internal async Task<Map> Finish(CancellationToken cancellation, IProgress<string> status = null)
        {
            if (poll == null) throw new InvalidOperationException("请先获取登录二维码。");
            Map result;
            using (var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            {
                double remaining = (expiresUtc - DateTime.UtcNow).TotalMilliseconds;
                if (remaining <= 0) throw new InvalidOperationException("二维码已过期，请刷新二维码。");
                lifetime.CancelAfter(TimeSpan.FromMilliseconds(remaining));
                try
                {
                    result = await WaitForApproval(lifetime.Token, status).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    cancellation.ThrowIfCancellationRequested();
                    throw new InvalidOperationException("二维码已过期，请刷新二维码。");
                }
            }
            // Phone approval is consumed only once. Retry the callback independently.
            for (int attempt = 0; ; attempt++)
            {
                try { return await Complete(result, cancellation).ConfigureAwait(false); }
                catch (HttpRequestException)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (attempt == 1) throw new InvalidOperationException("手机已确认，连接登录服务失败，请刷新二维码重试。");
                }
                catch (OperationCanceledException)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (attempt == 1) throw new InvalidOperationException("手机已确认，完成登录超时，请刷新二维码重试。");
                }
                await Task.Delay(600, cancellation).ConfigureAwait(false);
            }
        }

        private async Task<Map> WaitForApproval(CancellationToken cancellation, IProgress<string> status)
        {
            while (true)
            {
                cancellation.ThrowIfCancellationRequested();
                using (var request = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
                {
                    request.CancelAfter(TimeSpan.FromSeconds(30));
                    try
                    {
                        var result = await Json(poll, request.Token).ConfigureAwait(false);
                        int code = MiotJson.Number(result, "code", 0);
                        if (code != 0)
                            throw new InvalidOperationException("二维码已失效，请刷新二维码（" + code + "）。");
                        if (MiotJson.String(result, "location").Length > 0) return result;
                        if (status != null) status.Report("请在手机米家中确认登录。");
                    }
                    catch (OperationCanceledException) { cancellation.ThrowIfCancellationRequested(); }
                    catch (HttpRequestException)
                    {
                        if (status != null) status.Report("扫码连接已中断，正在重新连接…");
                    }
                }
                await Task.Delay(800, cancellation).ConfigureAwait(false);
            }
        }

        private async Task<Map> Complete(Map result, CancellationToken cancellation)
        {
            using (var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            {
                budget.CancelAfter(TimeSpan.FromSeconds(15));
                Uri callback = Trusted(MiotJson.String(result, "location"));
                using (var response = await Get(callback, budget.Token).ConfigureAwait(false))
                {
                    if ((int)response.StatusCode >= 500 || (int)response.StatusCode == 408 || (int)response.StatusCode == 429)
                        throw new HttpRequestException("小米账号服务暂时无法响应。");
                    if (!response.IsSuccessStatusCode) throw new InvalidOperationException("小米账号服务未能完成登入。");
                }
                string token = CookieValue("serviceToken", callback) ?? CookieValue("yetAnotherServiceToken", callback);
                string cUserId = MiotJson.String(result, "cUserId");
                if (cUserId.Length == 0) cUserId = CookieValue("cUserId", callback);
                var auth = new Map {
                    { "region", region }, { "ua", agent }, { "deviceId", deviceId },
                    { "ssecurity", MiotJson.String(result, "ssecurity") }, { "userId", MiotJson.String(result, "userId") },
                    { "cUserId", cUserId }, { "serviceToken", token }
                };
                if (!MiAccount.Valid(auth)) throw new InvalidOperationException("小米账号服务未返回完整会话，请重新扫码。");
                return auth;
            }
        }

        private string CookieValue(string name, Uri callback)
        {
            foreach (Uri origin in new[] { callback, new Uri("https://api.mijia.tech"), new Uri("https://api.io.mi.com"),
                new Uri("https://" + region + ".api.io.mi.com"), Account })
            {
                var cookie = cookies.GetCookies(origin)[name];
                if (cookie != null && !String.IsNullOrWhiteSpace(cookie.Value)) return cookie.Value;
            }
            return null;
        }

        private static Uri Trusted(string address)
        {
            Uri uri;
            if (String.IsNullOrWhiteSpace(address) || !Uri.TryCreate(Account, address, out uri) || uri.Scheme != "https"
                || !uri.IsDefaultPort || !String.IsNullOrEmpty(uri.UserInfo))
                throw new InvalidOperationException("小米账号服务返回了无效地址。");
            string host = uri.IdnHost;
            if (!new[] { "account.xiaomi.com", "api.mijia.tech", "api.io.mi.com", "mi.com" }
                .Any(root => host == root || host.EndsWith("." + root, StringComparison.Ordinal)))
                throw new InvalidOperationException("小米账号服务返回了未知地址。");
            return uri;
        }

        private async Task<HttpResponseMessage> Get(Uri address, CancellationToken cancellation)
        {
            for (int redirect = 0; redirect < 5; redirect++)
            {
                var response = await http.GetAsync(address, cancellation).ConfigureAwait(false);
                if ((int)response.StatusCode < 300 || (int)response.StatusCode >= 400 || response.Headers.Location == null)
                    return response;
                using (response) address = Trusted(new Uri(address, response.Headers.Location).AbsoluteUri);
            }
            throw new InvalidOperationException("小米账号服务重定向次数过多。");
        }

        private async Task<Map> Json(Uri address, CancellationToken cancellation)
        {
            using (var response = await Get(address, cancellation).ConfigureAwait(false))
            {
                if ((int)response.StatusCode == 408 || (int)response.StatusCode == 429 || (int)response.StatusCode >= 500)
                    throw new HttpRequestException("小米账号服务暂时无法响应。");
                if (!response.IsSuccessStatusCode)
                    throw new InvalidOperationException("小米账号服务返回 HTTP " + (int)response.StatusCode + "，请刷新二维码。");
                string body = (await response.Content.ReadAsStringAsync().ConfigureAwait(false)).Trim();
                const string prefix = "&&&START&&&";
                if (body.StartsWith(prefix, StringComparison.Ordinal)) body = body.Substring(prefix.Length);
                try
                {
                    var result = AppFiles.Json.Deserialize<Map>(body);
                    if (result == null) throw new ArgumentException();
                    return result;
                }
                catch (ArgumentException) { throw new InvalidOperationException("小米账号服务返回了无法识别的登入信息。"); }
            }
        }

        public void Dispose() { http.Dispose(); }
    }
}
