using System;
using System.Runtime.InteropServices;

namespace LiteStart
{
    internal static class NativeMethods
    {
        internal const int ATTACH_PARENT_PROCESS = -1;

        internal static readonly UIntPtr HKEY_CURRENT_USER = new UIntPtr(0x80000001u);
        internal static readonly UIntPtr HKEY_LOCAL_MACHINE = new UIntPtr(0x80000002u);

        internal const uint KEY_NOTIFY = 0x0010u;
        internal const uint KEY_WOW64_64KEY = 0x0100u;
        internal const uint KEY_WOW64_32KEY = 0x0200u;
        internal const uint REG_NOTIFY_CHANGE_NAME = 0x00000001u;
        internal const uint REG_NOTIFY_CHANGE_LAST_SET = 0x00000004u;
        internal const uint REG_NOTIFY_THREAD_AGNOSTIC = 0x10000000u;
        internal const int ERROR_INVALID_PARAMETER = 87;

        internal const uint SHGFI_ICON = 0x000000100u;
        internal const uint SHGFI_LARGEICON = 0x000000000u;
        internal const uint SHGFI_SMALLICON = 0x000000001u;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct SHFILEINFOW
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr SHGetFileInfoW(
            string pszPath,
            uint dwFileAttributes,
            ref SHFILEINFOW psfi,
            uint cbFileInfo,
            uint uFlags
        );

        [DllImport("kernel32.dll")]
        internal static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool AttachConsole(int dwProcessId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetProcessDpiAwarenessContext(IntPtr dpiFlag);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        internal static extern int RegOpenKeyExW(
            UIntPtr hKey,
            string lpSubKey,
            uint ulOptions,
            uint samDesired,
            out IntPtr phkResult
        );

        [DllImport("advapi32.dll")]
        internal static extern int RegNotifyChangeKeyValue(
            IntPtr hKey,
            [MarshalAs(UnmanagedType.Bool)] bool bWatchSubtree,
            uint dwNotifyFilter,
            IntPtr hEvent,
            [MarshalAs(UnmanagedType.Bool)] bool fAsynchronous
        );

        [DllImport("advapi32.dll")]
        internal static extern int RegCloseKey(IntPtr hKey);

        internal static void EnableDpiAwareness()
        {
            try
            {
                // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4
                if (!SetProcessDpiAwarenessContext(new IntPtr(-4)))
                {
                    SetProcessDPIAware();
                }
            }
            catch
            {
                try
                {
                    SetProcessDPIAware();
                }
                catch
                {
                    // Ignore on older environments
                }
            }
        }
    }
}
