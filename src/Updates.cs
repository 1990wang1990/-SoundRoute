using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;

namespace SoundRoute
{
    /// <summary>Signed update feed published alongside a GitHub Release.</summary>
    [DataContract]
    public sealed class UpdateManifest
    {
        [DataMember(Name = "schema")] public int Schema { get; set; }
        [DataMember(Name = "version")] public string Version { get; set; }
        [DataMember(Name = "tag")] public string Tag { get; set; }
        [DataMember(Name = "assetName")] public string AssetName { get; set; }
        [DataMember(Name = "downloadUrl")] public string DownloadUrl { get; set; }
        [DataMember(Name = "size")] public long Size { get; set; }
        [DataMember(Name = "sha256")] public string Sha256 { get; set; }
        [DataMember(Name = "publishedAt")] public string PublishedAt { get; set; }
        [DataMember(Name = "notes")] public string Notes { get; set; }
    }

    public enum UpdateCheckStatus { Disabled, Available, UpToDate, Error }

    public sealed class UpdateCheckResult
    {
        public UpdateCheckStatus Status { get; set; }
        public UpdateManifest Manifest { get; set; }
        public string Message { get; set; }
        public bool Available { get { return Status == UpdateCheckStatus.Available && Manifest != null; } }
    }

    public sealed class UpdatePackage
    {
        public UpdateManifest Manifest { get; set; }
        public string FilePath { get; set; }
        public string Sha256 { get; set; }
    }

    public sealed class UpdateSignatureResult
    {
        public bool Ok { get; set; }
        public string SignerSha256 { get; set; }
        public string Message { get; set; }
    }

    public interface IUpdateTransport
    {
        byte[] GetBytes(Uri uri, long maxBytes, Action<int> progress);
    }

