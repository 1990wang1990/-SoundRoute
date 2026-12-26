using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyVersion("1.3.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.3.0.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("1.3.0")]

namespace SoundRoute
{
    internal static class Program
    {
        private const string MutexName = @"Local\SoundRoute.SingleInstance.v1";
        private const string ShowEventName = @"Local\SoundRoute.Show.v1";

        [STAThread]
        private static void Main(string[] args)
        {
            AppLog.Initialize();
            CommandRequest cliRequest;
            string cliParseError;
            if (CommandLine.IsCommandMode(args, out cliRequest, out cliParseError))
            {
                int cliCode = 2;
                string cliOutput = "";
                string cliError = cliParseError ?? "";
                if (string.IsNullOrEmpty(cliError)) cliCode = CommandLine.SendToRunningInstance(cliRequest, out cliOutput, out cliError);
                // A Winexe process often has no console when its output is redirected.
                // Write UTF-8 directly so JSON and Chinese text remain well-formed in pipes.
                if (!string.IsNullOrEmpty(cliOutput))
                {
                    using (System.IO.Stream stdout = Console.OpenStandardOutput())
                    using (System.IO.StreamWriter writer = new System.IO.StreamWriter(stdout, new UTF8Encoding(false)))
                    {
                        writer.WriteLine(cliOutput);
                        writer.Flush();
                    }
                }
                else if (!string.IsNullOrEmpty(cliError))
                {
                    // In --json mode, failures are still the command's one stdout
                    // JSON object; stderr is kept clean for scripts and pipelines.
                    System.IO.Stream target = cliRequest.Json ? Console.OpenStandardOutput() : Console.OpenStandardError();
                    string failure = cliRequest.Json ? CommandLine.JsonEnvelope(false, cliCode, cliError, null) : "声路命令行：" + cliError;
                    using (target)
                    using (System.IO.StreamWriter writer = new System.IO.StreamWriter(target, new UTF8Encoding(false)))
                    {
                        writer.WriteLine(failure);
                        writer.Flush();
                    }
                }
                Environment.ExitCode = cliCode;
                return;
            }
            string version;
            try { version = typeof(Program).Assembly.GetName().Version.ToString(3); }
            catch { version = "1.3.0"; }
            AppLog.Info("启动", "SoundRoute " + version + " | " + Environment.OSVersion.VersionString + " | " +
                (Environment.Is64BitProcess ? "x64" : "x86") + " | pid=" + Process.GetCurrentProcess().Id +
                (args != null && args.Length > 0 ? " | args=" + string.Join(" ", args) : ""));
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                AppLog.Error("未处理异常", "UI 线程异常", e.Exception);
                try
                {
                    MessageBox.Show("声路遇到意外错误，已记录到诊断日志。\r\n\r\n" + AppLog.Describe(e.Exception) +
                        "\r\n\r\n日志：" + AppLog.CurrentFile, "声路", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                catch { }
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                AppLog.Error("未处理异常", "后台线程异常", e.ExceptionObject as Exception);
            };
            try
            {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    AppLog.Info("启动", "检测到已有实例，请求显示主窗口。");
                    SignalExistingInstance();
                    return;
                }

                bool startMinimized = false;
                if (args != null)
                {
                    for (int i = 0; i < args.Length; i++)
                    {
                        if (string.Equals(args[i], "--minimized", StringComparison.OrdinalIgnoreCase)) startMinimized = true;
                    }
                }

                int coHr = AudioNative.CoInitializeEx(IntPtr.Zero, 2);
                if (coHr < 0) AppLog.Warn("音频", "COM 初始化返回 " + AppLog.HResult(coHr));
                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (EventWaitHandle showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
                    {
                        using (MainForm form = new MainForm(startMinimized, showEvent))
                        {
                            AppLog.Info("启动", "消息循环就绪" + (startMinimized ? "（最小化到托盘）" : ""));
                            if (!startMinimized) form.Show();
                            IntPtr readyHandle = form.Handle;
                            using (AutomationServer automation = new AutomationServer(form))
                            {
                                Application.Run(form);
                            }
                        }
                    }
                }
                finally
                {
                    if (coHr >= 0) AudioNative.CoUninitialize();
                }
            }
            }
            catch (Exception ex)
            {
                AppLog.Error("致命错误", "启动失败", ex);
                try { MessageBox.Show("声路无法启动：" + AppLog.Describe(ex) + "\r\n\r\n日志：" + AppLog.CurrentFile, "声路", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
            }
            finally
            {
                AppLog.Info("退出", "进程结束");
                AppLog.Shutdown();
            }
        }

        private static void SignalExistingInstance()
        {
            string lastError = "";
            for (int i = 0; i < 12; i++)
            {
                try
                {
                    using (EventWaitHandle ev = EventWaitHandle.OpenExisting(ShowEventName))
                    {
                        ev.Set();
                        AppLog.Info("启动", "已通知现有实例显示窗口。");
                        return;
                    }
                }
                catch (WaitHandleCannotBeOpenedException)
                {
                    Thread.Sleep(70);
                }
                catch
                {
                    lastError = "无法访问显示事件";
                    return;
                }
            }
            if (!string.IsNullOrEmpty(lastError)) AppLog.Warn("启动", lastError);
        }
    }
}
