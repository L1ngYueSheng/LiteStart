using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using Microsoft.Win32;

namespace LiteStart
{
    internal static class StartupEngine
    {
        private const string RunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunOnceSubKey = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
        private const string ApprovedRunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        private const string ApprovedRun32SubKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32";
        private const string ApprovedFolderSubKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";
        private const string BackupRunOnceSubKey = @"Software\LiteStart\DisabledRunOnce";
        private const string BackupRunOnce32SubKey = @"Software\LiteStart\DisabledRunOnce32";
        private const string UwpSystemAppDataSubKey = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

        public static List<StartupItem> ScanAll(bool includeSystemTasks)
        {
            List<StartupItem> items = new List<StartupItem>();
            ScanRegistryItems(items);
            ScanStartupFolders(items);
            ScanScheduledTasks(items, includeSystemTasks);
            ScanUwpStartupApps(items);

            items.Sort(delegate(StartupItem a, StartupItem b)
            {
                int catCmp = ((int)a.Category).CompareTo((int)b.Category);
                if (catCmp != 0)
                {
                    return catCmp;
                }
                int enCmp = b.Enabled.CompareTo(a.Enabled);
                if (enCmp != 0)
                {
                    return enCmp;
                }
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });

            return items;
        }

        public static Dictionary<string, string> ScanQuickMonitorKeys()
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            CollectRegistryMonitorKeys(RegistryHive.CurrentUser, RegistryView.Default, RunSubKey, "HKCU_Run", map);
            CollectRegistryMonitorKeys(RegistryHive.LocalMachine, RegistryView.Registry64, RunSubKey, "HKLM64_Run", map);
            if (Environment.Is64BitOperatingSystem)
            {
                CollectRegistryMonitorKeys(RegistryHive.LocalMachine, RegistryView.Registry32, RunSubKey, "HKLM32_Run", map);
            }

            CollectFolderMonitorKeys(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "UserFolder", map);
            CollectFolderMonitorKeys(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "CommonFolder", map);
            return map;
        }

