using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace LiteStart
{
    internal sealed class StartupWatcher : IDisposable
    {
        private const string RunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const int DebounceMs = 1500;

        private sealed class RegWatchSlot
        {
            public IntPtr HKey;
            public ManualResetEvent WaitEvent;
            public RegisteredWaitHandle WaitHandle;
        }

        private readonly object _syncLock = new object();
        private readonly List<RegWatchSlot> _regSlots = new List<RegWatchSlot>();
        private readonly List<FileSystemWatcher> _folderWatchers = new List<FileSystemWatcher>();
        private System.Threading.Timer _debounceTimer;
        private bool _running;
        private bool _disposed;

        public event Action StartupSourcesChanged;

        public void Start()
        {
            lock (_syncLock)
            {
                if (_disposed || _running)
                {
                    return;
                }
                _running = true;

                StartRegistryWatch(NativeMethods.HKEY_CURRENT_USER, RunSubKey, NativeMethods.KEY_NOTIFY);
                StartRegistryWatch(
                    NativeMethods.HKEY_LOCAL_MACHINE,
                    RunSubKey,
                    NativeMethods.KEY_NOTIFY | NativeMethods.KEY_WOW64_64KEY
                );

                StartFolderWatch(Environment.GetFolderPath(Environment.SpecialFolder.Startup));
                StartFolderWatch(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup));
            }
        }

        public void Stop()
        {
            lock (_syncLock)
            {
                _running = false;
                if (_debounceTimer != null)
                {
                    _debounceTimer.Dispose();
                    _debounceTimer = null;
                }

                for (int i = 0; i < _regSlots.Count; i++)
                {
                    RegWatchSlot slot = _regSlots[i];
                    if (slot.WaitHandle != null)
                    {
                        try
                        {
                            slot.WaitHandle.Unregister(null);
                        }
                        catch
                        {
                            // Ignore unregister failure
                        }
                        slot.WaitHandle = null;
                    }
                    if (slot.HKey != IntPtr.Zero)
                    {
                        try
                        {
                            NativeMethods.RegCloseKey(slot.HKey);
                        }
                        catch
                        {
                            // Ignore close failure
                        }
                        slot.HKey = IntPtr.Zero;
                    }
                    if (slot.WaitEvent != null)
                    {
                        try
                        {
                            slot.WaitEvent.Close();
                        }
                        catch
                        {
                            // Ignore close failure
                        }
                        slot.WaitEvent = null;
                    }
                }
                _regSlots.Clear();

                for (int i = 0; i < _folderWatchers.Count; i++)
                {
                    try
                    {
                        _folderWatchers[i].EnableRaisingEvents = false;
                        _folderWatchers[i].Dispose();
                    }
                    catch
                    {
                        // Ignore dispose failure
                    }
                }
                _folderWatchers.Clear();
            }
        }

        private void StartRegistryWatch(UIntPtr rootHive, string subKey, uint samDesired)
        {
            IntPtr hKey;
            int rc = NativeMethods.RegOpenKeyExW(rootHive, subKey, 0u, samDesired, out hKey);
            if (rc != 0 || hKey == IntPtr.Zero)
            {
                return;
            }

            RegWatchSlot slot = new RegWatchSlot();
            slot.HKey = hKey;
            slot.WaitEvent = new ManualResetEvent(false);

            if (!ArmRegistryNotify(slot))
            {
                NativeMethods.RegCloseKey(slot.HKey);
                slot.WaitEvent.Close();
                return;
            }

            slot.WaitHandle = ThreadPool.RegisterWaitForSingleObject(
                slot.WaitEvent,
                OnRegistrySignaled,
                slot,
                -1,
                false
            );
            _regSlots.Add(slot);
        }

        private bool ArmRegistryNotify(RegWatchSlot slot)
        {
            if (slot == null || slot.HKey == IntPtr.Zero || slot.WaitEvent == null)
            {
                return false;
            }
            slot.WaitEvent.Reset();
            uint filter = NativeMethods.REG_NOTIFY_CHANGE_NAME | NativeMethods.REG_NOTIFY_CHANGE_LAST_SET;
            int rc = NativeMethods.RegNotifyChangeKeyValue(
                slot.HKey,
                false,
                filter,
                slot.WaitEvent.SafeWaitHandle.DangerousGetHandle(),
                true
            );
            return rc == 0;
        }

        private void OnRegistrySignaled(object state, bool timedOut)
        {
            if (timedOut)
            {
                return;
            }

            RegWatchSlot slot = state as RegWatchSlot;
            lock (_syncLock)
            {
                if (_disposed || !_running || slot == null || slot.HKey == IntPtr.Zero)
                {
                    return;
                }
                ArmRegistryNotify(slot);
            }

            ScheduleDebouncedCallback();
        }

        private void StartFolderWatch(string folderPath)
        {
            if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath))
            {
                return;
            }

            try
            {
                FileSystemWatcher watcher = new FileSystemWatcher(folderPath);
                watcher.IncludeSubdirectories = false;
                watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite;
                watcher.Created += OnFolderChanged;
                watcher.Deleted += OnFolderChanged;
                watcher.Renamed += OnFolderRenamed;
                watcher.EnableRaisingEvents = true;
                _folderWatchers.Add(watcher);
            }
            catch
            {
                // Ignore folder watch error
            }
        }

        private void OnFolderChanged(object sender, FileSystemEventArgs e)
        {
            ScheduleDebouncedCallback();
        }

        private void OnFolderRenamed(object sender, RenamedEventArgs e)
        {
            ScheduleDebouncedCallback();
        }

        private void ScheduleDebouncedCallback()
        {
            lock (_syncLock)
            {
                if (_disposed || !_running)
                {
                    return;
                }
                if (_debounceTimer == null)
                {
                    _debounceTimer = new System.Threading.Timer(OnDebounceTick, null, DebounceMs, Timeout.Infinite);
                }
                else
                {
                    _debounceTimer.Change(DebounceMs, Timeout.Infinite);
                }
            }
        }

        private void OnDebounceTick(object state)
        {
            Action handler;
            lock (_syncLock)
            {
                if (_disposed || !_running)
                {
                    return;
                }
                handler = StartupSourcesChanged;
            }

            if (handler != null)
            {
                try
                {
                    handler();
                }
                catch
                {
                    // Ignore subscriber failure
                }
            }
        }

        public void Dispose()
        {
            lock (_syncLock)
            {
                if (_disposed)
                {
                    return;
                }
                _disposed = true;
            }
            Stop();
        }
    }
}
