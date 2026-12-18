using System;
using System.Diagnostics;
using System.IO;

namespace LiteStart
{
    internal static class CommandLineParser
    {
        private static readonly string[] KnownExtensions = new string[]
        {
            ".exe", ".bat", ".cmd", ".com", ".vbs", ".js", ".msc", ".ps1", ".lnk"
        };

        private static readonly string[] SystemPatterns = new string[]
        {
            "securityhealth", "windows defender", "msmpeng", "realtek", "nvidia",
            "amd", "radeon", "intel", "igfx", "synaptics", "elan", "nahimic",
            "dolby", "waves", "conexant", "onedrive", "ctfmon"
        };

        public static void ParseCommand(string rawCommand, out string executablePath, out string arguments)
        {
            executablePath = string.Empty;
            arguments = string.Empty;

            if (string.IsNullOrEmpty(rawCommand))
            {
                return;
            }

            string trimmed = Environment.ExpandEnvironmentVariables(rawCommand.Trim());
            if (trimmed.Length == 0)
            {
                return;
            }

            if (trimmed[0] == '"')
            {
                int endQuote = trimmed.IndexOf('"', 1);
                if (endQuote > 1)
                {
                    executablePath = ResolveExecutablePath(trimmed.Substring(1, endQuote - 1).Trim());
                    if (endQuote + 1 < trimmed.Length)
                    {
                        arguments = trimmed.Substring(endQuote + 1).Trim();
                    }
                    return;
                }
            }

            string direct = ResolveExecutablePath(trimmed);
            if (!string.IsNullOrEmpty(direct) && File.Exists(direct))
            {
                executablePath = direct;
                return;
            }

            string lower = trimmed.ToLowerInvariant();
            for (int i = 0; i < KnownExtensions.Length; i++)
            {
                string ext = KnownExtensions[i];
                int idx = 0;
                while (idx < lower.Length)
                {
                    int hit = lower.IndexOf(ext, idx, StringComparison.Ordinal);
                    if (hit < 0)
                    {
                        break;
                    }
                    int splitPos = hit + ext.Length;
                    if (splitPos == trimmed.Length || char.IsWhiteSpace(trimmed[splitPos]))
                    {
                        string candidate = trimmed.Substring(0, splitPos).Trim();
                        string resolved = ResolveExecutablePath(candidate);
                        if (File.Exists(resolved))
                        {
                            executablePath = resolved;
                            if (splitPos < trimmed.Length)
                            {
                                arguments = trimmed.Substring(splitPos).Trim();
                            }
                            return;
                        }
                    }
                    idx = hit + 1;
                }
            }

            int firstSpace = trimmed.IndexOf(' ');
            if (firstSpace > 0)
            {
                executablePath = ResolveExecutablePath(trimmed.Substring(0, firstSpace).Trim());
                arguments = trimmed.Substring(firstSpace + 1).Trim();
            }
            else
            {
                executablePath = ResolveExecutablePath(trimmed);
            }
        }

        public static string ResolveExecutablePath(string rawPath)
        {
            if (string.IsNullOrEmpty(rawPath))
            {
                return string.Empty;
            }

            string cleaned = Environment.ExpandEnvironmentVariables(rawPath.Trim().Trim('"'));
            if (cleaned.Length == 0)
            {
                return string.Empty;
            }

            try
            {
                if (Path.IsPathRooted(cleaned))
                {
                    return cleaned;
                }
            }
            catch (ArgumentException)
            {
                return cleaned;
            }
            catch (NotSupportedException)
            {
                return cleaned;
            }
            catch (PathTooLongException)
            {
                return cleaned;
            }

            // Bare executable name (e.g. cmd.exe, rundll32.exe, powershell.exe)
            string[] searchRoots = new string[]
            {
                Environment.SystemDirectory,
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"System32\WindowsPowerShell\v1.0")
            };

            for (int i = 0; i < searchRoots.Length; i++)
            {
                string root = searchRoots[i];
                if (string.IsNullOrEmpty(root))
                {
                    continue;
                }
                try
                {
                    string probe = Path.Combine(root, cleaned);
                    if (File.Exists(probe))
                    {
                        return probe;
                    }
                    if (Path.GetExtension(cleaned).Length == 0)
                    {
                        string exeProbe = probe + ".exe";
                        if (File.Exists(exeProbe))
                        {
                            return exeProbe;
                        }
                    }
                }
                catch (ArgumentException)
                {
                    return cleaned;
                }
                catch (NotSupportedException)
                {
                    return cleaned;
                }
                catch (PathTooLongException)
                {
                    return cleaned;
                }
            }

            string pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(pathEnv))
            {
                string[] dirs = pathEnv.Split(';');
                for (int i = 0; i < dirs.Length; i++)
                {
                    string dir = dirs[i].Trim();
                    if (dir.Length == 0)
                    {
                        continue;
                    }
                    try
                    {
                        string probe = Path.Combine(dir, cleaned);
                        if (File.Exists(probe))
                        {
                            return probe;
                        }
                        if (Path.GetExtension(cleaned).Length == 0 && File.Exists(probe + ".exe"))
                        {
                            return probe + ".exe";
                        }
                    }
                    catch
                    {
                        // Ignore malformed PATH entry
                    }
                }
            }

            return cleaned;
        }

        public static void PopulateFileMetadata(StartupItem item)
        {
            if (item == null)
            {
                return;
            }

            if (item.Category == StartupCategory.UwpApp)
            {
                item.FileExists = true;
                return;
            }

            string exe = item.ExecutablePath;
            if (string.IsNullOrEmpty(exe))
            {
                item.FileExists = false;
                return;
            }

            try
            {
                item.FileExists = File.Exists(exe);
            }
            catch
            {
                item.FileExists = false;
            }

            if (!item.FileExists)
            {
                return;
            }

            try
            {
                FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(exe);
                if (!string.IsNullOrEmpty(fvi.CompanyName) && string.IsNullOrEmpty(item.Publisher))
                {
                    item.Publisher = fvi.CompanyName.Trim();
                }
                if (!string.IsNullOrEmpty(fvi.FileDescription) && string.IsNullOrEmpty(item.Description))
                {
                    item.Description = fvi.FileDescription.Trim();
                }
            }
            catch
            {
                // Ignore unreadable version info
            }

            DetectSystemOrDriver(item);
        }

        private static void DetectSystemOrDriver(StartupItem item)
        {
            string combined = string.Format(
                "{0} {1} {2} {3}",
                item.Name,
                item.Publisher,
                item.ExecutablePath,
                item.Description
            ).ToLowerInvariant();

            if (combined.IndexOf("microsoft corporation", StringComparison.Ordinal) >= 0 &&
                (combined.IndexOf("\\windows\\", StringComparison.Ordinal) >= 0 ||
                 combined.IndexOf("securityhealth", StringComparison.Ordinal) >= 0 ||
                 combined.IndexOf("onedrive", StringComparison.Ordinal) >= 0))
            {
                item.IsSystemOrDriver = true;
                return;
            }

            for (int i = 0; i < SystemPatterns.Length; i++)
            {
                if (combined.IndexOf(SystemPatterns[i], StringComparison.Ordinal) >= 0)
                {
                    item.IsSystemOrDriver = true;
                    return;
                }
            }
        }
    }
}