        private static void CollectRegistryMonitorKeys(RegistryHive hive, RegistryView view, string subKey, string prefix, Dictionary<string, string> map)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey key = baseKey.OpenSubKey(subKey, false))
                {
                    if (key == null)
                    {
                        return;
                    }
                    string[] names = key.GetValueNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        if (string.IsNullOrEmpty(names[i]))
                        {
                            continue;
                        }
                        string k = prefix + "|" + names[i];
                        map[k] = names[i];
                    }
                }
            }
            catch
            {
                // Ignore inaccessible registry hive
            }
        }

        private static void CollectFolderMonitorKeys(string folderPath, string prefix, Dictionary<string, string> map)
        {
            if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath))
            {
                return;
            }
            try
            {
                string[] files = Directory.GetFiles(folderPath);
                for (int i = 0; i < files.Length; i++)
                {
                    string file = files[i];
                    string fileName = Path.GetFileName(file);
                    if (ShouldSkipStartupFile(file, fileName))
                    {
                        continue;
                    }
                    string k = prefix + "|" + fileName;
                    map[k] = Path.GetFileNameWithoutExtension(fileName);
                }
            }
            catch
            {
                // Ignore folder access errors
            }
        }

        private static void ScanRegistryItems(List<StartupItem> items)
        {
            ReadRegistryRunKey(
                items,
                RegistryHive.CurrentUser,
                RegistryView.Default,
                RunSubKey,
                ApprovedRunSubKey,
                StartupSource.RegistryCurrentUserRun,
                "注册表 (当前用户)",
                "HKEY_CURRENT_USER\\" + RunSubKey,
                false,
                false,
                false
            );

            ReadRegistryRunKey(
                items,
                RegistryHive.CurrentUser,
                RegistryView.Default,
                RunOnceSubKey,
                null,
                StartupSource.RegistryCurrentUserRunOnce,
                "注册表 RunOnce (当前用户)",
                "HKEY_CURRENT_USER\\" + RunOnceSubKey,
                false,
                true,
                false
            );

            ReadRegistryRunKey(
                items,
                RegistryHive.CurrentUser,
                RegistryView.Default,
                BackupRunOnceSubKey,
                null,
                StartupSource.RegistryCurrentUserRunOnce,
                "注册表 RunOnce (当前用户)",
                "HKEY_CURRENT_USER\\" + RunOnceSubKey,
                false,
                true,
                true
            );

            ReadRegistryRunKey(
                items,
                RegistryHive.LocalMachine,
                RegistryView.Registry64,
                RunSubKey,
                ApprovedRunSubKey,
                StartupSource.RegistryMachineRun64,
                "注册表 (系统 64位)",
                "HKEY_LOCAL_MACHINE\\" + RunSubKey,
                true,
                false,
                false
            );

            ReadRegistryRunKey(
                items,
                RegistryHive.LocalMachine,
                RegistryView.Registry64,
                RunOnceSubKey,
                null,
                StartupSource.RegistryMachineRunOnce64,
                "注册表 RunOnce (系统 64位)",
                "HKEY_LOCAL_MACHINE\\" + RunOnceSubKey,
                true,
                true,
                false
            );

            ReadRegistryRunKey(
                items,
                RegistryHive.LocalMachine,
                RegistryView.Registry64,
                BackupRunOnceSubKey,
                null,
                StartupSource.RegistryMachineRunOnce64,
                "注册表 RunOnce (系统 64位)",
                "HKEY_LOCAL_MACHINE\\" + RunOnceSubKey,
                true,
                true,
                true
            );

            if (Environment.Is64BitOperatingSystem)
            {
                ReadRegistryRunKey(
                    items,
                    RegistryHive.LocalMachine,
                    RegistryView.Registry32,
                    RunSubKey,
                    ApprovedRun32SubKey,
                    StartupSource.RegistryMachineRun32,
                    "注册表 (系统 32位)",
                    @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run",
                    true,
                    false,
                    false
                );

                ReadRegistryRunKey(
                    items,
                    RegistryHive.LocalMachine,
                    RegistryView.Registry32,
                    RunOnceSubKey,
                    null,
                    StartupSource.RegistryMachineRunOnce32,
                    "注册表 RunOnce (系统 32位)",
                    @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\RunOnce",
                    true,
                    true,
                    false
                );

                ReadRegistryRunKey(
                    items,
                    RegistryHive.LocalMachine,
                    RegistryView.Registry64,
                    BackupRunOnce32SubKey,
                    null,
                    StartupSource.RegistryMachineRunOnce32,
                    "注册表 RunOnce (系统 32位)",
                    @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\RunOnce",
                    true,
                    true,
                    true
                );
            }
        }

        private static void ReadRegistryRunKey(
            List<StartupItem> items,
            RegistryHive hive,
            RegistryView view,
            string subKey,
            string approvedSubKey,
            StartupSource source,
            string sourceLabel,
            string displayLocation,
            bool requiresAdmin,
            bool isRunOnce,
            bool isBackupKey)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey key = baseKey.OpenSubKey(subKey, false))
                {
                    if (key == null)
                    {
                        return;
                    }

                    RegistryKey approvedKey = null;
                    try
                    {
                        if (!string.IsNullOrEmpty(approvedSubKey))
                        {
                            // StartupApproved (including Run32) always lives in native 64-bit hive view
                            RegistryView approvedView = hive == RegistryHive.LocalMachine
                                ? RegistryView.Registry64
                                : RegistryView.Default;
                            using (RegistryKey approvedBase = RegistryKey.OpenBaseKey(hive, approvedView))
                            {
                                approvedKey = approvedBase.OpenSubKey(approvedSubKey, false);
                            }
                        }

                        string[] valueNames = key.GetValueNames();
                        for (int i = 0; i < valueNames.Length; i++)
                        {
                            try
                            {
                                string valName = valueNames[i];
                                if (string.IsNullOrEmpty(valName))
                                {
                                    continue;
                                }

                                object valObj = key.GetValue(valName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                                string rawCmd = valObj as string;
                                if (rawCmd == null)
                                {
                                    continue;
                                }

                                StartupItem item = new StartupItem();
                                item.Category = StartupCategory.Registry;
                                item.Source = source;
                                item.SourceLabel = sourceLabel;
                                item.LocationPath = displayLocation;
                                item.RawName = valName;
                                item.Name = valName;
                                item.CommandLine = rawCmd.Trim();
                                item.RequiresAdmin = requiresAdmin;
                                item.IsRunOnceBackup = isBackupKey;
                                item.TriggerNote = isRunOnce ? "仅下次开机运行一次" : "登录后启动";
                                item.Id = string.Format("{0}|{1}|{2}", source, isBackupKey ? "BKP" : "ACT", valName);

                                if (isRunOnce)
                                {
                                    item.Enabled = !isBackupKey;
                                }
                                else
                                {
                                    item.Enabled = IsStartupApprovedEnabled(approvedKey, valName);
                                }

                                string exePath;
                                string args;
                                CommandLineParser.ParseCommand(item.CommandLine, out exePath, out args);
                                item.ExecutablePath = exePath;
                                item.Arguments = args;
                                CommandLineParser.PopulateFileMetadata(item);

                                items.Add(item);
                            }
                            catch
                            {
                                continue;
                            }
                        }
                    }
                    finally
                    {
                        if (approvedKey != null)
                        {
                            approvedKey.Dispose();
                        }
                    }
                }
            }
            catch
            {
                // Ignore inaccessible registry key
            }
        }

        private static bool IsStartupApprovedEnabled(RegistryKey approvedKey, string valueName)
        {
            if (approvedKey == null || string.IsNullOrEmpty(valueName))
            {
                return true;
            }
            try
            {
                byte[] data = approvedKey.GetValue(valueName) as byte[];
                if (data == null || data.Length == 0)
                {
                    return true;
                }
                return (data[0] & 1) == 0;
            }
            catch
            {
                return true;
            }
        }

        private static void ScanStartupFolders(List<StartupItem> items)
        {
            string userFolder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            ReadStartupFolder(items, userFolder, StartupSource.StartupFolderUser, "启动文件夹 (当前用户)", false);

            string commonFolder = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);
            ReadStartupFolder(items, commonFolder, StartupSource.StartupFolderCommon, "启动文件夹 (公共)", true);
        }

        private static void ReadStartupFolder(
            List<StartupItem> items,
            string folderPath,
            StartupSource source,
            string sourceLabel,
            bool isCommon)
        {
            if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath))
            {
                return;
            }

            try
            {
                string[] files = Directory.GetFiles(folderPath);
                for (int i = 0; i < files.Length; i++)
                {
                    string file = files[i];
                    string fileName = Path.GetFileName(file);
                    if (ShouldSkipStartupFile(file, fileName))
                    {
                        continue;
                    }

                    StartupItem item = new StartupItem();
                    item.Category = StartupCategory.StartupFolder;
                    item.Source = source;
                    item.SourceLabel = sourceLabel;
                    item.LocationPath = folderPath;
                    item.RawName = fileName;
                    item.Name = Path.GetFileNameWithoutExtension(fileName);
                    item.RequiresAdmin = isCommon;
                    item.TriggerNote = "登录后启动";
                    item.Id = string.Format("{0}|{1}", source, fileName);
                    item.Enabled = IsFolderItemEnabled(fileName, isCommon);

                    if (string.Equals(Path.GetExtension(fileName), ".lnk", StringComparison.OrdinalIgnoreCase))
                    {
                        string targetPath;
                        string shortcutArgs;
                        string shortcutDesc;
                        if (TryResolveShortcut(file, out targetPath, out shortcutArgs, out shortcutDesc))
                        {
                            string resolvedTarget = CommandLineParser.ResolveExecutablePath(targetPath);
                            item.ExecutablePath = resolvedTarget;
                            item.Arguments = shortcutArgs;
                            item.Description = shortcutDesc;
                            item.CommandLine = string.IsNullOrEmpty(shortcutArgs)
                                ? resolvedTarget
                                : string.Format("\"{0}\" {1}", resolvedTarget, shortcutArgs);
                        }
                        else
                        {
                            item.ExecutablePath = file;
                            item.CommandLine = file;
                        }
                    }
                    else
                    {
                        item.ExecutablePath = file;
                        item.CommandLine = file;
                    }

                    CommandLineParser.PopulateFileMetadata(item);
                    items.Add(item);
                }
            }
            catch
            {
                // Ignore folder scan error
            }
        }

        private static bool ShouldSkipStartupFile(string fullPath, string fileName)
        {
            if (string.IsNullOrEmpty(fileName))
            {
                return true;
            }
            if (string.Equals(fileName, "desktop.ini", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fileName, "thumbs.db", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            try
            {
                FileAttributes attrs = File.GetAttributes(fullPath);
                if ((attrs & FileAttributes.Hidden) != 0 && (attrs & FileAttributes.System) != 0)
                {
                    return true;
                }
            }
            catch
            {
                // Ignore attribute query failure
            }
            return false;
        }

        private static bool IsFolderItemEnabled(string fileName, bool isCommon)
        {
            bool hkcuEnabled = true;
            try
            {
                using (RegistryKey hkcu = Registry.CurrentUser.OpenSubKey(ApprovedFolderSubKey, false))
                {
                    hkcuEnabled = IsStartupApprovedEnabled(hkcu, fileName);
                }
            }
            catch
            {
                hkcuEnabled = true;
            }

            if (!isCommon)
            {
                return hkcuEnabled;
            }

            bool hklmEnabled = true;
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey hklm = baseKey.OpenSubKey(ApprovedFolderSubKey, false))
                {
                    hklmEnabled = IsStartupApprovedEnabled(hklm, fileName);
                }
            }
            catch
            {
                hklmEnabled = true;
            }

            return hkcuEnabled && hklmEnabled;
        }

        private static void ScanScheduledTasks(List<StartupItem> items, bool includeSystemTasks)
        {
            Type serviceType = Type.GetTypeFromProgID("Schedule.Service");
            if (serviceType == null)
            {
                return;
            }

            object service = null;
            object rootFolder = null;
            try
            {
                service = Activator.CreateInstance(serviceType);
                InvokeMethod(service, "Connect");
                rootFolder = InvokeMethod(service, "GetFolder", "\\");
                TraverseTaskFolder(rootFolder, "\\", includeSystemTasks, items);
            }
            catch
            {
                // Ignore Task Scheduler COM failure
            }
            finally
            {
                ReleaseCom(rootFolder);
                ReleaseCom(service);
            }
        }

        private static void TraverseTaskFolder(object folder, string folderPath, bool includeSystemTasks, List<StartupItem> items)
        {
            if (folder == null)
            {
                return;
            }

            if (!includeSystemTasks &&
                (string.Equals(folderPath, @"\Microsoft\Windows", StringComparison.OrdinalIgnoreCase) ||
                 folderPath.StartsWith(@"\Microsoft\Windows\", StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            object tasks = null;
            try
            {
                int flags = includeSystemTasks ? 1 : 0;
                tasks = InvokeMethod(folder, "GetTasks", flags);
                if (tasks != null)
                {
                    int count = Convert.ToInt32(GetProperty(tasks, "Count"));
                    for (int i = 1; i <= count; i++)
                    {
                        object task = null;
                        try
                        {
                            task = GetIndexedProperty(tasks, "Item", i);
                            TryExtractScheduledTask(task, folderPath, items);
                        }
                        catch
                        {
                            // Skip inaccessible individual task
                        }
                        finally
                        {
                            ReleaseCom(task);
                        }
                    }
                }
            }
            catch
            {
                // Ignore task enumeration errors in restricted folders
            }
            finally
            {
                ReleaseCom(tasks);
            }

            object subFolders = null;
            try
            {
                subFolders = InvokeMethod(folder, "GetFolders", 0);
                if (subFolders != null)
                {
                    int count = Convert.ToInt32(GetProperty(subFolders, "Count"));
                    for (int i = 1; i <= count; i++)
                    {
                        object sub = null;
                        try
                        {
                            sub = GetIndexedProperty(subFolders, "Item", i);
                            string subPath = Convert.ToString(GetProperty(sub, "Path"));
                            TraverseTaskFolder(sub, subPath, includeSystemTasks, items);
                        }
                        catch
                        {
                            // Skip inaccessible subfolder
                        }
                        finally
                        {
                            ReleaseCom(sub);
                        }
                    }
                }
            }
            catch
            {
                // Ignore subfolder enumeration errors
            }
            finally
            {
                ReleaseCom(subFolders);
            }
        }

        private static void TryExtractScheduledTask(object task, string folderPath, List<StartupItem> items)
        {
            if (task == null)
            {
                return;
            }

            object def = null;
            object triggers = null;
            object actions = null;
            object regInfo = null;
            try
            {
                def = GetProperty(task, "Definition");
                if (def == null)
                {
                    return;
                }

                triggers = GetProperty(def, "Triggers");
                if (triggers == null)
                {
                    return;
                }

                bool hasLogon = false;
                bool hasBoot = false;
                int trigCount = Convert.ToInt32(GetProperty(triggers, "Count"));
                for (int i = 1; i <= trigCount; i++)
                {
                    object trig = null;
                    try
                    {
                        trig = GetIndexedProperty(triggers, "Item", i);
                        int trigType = Convert.ToInt32(GetProperty(trig, "Type"));
                        // 9 = TASK_TRIGGER_LOGON, 8 = TASK_TRIGGER_BOOT
                        if (trigType == 9)
                        {
                            hasLogon = true;
                        }
                        else if (trigType == 8)
                        {
                            hasBoot = true;
                        }
                    }
                    finally
                    {
                        ReleaseCom(trig);
                    }
                }

                if (!hasLogon && !hasBoot)
                {
                    return;
                }

                string execPath = string.Empty;
                string execArgs = string.Empty;
                actions = GetProperty(def, "Actions");
                if (actions != null)
                {
                    int actCount = Convert.ToInt32(GetProperty(actions, "Count"));
                    for (int i = 1; i <= actCount; i++)
                    {
                        object act = null;
                        try
                        {
                            act = GetIndexedProperty(actions, "Item", i);
                            int actType = Convert.ToInt32(GetProperty(act, "Type"));
                            // 0 = TASK_ACTION_EXEC
                            if (actType == 0)
                            {
                                execPath = Convert.ToString(GetProperty(act, "Path")) ?? string.Empty;
                                execArgs = Convert.ToString(GetProperty(act, "Arguments")) ?? string.Empty;
                                break;
                            }
                        }
                        finally
                        {
                            ReleaseCom(act);
                        }
                    }
                }

                if (string.IsNullOrEmpty(execPath))
                {
                    return;
                }

                string taskName = Convert.ToString(GetProperty(task, "Name")) ?? string.Empty;
                string taskPath = Convert.ToString(GetProperty(task, "Path")) ?? string.Empty;
                bool enabled = Convert.ToBoolean(GetProperty(task, "Enabled"));

                string author = string.Empty;
                string desc = string.Empty;
                regInfo = GetProperty(def, "RegistrationInfo");
                if (regInfo != null)
                {
                    author = Convert.ToString(GetProperty(regInfo, "Author")) ?? string.Empty;
                    desc = Convert.ToString(GetProperty(regInfo, "Description")) ?? string.Empty;
                }

                StartupItem item = new StartupItem();
                item.Category = StartupCategory.ScheduledTask;
                item.Source = StartupSource.ScheduledTask;
                item.SourceLabel = hasBoot ? "计划任务 (开机触发)" : "计划任务 (登录触发)";
                item.LocationPath = folderPath;
                item.RawName = taskPath;
                item.Name = taskName;
                item.Enabled = enabled;
                item.TriggerNote = hasBoot ? "系统开机时触发" : "用户登录时触发";
                item.Publisher = author.Trim();
                item.Description = desc.Trim();
                item.RequiresAdmin = true;
                item.Id = "ScheduledTask|" + taskPath;

                string resolvedExe = CommandLineParser.ResolveExecutablePath(execPath);
                item.ExecutablePath = resolvedExe;
                item.Arguments = execArgs.Trim();
                item.CommandLine = string.IsNullOrEmpty(item.Arguments)
                    ? resolvedExe
                    : string.Format("\"{0}\" {1}", resolvedExe, item.Arguments);

                CommandLineParser.PopulateFileMetadata(item);
                items.Add(item);
            }
            finally
            {
                ReleaseCom(regInfo);
                ReleaseCom(actions);
                ReleaseCom(triggers);
                ReleaseCom(def);
            }
        }

        private static void ScanUwpStartupApps(List<StartupItem> items)
        {
            try
            {
                using (RegistryKey root = Registry.CurrentUser.OpenSubKey(UwpSystemAppDataSubKey, false))
                {
                    if (root == null)
                    {
                        return;
                    }

                    string[] packages = root.GetSubKeyNames();
                    for (int i = 0; i < packages.Length; i++)
                    {
                        string pkgName = packages[i];
                        using (RegistryKey pkgKey = root.OpenSubKey(pkgName, false))
                        {
                            if (pkgKey == null)
                            {
                                continue;
                            }
                            string[] taskIds = pkgKey.GetSubKeyNames();
                            for (int j = 0; j < taskIds.Length; j++)
                            {
                                try
                                {
                                    string taskId = taskIds[j];
                                    using (RegistryKey taskKey = pkgKey.OpenSubKey(taskId, false))
                                    {
                                        if (taskKey == null)
                                        {
                                            continue;
                                        }
                                        object stateObj = taskKey.GetValue("State");
                                        if (!(stateObj is int))
                                        {
                                            continue;
                                        }

                                        int state = (int)stateObj;
                                        if (state < 0 || state > 4)
                                        {
                                            continue;
                                        }
                                        bool enabled = (state == 2 || state == 4);
                                        bool policyLocked = (state == 3 || state == 4);

                                        StartupItem item = new StartupItem();
                                        item.Category = StartupCategory.UwpApp;
                                        item.Source = StartupSource.UwpApp;
                                        item.SourceLabel = "商店应用 (UWP)";
                                        item.LocationPath = pkgName;
                                        item.RawName = taskId;
                                        item.Name = FormatUwpDisplayName(pkgName, taskId);
                                        item.Enabled = enabled;
                                        item.PolicyLocked = policyLocked;
                                        item.RequiresAdmin = false;
                                        item.FileExists = true;
                                        item.CommandLine = string.Format("UWP 包: {0} ({1})", pkgName, taskId);
                                        item.ExecutablePath = string.Empty;
                                        item.Publisher = ExtractUwpPublisher(pkgName);
                                        item.Description = policyLocked ? "由系统策略锁定状态" : "Microsoft Store 应用自启任务";
                                        item.TriggerNote = "登录后由系统托管启动";
                                        item.Id = string.Format("UwpApp|{0}|{1}", pkgName, taskId);

                                        if (pkgName.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase))
                                        {
                                            item.IsSystemOrDriver = true;
                                        }

                                        items.Add(item);
                                    }
                                }
                                catch
                                {
                                    continue;
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Ignore UWP registry errors
            }
        }

        private static string FormatUwpDisplayName(string packageFamilyName, string taskId)
        {
            if (string.IsNullOrEmpty(packageFamilyName))
            {
                return taskId;
            }
            int underscore = packageFamilyName.LastIndexOf('_');
            string baseName = underscore > 0 ? packageFamilyName.Substring(0, underscore) : packageFamilyName;
            int dot = baseName.IndexOf('.');
            if (dot > 0 && dot + 1 < baseName.Length)
            {
                string shortName = baseName.Substring(dot + 1);
                if (shortName.Length >= 3)
                {
                    return shortName;
                }
            }
            return baseName;
        }

        private static string ExtractUwpPublisher(string packageFamilyName)
        {
            if (string.IsNullOrEmpty(packageFamilyName))
            {
                return string.Empty;
            }
            int dot = packageFamilyName.IndexOf('.');
            if (dot > 0)
            {
                return packageFamilyName.Substring(0, dot);
            }
            return "Microsoft Store";
        }

        public static StartupActionResult SetEnabled(StartupItem item, bool enable)
        {
            if (item == null)
            {
                return StartupActionResult.Fail("未选中启动项。", false);
            }

            try
            {
                switch (item.Source)
                {
                    case StartupSource.RegistryCurrentUserRun:
                        WriteStartupApproved(RegistryHive.CurrentUser, ApprovedRunSubKey, item.RawName, enable);
                        item.Enabled = enable;
                        return StartupActionResult.Ok();

                    case StartupSource.RegistryMachineRun64:
                        WriteStartupApproved(RegistryHive.LocalMachine, ApprovedRunSubKey, item.RawName, enable);
                        item.Enabled = enable;
                        return StartupActionResult.Ok();

                    case StartupSource.RegistryMachineRun32:
                        WriteStartupApproved(RegistryHive.LocalMachine, ApprovedRun32SubKey, item.RawName, enable);
                        item.Enabled = enable;
                        return StartupActionResult.Ok();

                    case StartupSource.RegistryCurrentUserRunOnce:
                        ToggleRunOnceItem(RegistryHive.CurrentUser, RegistryView.Default, RunOnceSubKey, BackupRunOnceSubKey, item, enable);
                        return StartupActionResult.Ok();

                    case StartupSource.RegistryMachineRunOnce64:
                        ToggleRunOnceItem(RegistryHive.LocalMachine, RegistryView.Registry64, RunOnceSubKey, BackupRunOnceSubKey, item, enable);
                        return StartupActionResult.Ok();

                    case StartupSource.RegistryMachineRunOnce32:
                        ToggleRunOnce32Item(item, enable);
                        return StartupActionResult.Ok();

                    case StartupSource.StartupFolderUser:
                        WriteStartupApproved(RegistryHive.CurrentUser, ApprovedFolderSubKey, item.RawName, enable);
                        item.Enabled = enable;
                        return StartupActionResult.Ok();

                    case StartupSource.StartupFolderCommon:
                        ToggleCommonStartupFolder(item, enable);
                        return StartupActionResult.Ok();

                    case StartupSource.ScheduledTask:
                        SetScheduledTaskEnabled(item.RawName, enable);
                        item.Enabled = enable;
                        return StartupActionResult.Ok();

                    case StartupSource.UwpApp:
                        if (item.PolicyLocked)
                        {
                            return StartupActionResult.Fail("该商店应用自启状态受系统策略锁定，无法修改。", false);
                        }
                        SetUwpStartupEnabled(item.LocationPath, item.RawName, enable);
                        item.Enabled = enable;
                        return StartupActionResult.Ok();

                    default:
                        return StartupActionResult.Fail("暂不支持修改该来源的启动状态。", false);
                }
            }
            catch (Exception ex)
            {
                return MapActionException(ex, "修改");
            }
        }

        private static StartupActionResult MapActionException(Exception ex, string actionLabel)
        {
            while (ex is TargetInvocationException && ex.InnerException != null)
            {
                ex = ex.InnerException;
            }
            if (ex is UnauthorizedAccessException)
            {
                return StartupActionResult.Fail("权限不足，需要管理员权限才能" + actionLabel + "此系统级启动项。", true);
            }
            if (ex is SecurityException)
            {
                return StartupActionResult.Fail("安全权限不足，请以管理员身份运行后重试。", true);
            }
            COMException comEx = ex as COMException;
            if (comEx != null)
            {
                bool needAdmin = ((uint)comEx.ErrorCode == 0x80070005u);
                return StartupActionResult.Fail(
                    needAdmin ? "计划任务拒绝访问，需要管理员权限。" : (actionLabel + "失败: " + comEx.Message),
                    needAdmin
                );
            }
            return StartupActionResult.Fail(actionLabel + "失败: " + ex.Message, false);
        }

        private static void WriteStartupApproved(RegistryHive hive, string subKey, string valueName, bool enable)
        {
            RegistryView view = hive == RegistryHive.LocalMachine ? RegistryView.Registry64 : RegistryView.Default;
            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
            using (RegistryKey key = baseKey.CreateSubKey(subKey))
            {
                if (key == null)
                {
                    throw new UnauthorizedAccessException();
                }
                byte[] payload = new byte[12];
                if (enable)
                {
                    payload[0] = 0x02;
                }
                else
                {
                    payload[0] = 0x03;
                    byte[] timeBytes = BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc());
                    Buffer.BlockCopy(timeBytes, 0, payload, 4, 8);
                }
                key.SetValue(valueName, payload, RegistryValueKind.Binary);
            }
        }

        private static void DeleteStartupApprovedValue(RegistryHive hive, string subKey, string valueName)
        {
            try
            {
                RegistryView view = hive == RegistryHive.LocalMachine ? RegistryView.Registry64 : RegistryView.Default;
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey key = baseKey.OpenSubKey(subKey, true))
                {
                    if (key != null && key.GetValue(valueName) != null)
                    {
                        key.DeleteValue(valueName, false);
                    }
                }
            }
            catch
            {
                // Best-effort cleanup
            }
        }

        private static void ToggleCommonStartupFolder(StartupItem item, bool enable)
        {
            // Common startup folder checks both HKLM and HKCU StartupApproved\StartupFolder
            if (enable)
            {
                WriteStartupApproved(RegistryHive.CurrentUser, ApprovedFolderSubKey, item.RawName, true);
                try
                {
                    WriteStartupApproved(RegistryHive.LocalMachine, ApprovedFolderSubKey, item.RawName, true);
                }
                catch (UnauthorizedAccessException)
                {
                    // If HKLM already enables it, HKCU alone suffices; otherwise bubble up
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    using (RegistryKey hklm = baseKey.OpenSubKey(ApprovedFolderSubKey, false))
                    {
                        if (!IsStartupApprovedEnabled(hklm, item.RawName))
                        {
                            throw;
                        }
                    }
                }
            }
            else
            {
                WriteStartupApproved(RegistryHive.CurrentUser, ApprovedFolderSubKey, item.RawName, false);
            }
            item.Enabled = enable;
        }

        private static void MoveRunOnceValue(RegistryKey src, RegistryKey dst, string valueName)
        {
            if (dst == null)
            {
                throw new UnauthorizedAccessException();
            }
            if (src == null)
            {
                throw new InvalidOperationException("找不到对应的 RunOnce 启动项，可能已被执行或删除。");
            }
            object liveVal = src.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (liveVal == null)
            {
                throw new InvalidOperationException("找不到对应的 RunOnce 启动项，可能已被执行或删除。");
            }
            RegistryValueKind kind = src.GetValueKind(valueName);
            if (dst.GetValue(valueName) != null)
            {
                throw new InvalidOperationException("目标位置已存在同名 RunOnce 启动项，为避免覆盖已取消操作。");
            }
            dst.SetValue(valueName, liveVal, kind);
            try
            {
                src.DeleteValue(valueName, true);
            }
            catch
            {
                try { dst.DeleteValue(valueName, false); } catch { }
                throw;
            }
        }

        private static void ToggleRunOnceItem(
            RegistryHive hive,
            RegistryView view,
            string activeSubKey,
            string backupSubKey,
            StartupItem item,
            bool enable)
        {
            string fromKey = enable ? backupSubKey : activeSubKey;
            string toKey = enable ? activeSubKey : backupSubKey;

            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
            using (RegistryKey src = baseKey.OpenSubKey(fromKey, true))
            using (RegistryKey dst = baseKey.CreateSubKey(toKey))
            {
                MoveRunOnceValue(src, dst, item.RawName);
            }

            item.Enabled = enable;
            item.IsRunOnceBackup = !enable;
        }

        private static void ToggleRunOnce32Item(StartupItem item, bool enable)
        {
            using (RegistryKey lm32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
            using (RegistryKey lm64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            {
                if (enable)
                {
                    using (RegistryKey dst = lm32.CreateSubKey(RunOnceSubKey))
                    using (RegistryKey src = lm64.OpenSubKey(BackupRunOnce32SubKey, true))
                    {
                        MoveRunOnceValue(src, dst, item.RawName);
                    }
                }
                else
                {
                    using (RegistryKey dst = lm64.CreateSubKey(BackupRunOnce32SubKey))
                    using (RegistryKey src = lm32.OpenSubKey(RunOnceSubKey, true))
                    {
                        MoveRunOnceValue(src, dst, item.RawName);
                    }
                }
            }
            item.Enabled = enable;
            item.IsRunOnceBackup = !enable;
        }

        private static void SetScheduledTaskEnabled(string taskPath, bool enable)
        {
            int lastSlash = taskPath.LastIndexOf('\\');
            string folderPath = lastSlash > 0 ? taskPath.Substring(0, lastSlash) : "\\";
            string taskName = lastSlash >= 0 ? taskPath.Substring(lastSlash + 1) : taskPath;

            Type serviceType = Type.GetTypeFromProgID("Schedule.Service");
            if (serviceType == null)
            {
                throw new InvalidOperationException("系统计划任务服务不可用。");
            }

            object service = null;
            object folder = null;
            object task = null;
            try
            {
                service = Activator.CreateInstance(serviceType);
                InvokeMethod(service, "Connect");
                folder = InvokeMethod(service, "GetFolder", folderPath);
                task = InvokeMethod(folder, "GetTask", taskName);
                SetProperty(task, "Enabled", enable);
            }
            finally
            {
                ReleaseCom(task);
                ReleaseCom(folder);
                ReleaseCom(service);
            }
        }

        private static void SetUwpStartupEnabled(string packageFamilyName, string taskId, bool enable)
        {
            string fullSubKey = string.Format(@"{0}\{1}\{2}", UwpSystemAppDataSubKey, packageFamilyName, taskId);
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(fullSubKey, true))
            {
                if (key == null)
                {
                    throw new InvalidOperationException("找不到该商店应用的启动配置键。");
                }
                key.SetValue("State", enable ? 2 : 1, RegistryValueKind.DWord);
            }
        }

        private static bool HasUnexpandedEnvVar(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }
            int first = value.IndexOf('%');
            if (first < 0)
            {
                return false;
            }
            int second = value.IndexOf('%', first + 1);
            return second > first + 1;
        }

        public static StartupActionResult AddStartupItem(string name, string exePath, string args, AddStartupTarget target)
        {
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(exePath))
            {
                return StartupActionResult.Fail("名称与程序路径不能为空。", false);
            }

            string trimmedName = name.Trim();
            string cleanExe = exePath.Trim().Trim('"');
            string cleanArgs = (args ?? string.Empty).Trim();
            string cmdLine = string.IsNullOrEmpty(cleanArgs)
                ? string.Format("\"{0}\"", cleanExe)
                : string.Format("\"{0}\" {1}", cleanExe, cleanArgs);

            try
            {
                if (target == AddStartupTarget.RegistryCurrentUserRun)
                {
                    RegistryValueKind kind = HasUnexpandedEnvVar(cmdLine)
                        ? RegistryValueKind.ExpandString
                        : RegistryValueKind.String;
                    using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunSubKey))
                    {
                        if (key == null)
                        {
                            return StartupActionResult.Fail("无法打开注册表 Run 键。", false);
                        }
                        key.SetValue(trimmedName, cmdLine, kind);
                    }
                    DeleteStartupApprovedValue(RegistryHive.CurrentUser, ApprovedRunSubKey, trimmedName);
                    return StartupActionResult.Ok();
                }

                if (target == AddStartupTarget.RegistryMachineRun64)
                {
                    RegistryValueKind kind = HasUnexpandedEnvVar(cmdLine)
                        ? RegistryValueKind.ExpandString
                        : RegistryValueKind.String;
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    using (RegistryKey key = baseKey.CreateSubKey(RunSubKey))
                    {
                        if (key == null)
                        {
                            return StartupActionResult.Fail("无法打开系统注册表 Run 键。", true);
                        }
                        key.SetValue(trimmedName, cmdLine, kind);
                    }
                    DeleteStartupApprovedValue(RegistryHive.LocalMachine, ApprovedRunSubKey, trimmedName);
                    return StartupActionResult.Ok();
                }

                if (target == AddStartupTarget.StartupFolderUser)
                {
                    string folder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                    if (!Directory.Exists(folder))
                    {
                        Directory.CreateDirectory(folder);
                    }
                    string safeFileName = SanitizeFileName(trimmedName) + ".lnk";
                    string lnkPath = Path.Combine(folder, safeFileName);
                    CreateShortcut(lnkPath, cleanExe, cleanArgs);
                    DeleteStartupApprovedValue(RegistryHive.CurrentUser, ApprovedFolderSubKey, safeFileName);
                    return StartupActionResult.Ok();
                }

                return StartupActionResult.Fail("不支持的添加目标。", false);
            }
            catch (UnauthorizedAccessException)
            {
                return StartupActionResult.Fail("权限不足，添加系统级自启项需要管理员权限。", true);
            }
            catch (SecurityException)
            {
                return StartupActionResult.Fail("安全权限不足，请提权后重试。", true);
            }
            catch (Exception ex)
            {
                return StartupActionResult.Fail("添加失败: " + ex.Message, false);
            }
        }

        public static StartupActionResult EditRegistryItem(StartupItem item, string newName, string newCommand)
        {
            if (item == null || item.Category != StartupCategory.Registry)
            {
                return StartupActionResult.Fail("仅支持编辑注册表类型的启动项。", false);
            }
            if (string.IsNullOrEmpty(newName) || string.IsNullOrEmpty(newCommand))
            {
                return StartupActionResult.Fail("名称与启动命令不能为空。", false);
            }

            string cleanName = newName.Trim();
            string cleanCmd = newCommand.Trim();

            try
            {
                RegistryHive hive;
                RegistryView view;
                string subKey;
                string approvedSubKey;
                ResolveRegistryLocation(item, out hive, out view, out subKey, out approvedSubKey);

                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey key = baseKey.OpenSubKey(subKey, true))
                {
                    if (key == null)
                    {
                        return StartupActionResult.Fail("找不到目标注册表键。", false);
                    }
                    bool renamed = !string.Equals(cleanName, item.RawName, StringComparison.OrdinalIgnoreCase);
                    if (renamed && key.GetValue(cleanName) != null)
                    {
                        return StartupActionResult.Fail("已存在同名注册表启动项，请使用其他名称。", false);
                    }
                    RegistryValueKind kind = RegistryValueKind.String;
                    try
                    {
                        if (key.GetValue(item.RawName) != null)
                        {
                            kind = key.GetValueKind(item.RawName);
                        }
                    }
                    catch
                    {
                        kind = RegistryValueKind.String;
                    }
                    key.SetValue(cleanName, cleanCmd, kind);
                    if (renamed)
                    {
                        key.DeleteValue(item.RawName, false);
                        if (!string.IsNullOrEmpty(approvedSubKey))
                        {
                            MigrateStartupApprovedName(hive, approvedSubKey, item.RawName, cleanName);
                        }
                    }
                }
                return StartupActionResult.Ok();
            }
            catch (UnauthorizedAccessException)
            {
                return StartupActionResult.Fail("权限不足，需要管理员权限才能编辑系统级启动项。", true);
            }
            catch (SecurityException)
            {
                return StartupActionResult.Fail("安全权限不足，请以管理员身份运行后重试。", true);
            }
            catch (Exception ex)
            {
                return StartupActionResult.Fail("编辑失败: " + ex.Message, false);
            }
        }

        private static void MigrateStartupApprovedName(RegistryHive hive, string approvedSubKey, string oldName, string newName)
        {
            try
            {
                RegistryView view = hive == RegistryHive.LocalMachine ? RegistryView.Registry64 : RegistryView.Default;
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey key = baseKey.OpenSubKey(approvedSubKey, true))
                {
                    if (key == null)
                    {
                        return;
                    }
                    object val = key.GetValue(oldName);
                    if (val != null)
                    {
                        key.SetValue(newName, val, RegistryValueKind.Binary);
                        key.DeleteValue(oldName, false);
                    }
                    else
                    {
                        key.DeleteValue(newName, false);
                    }
                }
            }
            catch
            {
                // Best-effort migration
            }
        }

        public static StartupActionResult DeleteItem(StartupItem item)
        {
            if (item == null)
            {
                return StartupActionResult.Fail("未选中启动项。", false);
            }

            try
            {
                if (item.Category == StartupCategory.Registry)
                {
                    RegistryHive hive;
                    RegistryView view;
                    string subKey;
                    string approvedSubKey;
                    ResolveRegistryLocation(item, out hive, out view, out subKey, out approvedSubKey);

                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                    using (RegistryKey key = baseKey.OpenSubKey(subKey, true))
                    {
                        if (key != null)
                        {
                            key.DeleteValue(item.RawName, false);
                        }
                    }
                    if (!string.IsNullOrEmpty(approvedSubKey))
                    {
                        DeleteStartupApprovedValue(hive, approvedSubKey, item.RawName);
                    }
                    return StartupActionResult.Ok();
                }

                if (item.Category == StartupCategory.StartupFolder)
                {
                    string filePath = Path.Combine(item.LocationPath, item.RawName);
                    if (File.Exists(filePath))
                    {
                        File.Delete(filePath);
                    }
                    if (item.Source == StartupSource.StartupFolderUser)
                    {
                        DeleteStartupApprovedValue(RegistryHive.CurrentUser, ApprovedFolderSubKey, item.RawName);
                    }
                    else
                    {
                        DeleteStartupApprovedValue(RegistryHive.CurrentUser, ApprovedFolderSubKey, item.RawName);
                        DeleteStartupApprovedValue(RegistryHive.LocalMachine, ApprovedFolderSubKey, item.RawName);
                    }
                    return StartupActionResult.Ok();
                }

                if (item.Category == StartupCategory.ScheduledTask)
                {
                    DeleteScheduledTask(item.RawName);
                    return StartupActionResult.Ok();
                }

                if (item.Category == StartupCategory.UwpApp)
                {
                    return StartupActionResult.Fail("微软商店应用注册自启无法直接删除条目，请使用「禁用」功能。", false);
                }

                return StartupActionResult.Fail("不支持删除该类型启动项。", false);
            }
            catch (Exception ex)
            {
                return MapActionException(ex, "删除");
            }
        }

        private static void DeleteScheduledTask(string taskPath)
        {
            int lastSlash = taskPath.LastIndexOf('\\');
            string folderPath = lastSlash > 0 ? taskPath.Substring(0, lastSlash) : "\\";
            string taskName = lastSlash >= 0 ? taskPath.Substring(lastSlash + 1) : taskPath;

            Type serviceType = Type.GetTypeFromProgID("Schedule.Service");
            if (serviceType == null)
            {
                throw new InvalidOperationException("系统计划任务服务不可用。");
            }

            object service = null;
            object folder = null;
            try
            {
                service = Activator.CreateInstance(serviceType);
                InvokeMethod(service, "Connect");
                folder = InvokeMethod(service, "GetFolder", folderPath);
                InvokeMethod(folder, "DeleteTask", taskName, 0);
            }
            finally
            {
                ReleaseCom(folder);
                ReleaseCom(service);
            }
        }

        private static void ResolveRegistryLocation(
            StartupItem item,
            out RegistryHive hive,
            out RegistryView view,
            out string subKey,
            out string approvedSubKey)
        {
            approvedSubKey = null;
            switch (item.Source)
            {
                case StartupSource.RegistryCurrentUserRun:
                    hive = RegistryHive.CurrentUser;
                    view = RegistryView.Default;
                    subKey = RunSubKey;
                    approvedSubKey = ApprovedRunSubKey;
                    break;
                case StartupSource.RegistryCurrentUserRunOnce:
                    hive = RegistryHive.CurrentUser;
                    view = RegistryView.Default;
                    subKey = item.IsRunOnceBackup ? BackupRunOnceSubKey : RunOnceSubKey;
                    break;
                case StartupSource.RegistryMachineRun64:
                    hive = RegistryHive.LocalMachine;
                    view = RegistryView.Registry64;
                    subKey = RunSubKey;
                    approvedSubKey = ApprovedRunSubKey;
                    break;
                case StartupSource.RegistryMachineRun32:
                    hive = RegistryHive.LocalMachine;
                    view = RegistryView.Registry32;
                    subKey = RunSubKey;
                    approvedSubKey = ApprovedRun32SubKey;
                    break;
                case StartupSource.RegistryMachineRunOnce64:
                    hive = RegistryHive.LocalMachine;
                    view = RegistryView.Registry64;
                    subKey = item.IsRunOnceBackup ? BackupRunOnceSubKey : RunOnceSubKey;
                    break;
                case StartupSource.RegistryMachineRunOnce32:
                    hive = RegistryHive.LocalMachine;
                    view = item.IsRunOnceBackup ? RegistryView.Registry64 : RegistryView.Registry32;
                    subKey = item.IsRunOnceBackup ? BackupRunOnce32SubKey : RunOnceSubKey;
                    break;
                default:
                    throw new InvalidOperationException("无效的注册表来源。");
            }
        }

        public static bool OpenFileLocation(StartupItem item)
        {
            if (item == null || string.IsNullOrEmpty(item.ExecutablePath))
            {
                return false;
            }
            try
            {
                if (File.Exists(item.ExecutablePath))
                {
                    Process.Start("explorer.exe", string.Format("/select,\"{0}\"", item.ExecutablePath));
                    return true;
                }
                string dir = Path.GetDirectoryName(item.ExecutablePath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    Process.Start("explorer.exe", string.Format("\"{0}\"", dir));
                    return true;
                }
            }
            catch
            {
                // Ignore explorer failure
            }
            return false;
        }

        public static bool OpenSourceLocation(StartupItem item)
        {
            if (item == null)
            {
                return false;
            }
            try
            {
                if (item.Category == StartupCategory.StartupFolder && Directory.Exists(item.LocationPath))
                {
                    Process.Start("explorer.exe", string.Format("\"{0}\"", item.LocationPath));
                    return true;
                }
                if (item.Category == StartupCategory.ScheduledTask)
                {
                    Process.Start("taskschd.msc");
                    return true;
                }
                if (item.Category == StartupCategory.Registry)
                {
                    using (RegistryKey regeditKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Applets\Regedit"))
                    {
                        if (regeditKey != null)
                        {
                            regeditKey.SetValue("LastKey", @"计算机\" + item.LocationPath, RegistryValueKind.String);
                        }
                    }
                    Process.Start("regedit.exe");
                    return true;
                }
            }
            catch
            {
                // Ignore failure
            }
            return false;
        }

        public static bool LaunchItemNow(StartupItem item, out string error)
        {
            error = string.Empty;
            if (item == null || item.Category == StartupCategory.UwpApp)
            {
                error = "商店应用自启任务请从开始菜单直接启动。";
                return false;
            }
            if (string.IsNullOrEmpty(item.ExecutablePath) || !File.Exists(item.ExecutablePath))
            {
                error = "目标可执行文件不存在，无法启动。";
                return false;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = item.ExecutablePath;
                psi.Arguments = item.Arguments ?? string.Empty;
                string workDir = Path.GetDirectoryName(item.ExecutablePath);
                if (!string.IsNullOrEmpty(workDir) && Directory.Exists(workDir))
                {
                    psi.WorkingDirectory = workDir;
                }
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static void ExportBackupToFile(List<StartupItem> items, string filePath)
        {
            StringBuilder sb = new StringBuilder(4096);
            sb.AppendLine("; LiteStart 轻启 - 开机自启项备份快照");
            sb.AppendLine("; 导出时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("; 总条目数: " + items.Count.ToString());
            sb.AppendLine();

            for (int i = 0; i < items.Count; i++)
            {
                StartupItem it = items[i];
                sb.AppendLine("[Item." + i.ToString() + "]");
                sb.AppendLine("Name=" + it.Name);
                sb.AppendLine("Enabled=" + (it.Enabled ? "1" : "0"));
                sb.AppendLine("Source=" + it.SourceLabel);
                sb.AppendLine("Location=" + it.LocationPath);
                sb.AppendLine("RawName=" + it.RawName);
                sb.AppendLine("Command=" + it.CommandLine);
                sb.AppendLine("FileExists=" + (it.FileExists ? "1" : "0"));
                sb.AppendLine("Publisher=" + it.Publisher);
                sb.AppendLine();
            }

            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(false));
        }

        private static bool TryResolveShortcut(string lnkPath, out string targetPath, out string args, out string description)
        {
            targetPath = string.Empty;
            args = string.Empty;
            description = string.Empty;

            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
            {
                return false;
            }

            object shell = null;
            object shortcut = null;
            try
            {
                shell = Activator.CreateInstance(shellType);
                shortcut = InvokeMethod(shell, "CreateShortcut", lnkPath);
                if (shortcut == null)
                {
                    return false;
                }
                targetPath = Convert.ToString(GetProperty(shortcut, "TargetPath")) ?? string.Empty;
                args = Convert.ToString(GetProperty(shortcut, "Arguments")) ?? string.Empty;
                description = Convert.ToString(GetProperty(shortcut, "Description")) ?? string.Empty;
                return !string.IsNullOrEmpty(targetPath);
            }
            catch
            {
                return false;
            }
            finally
            {
                ReleaseCom(shortcut);
                ReleaseCom(shell);
            }
        }

        private static void CreateShortcut(string lnkPath, string targetPath, string args)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
            {
                throw new InvalidOperationException("WScript.Shell COM 组件不可用。");
            }

            object shell = null;
            object shortcut = null;
            try
            {
                shell = Activator.CreateInstance(shellType);
                shortcut = InvokeMethod(shell, "CreateShortcut", lnkPath);
                SetProperty(shortcut, "TargetPath", targetPath);
                if (!string.IsNullOrEmpty(args))
                {
                    SetProperty(shortcut, "Arguments", args);
                }
                string dir = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    SetProperty(shortcut, "WorkingDirectory", dir);
                }
                InvokeMethod(shortcut, "Save");
            }
            finally
            {
                ReleaseCom(shortcut);
                ReleaseCom(shell);
            }
        }

        private static string SanitizeFileName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                char ch = name[i];
                bool bad = false;
                for (int j = 0; j < invalid.Length; j++)
                {
                    if (ch == invalid[j])
                    {
                        bad = true;
                        break;
                    }
                }
                sb.Append(bad ? '_' : ch);
            }
            string res = sb.ToString().Trim();
            return res.Length == 0 ? "StartupItem" : res;
        }

        private static object InvokeMethod(object target, string methodName, params object[] args)
        {
            return target.GetType().InvokeMember(
                methodName,
                BindingFlags.InvokeMethod | BindingFlags.Public | BindingFlags.Instance,
                null,
                target,
                args
            );
        }

        private static object GetProperty(object target, string propName)
        {
            return target.GetType().InvokeMember(
                propName,
                BindingFlags.GetProperty | BindingFlags.Public | BindingFlags.Instance,
                null,
                target,
                null
            );
        }

        private static object GetIndexedProperty(object target, string propName, object index)
        {
            return target.GetType().InvokeMember(
                propName,
                BindingFlags.GetProperty | BindingFlags.Public | BindingFlags.Instance,
                null,
                target,
                new object[] { index }
            );
        }

        private static void SetProperty(object target, string propName, object value)
        {
            target.GetType().InvokeMember(
                propName,
                BindingFlags.SetProperty | BindingFlags.Public | BindingFlags.Instance,
                null,
                target,
                new object[] { value }
            );
        }

        private static void ReleaseCom(object comObj)
        {
            if (comObj != null && Marshal.IsComObject(comObj))
            {
                try
                {
                    Marshal.FinalReleaseComObject(comObj);
                }
                catch
                {
                    // Ignore release failure
                }
            }
        }
    }
}
