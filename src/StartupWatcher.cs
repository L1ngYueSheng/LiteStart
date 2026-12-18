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
                if (Environment.Is64BitOperatingSystem)
                {
                    StartRegistryWatch(
                        NativeMethods.HKEY_LOCAL_MACHINE,
                        RunSubKey,
                        NativeMethods.KEY_NOTIFY | NativeMethods.KEY_WOW64_32KEY
                    );
                }

                StartFolderWatch(Environment.GetFolderPath(Environment.SpecialFolder.Startup));
                StartFolderWatch(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup));
            }
        }

        public void Stop()
        {
            System.Threading.Timer timerToDispose;
            List<RegWatchSlot> slotsToDispose;
            List<FileSystemWatcher> watchersToDispose;

            lock (_syncLock)
            {
                _running = false;
                timerToDispose = _debounceTimer;
                _debounceTimer = null;

                slotsToDispose = new List<RegWatchSlot>(_regSlots);
                _regSlots.Clear();

                watchersToDispose = new List<FileSystemWatcher>(_folderWatchers);
                _folderWatchers.Clear();
            }

            if (timerToDispose != null)
            {
                try
                {
                    using (ManualResetEvent done = new ManualResetEvent(false))
                    {
                        if (timerToDispose.Dispose(done))
                        {
                            done.WaitOne(2000);
                        }
                    }
                }
                catch
                {
                    // Ignore timer dispose failure
                }
            }

            for (int i = 0; i < slotsToDispose.Count; i++)
            {
                CloseWatchSlot(slotsToDispose[i]);
            }

            for (int i = 0; i < watchersToDispose.Count; i++)
            {
                try
                {
                    watchersToDispose[i].EnableRaisingEvents = false;
                    watchersToDispose[i].Dispose();
                }
                catch
                {
                    // Ignore dispose failure
                }
            }
        }

        private static void CloseWatchSlot(RegWatchSlot slot)
        {
            if (slot == null)
            {
                return;
            }
            if (slot.WaitHandle != null)
            {
                try
                {
                    using (ManualResetEvent done = new ManualResetEvent(false))
                    {
                        if (slot.WaitHandle.Unregister(done))
                        {
                            done.WaitOne(2000);
                        }
                    }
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
                true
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
            uint baseFilter = NativeMethods.REG_NOTIFY_CHANGE_NAME | NativeMethods.REG_NOTIFY_CHANGE_LAST_SET;
            int rc = NativeMethods.RegNotifyChangeKeyValue(
                slot.HKey,
                false,
                baseFilter | NativeMethods.REG_NOTIFY_THREAD_AGNOSTIC,
                slot.WaitEvent.SafeWaitHandle.DangerousGetHandle(),
                true
            );
            if (rc == NativeMethods.ERROR_INVALID_PARAMETER)
            {
                rc = NativeMethods.RegNotifyChangeKeyValue(
                    slot.HKey,
                    false,
                    baseFilter,
                    slot.WaitEvent.SafeWaitHandle.DangerousGetHandle(),
                    true
                );
            }
            return rc == 0;
        }

        private void OnRegistrySignaled(object state, bool timedOut)
        {
            if (timedOut)
            {
                return;
            }

            RegWatchSlot slot = state as RegWatchSlot;
            RegWatchSlot deadSlot = null;
            lock (_syncLock)
            {
                if (_disposed || !_running || slot == null || slot.HKey == IntPtr.Zero || !_regSlots.Contains(slot))
                {
                    return;
                }
                if (ArmRegistryNotify(slot))
                {
                    slot.WaitHandle = ThreadPool.RegisterWaitForSingleObject(
                        slot.WaitEvent,
                        OnRegistrySignaled,
                        slot,
                        -1,
                        true
                    );
                }
                else
                {
                    _regSlots.Remove(slot);
                    slot.WaitHandle = null;
                    deadSlot = slot;
                }
            }

            if (deadSlot != null)
            {
                CloseWatchSlot(deadSlot);
                return;
            }

            ScheduleDebouncedCallback();
        }

        private void StartFolderWatch(string folderPath)
        {
            if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath))
            {
                return;
            }

            FileSystemWatcher watcher = null;
            try
            {
                watcher = new FileSystemWatcher(folderPath);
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
                if (watcher != null)
                {
                    try { watcher.Dispose(); } catch { }
                }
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
