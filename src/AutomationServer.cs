using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace SoundRoute
{
    [DataContract]
    public sealed class CommandRequest
    {
        [DataMember(Name = "command")] public string Command { get; set; }
        [DataMember(Name = "args")] public string[] Args { get; set; }
        [DataMember(Name = "json")] public bool Json { get; set; }
    }

    [DataContract]
    public sealed class CommandReply
    {
        [DataMember(Name = "ok")] public bool Ok { get; set; }
        [DataMember(Name = "code")] public int Code { get; set; }
        [DataMember(Name = "message")] public string Message { get; set; }
        [DataMember(Name = "data")] public string DataJson { get; set; }
        // Display is CLI text or, for --json, the complete JSON envelope. The pipe
        // itself always carries JSON via DataContractJsonSerializer.
        [DataMember(Name = "display")] public string Display { get; set; }
    }

    public static class CommandLine
    {
        public const string PipeName = "SoundRoute.Automation.v1";

        public static bool IsCommandMode(string[] args, out CommandRequest request, out string error)
        {
            request = new CommandRequest { Command = "", Args = new string[0], Json = false };
            error = "";
            if (args == null || args.Length == 0) return false;
            // Preserve the original special launch used by the auto-run entry.
            if (args.Length == 1 && string.Equals(args[0], "--minimized", StringComparison.OrdinalIgnoreCase)) return false;
            List<string> position = new List<string>();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i] ?? "";
                if (string.Equals(a, "--json", StringComparison.OrdinalIgnoreCase)) { request.Json = true; continue; }
                if (string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(a, "--help", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "-h", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "/?", StringComparison.OrdinalIgnoreCase))
                { request.Command = "help"; request.Args = new string[0]; return true; }
                if (string.Equals(a, "--version", StringComparison.OrdinalIgnoreCase)) { request.Command = "version"; request.Args = new string[0]; return true; }
                if (a.StartsWith("--", StringComparison.Ordinal)) { error = "未知选项：" + a; request.Command = ""; return true; }
                position.Add(a);
            }
            if (position.Count == 0) { request.Command = "help"; return true; }
            request.Command = position[0].ToLowerInvariant();
            position.RemoveAt(0);
            request.Args = position.ToArray();
            return true;
        }

        public static string HelpText()
        {
            return "声路 SoundRoute 命令行（与正在运行的实例通信，不创建第二个进程）\r\n" +
                "\r\n" +
                "用法：SoundRoute.exe <命令> [参数] [--json]\r\n" +
                "\r\n" +
                "  list | devices          列出播放设备、角色与当前输出\r\n" +
                "  status                  当前输出、音量、角色和通信策略\r\n" +
                "  scenes                  列出场景预设及可用性\r\n" +
                "  switch <设备|speaker|headphone>  切换输出（名称、ID、外放/耳机别名）\r\n" +
                "  favorite <名称|ID>      切换到已收藏的常用输出\r\n" +
                "  scene <名称|ID>         应用场景（输出、音量、静音、通信策略）\r\n" +
                "  volume <0-100|+N|-N|up|down>  设置/增减当前输出音量\r\n" +
                "  mute [on|off|toggle]    设置或切换当前输出静音\r\n" +
                "  policy <follow|keep>    通信输出是否跟随播放输出\r\n" +
                "  update [status|check|download]  查询更新状态；手动检查或下载已签名更新\r\n" +
                "  help                    显示本帮助\r\n" +
                "\r\n" +
                "--json 只输出一个 JSON 对象：{ok, code, message, data}。\r\n" +
                "需要声路已在运行；命令等待切换和确认完成，失败或超时返回非零退出码。\r\n" +
                "更新只会在设置中心明确确认后安装；命令行不会静默重启程序。\r\n";
        }

        public static string JsonEnvelope(bool ok, int code, string message, string dataJson)
        {
            return "{\"ok\":" + (ok ? "true" : "false") + ",\"code\":" + code + ",\"message\":\"" + JsonEscape(message ?? "") + "\",\"data\":" + (string.IsNullOrEmpty(dataJson) ? "null" : dataJson) + "}";
        }

        public static string JsonEscape(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder(s.Length + 16);
            foreach (char c in s)
            {
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\t') sb.Append("\\t");
                else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.ToString();
        }

        public static int SendToRunningInstance(CommandRequest request, out string output, out string error)
        {
            output = ""; error = "";
            if (request.Command == "help")
            {
                output = request.Json ? JsonEnvelope(true, 0, "声路命令行帮助", "{\"usage\":\"" + JsonEscape(HelpText()) + "\"}") : HelpText();
                return 0;
            }
            if (request.Command == "version")
            {
                string v;
                try { v = typeof(CommandLine).Assembly.GetName().Version.ToString(3); } catch { v = "1.4.0"; }
                output = request.Json ? "{\"ok\":true,\"code\":0,\"message\":\"\",\"data\":{\"version\":\"" + v + "\"}}" : "SoundRoute " + v;
                return 0;
            }
            if (string.IsNullOrEmpty(request.Command)) { error = "命令行参数无效，请使用 --help 查看用法。"; return 2; }
            string last = "";
            for (int attempt = 0; attempt < 16; attempt++)
            {
                NamedPipeClientStream pipe = null;
                try
                {
                    pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut);
                    pipe.Connect(350);
                    byte[] payload;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(CommandRequest));
                        ser.WriteObject(ms, request);
                        payload = ms.ToArray();
                    }
                    pipe.Write(payload, 0, payload.Length);
                    pipe.WriteByte((byte)'\n');
                    pipe.Flush();
                    using (StreamReader reader = new StreamReader(pipe, new UTF8Encoding(false), false, 4096, true))
                    {
                        string line = reader.ReadLine();
                        if (string.IsNullOrEmpty(line)) { error = "声路命令服务返回了空响应。"; return 4; }
                        CommandReply reply;
                        using (MemoryStream ms = new MemoryStream(Encoding.UTF8.GetBytes(line)))
                        {
                            DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(CommandReply));
                            reply = ser.ReadObject(ms) as CommandReply;
                        }
                        if (reply == null) { error = "无法解析声路命令服务的响应。"; return 4; }
                        output = reply.Display ?? "";
                        if (!reply.Ok) error = reply.Message ?? "";
                        return reply.Code;
                    }
                }
                catch (TimeoutException) { last = "管道连接超时"; }
                catch (FileNotFoundException) { last = "未找到管道"; }
                catch (IOException ex) { last = ex.Message; }
                catch (Exception ex) { last = ex.Message; break; }
                finally { if (pipe != null) { try { pipe.Dispose(); } catch { } } }
                Thread.Sleep(90);
            }
            error = "无法连接到正在运行的声路实例（" + last + "）。请先启动 SoundRoute.exe。";
            return 2;
        }
    }

    internal sealed class AutomationServer : IDisposable
    {
        private readonly MainForm _owner;
        private readonly Thread _thread;
        private readonly ManualResetEvent _stop = new ManualResetEvent(false);
        private volatile bool _disposed;

        public AutomationServer(MainForm owner)
        {
            _owner = owner;
            _thread = new Thread(Loop);
            _thread.IsBackground = true;
            _thread.Name = "SoundRoute.AutomationPipe";
            _thread.Start();
        }

        private void Loop()
        {
            AppLog.Info("命令", "本地命令通道已启动：" + CommandLine.PipeName);
            while (!_disposed)
            {
                NamedPipeServerStream server = null;
                try
                {
                    server = new NamedPipeServerStream(CommandLine.PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    IAsyncResult waiting = server.BeginWaitForConnection(null, null);
                    int signalled = WaitHandle.WaitAny(new WaitHandle[] { waiting.AsyncWaitHandle, _stop });
                    if (signalled == 1) { server.Dispose(); return; }
                    server.EndWaitForConnection(waiting);
                    CommandRequest request;
                    using (StreamReader reader = new StreamReader(server, new UTF8Encoding(false), false, 4096, true))
                    {
                        string line = reader.ReadLine();
                        if (string.IsNullOrEmpty(line)) continue;
                        using (MemoryStream ms = new MemoryStream(Encoding.UTF8.GetBytes(line)))
                        {
                            DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(CommandRequest));
                            request = ser.ReadObject(ms) as CommandRequest;
                        }
                    }
                    CommandReply reply = Dispatch(request);
                    if (reply == null) reply = MakeReply(request, false, 4, "没有收到命令结果。", null);
                    byte[] data;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(CommandReply));
                        ser.WriteObject(ms, reply);
                        data = ms.ToArray();
                    }
                    server.Write(data, 0, data.Length);
                    server.Flush();
                    try { server.WaitForPipeDrain(); } catch { }
                }
                catch (Exception ex)
                {
                    if (!_disposed) AppLog.Warn("命令", "本地命令处理异常：" + AppLog.Describe(ex));
                }
                finally { if (server != null) { try { server.Dispose(); } catch { } } }
            }
        }

        private CommandReply Dispatch(CommandRequest request)
        {
            if (request == null) return null;
            AutoResetEvent done = new AutoResetEvent(false);
            CommandReply reply = null;
            try
            {
                if (_owner.IsDisposed || !_owner.IsHandleCreated) return MakeReply(request, false, 4, "声路窗口尚未就绪。", null);
                _owner.BeginInvoke(new MethodInvoker(delegate
                {
                    try
                    {
                        _owner.DispatchAutomation(request, delegate(CommandReply result)
                        {
                            reply = result;
                            try { done.Set(); } catch { }
                        });
                    }
                    catch (Exception ex)
                    {
                        reply = MakeReply(request, false, 4, "执行命令时异常：" + ex.Message, null);
                        try { done.Set(); } catch { }
                    }
                }));
            }
            catch (Exception ex) { return MakeReply(request, false, 4, "无法把命令送到界面线程：" + ex.Message, null); }
            if (!done.WaitOne(15000))
            {
                AppLog.Warn("命令", "命令等待超时：" + request.Command);
                return MakeReply(request, false, 4, "等待声路执行命令超时（15 秒）。", null);
            }
            return reply;
        }

        internal static CommandReply MakeReply(CommandRequest request, bool ok, int code, string message, string dataJson, string plainDisplay = null)
        {
            CommandReply r = new CommandReply();
            r.Ok = ok; r.Code = code; r.Message = message ?? ""; r.DataJson = dataJson;
            if (request != null && request.Json) r.Display = CommandLine.JsonEnvelope(ok, code, r.Message, dataJson);
            else r.Display = plainDisplay ?? (string.IsNullOrEmpty(message) ? (dataJson ?? "") : message);
            return r;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _stop.Set(); } catch { }
        }
    }
}
