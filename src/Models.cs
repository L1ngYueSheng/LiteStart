using System;
using System.Collections.Generic;

namespace LiteStart
{
    internal enum StartupCategory
    {
        Registry = 0,
        StartupFolder = 1,
        ScheduledTask = 2,
        UwpApp = 3
    }

    internal enum StartupSource
    {
        RegistryCurrentUserRun = 0,
        RegistryCurrentUserRunOnce = 1,
        RegistryMachineRun64 = 2,
        RegistryMachineRun32 = 3,
        RegistryMachineRunOnce64 = 4,
        RegistryMachineRunOnce32 = 5,
        StartupFolderUser = 6,
        StartupFolderCommon = 7,
        ScheduledTask = 8,
        UwpApp = 9
    }

    internal enum AddStartupTarget
    {
        RegistryCurrentUserRun = 0,
        RegistryMachineRun64 = 1,
        StartupFolderUser = 2
    }

    internal sealed class StartupItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string RawName { get; set; }
        public StartupCategory Category { get; set; }
        public StartupSource Source { get; set; }
        public string SourceLabel { get; set; }
        public string LocationPath { get; set; }
        public string CommandLine { get; set; }
        public string ExecutablePath { get; set; }
        public string Arguments { get; set; }
        public string Publisher { get; set; }
        public string Description { get; set; }
        public bool Enabled { get; set; }
        public bool PolicyLocked { get; set; }
        public bool RequiresAdmin { get; set; }
        public bool FileExists { get; set; }
        public bool IsSystemOrDriver { get; set; }
        public bool IsRunOnceBackup { get; set; }
        public string TriggerNote { get; set; }

        public StartupItem()
        {
            Id = string.Empty;
            Name = string.Empty;
            RawName = string.Empty;
            SourceLabel = string.Empty;
            LocationPath = string.Empty;
            CommandLine = string.Empty;
            ExecutablePath = string.Empty;
            Arguments = string.Empty;
            Publisher = string.Empty;
            Description = string.Empty;
            FileExists = true;
            TriggerNote = string.Empty;
        }
    }

    internal sealed class StartupActionResult
    {
        public bool Success { get; set; }
        public bool RequiresElevation { get; set; }
        public string ErrorMessage { get; set; }

        public static StartupActionResult Ok()
        {
            StartupActionResult r = new StartupActionResult();
            r.Success = true;
            r.ErrorMessage = string.Empty;
            return r;
        }

        public static StartupActionResult Fail(string message, bool requiresElevation)
        {
            StartupActionResult r = new StartupActionResult();
            r.Success = false;
            r.RequiresElevation = requiresElevation;
            r.ErrorMessage = message ?? string.Empty;
            return r;
        }
    }

    internal sealed class OperationHistoryItem
    {
        public string TimeText { get; set; }
        public string Action { get; set; }
        public string ItemName { get; set; }
        public string SourceLabel { get; set; }
        public string Detail { get; set; }

        public OperationHistoryItem()
        {
            TimeText = string.Empty;
            Action = string.Empty;
            ItemName = string.Empty;
            SourceLabel = string.Empty;
            Detail = string.Empty;
        }
    }

    internal sealed class AppConfig
    {
        public bool CloseToTray { get; set; }
        public bool ShowTrayNotifications { get; set; }
        public bool AutoStartWithWindows { get; set; }
        public bool ShowSystemScheduledTasks { get; set; }
        public bool MonitorNewStartups { get; set; }
        public HashSet<string> KnownStartupKeys { get; set; }
        public List<OperationHistoryItem> History { get; set; }

        public AppConfig()
        {
            CloseToTray = true;
            ShowTrayNotifications = true;
            AutoStartWithWindows = false;
            ShowSystemScheduledTasks = false;
            MonitorNewStartups = false;
            KnownStartupKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            History = new List<OperationHistoryItem>();
        }
    }
}
