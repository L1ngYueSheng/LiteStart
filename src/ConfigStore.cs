using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace LiteStart
{
    internal static class ConfigStore
    {
        private const string RunRegistryKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "LiteStart";
        private const int MaxHistoryCount = 50;

        private static readonly object _syncLock = new object();
        private static string _cachedConfigPath;
        private static bool? _isAdminCached;

        public static object SyncLock
        {
            get { return _syncLock; }
        }

        public static string GetConfigFilePath()
        {
            lock (_syncLock)
            {
                if (!string.IsNullOrEmpty(_cachedConfigPath))
                {
                    return _cachedConfigPath;
                }

                string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                string portablePath = Path.Combine(exeDir, "LiteStart.ini");
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string appDir = Path.Combine(localAppData, "LiteStart");
                string localPath = Path.Combine(appDir, "LiteStart.ini");

                if (File.Exists(portablePath))
                {
                    bool sharingViolation;
                    if (CanWriteToFile(portablePath, out sharingViolation) || sharingViolation)
                    {
                        _cachedConfigPath = portablePath;
                        return _cachedConfigPath;
                    }
                }
                else if (!File.Exists(localPath) && CanWriteToDirectory(exeDir))
                {
                    _cachedConfigPath = portablePath;
                    return _cachedConfigPath;
                }

                if (!Directory.Exists(appDir))
                {
                    Directory.CreateDirectory(appDir);
                }
                _cachedConfigPath = localPath;
                return _cachedConfigPath;
            }
        }

        private static bool CanWriteToDirectory(string dir)
        {
            try
            {
                string probe = Path.Combine(dir, ".litestart_write_probe_" + Guid.NewGuid().ToString("N"));
                using (FileStream fs = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.WriteByte(0x20);
                }
                File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool CanWriteToFile(string filePath, out bool sharingViolation)
        {
            sharingViolation = false;
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite))
                {
                    return fs.CanWrite;
                }
            }
            catch (IOException ex)
            {
                int hr = System.Runtime.InteropServices.Marshal.GetHRForException(ex) & 0xFFFF;
                if (hr == 32 || hr == 33)
                {
                    sharingViolation = true;
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        public static AppConfig Load()
        {
            AppConfig config = new AppConfig();
            string path = GetConfigFilePath();

            if (File.Exists(path))
            {
                try
                {
                    string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                    ParseIniLines(lines, config);
                }
                catch
                {
                    // Fallback to defaults on parse error
                }
            }

            config.AutoStartWithWindows = IsAutoStartRegistered();
            return config;
        }

        public static void Save(AppConfig config)
        {
            if (config == null)
            {
                return;
            }

            lock (_syncLock)
            {
                StringBuilder sb = new StringBuilder(2048);
                sb.AppendLine("; LiteStart UTF-8 Configuration");
                sb.AppendLine("[Settings]");
                sb.AppendLine("CloseToTray=" + BoolToStr(config.CloseToTray));
                sb.AppendLine("ShowTrayNotifications=" + BoolToStr(config.ShowTrayNotifications));
                sb.AppendLine("AutoStartWithWindows=" + BoolToStr(config.AutoStartWithWindows));
                sb.AppendLine("ShowSystemScheduledTasks=" + BoolToStr(config.ShowSystemScheduledTasks));
                sb.AppendLine("MonitorNewStartups=" + BoolToStr(config.MonitorNewStartups));
                sb.AppendLine();

                sb.AppendLine("[KnownStartups]");
                int kIdx = 0;
                foreach (string key in config.KnownStartupKeys)
                {
                    if (!string.IsNullOrEmpty(key))
                    {
                        sb.AppendLine("Key" + kIdx.ToString() + "=" + EscapeValue(key));
                        kIdx++;
                    }
                }
                sb.AppendLine();

                sb.AppendLine("[History]");
                int start = 0;
                if (config.History.Count > MaxHistoryCount)
                {
                    start = config.History.Count - MaxHistoryCount;
                }
                int idx = 0;
                for (int i = start; i < config.History.Count; i++)
                {
                    OperationHistoryItem item = config.History[i];
                    string packed = string.Format(
                        "{0}\t{1}\t{2}\t{3}\t{4}",
                        EscapeValue(item.TimeText),
                        EscapeValue(item.Action),
                        EscapeValue(item.ItemName),
                        EscapeValue(item.SourceLabel),
                        EscapeValue(item.Detail)
                    );
                    sb.AppendLine("Item" + idx.ToString() + "=" + packed);
                    idx++;
                }

                string path = GetConfigFilePath();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string tmpPath = path + ".tmp." + Guid.NewGuid().ToString("N");
                try
                {
                    File.WriteAllText(tmpPath, sb.ToString(), new UTF8Encoding(false));
                    if (File.Exists(path))
                    {
                        try
                        {
                            File.Replace(tmpPath, path, null, true);
                        }
                        catch
                        {
                            File.Delete(path);
                            File.Move(tmpPath, path);
                        }
                    }
                    else
                    {
                        File.Move(tmpPath, path);
                    }
                }
                catch
                {
                    try
                    {
                        if (File.Exists(tmpPath))
                        {
                            File.Delete(tmpPath);
                        }
                    }
                    catch
                    {
                        // Ignore temp cleanup error
                    }
                    throw;
                }
            }
        }

        private static void ParseIniLines(string[] lines, AppConfig config)
        {
            string currentSection = string.Empty;

            for (int i = 0; i < lines.Length; i++)
            {
                string raw = lines[i];
                if (raw == null)
                {
                    continue;
                }
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#"))
                {
                    continue;
                }

                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    currentSection = line.Substring(1, line.Length - 2).Trim();
                    continue;
                }

                int eq = line.IndexOf('=');
                if (eq <= 0)
                {
                    continue;
                }

                string key = line.Substring(0, eq).Trim();
                string val = line.Substring(eq + 1);

                if (string.Equals(currentSection, "Settings", StringComparison.OrdinalIgnoreCase))
                {
                    ApplySetting(config, key, val.Trim());
                }
                else if (string.Equals(currentSection, "KnownStartups", StringComparison.OrdinalIgnoreCase))
                {
                    string k = val.Trim();
                    if (k.Length > 0)
                    {
                        config.KnownStartupKeys.Add(k);
                    }
                }
                else if (string.Equals(currentSection, "History", StringComparison.OrdinalIgnoreCase))
                {
                    string[] parts = val.Split('\t');
                    if (parts.Length >= 4)
                    {
                        OperationHistoryItem h = new OperationHistoryItem();
                        h.TimeText = parts[0];
                        h.Action = parts[1];
                        h.ItemName = parts[2];
                        h.SourceLabel = parts[3];
                        h.Detail = parts.Length >= 5 ? parts[4] : string.Empty;
                        config.History.Add(h);
                    }
                }
            }
        }

        private static void ApplySetting(AppConfig config, string key, string val)
        {
            if (string.Equals(key, "CloseToTray", StringComparison.OrdinalIgnoreCase))
            {
                config.CloseToTray = ParseBool(val, true);
            }
            else if (string.Equals(key, "ShowTrayNotifications", StringComparison.OrdinalIgnoreCase))
            {
                config.ShowTrayNotifications = ParseBool(val, true);
            }
            else if (string.Equals(key, "AutoStartWithWindows", StringComparison.OrdinalIgnoreCase))
            {
                config.AutoStartWithWindows = ParseBool(val, false);
            }
            else if (string.Equals(key, "ShowSystemScheduledTasks", StringComparison.OrdinalIgnoreCase))
            {
                config.ShowSystemScheduledTasks = ParseBool(val, false);
            }
            else if (string.Equals(key, "MonitorNewStartups", StringComparison.OrdinalIgnoreCase))
            {
                config.MonitorNewStartups = ParseBool(val, false);
            }
        }

        public static void AppendHistory(AppConfig config, string action, string itemName, string sourceLabel, string detail)
        {
            if (config == null)
            {
                return;
            }
            OperationHistoryItem item = new OperationHistoryItem();
            item.TimeText = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            item.Action = action ?? string.Empty;
            item.ItemName = itemName ?? string.Empty;
            item.SourceLabel = sourceLabel ?? string.Empty;
            item.Detail = detail ?? string.Empty;
            config.History.Add(item);
            if (config.History.Count > MaxHistoryCount)
            {
                config.History.RemoveRange(0, config.History.Count - MaxHistoryCount);
            }
        }

        public static bool IsAutoStartRegistered()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryKeyPath, false))
                {
                    if (key == null)
                    {
                        return false;
                    }
                    object val = key.GetValue(RunValueName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetAutoStart(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunRegistryKeyPath))
                {
                    if (key == null)
                    {
                        return false;
                    }
                    if (enable)
                    {
                        string exePath = Process.GetCurrentProcess().MainModule.FileName;
                        key.SetValue(RunValueName, "\"" + exePath + "\" --tray", RegistryValueKind.String);
                    }
                    else
                    {
                        key.DeleteValue(RunValueName, false);
                    }
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool IsAdministrator()
        {
            if (_isAdminCached.HasValue)
            {
                return _isAdminCached.Value;
            }
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(id);
                    bool isAdmin = principal.IsInRole(WindowsBuiltInRole.Administrator);
                    _isAdminCached = isAdmin;
                    return isAdmin;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool RestartAsAdministrator(string args)
        {
            try
            {
                string exePath;
                using (Process cur = Process.GetCurrentProcess())
                {
                    exePath = cur.MainModule.FileName;
                }
                string finalArgs = args ?? string.Empty;
                if (finalArgs.IndexOf("--elevated-wait", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    finalArgs = finalArgs.Length == 0 ? "--elevated-wait" : (finalArgs + " --elevated-wait");
                }
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exePath;
                psi.Arguments = finalArgs;
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                using (Process proc = Process.Start(psi))
                {
                    return proc != null;
                }
            }
            catch
            {
                return false;
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes <= 0)
            {
                return "0 B";
            }
            if (bytes < 1024L)
            {
                return bytes.ToString() + " B";
            }
            if (bytes < 1024L * 1024L)
            {
                return string.Format("{0:0.0} KB", bytes / 1024.0);
            }
            if (bytes < 1024L * 1024L * 1024L)
            {
                return string.Format("{0:0.0} MB", bytes / (1024.0 * 1024.0));
            }
            return string.Format("{0:0.00} GB", bytes / (1024.0 * 1024.0 * 1024.0));
        }

        private static string BoolToStr(bool v)
        {
            return v ? "1" : "0";
        }

        private static bool ParseBool(string val, bool defaultValue)
        {
            if (string.IsNullOrEmpty(val))
            {
                return defaultValue;
            }
            if (string.Equals(val, "1", StringComparison.Ordinal) ||
                string.Equals(val, "true", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(val, "yes", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (string.Equals(val, "0", StringComparison.Ordinal) ||
                string.Equals(val, "false", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(val, "no", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return defaultValue;
        }

        private static string EscapeValue(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return string.Empty;
            }
            return s.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
        }
    }
}