    public static class UpdatePaths
    {
        public static string StagingRoot
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SoundRoute", "updates");
            }
        }
    }

    /// <summary>
    /// Pure validation rules for the public update feed. The feed is deliberately
    /// boring: HTTPS GitHub Releases, an immutable SemVer tag, exact size and digest,
    /// and an executable whose Authenticode certificate matches the embedded pin.
    /// </summary>
    public static class UpdateRules
    {
        public const int SchemaVersion = 1;
        public const int MaxManifestBytes = 65536;
        public const long MaxExecutableBytes = 128L * 1024L * 1024L;
        private static readonly Regex SemVer = new Regex(@"^(0|[1-9][0-9]{0,5})\.(0|[1-9][0-9]{0,5})\.(0|[1-9][0-9]{0,5})$", RegexOptions.CultureInvariant);
        private static readonly Regex Hex64 = new Regex(@"^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant);

        public static Version ParseVersion(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            Match m = SemVer.Match(value);
            if (!m.Success) return null;
            try
            {
                Version v = new Version(Int32.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                    Int32.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
                    Int32.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture));
                if (v.Major > 65534 || v.Minor > 65534 || v.Build > 65534) return null;
                return v;
            }
            catch { return null; }
        }

        public static bool IsHexSha256(string value)
        {
            return !string.IsNullOrEmpty(value) && Hex64.IsMatch(value);
        }

        public static bool IsAllowedUri(Uri uri, bool feed)
        {
            if (uri == null || !uri.IsAbsoluteUri || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.IsNullOrEmpty(uri.UserInfo) || !uri.IsDefaultPort) return false;
            string host = (uri.Host ?? "").ToLowerInvariant();
            if (feed) return host == "github.com";
            return host == "github.com" || host.EndsWith(".githubusercontent.com", StringComparison.Ordinal);
        }

        public static void ValidateConfiguration(string feedUrl, string signerSha256)
        {
            Uri feed;
            if (!Uri.TryCreate(feedUrl ?? "", UriKind.Absolute, out feed) || !IsAllowedUri(feed, true))
                throw new InvalidOperationException("更新源必须是 GitHub 上的 HTTPS 地址。");
            if (!IsHexSha256(signerSha256 ?? ""))
                throw new InvalidOperationException("更新构建缺少有效的签名证书 SHA-256 指纹。");
        }

        public static UpdateManifest ParseAndValidate(byte[] utf8Json, string feedUrl)
        {
            ValidateConfiguration(feedUrl, new string('a', 64));
            if (utf8Json == null || utf8Json.Length == 0 || utf8Json.Length > MaxManifestBytes)
                throw new InvalidDataException("更新清单大小无效。");
            UpdateManifest m;
            try
            {
                string json = new UTF8Encoding(false, true).GetString(utf8Json);
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(UpdateManifest));
                using (MemoryStream ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                    m = ser.ReadObject(ms) as UpdateManifest;
            }
            catch (Exception ex) { throw new InvalidDataException("无法解析更新清单：" + ex.Message); }
            ValidateManifest(m, feedUrl);
            return m;
        }

        public static void ValidateManifest(UpdateManifest m, string feedUrl)
        {
            if (m == null) throw new InvalidDataException("更新清单为空。");
            if (m.Schema != SchemaVersion) throw new InvalidDataException("不支持的更新清单版本：" + m.Schema.ToString(CultureInfo.InvariantCulture));
            Version version = ParseVersion(m.Version);
            if (version == null) throw new InvalidDataException("更新版本号不是规范的 x.y.z。");
            if (!string.Equals(m.Tag, "v" + m.Version, StringComparison.Ordinal))
                throw new InvalidDataException("发行标签与版本号不一致。");
            if (!string.Equals(m.AssetName, "SoundRoute.exe", StringComparison.Ordinal))
                throw new InvalidDataException("更新资产名称必须是 SoundRoute.exe。");
            if (m.Size <= 0 || m.Size > MaxExecutableBytes) throw new InvalidDataException("更新包大小超出允许范围。");
            if (!IsHexSha256(m.Sha256)) throw new InvalidDataException("更新包缺少有效的 SHA-256。");
            if (m.Sha256 != m.Sha256.ToLowerInvariant()) throw new InvalidDataException("更新包 SHA-256 必须使用小写十六进制。");
            Uri feed;
            if (!Uri.TryCreate(feedUrl ?? "", UriKind.Absolute, out feed) || !IsAllowedUri(feed, true))
                throw new InvalidDataException("更新源地址不受信任。");
            Uri dl;
            if (!Uri.TryCreate(m.DownloadUrl ?? "", UriKind.Absolute, out dl) || !IsAllowedUri(dl, false))
                throw new InvalidDataException("下载地址必须是受信任的 GitHub HTTPS 地址。");
            if (!string.IsNullOrEmpty(dl.Query) || !string.IsNullOrEmpty(dl.Fragment)) throw new InvalidDataException("下载地址不能携带查询参数或片段。");
            if (!dl.AbsolutePath.EndsWith("/releases/download/" + m.Tag + "/" + m.AssetName, StringComparison.Ordinal))
                throw new InvalidDataException("下载地址不是该版本的发行资产。");
            DateTimeOffset published;
            if (string.IsNullOrEmpty(m.PublishedAt) || !DateTimeOffset.TryParse(m.PublishedAt, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out published))
                throw new InvalidDataException("更新时间无效。");
            if (published > DateTimeOffset.UtcNow.AddDays(2)) throw new InvalidDataException("更新时间异常地晚于当前时间。");
            if (m.Notes == null) m.Notes = "";
            if (m.Notes.Length > 12000) throw new InvalidDataException("更新说明过长。");
        }

        public static bool IsNewer(Version remote, Version current)
        {
            return remote != null && current != null && remote > current;
        }

        internal static bool FixedTimeEqualsAscii(string expected, string actual)
        {
            if (expected == null || actual == null) return false;
            byte[] a = Encoding.ASCII.GetBytes(expected.ToLowerInvariant());
            byte[] b = Encoding.ASCII.GetBytes(actual.ToLowerInvariant());
            if (a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }
    }

    /// <summary>HTTPS-only transport with bounded reads and no proxy authentication prompts.</summary>
    public sealed class HttpsUpdateTransport : IUpdateTransport
    {
        public byte[] GetBytes(Uri uri, long maxBytes, Action<int> progress)
        {
            if (uri == null || !uri.IsAbsoluteUri || uri.Scheme != Uri.UriSchemeHttps) throw new InvalidOperationException("仅允许 HTTPS 更新地址。");
            if (maxBytes <= 0) throw new ArgumentOutOfRangeException("maxBytes");
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(uri);
            request.Method = "GET";
            request.UserAgent = "SoundRoute-Updater/" + UpdateBuildInfo.ProductVersion;
            request.Accept = "application/json, application/octet-stream";
            request.AllowAutoRedirect = true;
            request.MaximumAutomaticRedirections = 5;
            request.Timeout = 15000;
            request.ReadWriteTimeout = 15000;
            request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            {
                int status = (int)response.StatusCode;
                if (status < 200 || status > 299) throw new WebException("更新服务器返回 HTTP " + status.ToString(CultureInfo.InvariantCulture));
                if (response.ContentLength > maxBytes) throw new InvalidDataException("服务器响应超过允许大小。");
                using (Stream input = response.GetResponseStream())
                using (MemoryStream output = new MemoryStream())
                {
                    if (input == null) throw new IOException("服务器没有返回内容。");
                    byte[] buffer = new byte[16384];
                    long total = 0;
                    int lastPercent = -1;
                    while (true)
                    {
                        int n = input.Read(buffer, 0, buffer.Length);
                        if (n <= 0) break;
                        total += n;
                        if (total > maxBytes) throw new InvalidDataException("服务器响应超过允许大小。");
                        output.Write(buffer, 0, n);
                        if (progress != null && response.ContentLength > 0)
                        {
                            int percent = (int)Math.Min(99, total * 100 / response.ContentLength);
                            if (percent != lastPercent) { lastPercent = percent; progress(percent); }
                        }
                    }
                    if (progress != null) progress(100);
                    return output.ToArray();
                }
            }
        }
    }

    /// <summary>
    /// HTTPS fetch, strict manifest checks, staged download and pinned Authenticode.
    /// No update is executable until both the digest and the signature pass.
    /// </summary>
    public sealed class UpdateClient
    {
        private readonly Version _current;
        private readonly string _feedUrl;
        private readonly string _pin;
        private readonly IUpdateTransport _transport;
        private readonly Func<string, string, UpdateSignatureResult> _verifier;

        public UpdateClient(string currentVersion, string feedUrl, string signerSha256, IUpdateTransport transport)
            : this(currentVersion, feedUrl, signerSha256, transport, null) { }

        public UpdateClient(string currentVersion, string feedUrl, string signerSha256, IUpdateTransport transport,
            Func<string, string, UpdateSignatureResult> verifier)
        {
            _current = UpdateRules.ParseVersion(currentVersion);
            if (_current == null) throw new ArgumentException("当前版本号无效。", "currentVersion");
            UpdateRules.ValidateConfiguration(feedUrl, signerSha256);
            if (transport == null) throw new ArgumentNullException("transport");
            _feedUrl = feedUrl;
            _pin = signerSha256.ToLowerInvariant();
            _transport = transport;
            _verifier = verifier ?? UpdateSignature.Verify;
        }

        public UpdateCheckResult CheckForUpdate()
        {
            try
            {
                byte[] bytes = _transport.GetBytes(new Uri(_feedUrl), UpdateRules.MaxManifestBytes, null);
                UpdateManifest m = UpdateRules.ParseAndValidate(bytes, _feedUrl);
                Version remote = UpdateRules.ParseVersion(m.Version);
                if (!UpdateRules.IsNewer(remote, _current))
                    return new UpdateCheckResult { Status = UpdateCheckStatus.UpToDate, Manifest = m, Message = "当前已是最新版本 v" + _current.ToString(3) + "。" };
                return new UpdateCheckResult { Status = UpdateCheckStatus.Available, Manifest = m, Message = "发现新版本 v" + m.Version + "。" };
            }
            catch (Exception ex)
            {
                return new UpdateCheckResult { Status = UpdateCheckStatus.Error, Message = ex.Message };
            }
        }

        public UpdatePackage DownloadAndStage(UpdateManifest manifest, string stagingRoot, Action<int> progress)
        {
            if (manifest == null) throw new ArgumentNullException("manifest");
            if (string.IsNullOrEmpty(stagingRoot)) stagingRoot = UpdatePaths.StagingRoot;
            UpdateRules.ValidateManifest(manifest, _feedUrl);
            // Never download a package older than or equal to the running version,
            // even if a caller supplies a previously cached manifest object.
            if (!UpdateRules.IsNewer(UpdateRules.ParseVersion(manifest.Version), _current))
                throw new InvalidDataException("拒绝安装不高于当前版本的更新包。");
            byte[] bytes = _transport.GetBytes(new Uri(manifest.DownloadUrl), manifest.Size + 1, progress);
            if (bytes == null || bytes.LongLength != manifest.Size)
                throw new InvalidDataException("更新包大小与清单不一致。");
            string actual = ComputeSha256(bytes);
            if (!UpdateRules.FixedTimeEqualsAscii(manifest.Sha256, actual))
                throw new InvalidDataException("更新包 SHA-256 与清单不一致。");
            string dir = Path.Combine(stagingRoot, manifest.Version);
            Directory.CreateDirectory(dir);
            string temp = Path.Combine(dir, "SoundRoute.download." + Guid.NewGuid().ToString("N") + ".tmp");
            string final = Path.Combine(dir, "SoundRoute.exe");
            try
            {
                using (FileStream fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
                UpdateSignatureResult sig = _verifier(temp, _pin);
                if (sig == null || !sig.Ok) throw new InvalidDataException("更新包签名校验失败：" + (sig != null ? sig.Message : "验证器没有返回结果"));
                if (File.Exists(final)) File.Delete(final);
                File.Move(temp, final);
                return new UpdatePackage { Manifest = manifest, FilePath = final, Sha256 = actual };
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }
        }

        public static string ComputeSha256(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(bytes);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }
    }

    /// <summary>
    /// Authenticode validation plus certificate pinning. The pin is compiled into the
    /// application by the release workflow from the PFX actually used for signing.
    /// </summary>
    public static class UpdateSignature
    {
        private static readonly Guid WINTRUST_ACTION_GENERIC_VERIFY_V2 = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
        private const uint CERT_E_UNTRUSTEDROOT = 0x800B0109;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_FILE_INFO
        {
            public uint cbStruct;
            [MarshalAs(UnmanagedType.LPWStr)] public string pcwszFilePath;
            public IntPtr hFile;
            public IntPtr pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINTRUST_DATA
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData;
            public IntPtr pSIPClientData;
            public uint dwUIChoice;
            public uint fdwRevocationChecks;
            public uint dwUnionChoice;
            public IntPtr pFile;
            public uint dwStateAction;
            public IntPtr hWVTStateData;
            public IntPtr pwszURLReference;
            public uint dwProvFlags;
            public uint dwUIContext;
            public IntPtr pSignatureSettings;
        }

        [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern uint WinVerifyTrust(IntPtr hwnd, ref Guid actionId, IntPtr data);

        public static string GetSignerSha256(string filePath)
        {
            X509Certificate2 cert2 = GetSignerCertificate(filePath);
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(cert2.RawData);
                StringBuilder sb = new StringBuilder(64);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        private static X509Certificate2 GetSignerCertificate(string filePath)
        {
            X509Certificate cert = X509Certificate.CreateFromSignedFile(filePath);
            X509Certificate2 cert2 = cert as X509Certificate2;
            return cert2 ?? new X509Certificate2(cert);
        }

        internal static bool IsSelfIssuedSigner(string filePath)
        {
            X509Certificate2 cert = GetSignerCertificate(filePath);
            byte[] issuer = cert.IssuerName.RawData;
            byte[] subject = cert.SubjectName.RawData;
            if (issuer == null || subject == null || issuer.Length != subject.Length) return false;
            int difference = 0;
            for (int i = 0; i < issuer.Length; i++) difference |= issuer[i] ^ subject[i];
            return difference == 0;
        }

        internal static bool IsAcceptableNativeChainResult(uint hr, bool selfIssuedSigner)
        {
            // A project certificate pinned by its DER SHA-256 is itself the trust anchor.
            // Windows still checks the Authenticode digest and timestamp; only the absence
            // of that self-issued anchor from the machine's trusted-root store is waived.
            // Every other chain error (bad digest, expired without timestamp, revoked,
            // explicitly distrusted, wrong EKU, ...) remains a hard failure.
            return hr == 0 || (hr == CERT_E_UNTRUSTEDROOT && selfIssuedSigner);
        }

        public static UpdateSignatureResult Verify(string filePath, string expectedSignerSha256)
        {
            return VerifyWithChainValidator(filePath, expectedSignerSha256, VerifyNativeChain);
        }

        public static UpdateSignatureResult VerifyWithChainValidator(string filePath, string expectedSignerSha256, Func<string, uint> chainValidator)
        {
            if (chainValidator == null) throw new ArgumentNullException("chainValidator");
            if (!UpdateRules.IsHexSha256(expectedSignerSha256))
                return new UpdateSignatureResult { Ok = false, Message = "未配置受信任的签名证书指纹。" };
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                return new UpdateSignatureResult { Ok = false, Message = "待验证的更新包不存在。" };
            string signer;
            try { signer = GetSignerSha256(filePath); }
            catch (CryptographicException) { return new UpdateSignatureResult { Ok = false, Message = "更新包没有有效的 Authenticode 签名。" }; }
            catch (Exception ex) { return new UpdateSignatureResult { Ok = false, Message = "无法读取数字签名：" + ex.Message }; }
            if (!UpdateRules.FixedTimeEqualsAscii(expectedSignerSha256, signer))
                return new UpdateSignatureResult { Ok = false, SignerSha256 = signer, Message = "签名证书指纹与受信任指纹不一致。" };
            uint hr = chainValidator(filePath);
            bool selfIssued = false;
            if (hr != 0)
            {
                try { selfIssued = IsSelfIssuedSigner(filePath); }
                catch (CryptographicException) { selfIssued = false; }
            }
            if (!IsAcceptableNativeChainResult(hr, selfIssued))
                return new UpdateSignatureResult { Ok = false, SignerSha256 = signer, Message = "Authenticode 签名或证书链无效（0x" + hr.ToString("X8", CultureInfo.InvariantCulture) + "）。" };
            if (hr != 0)
                return new UpdateSignatureResult { Ok = true, SignerSha256 = signer, Message = "签名有效且证书指纹匹配（项目固定自签名证书）。" };
            return new UpdateSignatureResult { Ok = true, SignerSha256 = signer, Message = "签名有效且证书指纹匹配。" };
        }

        private static uint VerifyNativeChain(string filePath)
        {
            WINTRUST_FILE_INFO fileInfo = new WINTRUST_FILE_INFO();
            fileInfo.cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO));
            fileInfo.pcwszFilePath = filePath;
            IntPtr pFile = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)));
            IntPtr pData = IntPtr.Zero;
            try
            {
                Marshal.StructureToPtr(fileInfo, pFile, false);
                WINTRUST_DATA data = new WINTRUST_DATA();
                data.cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA));
                data.dwUIChoice = 2; // WTD_UI_NONE
                data.fdwRevocationChecks = 0; // WTD_REVOKE_NONE (no blocking OCSP stall)
                data.dwUnionChoice = 1; // WTD_CHOICE_FILE
                data.pFile = pFile;
                data.dwStateAction = 1; // WTD_STATEACTION_VERIFY
                data.dwProvFlags = 0x00001000; // WTD_CACHE_ONLY_URL_RETRIEVAL
                pData = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_DATA)));
                Marshal.StructureToPtr(data, pData, false);
                Guid action = WINTRUST_ACTION_GENERIC_VERIFY_V2;
                uint result = WinVerifyTrust(IntPtr.Zero, ref action, pData);
                // Release the state data even when verification failed.
                data = (WINTRUST_DATA)Marshal.PtrToStructure(pData, typeof(WINTRUST_DATA));
                data.dwStateAction = 2; // WTD_STATEACTION_CLOSE
                Marshal.StructureToPtr(data, pData, false);
                WinVerifyTrust(IntPtr.Zero, ref action, pData);
                return result;
            }
            finally
            {
                if (pData != IntPtr.Zero) Marshal.FreeHGlobal(pData);
                Marshal.FreeHGlobal(pFile);
            }
        }
    }
}
