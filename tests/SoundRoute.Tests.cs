using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SoundRoute;

namespace SoundRoute.Tests
{
    internal static class TestProgram
    {
        private static int _passed;
        private static readonly List<string> Failed = new List<string>();
        private const string Feed = "https://github.com/example-owner/soundroute/releases/latest/download/update.json";
        private const string Pin = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

        private static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            Console.WriteLine("SoundRoute update and installer unit tests");
            Run("version parser accepts canonical semantic versions", TestVersionParser);
            Run("version ordering is numeric, not lexical", TestVersionOrdering);
            Run("download and feed URLs are restricted to GitHub HTTPS", TestUriPolicy);
            Run("manifest validation rejects malformed or untrusted input", TestManifestRules);
            Run("manifest JSON parsing accepts valid UTF-8 and rejects garbage", TestManifestParsing);
            Run("SHA-256 and fixed-time fingerprint comparison", TestDigest);
            Run("update check reports available, current, and error states", TestCheckForUpdate);
            Run("download stages only size/hash/signature-verified payloads", TestDownloadGate);
            Run("installed helper replaces atomically and retains a backup", TestInstallerAtomicReplace);
            Run("installed helper rejects missing, same, or invalid targets", TestInstallerRejectsBadInputs);
            Run("Authenticode chain and certificate pin are both enforced", TestAuthenticode);
            Run("untrusted-root exception is limited to self-issued pinned signers", TestSelfIssuedPolicy);
            Console.WriteLine();
            Console.WriteLine("Passed: " + _passed + " Failed: " + Failed.Count);
            if (Failed.Count == 0) return 0;
            foreach (string failure in Failed) Console.WriteLine("FAILED: " + failure);
            return 1;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("PASS  " + name);
            }
            catch (Exception ex)
            {
                Failed.Add(name + " :: " + ex.Message);
                Console.WriteLine("FAIL  " + name + " :: " + ex.Message);
                Console.WriteLine(ex.StackTrace);
            }
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new Exception(message + " (expected=" + expected + ", actual=" + actual + ")");
        }

        private static T Throws<T>(Action action, string message) where T : Exception
        {
            try { action(); }
            catch (T ex) { return ex; }
            throw new Exception(message);
        }

        private static void TestVersionParser()
        {
            string[] valid = { "0.0.0", "1.4.0", "1.10.3", "10.20.30", "65534.65534.65534" };
            foreach (string s in valid) Check(UpdateRules.ParseVersion(s) != null, "valid version rejected: " + s);
            string[] invalid = { null, "", "v1.4.0", "1.4", "1.4.0.0", "01.4.0", "1.04.0", "1.4.0-beta", "1.4.0+meta", "1.65535.0", " 1.4.0", "1..0", "-1.0.0" };
            foreach (string s in invalid) Check(UpdateRules.ParseVersion(s) == null, "invalid version accepted: " + (s ?? "<null>"));
            Equal(new Version(1, 10, 3), UpdateRules.ParseVersion("1.10.3"), "parsed version");
        }

        private static void TestVersionOrdering()
        {
            Check(UpdateRules.IsNewer(new Version(1, 10, 0), new Version(1, 9, 99)), "minor update should be newer");
            Check(UpdateRules.IsNewer(new Version(2, 0, 0), new Version(1, 99, 99)), "major update should be newer");
            Check(!UpdateRules.IsNewer(new Version(1, 4, 0), new Version(1, 4, 0)), "equal is not newer");
            Check(!UpdateRules.IsNewer(new Version(1, 3, 9), new Version(1, 4, 0)), "downgrade is not newer");
            Check(!UpdateRules.IsNewer(null, new Version(1, 4, 0)), "null remote");
            Check(!UpdateRules.IsNewer(new Version(1, 4, 1), null), "null current");
        }

        private static void TestUriPolicy()
        {
            Check(UpdateRules.IsAllowedUri(new Uri(Feed), true), "canonical GitHub feed should be accepted");
            Check(UpdateRules.IsAllowedUri(new Uri("https://github.com/example/repo/releases/download/v1.5.0/SoundRoute.exe"), false), "GitHub download should be accepted");
            Check(UpdateRules.IsAllowedUri(new Uri("https://objects.githubusercontent.com/github-production-release-asset/1/2?x=1"), false), "GitHub release CDN should be accepted for asset redirects");
            string[] deniedFeed = { "http://github.com/a/b", "https://raw.githubusercontent.com/a/b/main/update.json", "https://github.com.evil.example/a", "https://user@github.com/a/b", "https://github.com:444/a", "file:///C:/update.json" };
            foreach (string url in deniedFeed) Check(!UpdateRules.IsAllowedUri(new Uri(url), true), "untrusted feed accepted: " + url);
            string[] deniedDownload = { "http://github.com/a/b/releases/download/v1.5.0/SoundRoute.exe", "https://github.com.evil.example/a", "https://evilgithubusercontent.com/x", "https://raw.githubusercontent.com.evil.example/x", "ftp://github.com/x" };
            foreach (string url in deniedDownload) Check(!UpdateRules.IsAllowedUri(new Uri(url), false), "untrusted download accepted: " + url);
            Check(!UpdateRules.IsAllowedUri(null, true), "null URI");
            UpdateRules.ValidateConfiguration(Feed, Pin);
            Throws<InvalidOperationException>(delegate { UpdateRules.ValidateConfiguration("http://github.com/a", Pin); }, "HTTP config must fail");
            Throws<InvalidOperationException>(delegate { UpdateRules.ValidateConfiguration(Feed, "abc"); }, "short fingerprint must fail");
        }

        private static UpdateManifest GoodManifest(string version)
        {
            return new UpdateManifest
            {
                Schema = 1,
                Version = version,
                Tag = "v" + version,
                AssetName = "SoundRoute.exe",
                DownloadUrl = "https://github.com/example-owner/soundroute/releases/download/v" + version + "/SoundRoute.exe",
                Size = 128,
                Sha256 = new string('a', 64),
                PublishedAt = DateTime.UtcNow.AddHours(-1).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                Notes = "Signed release notes"
            };
        }

        private static void ExpectInvalid(Action<UpdateManifest> mutate, string label)
        {
            UpdateManifest m = GoodManifest("1.5.0");
            mutate(m);
            Throws<InvalidDataException>(delegate { UpdateRules.ValidateManifest(m, Feed); }, "manifest should be rejected: " + label);
        }

        private static void TestManifestRules()
        {
            UpdateRules.ValidateManifest(GoodManifest("1.5.0"), Feed);
            UpdateManifest normalized = GoodManifest("1.5.0"); normalized.Notes = null;
            UpdateRules.ValidateManifest(normalized, Feed);
            Equal("", normalized.Notes, "null notes normalized");
            ExpectInvalid(delegate(UpdateManifest m) { m.Schema = 2; }, "schema");
            ExpectInvalid(delegate(UpdateManifest m) { m.Version = "1.5"; }, "version");
            ExpectInvalid(delegate(UpdateManifest m) { m.Tag = "1.5.0"; }, "tag");
            ExpectInvalid(delegate(UpdateManifest m) { m.AssetName = "Other.exe"; }, "asset name");
            ExpectInvalid(delegate(UpdateManifest m) { m.Size = 0; }, "zero size");
            ExpectInvalid(delegate(UpdateManifest m) { m.Size = UpdateRules.MaxExecutableBytes + 1; }, "oversized");
            ExpectInvalid(delegate(UpdateManifest m) { m.Sha256 = new string('A', 64); }, "uppercase hash");
            ExpectInvalid(delegate(UpdateManifest m) { m.Sha256 = "xyz"; }, "bad hash");
            ExpectInvalid(delegate(UpdateManifest m) { m.DownloadUrl = "http://github.com/example-owner/soundroute/releases/download/v1.5.0/SoundRoute.exe"; }, "HTTP asset");
            ExpectInvalid(delegate(UpdateManifest m) { m.DownloadUrl = "https://github.com.evil.example/example-owner/soundroute/releases/download/v1.5.0/SoundRoute.exe"; }, "evil host");
            ExpectInvalid(delegate(UpdateManifest m) { m.DownloadUrl = m.DownloadUrl + "?token=abc"; }, "query");
            ExpectInvalid(delegate(UpdateManifest m) { m.DownloadUrl = m.DownloadUrl + "#fragment"; }, "fragment");
            ExpectInvalid(delegate(UpdateManifest m) { m.DownloadUrl = "https://github.com/example-owner/soundroute/releases/download/v1.4.9/SoundRoute.exe"; }, "wrong tag path");
            ExpectInvalid(delegate(UpdateManifest m) { m.DownloadUrl = "https://github.com/example-owner/soundroute/releases/download/v1.5.0/Other.exe"; }, "wrong asset path");
            ExpectInvalid(delegate(UpdateManifest m) { m.PublishedAt = DateTime.UtcNow.AddDays(4).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture); }, "far-future timestamp");
            ExpectInvalid(delegate(UpdateManifest m) { m.PublishedAt = "not a date"; }, "bad timestamp");
            ExpectInvalid(delegate(UpdateManifest m) { m.Notes = new string('x', 12001); }, "excessive notes");
        }

        private static string JsonFor(UpdateManifest m)
        {
            return "{\"schema\":" + m.Schema + ",\"version\":\"" + m.Version + "\",\"tag\":\"" + m.Tag +
                "\",\"assetName\":\"" + m.AssetName + "\",\"downloadUrl\":\"" + m.DownloadUrl + "\",\"size\":" + m.Size +
                ",\"sha256\":\"" + m.Sha256 + "\",\"publishedAt\":\"" + m.PublishedAt + "\",\"notes\":\"" + m.Notes + "\"}";
        }

        private static void TestManifestParsing()
        {
            UpdateManifest m = GoodManifest("1.5.0");
            string json = JsonFor(m);
            UpdateManifest parsed = UpdateRules.ParseAndValidate(new UTF8Encoding(false).GetBytes(json), Feed);
            Equal("1.5.0", parsed.Version, "parsed version");
            Equal(m.DownloadUrl, parsed.DownloadUrl, "parsed URL");
            ExpectInvalid(delegate(UpdateManifest x) { x.Version = "01.5.0"; }, "leading zero");
            Throws<InvalidDataException>(delegate { UpdateRules.ParseAndValidate(Encoding.UTF8.GetBytes("not json"), Feed); }, "garbage JSON");
            Throws<InvalidDataException>(delegate { UpdateRules.ParseAndValidate(null, Feed); }, "null bytes");
            Throws<InvalidDataException>(delegate { UpdateRules.ParseAndValidate(new byte[UpdateRules.MaxManifestBytes + 1], Feed); }, "oversized JSON");
            string tampered = json.Replace("\"tag\":\"v1.5.0\"", "\"tag\":\"v1.4.9\"");
            Throws<InvalidDataException>(delegate { UpdateRules.ParseAndValidate(Encoding.UTF8.GetBytes(tampered), Feed); }, "tampered manifest field");
        }

        private static void TestDigest()
        {
            Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", UpdateClient.ComputeSha256(Encoding.ASCII.GetBytes("abc")), "known SHA-256 vector");
            Equal("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", UpdateClient.ComputeSha256(new byte[0]), "empty SHA-256 vector");
        }

        private sealed class FakeTransport : IUpdateTransport
        {
            public readonly List<Uri> Requests = new List<Uri>();
            public readonly List<long> MaxBytes = new List<long>();
            public Func<Uri, long, Action<int>, byte[]> Handler;

            public byte[] GetBytes(Uri uri, long maxBytes, Action<int> progress)
            {
                Requests.Add(uri);
                MaxBytes.Add(maxBytes);
                if (Handler == null) throw new IOException("offline");
                return Handler(uri, maxBytes, progress);
            }
        }

        private static void TestCheckForUpdate()
        {
            UpdateManifest m = GoodManifest("1.5.0");
            byte[] feed = new UTF8Encoding(false).GetBytes(JsonFor(m));
            FakeTransport transport = new FakeTransport();
            transport.Handler = delegate(Uri uri, long max, Action<int> progress) { return feed; };
            UpdateClient client = new UpdateClient("1.4.0", Feed, Pin, transport, delegate(string path, string expected) { return new UpdateSignatureResult { Ok = true }; });
            UpdateCheckResult result = client.CheckForUpdate();
            Equal(UpdateCheckStatus.Available, result.Status, "newer update status");
            Check(result.Available, "result should expose available flag");
            Equal("1.5.0", result.Manifest.Version, "remote version");
            Equal(new Uri(Feed), transport.Requests[0], "feed request URI");
            Equal((long)UpdateRules.MaxManifestBytes, transport.MaxBytes[0], "manifest read bound");
            UpdateClient current = new UpdateClient("1.5.0", Feed, Pin, transport, null);
            Equal(UpdateCheckStatus.UpToDate, current.CheckForUpdate().Status, "same version");
            UpdateClient newer = new UpdateClient("1.6.0", Feed, Pin, transport, null);
            Equal(UpdateCheckStatus.UpToDate, newer.CheckForUpdate().Status, "older feed must not downgrade");
            transport.Handler = delegate(Uri uri, long max, Action<int> progress) { throw new IOException("offline test"); };
            UpdateCheckResult fail = client.CheckForUpdate();
            Equal(UpdateCheckStatus.Error, fail.Status, "network failure status");
            Check(fail.Message.Contains("offline test"), "network error should be surfaced");
            transport.Handler = delegate(Uri uri, long max, Action<int> progress) { return Encoding.UTF8.GetBytes("{}"); };
            Equal(UpdateCheckStatus.Error, client.CheckForUpdate().Status, "invalid feed status");
            Throws<ArgumentException>(delegate { new UpdateClient("1.4", Feed, Pin, transport); }, "bad client version");
            Throws<InvalidOperationException>(delegate { new UpdateClient("1.4.0", "http://github.com/x", Pin, transport); }, "bad client feed");
        }

        private static void Cleanup(string dir)
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }

        private static string NewWorkDir()
        {
            // Keep test files beside the test executable. Some managed desktop
            // security policies deny unsigned test binaries access to TEMP.
            string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-work", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return root;
        }

        private static void TestDownloadGate()
        {
            string root = NewWorkDir();
            try
            {
                byte[] payload = Encoding.UTF8.GetBytes("verified update payload for unit tests");
                UpdateManifest m = GoodManifest("1.5.0");
                m.Size = payload.Length;
                m.Sha256 = UpdateClient.ComputeSha256(payload);
                FakeTransport transport = new FakeTransport();
                int verifierCalls = 0;
                UpdateClient client = new UpdateClient("1.4.0", Feed, Pin, transport, delegate(string file, string expectedPin)
                {
                    verifierCalls++;
                    Equal(Pin, expectedPin, "pinned fingerprint passed to verifier");
                    using (FileStream fs = File.OpenRead(file))
                    {
                        byte[] staged = new byte[fs.Length];
                        int read = fs.Read(staged, 0, staged.Length);
                        Equal(payload.Length, read, "verifier sees full staged bytes");
                        Equal(m.Sha256, UpdateClient.ComputeSha256(staged), "verifier sees hash-verified bytes");
                    }
                    return new UpdateSignatureResult { Ok = true, SignerSha256 = expectedPin, Message = "ok" };
                });
                transport.Handler = delegate(Uri uri, long max, Action<int> progress)
                {
                    Equal(m.Size + 1, max, "transport bound must detect oversized responses");
                    if (progress != null) { progress(35); progress(100); }
                    return payload;
                };
                List<int> progressSeen = new List<int>();
                UpdatePackage package = client.DownloadAndStage(m, root, delegate(int p) { progressSeen.Add(p); });
                Equal(1, verifierCalls, "verifier call count");
                Equal(m.Sha256, package.Sha256, "package hash");
                Equal(new Uri(m.DownloadUrl), transport.Requests[0], "download URI");
                Check(File.Exists(package.FilePath), "staged executable exists");
                Equal(payload.Length, (int)new FileInfo(package.FilePath).Length, "staged size");
                Equal(Convert.ToBase64String(payload), Convert.ToBase64String(File.ReadAllBytes(package.FilePath)), "staged content");
                Equal("35,100", string.Join(",", progressSeen.ConvertAll(delegate(int x) { return x.ToString(CultureInfo.InvariantCulture); }).ToArray()), "progress forwarded");
                Equal(0, Directory.GetFiles(Path.GetDirectoryName(package.FilePath), "*.tmp").Length, "temporary download cleaned");

                verifierCalls = 0;
                UpdatePackage again = client.DownloadAndStage(m, root, null);
                Equal(1, verifierCalls, "existing verified package may be atomically replaced");
                Check(File.Exists(again.FilePath), "replacement package exists");

                m.Size = payload.Length + 1; // now transport bound is size+1; return short payload
                Throws<InvalidDataException>(delegate { client.DownloadAndStage(m, root, null); }, "short payload");
                Equal(1, verifierCalls, "size mismatch must not invoke verifier");
                m.Size = payload.Length;
                m.Sha256 = new string('b', 64);
                InvalidDataException hashError = Throws<InvalidDataException>(delegate { client.DownloadAndStage(m, root, null); }, "digest mismatch");
                Check(hashError.Message.Contains("SHA-256"), "digest mismatch message");
                Equal(1, verifierCalls, "hash mismatch must not invoke verifier");
                m.Sha256 = UpdateClient.ComputeSha256(payload);
                UpdateClient rejectSignature = new UpdateClient("1.4.0", Feed, Pin, transport, delegate(string path, string expected) { verifierCalls++; return new UpdateSignatureResult { Ok = false, Message = "test rejection" }; });
                InvalidDataException sigError = Throws<InvalidDataException>(delegate { rejectSignature.DownloadAndStage(m, root, null); }, "bad signature");
                Check(sigError.Message.Contains("test rejection"), "signature error surfaced");
                Equal(2, verifierCalls, "verifier invoked for bad signature");
                Equal(0, Directory.GetFiles(Path.Combine(root, "1.5.0"), "*.tmp").Length, "failed signature leaves no temp files");
                UpdateManifest older = GoodManifest("1.4.0"); older.Size = payload.Length; older.Sha256 = m.Sha256;
                int beforeRequests = transport.Requests.Count;
                Throws<InvalidDataException>(delegate { client.DownloadAndStage(older, root, null); }, "downgrade package rejected");
                Equal(beforeRequests, transport.Requests.Count, "downgrade rejected before network");
                Throws<ArgumentNullException>(delegate { client.DownloadAndStage(null, root, null); }, "null manifest");
                UpdateManifest bad = GoodManifest("1.5.0"); bad.AssetName = "evil.exe"; bad.Size = payload.Length; bad.Sha256 = m.Sha256;
                Throws<InvalidDataException>(delegate { client.DownloadAndStage(bad, root, null); }, "invalid manifest rejected before download");
                Equal(beforeRequests, transport.Requests.Count, "invalid manifest never downloads");
            }
            finally { Cleanup(root); }
        }

        private static void TestInstallerAtomicReplace()
        {
            string root = NewWorkDir();
            try
            {
                string target = Path.Combine(root, "SoundRoute.exe");
                string source = Path.Combine(root, "staged.exe");
                File.WriteAllText(target, "old-version");
                File.WriteAllText(source, "new-version");
                string backup, error;
                Check(UpdateInstaller.ApplyStagedFile(source, target, out backup, out error), "first apply failed: " + error);
                Equal(target + ".update-backup", backup, "backup path");
                Equal("new-version", File.ReadAllText(target), "target updated");
                Equal("old-version", File.ReadAllText(backup), "backup retained");
                Check(!File.Exists(target + ".update-new"), "temp sibling cleaned");
                File.WriteAllText(source, "newer-version");
                Check(UpdateInstaller.ApplyStagedFile(source, target, out backup, out error), "second apply failed: " + error);
                Equal("newer-version", File.ReadAllText(target), "target updated again");
                Equal("new-version", File.ReadAllText(backup), "backup rotated to previous version");
                string args = UpdateInstaller.BuildApplyArguments(@"C:\Apps\Sound Route\SoundRoute.exe", 4321, true);
                Check(args.Contains("--apply-update") && args.Contains("--parent 4321") && args.Contains("--target \"C:\\Apps\\Sound Route\\SoundRoute.exe\"") && args.Contains("--minimized"), "helper arguments");
                Check(!UpdateInstaller.BuildApplyArguments(target, 1, false).Contains("--minimized"), "foreground restart");
            }
            finally { Cleanup(root); }
        }

        private static void TestInstallerRejectsBadInputs()
        {
            string root = NewWorkDir();
            try
            {
                string target = Path.Combine(root, "SoundRoute.exe");
                string missing = Path.Combine(root, "missing.exe");
                string source = Path.Combine(root, "staged.exe");
                File.WriteAllText(target, "original");
                File.WriteAllText(source, "replacement");
                string backup, error;
                Check(!UpdateInstaller.ApplyStagedFile(missing, target, out backup, out error), "missing source accepted");
                Check(!UpdateInstaller.ApplyStagedFile(source, missing, out backup, out error), "missing target accepted");
                Check(!UpdateInstaller.ApplyStagedFile(target, target, out backup, out error), "same file accepted");
                Equal("original", File.ReadAllText(target), "failed applies preserve target");
                Equal(1, Directory.GetFiles(root, "SoundRoute.exe*").Length, "failed applies leave no backup/temp");
                int code;
                Check(!UpdateInstaller.TryApplyMode(new string[] { "status" }, out code), "normal command should not enter helper mode");
                Equal(0, code, "normal command exit code untouched");
                Check(UpdateInstaller.TryApplyMode(new string[] { "--apply-update", "--target", Path.Combine(root, "wrong.exe") }, out code), "invalid helper target should be handled and refused");
                Equal(8, code, "invalid target refusal code");
                Check(UpdateInstaller.TryApplyMode(new string[] { "--apply-update", "--target", Path.Combine(root, "absent", "SoundRoute.exe") }, out code), "missing helper target should be handled and refused");
                Equal(8, code, "missing target refusal code");
                Throws<ArgumentException>(delegate { UpdateInstaller.BuildApplyArguments("", 1, false); }, "empty target argument");
            }
            finally { Cleanup(root); }
        }

        private static void TestAuthenticode()
        {
            // notepad.exe on Windows 11 is catalog-signed only; CreateFromSignedFile
            // needs an embedded Authenticode signature, like the compiler binary.
            string signedExe = Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location), "csc.exe");
            Check(File.Exists(signedExe), "embedded-signed compiler executable not found for smoke test");
            string signer = UpdateSignature.GetSignerSha256(signedExe);
            Check(UpdateRules.IsHexSha256(signer), "signer fingerprint should be 64 hex chars");
            UpdateSignatureResult good = UpdateSignature.Verify(signedExe, signer);
            Check(good.Ok, "trusted Authenticode executable should verify: " + good.Message);
            Equal(signer, good.SignerSha256, "verified signer fingerprint");
            UpdateSignatureResult wrongPin = UpdateSignature.Verify(signedExe, new string('0', 64));
            Check(!wrongPin.Ok && wrongPin.Message.Contains("不一致"), "wrong pin must be rejected before chain check");
            string unsigned = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "unsigned-" + Guid.NewGuid().ToString("N") + ".exe");
            try
            {
                File.WriteAllBytes(unsigned, new byte[] { 0x4D, 0x5A, 0, 0, 1, 2, 3 });
                UpdateSignatureResult bad = UpdateSignature.Verify(unsigned, signer);
                Check(!bad.Ok, "unsigned payload must be rejected");
            }
            finally { try { File.Delete(unsigned); } catch { } }
            UpdateSignatureResult chainRejected = UpdateSignature.VerifyWithChainValidator(signedExe, signer, delegate(string path) { return 0x800B0109; });
            Check(!chainRejected.Ok && chainRejected.Message.Contains("0x800B0109"), "native chain rejection must fail closed: " + chainRejected.Message);
            Throws<ArgumentNullException>(delegate { UpdateSignature.VerifyWithChainValidator(signedExe, signer, null); }, "null chain validator");
            UpdateSignatureResult badPinFormat = UpdateSignature.Verify(signedExe, "not-a-pin");
            Check(!badPinFormat.Ok, "missing pin must fail closed");
        }

        private static void TestSelfIssuedPolicy()
        {
            // csc.exe is Authenticode-signed by Microsoft, so its issuer is not its subject.
            string trustedButNotSelfIssued = Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location), "csc.exe");
            Check(!UpdateSignature.IsSelfIssuedSigner(trustedButNotSelfIssued), "Microsoft-issued signer must not be classified as self-issued");
            Check(UpdateSignature.IsAcceptableNativeChainResult(0, false), "fully trusted third-party signer should pass the native chain policy");
            Check(UpdateSignature.IsAcceptableNativeChainResult(0, true), "trusted project signer should pass the native chain policy");
            Check(UpdateSignature.IsAcceptableNativeChainResult(0x800B0109, true), "only untrusted-root for a pinned self-issued signer should be allowed");
            Check(!UpdateSignature.IsAcceptableNativeChainResult(0x800B0109, false), "untrusted-root must reject a non-self-issued certificate even with a matching pin");
            uint[] hardFailures = { 0x80096010, 0x800B0101, 0x800B010A, 0x800B010C, 0x800B0111, 0x800B0110, 0x80092010, 0x800B0001, 0x80070057 };
            foreach (uint hr in hardFailures)
            {
                Check(!UpdateSignature.IsAcceptableNativeChainResult(hr, true), "hard chain failure was accepted: 0x" + hr.ToString("X8"));
                Check(!UpdateSignature.IsAcceptableNativeChainResult(hr, false), "hard chain failure was accepted for third-party signer: 0x" + hr.ToString("X8"));
            }
        }
    }
}
