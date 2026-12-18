using System;
using System.Collections.Generic;
using System.Drawing;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LiteStart
{
    internal static class Program
    {
        private const string MutexName = @"Local\LiteStart_SingleInstance_Mutex";
        private const string ShowEventName = @"Local\LiteStart_ShowMain_Event";

        [STAThread]
        internal static void Main(string[] args)
        {
            NativeMethods.EnableDpiAwareness();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (HasCliCommand(args))
            {
                int exitCode = RunCliMode(args);
                Environment.ExitCode = exitCode;
                return;
            }

            bool startMinimized = HasArg(args, "--tray");
            bool waitForMutex = HasArg(args, "--elevated-wait");

            Mutex instanceMutex = null;
            bool hasMutex = false;
            try
            {
                try
                {
                    SecurityIdentifier userSid;
                    using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                    {
                        userSid = id.User;
                    }
                    MutexSecurity mSec = new MutexSecurity();
                    mSec.AddAccessRule(new MutexAccessRule(userSid, MutexRights.FullControl, AccessControlType.Allow));
                    bool createdNew;
                    instanceMutex = new Mutex(false, MutexName, out createdNew, mSec);
                }
                catch (UnauthorizedAccessException)
                {
                    if (!startMinimized)
                    {
                        SignalExistingInstance();
                    }
                    return;
                }

                try
                {
                    hasMutex = instanceMutex.WaitOne(waitForMutex ? 10000 : 0, false);
                }
                catch (AbandonedMutexException)
                {
                    hasMutex = true;
                }

                if (!hasMutex)
                {
                    if (!startMinimized)
                    {
                        SignalExistingInstance();
                    }
                    return;
                }

                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    MessageBox.Show(
                        "操作遇到意外异常：\n" + e.Exception.GetType().Name + ": " + e.Exception.Message,
                        "LiteStart 提示",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning
                    );
                };

                SecurityIdentifier evtUserSid;
                using (WindowsIdentity evtId = WindowsIdentity.GetCurrent())
                {
                    evtUserSid = evtId.User;
                }
                EventWaitHandleSecurity eSec = new EventWaitHandleSecurity();
                eSec.AddAccessRule(new EventWaitHandleAccessRule(evtUserSid, EventWaitHandleRights.Modify | EventWaitHandleRights.Synchronize, AccessControlType.Allow));
                bool evtCreated;
                using (EventWaitHandle showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName, out evtCreated, eSec))
                using (TrayAppContext ctx = new TrayAppContext(startMinimized, showEvent))
                {
                    Application.Run(ctx);
                }
            }
            finally
            {
                if (hasMutex && instanceMutex != null)
                {
                    try { instanceMutex.ReleaseMutex(); } catch { }
                }
                if (instanceMutex != null)
                {
                    try { instanceMutex.Close(); } catch { }
                }
            }
        }

        private static bool HasCliCommand(string[] args)
        {
            if (args == null || args.Length == 0)
            {
                return false;
            }
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "--list", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--list-enabled", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--list-invalid", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--enable", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--disable", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--help", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "-h", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasArg(string[] args, string flag)
        {
            if (args == null)
            {
                return false;
            }
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string GetArgValue(string[] args, string flag)
        {
            if (args == null)
            {
                return null;
            }
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }
            return null;
        }

        private static void SignalExistingInstance()
        {
            try
            {
                using (EventWaitHandle evt = EventWaitHandle.OpenExisting(ShowEventName))
                {
                    evt.Set();
                }
            }
            catch
            {
                // Ignore if already exiting
            }
        }

        private static int RunCliMode(string[] args)
        {
            NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
            }
            catch
            {
                // Ignore when output is redirected or console unavailable
            }

            if (HasArg(args, "--help") || HasArg(args, "-h"))
            {
                Console.WriteLine("LiteStart 轻启 - 命令行用法:");
                Console.WriteLine("  LiteStart.exe                  打开图形界面");
                Console.WriteLine("  LiteStart.exe --tray           静默启动并驻留系统托盘");
                Console.WriteLine("  LiteStart.exe --list           列出全部开机自启项");
                Console.WriteLine("  LiteStart.exe --list-enabled   仅列出当前已启用的自启项");
                Console.WriteLine("  LiteStart.exe --list-invalid   仅列出目标文件缺失的失效项");
                Console.WriteLine("  LiteStart.exe --enable <名称>  按名称启用匹配的开机自启项");
                Console.WriteLine("  LiteStart.exe --disable <名称> 按名称禁用匹配的开机自启项");
                return 0;
            }

            AppConfig config = ConfigStore.Load();

            bool hasEnable = HasArg(args, "--enable");
            bool hasDisable = HasArg(args, "--disable");
            if (hasEnable || hasDisable)
            {
                int cliResult = 0;
                if (hasEnable)
                {
                    string enableTarget = GetArgValue(args, "--enable");
                    if (string.IsNullOrEmpty(enableTarget) || enableTarget.StartsWith("-"))
                    {
                        Console.WriteLine("错误: --enable 需要提供目标名称。");
                        return 1;
                    }
                    int rc = RunCliToggle(config, enableTarget, true);
                    if (rc != 0)
                    {
                        cliResult = rc;
                    }
                }
                if (hasDisable)
                {
                    string disableTarget = GetArgValue(args, "--disable");
                    if (string.IsNullOrEmpty(disableTarget) || disableTarget.StartsWith("-"))
                    {
                        Console.WriteLine("错误: --disable 需要提供目标名称。");
                        return 1;
                    }
                    int rc = RunCliToggle(config, disableTarget, false);
                    if (rc != 0)
                    {
                        cliResult = rc;
                    }
                }
                return cliResult;
            }

            bool onlyEnabled = HasArg(args, "--list-enabled");
            bool onlyInvalid = HasArg(args, "--list-invalid");

            List<StartupItem> items = StartupEngine.ScanAll(config.ShowSystemScheduledTasks);
            int shown = 0;
            Console.WriteLine("=== LiteStart 开机自启项列表 ===");
            for (int i = 0; i < items.Count; i++)
            {
                StartupItem it = items[i];
                if (onlyEnabled && !it.Enabled)
                {
                    continue;
                }
                if (onlyInvalid && it.FileExists)
                {
                    continue;
                }
                shown++;
                string statusTag = it.Enabled ? "启用" : "禁用";
                if (!it.FileExists)
                {
                    statusTag += "|缺失";
                }
                Console.WriteLine(string.Format(
                    "[{0,-5}] {1,-26} | {2,-18} | {3}",
                    statusTag,
                    Truncate(it.Name, 26),
                    Truncate(it.SourceLabel, 18),
                    it.CommandLine
                ));
            }
            Console.WriteLine(string.Format("总计显示: {0} 项 (扫描总量: {1} 项)", shown, items.Count));
            return 0;
        }

        private static int RunCliToggle(AppConfig config, string targetName, bool enable)
        {
            List<StartupItem> items = StartupEngine.ScanAll(true);
            List<StartupItem> matches = new List<StartupItem>();

            for (int i = 0; i < items.Count; i++)
            {
                if (string.Equals(items[i].RawName, targetName, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(items[i].Name, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    matches.Add(items[i]);
                }
            }

            if (matches.Count == 0)
            {
                Console.WriteLine("未找到名称匹配的启动项: " + targetName);
                return 1;
            }

            int ok = 0;
            int fail = 0;
            for (int i = 0; i < matches.Count; i++)
            {
                StartupItem item = matches[i];
                StartupActionResult res = StartupEngine.SetEnabled(item, enable);
                if (res.Success)
                {
                    ok++;
                    string act = enable ? "启用" : "禁用";
                    ConfigStore.AppendHistory(config, act, item.Name, item.SourceLabel, "命令行: " + item.CommandLine);
                    Console.WriteLine(string.Format("成功{0}: {1} ({2})", act, item.Name, item.SourceLabel));
                }
                else
                {
                    fail++;
                    Console.WriteLine(string.Format("操作失败: {0} ({1}) -> {2}", item.Name, item.SourceLabel, res.ErrorMessage));
                }
            }

            if (ok > 0)
            {
                ConfigStore.Save(config);
            }
            return fail == 0 ? 0 : 2;
        }

        private static string Truncate(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s))
            {
                return string.Empty;
            }
            if (s.Length <= maxLen)
            {
                return s;
            }
            return s.Substring(0, maxLen - 2) + "..";
        }
    }

    internal sealed class TrayAppContext : ApplicationContext
    {
        private readonly AppConfig _config;
        private readonly NotifyIcon _notifyIcon;
        private readonly Icon _trayIcon;
        private readonly ContextMenuStrip _trayMenu;
        private readonly ToolStripMenuItem _miMonitor;
        private readonly ToolStripMenuItem _miAutoStart;
        private readonly ToolStripMenuItem _miElevate;
        private readonly SynchronizationContext _uiSync;
        private readonly StartupWatcher _watcher;
        private RegisteredWaitHandle _wakeWaitHandle;
        private MainForm _mainForm;
        private int _watcherChecking;
        private bool _disposed;
        private bool _isExiting;

        public bool StartedInTrayMode { get; private set; }

        public TrayAppContext(bool startMinimized, EventWaitHandle wakeEvent)
        {
            StartedInTrayMode = startMinimized;
            _uiSync = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            _config = ConfigStore.Load();
            _trayIcon = IconFactory.GetTrayIcon();
            _watcher = new StartupWatcher();
            _watcher.StartupSourcesChanged += OnStartupSourcesChanged;

            _trayMenu = new ContextMenuStrip();
            ToolStripMenuItem miOpen = new ToolStripMenuItem("打开主界面");
            miOpen.Font = new Font(miOpen.Font, FontStyle.Bold);
            miOpen.Click += delegate { ShowMainWindow(); };

            ToolStripMenuItem miRefresh = new ToolStripMenuItem("立即检测自启项");
            miRefresh.Click += delegate
            {
                ShowMainWindow();
                if (_mainForm != null && !_mainForm.IsDisposed)
                {
                    _mainForm.RefreshStartupItems(false);
                }
            };

            _miMonitor = new ToolStripMenuItem();
            _miMonitor.Click += delegate
            {
                _config.MonitorNewStartups = !_config.MonitorNewStartups;
                ApplyWatcherState(_config.MonitorNewStartups);
                ConfigStore.Save(_config);
                UpdateTrayMenuState();
                if (_mainForm != null && !_mainForm.IsDisposed)
                {
                    _mainForm.SyncExternalConfigAndRefresh();
                }
            };

            _miAutoStart = new ToolStripMenuItem("开机静默自启");
            _miAutoStart.Click += delegate
            {
                bool target = !_config.AutoStartWithWindows;
                if (ConfigStore.SetAutoStart(target))
                {
                    _config.AutoStartWithWindows = target;
                    ConfigStore.Save(_config);
                    UpdateTrayMenuState();
                    if (_mainForm != null && !_mainForm.IsDisposed)
                    {
                        _mainForm.SyncExternalConfigAndRefresh();
                    }
                }
            };

            _miElevate = new ToolStripMenuItem("以管理员权限重启");
            _miElevate.Visible = !ConfigStore.IsAdministrator();
            _miElevate.Click += delegate
            {
                string elevateArgs = (_mainForm != null && !_mainForm.IsDisposed && _mainForm.Visible)
                    ? string.Empty
                    : "--tray";
                if (ConfigStore.RestartAsAdministrator(elevateArgs))
                {
                    ExitApplication();
                }
            };

            ToolStripMenuItem miExit = new ToolStripMenuItem("退出程序");
            miExit.Click += delegate { ExitApplication(); };

            _trayMenu.Items.Add(miOpen);
            _trayMenu.Items.Add(miRefresh);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(_miMonitor);
            _trayMenu.Items.Add(_miAutoStart);
            _trayMenu.Items.Add(_miElevate);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(miExit);
            _trayMenu.Opening += delegate { UpdateTrayMenuState(); };

            _notifyIcon = new NotifyIcon();
            _notifyIcon.Icon = _trayIcon;
            _notifyIcon.Text = "LiteStart 轻启 · 轻量开机自启管理";
            _notifyIcon.ContextMenuStrip = _trayMenu;
            _notifyIcon.Visible = true;
            _notifyIcon.DoubleClick += delegate { ShowMainWindow(); };

            _wakeWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                wakeEvent,
                delegate(object state, bool timedOut)
                {
                    if (!timedOut)
                    {
                        _uiSync.Post(delegate { ShowMainWindow(); }, null);
                    }
                },
                null,
                -1,
                false
            );

            ApplyWatcherState(_config.MonitorNewStartups);
            UpdateTrayMenuState();

            if (!startMinimized)
            {
                ShowMainWindow();
            }
            else
            {
                TrimMemory();
            }
        }

        public void ApplyWatcherState(bool enabled)
        {
            if (enabled)
            {
                bool needSave = false;
                lock (ConfigStore.SyncLock)
                {
                    if (_config.KnownStartupKeys.Count == 0)
                    {
                        Dictionary<string, string> baseline = StartupEngine.ScanQuickMonitorKeys();
                        foreach (string key in baseline.Keys)
                        {
                            _config.KnownStartupKeys.Add(key);
                        }
                        needSave = true;
                    }
                }
                if (needSave)
                {
                    ConfigStore.Save(_config);
                }
                _watcher.Start();
            }
            else
            {
                _watcher.Stop();
            }
        }

        private void OnStartupSourcesChanged()
        {
            if (_disposed || _isExiting)
            {
                return;
            }
            if (Interlocked.CompareExchange(ref _watcherChecking, 1, 0) != 0)
            {
                return;
            }

            try
            {
                Dictionary<string, string> current = StartupEngine.ScanQuickMonitorKeys();
                List<string> newlyAddedNames = new List<string>();
                bool showNotify;

                lock (ConfigStore.SyncLock)
                {
                    foreach (KeyValuePair<string, string> kv in current)
                    {
                        if (!_config.KnownStartupKeys.Contains(kv.Key))
                        {
                            newlyAddedNames.Add(kv.Value);
                        }
                    }

                    _config.KnownStartupKeys.Clear();
                    foreach (string k in current.Keys)
                    {
                        _config.KnownStartupKeys.Add(k);
                    }
                    showNotify = _config.ShowTrayNotifications;
                }

                try
                {
                    ConfigStore.Save(_config);
                }
                catch
                {
                    // Ignore transient INI save failure from background watcher thread
                }

                if (newlyAddedNames.Count > 0 && showNotify)
                {
                    string preview = newlyAddedNames.Count == 1
                        ? newlyAddedNames[0]
                        : string.Format("{0} 等 {1} 项", newlyAddedNames[0], newlyAddedNames.Count);
                    string msg = string.Format("检测到新增开机自启项：{0}，点击托盘图标可管理。", preview);
                    _uiSync.Post(delegate { ShowBalloon("LiteStart 自启变动提醒", msg); }, null);
                }

                MainForm form = _mainForm;
                if (form != null && !form.IsDisposed)
                {
                    form.SyncExternalConfigAndRefresh();
                }
            }
            finally
            {
                Interlocked.Exchange(ref _watcherChecking, 0);
                TrimMemory();
            }
        }

        public void ShowMainWindow()
        {
            if (_disposed || _isExiting)
            {
                return;
            }
            if (_mainForm == null || _mainForm.IsDisposed)
            {
                _mainForm = new MainForm(this, _config);
                _mainForm.FormClosed += OnMainFormClosed;
                _mainForm.Show();
            }
            else
            {
                if (_mainForm.WindowState == FormWindowState.Minimized)
                {
                    _mainForm.WindowState = FormWindowState.Normal;
                }
                _mainForm.Activate();
            }
        }

        private void OnMainFormClosed(object sender, FormClosedEventArgs e)
        {
            if (_mainForm != null)
            {
                _mainForm.FormClosed -= OnMainFormClosed;
                _mainForm.Dispose();
                _mainForm = null;
            }
            TrimMemory();
        }

        public void UpdateTrayMenuPublic()
        {
            UpdateTrayMenuState();
        }

        private void UpdateTrayMenuState()
        {
            _miMonitor.Checked = _config.MonitorNewStartups;
            _miMonitor.Text = _config.MonitorNewStartups
                ? "新自启项监控: 已开启 (0% CPU)"
                : "新自启项监控: 已关闭 (点击开启)";
            _miAutoStart.Checked = _config.AutoStartWithWindows;
        }

        public void ShowBalloon(string title, string text)
        {
            if (_disposed || _isExiting)
            {
                return;
            }
            if (_notifyIcon != null && _notifyIcon.Visible)
            {
                _notifyIcon.ShowBalloonTip(3500, title, text, ToolTipIcon.Info);
            }
        }

        public void TrimMemory()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                {
                    NativeMethods.SetProcessWorkingSetSize(
                        NativeMethods.GetCurrentProcess(),
                        new IntPtr(-1),
                        new IntPtr(-1)
                    );
                }
            }
            catch
            {
                // Ignore trim failure
            }
        }

        public void ExitApplication()
        {
            if (_isExiting)
            {
                return;
            }
            _isExiting = true;
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _disposed = true;
                if (_wakeWaitHandle != null)
                {
                    try
                    {
                        using (ManualResetEvent done = new ManualResetEvent(false))
                        {
                            if (_wakeWaitHandle.Unregister(done))
                            {
                                done.WaitOne(2000);
                            }
                        }
                    }
                    catch
                    {
                        // Ignore unregister failure
                    }
                    _wakeWaitHandle = null;
                }
                if (_watcher != null)
                {
                    _watcher.Dispose();
                }
                if (_mainForm != null && !_mainForm.IsDisposed)
                {
                    _mainForm.Dispose();
                    _mainForm = null;
                }
                if (_notifyIcon != null)
                {
                    _notifyIcon.Visible = false;
                    _notifyIcon.Dispose();
                }
                if (_trayMenu != null)
                {
                    _trayMenu.Dispose();
                }
                if (_trayIcon != null)
                {
                    _trayIcon.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }
}
