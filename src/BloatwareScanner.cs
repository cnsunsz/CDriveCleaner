using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace CDriveCleaner
{
    /// <summary>
    /// 类 Geek 的国内常见推广/流氓软件检测、卸载与残留深度清理引擎。
    /// 严格保护微信、QQ、企业微信、腾讯会议、WPS Office 等正常办公通讯软件，绝不误删。
    /// 全程纯内存扫描，零临时文件残留。
    /// </summary>
    public static class BloatwareScanner
    {
        private const string IconShieldOff = "M12,2 L4,5.5 V11.5 C4,16.8 7.4,21.6 12,23 C16.6,21.6 20,16.8 20,11.5 V5.5 Z M9,9 L15,15 M15,9 L9,15";
        private const string IconTrashApp  = "M9,3 H15 L16,5 H21 V7 H3 V5 H8 Z M5,9 H19 L18,20 A2,2 0 0,1 16,22 H8 A2,2 0 0,1 6,20 Z";

        /// <summary>
        /// 明确白名单：匹配以下关键词的软件/目录/注册表键一律跳过，严禁误删
        /// </summary>
        private static readonly string[] WhitelistKeywords =
        {
            "wechat", "xwechat", "wxwork", "weixin", "微信", "企业微信",
            "wemeet", "腾讯会议", "wegame", "lol", "valorant", "tencent games",
            "wps office", "wpsoffice", "office6", "kingsoft\\wps",
            "qqmusic", "qq音乐", "qq.exe", "qqnt", "tencent\\tim", "tim.exe", "tencent files",
            "visualstudio", "vscode", "python", "dotnet", "microsoft", "amd", "nvidia", "intel"
        };

        /// <summary>
        /// 常见流氓/捆绑/推广软件家族定义（用于残留文件、服务、进程与注册表键清理）
        /// </summary>
        public sealed class BloatwareFamily
        {
            public string Id { get; set; }
            public string Title { get; set; }
            public string Subtitle { get; set; }
            public string IconBg { get; set; }
            public string[] UninstallKeywords { get; set; }
            public string[] ProcessNames { get; set; }
            public string[] ServiceNames { get; set; }
            public string[] RelativeDirs { get; set; }
            public string[] RegSubKeysHKCU { get; set; }
            public string[] RegSubKeysHKLM { get; set; }
        }

        private static readonly BloatwareFamily[] Families =
        {
            new BloatwareFamily
            {
                Id = "bloat_360",
                Title = "[360 系] 360卫士 / 杀毒 / 壁纸 / 画报 / 浏览器 / 鲁大师残留",
                Subtitle = "扫描 360Safe、360sd、360浏览器、360壁纸/画报、360压缩/驱动大师及鲁大师的残留目录、服务与注册表",
                IconBg = "#34C759",
                UninstallKeywords = new[] { "360安全卫士", "360杀毒", "360壁纸", "360画报", "360安全浏览器", "360极速浏览器", "360驱动大师", "360压缩", "360软件管家", "鲁大师", "ludashi", "360zip", "360drvmgr", "360se", "360chrome", "360wallpaper", "huabao" },
                ProcessNames = new[] { "360tray", "360safe", "360sd", "360rp", "zhudongfangyu", "360bdoctor", "360wallpaper", "360huabao", "360se", "360chrome", "360drvmgr", "computerz_cn", "ludashi", "ldstray", "lpi" },
                ServiceNames = new[] { "360rp", "zhudongfangyu", "QHSafeTray", "QHActiveDefense", "360WebShield", "360Box64", "360DrvMgrService", "ComputerZ", "LuDaShi" },
                RelativeDirs = new[]
                {
                    @"ProgramFiles\360", @"ProgramFilesX86\360", @"ProgramData\360safe", @"ProgramData\360SD", @"ProgramData\360se6", @"ProgramData\Qihoo",
                    @"LocalAppData\360", @"LocalAppData\360Chrome", @"LocalAppData\360se6", @"LocalAppData\360Wallpaper",
                    @"RoamingAppData\360safe", @"RoamingAppData\360se6", @"RoamingAppData\360Login", @"RoamingAppData\360Huabao", @"RoamingAppData\360Wallpaper",
                    @"ProgramFiles\LuDaShi", @"ProgramFilesX86\LuDaShi", @"ProgramData\LuDaShi", @"LocalAppData\LuDaShi", @"RoamingAppData\LuDaShi"
                },
                RegSubKeysHKCU = new[] { @"Software\360", @"Software\360Safe", @"Software\360se6", @"Software\360Chrome", @"Software\360Wallpaper", @"Software\360Huabao", @"Software\Qihoo", @"Software\LuDaShi" },
                RegSubKeysHKLM = new[] { @"SOFTWARE\360Safe", @"SOFTWARE\WOW6432Node\360Safe", @"SOFTWARE\WOW6432Node\360MachineSignature", @"SOFTWARE\WOW6432Node\360se6", @"SOFTWARE\WOW6432Node\LuDaShi", @"SOFTWARE\LuDaShi" }
            },
            new BloatwareFamily
            {
                Id = "bloat_kingsoft",
                Title = "[金山毒霸系] 毒霸 / 猎豹浏览器 / 驱动精灵 / 金山壁纸残留",
                Subtitle = "扫描金山毒霸、猎豹、驱逐舰、金山壁纸及驱动精灵残留（已白名单保护 WPS Office，绝不误删）",
                IconBg = "#FF9500",
                UninstallKeywords = new[] { "金山毒霸", "猎豹安全浏览器", "猎豹浏览器", "猎豹护眼", "金山壁纸", "毒霸壁纸", "驱动精灵", "kingsoft antivirus", "duba", "liebao", "drivergenius", "kwallpaper", "kismain" },
                ProcessNames = new[] { "kxetray", "kxescore", "kismain", "ksafe", "kpop", "kwallpaper", "liebao", "dgservice", "drivergenius", "mydrivers" },
                ServiceNames = new[] { "kxescore", "kxetray", "KISService", "KSafeSvc", "DriverGenius", "DgService" },
                RelativeDirs = new[]
                {
                    @"ProgramFiles\kingsoft\kingsoft antivirus", @"ProgramFilesX86\kingsoft\kingsoft antivirus",
                    @"ProgramFiles\liebao", @"ProgramFilesX86\liebao",
                    @"ProgramFiles\MyDrivers", @"ProgramFilesX86\MyDrivers",
                    @"ProgramData\kingsoft\duba", @"ProgramData\kingsoft\kismain", @"ProgramData\MyDrivers",
                    @"LocalAppData\liebao", @"LocalAppData\Kingsoft\PowerWord", @"LocalAppData\MyDrivers", @"LocalAppData\kWallpaper",
                    @"RoamingAppData\kingsoft\duba", @"RoamingAppData\kingsoft\kismain", @"RoamingAppData\kingsoft\kxescore", @"RoamingAppData\liebao", @"RoamingAppData\MyDrivers", @"RoamingAppData\kWallpaper"
                },
                RegSubKeysHKCU = new[] { @"Software\kingsoft\antivirus", @"Software\kingsoft\kismain", @"Software\liebao", @"Software\MyDrivers", @"Software\kWallpaper" },
                RegSubKeysHKLM = new[] { @"SOFTWARE\WOW6432Node\kingsoft\antivirus", @"SOFTWARE\WOW6432Node\kingsoft\kismain", @"SOFTWARE\WOW6432Node\liebao", @"SOFTWARE\WOW6432Node\MyDrivers" }
            },
            new BloatwareFamily
            {
                Id = "bloat_tencent",
                Title = "[腾讯推广系] 电脑管家 / 桌面整理 / QQ浏览器残留",
                Subtitle = "仅清理腾讯电脑管家 (QQPCMgr)、DeskGo 桌面整理、QQ浏览器与弹窗残留（严格保护微信 / QQ / 企微 / 会议 / 游戏）",
                IconBg = "#007AFF",
                UninstallKeywords = new[] { "腾讯电脑管家", "电脑管家", "qqpcmgr", "qq浏览器", "qqbrowser", "腾讯桌面整理", "deskgo", "qq旋风", "qqdownload", "qqdoctor", "软件管理" },
                ProcessNames = new[] { "qqpctray", "qqpcrtp", "qqpcpatch", "qqbrowser", "deskgo", "desktopmgr", "qqdoctor" },
                ServiceNames = new[] { "QQPCRTP", "QPCore", "QMIEProtect", "QQBrowserUpdater" },
                RelativeDirs = new[]
                {
                    @"ProgramFiles\Tencent\QQPCMgr", @"ProgramFilesX86\Tencent\QQPCMgr",
                    @"ProgramFiles\Tencent\DeskGo", @"ProgramFilesX86\Tencent\DeskGo",
                    @"ProgramFiles\Tencent\QQBrowser", @"ProgramFilesX86\Tencent\QQBrowser",
                    @"ProgramData\Tencent\QQPCMgr", @"ProgramData\Tencent\DeskGo", @"ProgramData\Tencent\QQBrowser", @"ProgramData\Tencent\TSVulFw",
                    @"LocalAppData\Tencent\QQBrowser", @"LocalAppData\Tencent\QQPCMgr",
                    @"RoamingAppData\Tencent\QQPCMgr", @"RoamingAppData\Tencent\DeskGo", @"RoamingAppData\Tencent\QQBrowser", @"RoamingAppData\Tencent\QQDownload", @"RoamingAppData\Tencent\QQDoctor"
                },
                RegSubKeysHKCU = new[] { @"Software\Tencent\QQPCMgr", @"Software\Tencent\DeskGo", @"Software\Tencent\QQBrowser", @"Software\Tencent\QQDownload", @"Software\Tencent\QQDoctor" },
                RegSubKeysHKLM = new[] { @"SOFTWARE\WOW6432Node\Tencent\QQPCMgr", @"SOFTWARE\WOW6432Node\Tencent\DeskGo", @"SOFTWARE\WOW6432Node\Tencent\QQBrowser", @"SOFTWARE\Tencent\QQPCMgr" }
            },
            new BloatwareFamily
            {
                Id = "bloat_others",
                Title = "[2345 / 壁纸 / 压软推广系] 2345系 / 驱动人生 / 小鸟元气飞火壁纸 / 快压 / Flash大厅",
                Subtitle = "清理 2345 卫士/看图王/好压、驱动人生、搜狗/小鸟/元气/飞火壁纸、快压及 Flash Helper 推广残留",
                IconBg = "#FF3B30",
                UninstallKeywords = new[] { "2345", "好压", "haozip", "快压", "kuaizip", "驱动人生", "drivethelife", "小鸟壁纸", "birdwallpaper", "元气壁纸", "yuanqi", "飞火壁纸", "飞火动态壁纸", "搜狗壁纸", "sogouwallpaper", "flash中心", "flash大厅", "flashhelper" },
                ProcessNames = new[] { "2345safesvc", "2345pic", "2345explorer", "haozip", "kuaizip", "dtlservice", "drivethelife", "birdwallpaper", "yuanqi", "firefly", "sogouwallpaper", "flashhelper", "flashcenter" },
                ServiceNames = new[] { "2345SafeSvc", "2345RTProtect", "KuaizipSvc", "DtlService", "Flash Helper Service", "FlashCenterService" },
                RelativeDirs = new[]
                {
                    @"ProgramFiles\2345Soft", @"ProgramFilesX86\2345Soft", @"ProgramData\2345Soft", @"LocalAppData\2345Soft", @"RoamingAppData\2345Soft",
                    @"ProgramFiles\Kuaizip", @"ProgramFilesX86\Kuaizip", @"ProgramData\Kuaizip", @"RoamingAppData\Kuaizip",
                    @"ProgramFiles\HaoZip", @"ProgramFilesX86\HaoZip", @"RoamingAppData\HaoZip",
                    @"ProgramFiles\DriveTheLife", @"ProgramFilesX86\DriveTheLife", @"ProgramData\DriveTheLife", @"RoamingAppData\DriveTheLife",
                    @"LocalAppData\BirdWallpaper", @"RoamingAppData\BirdWallpaper",
                    @"LocalAppData\Yuanqi", @"RoamingAppData\Yuanqi",
                    @"LocalAppData\SogouWallpaper", @"RoamingAppData\SogouWallpaper",
                    @"ProgramFiles\FlashCenter", @"ProgramFilesX86\FlashCenter", @"LocalAppData\FlashCenter", @"RoamingAppData\FlashCenter",
                    @"LocalAppData\Temp\2345", @"LocalAppData\Temp\360"
                },
                RegSubKeysHKCU = new[] { @"Software\2345.com", @"Software\2345Soft", @"Software\Kuaizip", @"Software\HaoZip", @"Software\DriveTheLife", @"Software\BirdWallpaper", @"Software\YuanqiWallpaper", @"Software\SogouWallpaper", @"Software\FlashCenter" },
                RegSubKeysHKLM = new[] { @"SOFTWARE\WOW6432Node\2345.com", @"SOFTWARE\WOW6432Node\2345Soft", @"SOFTWARE\WOW6432Node\Kuaizip", @"SOFTWARE\WOW6432Node\DriveTheLife", @"SOFTWARE\WOW6432Node\FlashCenter" }
            }
        };

        /// <summary>
        /// 已安装的可疑/推广软件卸载记录（类 Geek 卸载项）
        /// </summary>
        public sealed class DetectedAppEntry
        {
            public string DisplayName { get; set; }
            public string Publisher { get; set; }
            public string Version { get; set; }
            public string InstallLocation { get; set; }
            public string UninstallString { get; set; }
            public string QuietUninstallString { get; set; }
            public bool IsHKCU { get; set; }
            public string RegKeyPath { get; set; }
            public long EstimatedBytes { get; set; }
        }

        /// <summary>
        /// 构建默认的「软件卸载与残留」静态家族条目（默认全部不勾选，启动零扫描）
        /// </summary>
        public static List<CleanItemViewModel> BuildFamilyCatalogItems()
        {
            var items = new List<CleanItemViewModel>();
            foreach (var fam in Families)
            {
                items.Add(new CleanItemViewModel
                {
                    Id = fam.Id,
                    Title = fam.Title,
                    Subtitle = fam.Subtitle,
                    Category = CleanCategory.BloatwareRemoval,
                    DriveRoot = @"C:\",
                    IconBg = fam.IconBg,
                    IconPath = IconShieldOff,
                    RequireAdmin = true,
                    IsSelected = false,
                    SpecialKind = SpecialActionKind.BloatwareResidue,
                    TargetPaths = ResolveExistingFamilyDirs(fam)
                });
            }
            return items;
        }

        /// <summary>
        /// 扫描注册表中已安装的常见国内流氓/推广软件（严格跳过白名单软件）
        /// </summary>
        public static List<DetectedAppEntry> ScanInstalledBloatware()
        {
            var found = new List<DetectedAppEntry>();
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var allKeywords = Families.SelectMany(f => f.UninstallKeywords).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

            var roots = new (RegistryKey Hive, string SubPath, bool IsHKCU)[]
            {
                (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", false),
                (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", false),
                (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", true)
            };

            foreach (var (hive, subPath, isHkcu) in roots)
            {
                try
                {
                    using var baseKey = hive.OpenSubKey(subPath);
                    if (baseKey == null) continue;

                    foreach (var keyName in baseKey.GetSubKeyNames())
                    {
                        try
                        {
                            using var appKey = baseKey.OpenSubKey(keyName);
                            if (appKey == null) continue;

                            string displayName = (appKey.GetValue("DisplayName") as string ?? string.Empty).Trim();
                            if (string.IsNullOrEmpty(displayName)) continue;

                            string installLoc = (appKey.GetValue("InstallLocation") as string ?? string.Empty).Trim();
                            string publisher = (appKey.GetValue("Publisher") as string ?? string.Empty).Trim();
                            string combined = $"{displayName} {publisher} {installLoc}".ToLowerInvariant();

                            // 白名单一票否决（保护微信/QQ/企微/WPS/系统组件）
                            if (WhitelistKeywords.Any(w => combined.Contains(w.ToLowerInvariant())))
                                continue;

                            bool matched = allKeywords.Any(kw => combined.Contains(kw.ToLowerInvariant()));
                            if (!matched) continue;

                            string dedupKey = $"{displayName}|{installLoc}";
                            if (!seenNames.Add(dedupKey)) continue;

                            long estBytes = 0;
                            object estKbObj = appKey.GetValue("EstimatedSize");
                            if (estKbObj is int kbInt && kbInt > 0) estBytes = kbInt * 1024L;
                            else if (!string.IsNullOrWhiteSpace(installLoc) && Directory.Exists(installLoc))
                                estBytes = CleanEngine.GetPathSizeBytes(installLoc);

                            found.Add(new DetectedAppEntry
                            {
                                DisplayName = displayName,
                                Publisher = publisher,
                                Version = (appKey.GetValue("DisplayVersion") as string ?? string.Empty).Trim(),
                                InstallLocation = installLoc,
                                UninstallString = (appKey.GetValue("UninstallString") as string ?? string.Empty).Trim(),
                                QuietUninstallString = (appKey.GetValue("QuietUninstallString") as string ?? string.Empty).Trim(),
                                IsHKCU = isHkcu,
                                RegKeyPath = $@"{subPath}\{keyName}",
                                EstimatedBytes = estBytes
                            });
                        }
                        catch { }
                    }
                }
                catch { }
            }

            return found.OrderByDescending(x => x.EstimatedBytes).ToList();
        }

        /// <summary>
        /// 通用类 Geek 扫描：枚举电脑上所有可见的已安装软件（支持搜索过滤与卸载清残留）
        /// </summary>
        public static List<DetectedAppEntry> ScanAllInstalledApps()
        {
            var found = new List<DetectedAppEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var roots = new (RegistryKey Hive, string SubPath, bool IsHKCU)[]
            {
                (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", false),
                (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", false),
                (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", true)
            };

            foreach (var (hive, subPath, isHkcu) in roots)
            {
                try
                {
                    using var baseKey = hive.OpenSubKey(subPath);
                    if (baseKey == null) continue;

                    foreach (var keyName in baseKey.GetSubKeyNames())
                    {
                        try
                        {
                            using var appKey = baseKey.OpenSubKey(keyName);
                            if (appKey == null) continue;

                            // 跳过系统隐藏组件与更新补丁
                            if (appKey.GetValue("SystemComponent") is int sysComp && sysComp == 1) continue;
                            string releaseType = appKey.GetValue("ReleaseType") as string ?? string.Empty;
                            if (releaseType.IndexOf("Update", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                            if (appKey.GetValue("ParentKeyName") != null) continue;

                            string displayName = (appKey.GetValue("DisplayName") as string ?? string.Empty).Trim();
                            if (string.IsNullOrEmpty(displayName)) continue;

                            string uninstallStr = (appKey.GetValue("UninstallString") as string ?? string.Empty).Trim();
                            string quietUninstallStr = (appKey.GetValue("QuietUninstallString") as string ?? string.Empty).Trim();
                            if (string.IsNullOrEmpty(uninstallStr) && string.IsNullOrEmpty(quietUninstallStr)) continue;

                            string installLoc = (appKey.GetValue("InstallLocation") as string ?? string.Empty).Trim().Trim('"');
                            string publisher = (appKey.GetValue("Publisher") as string ?? string.Empty).Trim();
                            string version = (appKey.GetValue("DisplayVersion") as string ?? string.Empty).Trim();

                            string dedupKey = $"{displayName}|{version}";
                            if (!seen.Add(dedupKey)) continue;

                            long estBytes = 0;
                            object estKbObj = appKey.GetValue("EstimatedSize");
                            if (estKbObj is int kbInt && kbInt > 0) estBytes = kbInt * 1024L;
                            else if (estKbObj is long kbLong && kbLong > 0) estBytes = kbLong * 1024L;

                            found.Add(new DetectedAppEntry
                            {
                                DisplayName = displayName,
                                Publisher = publisher,
                                Version = version,
                                InstallLocation = installLoc,
                                UninstallString = uninstallStr,
                                QuietUninstallString = quietUninstallStr,
                                IsHKCU = isHkcu,
                                RegKeyPath = $@"{subPath}\{keyName}",
                                EstimatedBytes = estBytes
                            });
                        }
                        catch { }
                    }
                }
                catch { }
            }

            return found.OrderBy(a => a.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>
        /// 通用类 Geek 卸载与残留深度清理（调用自带卸载器 -> 精确清扫残留文件夹与注册表键）
        /// </summary>
        public static (long FreedBytes, string Badge, string LogLine) ExecuteGenericAppUninstallAndClean(DetectedAppEntry app, Action<string> progressCallback = null)
        {
            if (app == null) return (0, "无效条目", "[跳过] 未找到软件信息");

            long before = (!string.IsNullOrWhiteSpace(app.InstallLocation) && Directory.Exists(app.InstallLocation))
                ? CleanEngine.GetPathSizeBytes(app.InstallLocation)
                : app.EstimatedBytes;

            // 1. 调用软件自带卸载程序（通用软件优先使用标准 UninstallString 以保留用户交互选项）
            string cmd = !string.IsNullOrWhiteSpace(app.UninstallString) ? app.UninstallString : app.QuietUninstallString;
            if (!string.IsNullOrWhiteSpace(cmd))
            {
                progressCallback?.Invoke($"正在调用卸载程序：{app.DisplayName} ...");
                RunUninstallCommand(cmd);
                Thread.Sleep(1000);
            }

            // 2. 构造安全精确匹配令牌（仅用 InstallLocation 末级文件夹名与去版本号的软件核心名，避免误删）
            var genericStopWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "app", "apps", "bin", "client", "common", "data", "desktop", "driver", "drivers",
                "files", "game", "games", "microsoft", "office", "program", "program files", "program files (x86)",
                "programs", "runtime", "setup", "software", "system", "tools", "update", "updater", "windows", "x64", "x86"
            };

            var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(app.InstallLocation))
            {
                string leaf = Path.GetFileName(app.InstallLocation.TrimEnd('\\'));
                if (!string.IsNullOrWhiteSpace(leaf) && leaf.Length >= 4 && !genericStopWords.Contains(leaf))
                    tokens.Add(leaf);
            }
            string cleanName = Regex.Replace(app.DisplayName ?? string.Empty, @"\s*\(?v?\d+(\.\d+)*\)?\s*|\s*(x64|x86|64-bit|32-bit)\s*$", "", RegexOptions.IgnoreCase).Trim();
            if (cleanName.Length >= 4 && !genericStopWords.Contains(cleanName))
                tokens.Add(cleanName);

            // 3. 清理残留文件夹（原安装目录 + AppData/ProgramData 下精确同名文件夹）
            int removedDirs = 0;
            long freedDirs = 0;
            var candidateDirs = new List<string>();
            if (!string.IsNullOrWhiteSpace(app.InstallLocation) && Directory.Exists(app.InstallLocation) && !IsUnsafeRootPath(app.InstallLocation))
                candidateDirs.Add(app.InstallLocation);

            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string pd = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            foreach (var baseDir in new[] { local, roaming, pd })
            {
                foreach (var tk in tokens)
                {
                    string exact = Path.Combine(baseDir, tk);
                    if (Directory.Exists(exact) && !IsUnsafeRootPath(exact))
                        candidateDirs.Add(exact);
                }
            }

            foreach (var d in candidateDirs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(d)) continue;
                long dBefore = CleanEngine.GetPathSizeBytes(d);
                progressCallback?.Invoke($"正在清扫残留目录：{d}");
                TryDeleteDirectoryForce(d);
                long dAfter = Directory.Exists(d) ? CleanEngine.GetPathSizeBytes(d) : 0;
                freedDirs += Math.Max(0, dBefore - dAfter);
                if (!Directory.Exists(d)) removedDirs++;
            }

            // 4. 清理注册表残留键（卸载项本身 + HKCU/HKLM 下精确同名键）
            int removedRegs = 0;
            if (TryDeleteRegTree(app.IsHKCU ? Registry.CurrentUser : Registry.LocalMachine, app.RegKeyPath))
                removedRegs++;

            foreach (var tk in tokens)
            {
                if (TryDeleteRegTree(Registry.CurrentUser, $@"Software\{tk}")) removedRegs++;
                if (TryDeleteRegTree(Registry.LocalMachine, $@"SOFTWARE\{tk}")) removedRegs++;
                if (TryDeleteRegTree(Registry.LocalMachine, $@"SOFTWARE\WOW6432Node\{tk}")) removedRegs++;
            }

            long totalFreed = Math.Max(freedDirs, Math.Max(0, before - ((!string.IsNullOrWhiteSpace(app.InstallLocation) && Directory.Exists(app.InstallLocation)) ? CleanEngine.GetPathSizeBytes(app.InstallLocation) : 0)));
            string badge = $"已卸载(录{removedDirs}/注{removedRegs})";
            return (totalFreed, badge, $"[通用卸载] {app.DisplayName}：释放约 {CleanItemViewModel.FormatRawBytes(totalFreed)}，清除残留目录 {removedDirs} 个，清除注册表键 {removedRegs} 个");
        }

        /// <summary>
        /// 统计某个家族当前的残留文件总字节数以及隐藏后台引擎/服务/计划任务/自启项/注册表总数
        /// </summary>
        public static long ScanFamilyResidueBytes(CleanItemViewModel item, out int regOrSvcCount)
        {
            regOrSvcCount = 0;
            var fam = Families.FirstOrDefault(f => f.Id == item.Id);
            if (fam == null) return 0;

            var dirs = ResolveExistingFamilyDirs(fam);
            item.TargetPaths = dirs;
            long bytes = CleanEngine.SumPathsBytes(dirs);

            // 1. 后台驻留进程
            foreach (var pName in fam.ProcessNames)
            {
                try { regOrSvcCount += Process.GetProcessesByName(pName).Length; } catch { }
            }

            // 2. 残留服务
            foreach (var svcName in fam.ServiceNames)
                if (ServiceExists(svcName)) regOrSvcCount++;

            // 3. 隐藏计划任务
            regOrSvcCount += FindMatchingScheduledTasks(fam).Count;

            // 4. 开机自启动注册表项 & 启动文件夹残留
            regOrSvcCount += FindMatchingStartupEntries(fam).Count;
            regOrSvcCount += FindMatchingStartupShortcuts(fam).Count;

            // 5. 注册表残留键
            foreach (var rk in fam.RegSubKeysHKCU)
                if (RegKeyExists(Registry.CurrentUser, rk)) regOrSvcCount++;
            foreach (var rk in fam.RegSubKeysHKLM)
                if (RegKeyExists(Registry.LocalMachine, rk)) regOrSvcCount++;

            return bytes;
        }

        /// <summary>
        /// 执行某个流氓软件家族的彻底残留清理（结束后台引擎进程 -> 停删残留服务 -> 删除计划任务 -> 移除自启项与快捷方式 -> 清空目录 -> 清除注册表残留键）
        /// </summary>
        public static (long FreedBytes, string Badge, string LogLine) ExecuteFamilyResidueClean(CleanItemViewModel item, Action<string> progressCallback = null)
        {
            var fam = Families.FirstOrDefault(f => f.Id == item.Id);
            if (fam == null) return (0, "未知家族", $"[跳过] {item.Title}");

            progressCallback?.Invoke($"正在扫描并终止 {fam.Title} 后台驻留引擎与进程...");

            // 1. 仅结束精确匹配的推广/后台守护进程名
            int killedProcs = 0;
            foreach (var pName in fam.ProcessNames)
            {
                foreach (var p in Process.GetProcessesByName(pName))
                {
                    try { p.Kill(); p.WaitForExit(2000); killedProcs++; } catch { }
                }
            }
            if (killedProcs > 0) Thread.Sleep(500);

            // 2. 停用并移除对应的残留后台服务
            int removedSvcs = 0;
            foreach (var svcName in fam.ServiceNames)
            {
                if (!ServiceExists(svcName)) continue;
                try
                {
                    using var sc = new ServiceController(svcName);
                    if (sc.Status == ServiceControllerStatus.Running)
                    {
                        sc.Stop();
                        sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(6));
                    }
                }
                catch { }
                RunScDelete(svcName);
                removedSvcs++;
            }

            // 3. 删除匹配的隐藏计划任务（防止重启或定时复活）
            int removedTasks = 0;
            foreach (var taskName in FindMatchingScheduledTasks(fam))
            {
                progressCallback?.Invoke($"正在移除隐藏计划任务：{taskName}");
                if (DeleteScheduledTask(taskName)) removedTasks++;
            }

            // 4. 删除开机自启动注册表项与启动文件夹残留快捷方式
            int removedStartups = 0;
            foreach (var se in FindMatchingStartupEntries(fam))
            {
                if (DeleteStartupEntry(se.Hive, se.SubPath, se.ValueName)) removedStartups++;
            }
            foreach (var lnk in FindMatchingStartupShortcuts(fam))
            {
                try { File.SetAttributes(lnk, FileAttributes.Normal); File.Delete(lnk); removedStartups++; } catch { }
            }

            // 5. 删除匹配的残留目录（安全保护白名单路径）
            var dirs = ResolveExistingFamilyDirs(fam);
            long before = CleanEngine.SumPathsBytes(dirs);
            foreach (var d in dirs)
            {
                if (IsPathWhitelisted(d)) continue;
                progressCallback?.Invoke($"正在移除残留目录：{d}");
                TryDeleteDirectoryForce(d);
            }
            long after = CleanEngine.SumPathsBytes(dirs);
            long freed = Math.Max(0, before - after);

            // 6. 删除对应的残留注册表键
            int removedRegs = 0;
            foreach (var rk in fam.RegSubKeysHKCU)
                if (TryDeleteRegTree(Registry.CurrentUser, rk)) removedRegs++;
            foreach (var rk in fam.RegSubKeysHKLM)
                if (TryDeleteRegTree(Registry.LocalMachine, rk)) removedRegs++;

            bool anyAction = (freed > 0 || killedProcs > 0 || removedSvcs > 0 || removedTasks > 0 || removedStartups > 0 || removedRegs > 0);
            string badge = anyAction
                ? $"已清(进{killedProcs}/服{removedSvcs}/任{removedTasks}/启{removedStartups})"
                : "非常干净";

            return (freed, badge, $"[完成] {fam.Title}：释放 {CleanItemViewModel.FormatRawBytes(freed)}，结束后台进程 {killedProcs}，移除服务 {removedSvcs}，删除计划任务 {removedTasks}，清理自启项 {removedStartups}，清理注册表键 {removedRegs}");
        }

        /// <summary>
        /// 类 Geek 卸载单个已检测到的流氓/推广软件（先调用卸载程序 -> 再自动清扫安装目录与注册表残留）
        /// </summary>
        public static (long FreedBytes, string Badge, string LogLine) ExecuteAppUninstallAndClean(DetectedAppEntry app, Action<string> progressCallback = null)
        {
            if (app == null) return (0, "无效条目", "[跳过] 未找到软件信息");

            long before = (!string.IsNullOrWhiteSpace(app.InstallLocation) && Directory.Exists(app.InstallLocation))
                ? CleanEngine.GetPathSizeBytes(app.InstallLocation)
                : app.EstimatedBytes;

            // 1. 调用软件自带卸载程序（优先静默参数，否则标准界面）
            string cmd = !string.IsNullOrWhiteSpace(app.QuietUninstallString) ? app.QuietUninstallString : app.UninstallString;
            if (!string.IsNullOrWhiteSpace(cmd))
            {
                progressCallback?.Invoke($"正在调用卸载程序：{app.DisplayName} ...");
                RunUninstallCommand(cmd);
                Thread.Sleep(1000);
            }

            // 2. 类 Geek 强力残留清扫：清理残留安装目录（白名单二次校验）
            bool removedDir = false;
            if (!string.IsNullOrWhiteSpace(app.InstallLocation) &&
                Directory.Exists(app.InstallLocation) &&
                !IsPathWhitelisted(app.InstallLocation) &&
                !IsUnsafeRootPath(app.InstallLocation))
            {
                progressCallback?.Invoke($"正在清扫残留目录：{app.InstallLocation}");
                TryDeleteDirectoryForce(app.InstallLocation);
                removedDir = !Directory.Exists(app.InstallLocation);
            }

            // 3. 清除注册表卸载残留键
            bool removedReg = TryDeleteRegTree(app.IsHKCU ? Registry.CurrentUser : Registry.LocalMachine, app.RegKeyPath);

            long after = (!string.IsNullOrWhiteSpace(app.InstallLocation) && Directory.Exists(app.InstallLocation))
                ? CleanEngine.GetPathSizeBytes(app.InstallLocation)
                : 0;
            long freed = Math.Max(0, before - after);

            string badge = removedReg || removedDir ? "已卸载并清残留" : "已触发卸载";
            return (freed, badge, $"[卸载] {app.DisplayName}：释放约 {CleanItemViewModel.FormatRawBytes(freed)}，注册表卸载键清理={(removedReg ? "是" : "否")}");
        }

        // ==================== 辅助方法 ====================

        private static List<string> ResolveExistingFamilyDirs(BloatwareFamily fam)
        {
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string pd = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

            var results = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var rel in fam.RelativeDirs)
            {
                string full = null;
                if (rel.StartsWith(@"ProgramFiles\", StringComparison.OrdinalIgnoreCase))
                    full = Path.Combine(pf, rel.Substring(@"ProgramFiles\".Length));
                else if (rel.StartsWith(@"ProgramFilesX86\", StringComparison.OrdinalIgnoreCase))
                    full = Path.Combine(pf86, rel.Substring(@"ProgramFilesX86\".Length));
                else if (rel.StartsWith(@"ProgramData\", StringComparison.OrdinalIgnoreCase))
                    full = Path.Combine(pd, rel.Substring(@"ProgramData\".Length));
                else if (rel.StartsWith(@"LocalAppData\", StringComparison.OrdinalIgnoreCase))
                    full = Path.Combine(local, rel.Substring(@"LocalAppData\".Length));
                else if (rel.StartsWith(@"RoamingAppData\", StringComparison.OrdinalIgnoreCase))
                    full = Path.Combine(roaming, rel.Substring(@"RoamingAppData\".Length));

                if (!string.IsNullOrEmpty(full) && Directory.Exists(full) && !IsPathWhitelisted(full) && seen.Add(full))
                    results.Add(full);
            }
            return results;
        }

        private static bool IsPathWhitelisted(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return true;
            string low = path.ToLowerInvariant();
            return WhitelistKeywords.Any(w => low.Contains(w.ToLowerInvariant()));
        }

        private static bool IsUnsafeRootPath(string path)
        {
            string norm = path.TrimEnd('\\');
            if (norm.Length <= 3) return true; // 例如 C: 或 D:\
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles).TrimEnd('\\');
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86).TrimEnd('\\');
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\');
            return norm.Equals(pf, StringComparison.OrdinalIgnoreCase) ||
                   norm.Equals(pf86, StringComparison.OrdinalIgnoreCase) ||
                   norm.Equals(win, StringComparison.OrdinalIgnoreCase);
        }

        private static bool RegKeyExists(RegistryKey hive, string subPath)
        {
            try
            {
                using var k = hive.OpenSubKey(subPath);
                return k != null;
            }
            catch { return false; }
        }

        private static bool TryDeleteRegTree(RegistryKey hive, string subPath)
        {
            try
            {
                using var k = hive.OpenSubKey(subPath);
                if (k == null) return false;
            }
            catch { return false; }

            try
            {
                hive.DeleteSubKeyTree(subPath, false);
                return true;
            }
            catch { return false; }
        }

        private static bool ServiceExists(string serviceName)
        {
            try
            {
                return ServiceController.GetServices().Any(s => s.ServiceName.Equals(serviceName, StringComparison.OrdinalIgnoreCase));
            }
            catch { return false; }
        }

        private static List<string> FindMatchingScheduledTasks(BloatwareFamily fam)
        {
            var matched = new List<string>();
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = "/query /fo csv /nh",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using var p = Process.Start(psi);
                if (p == null) return matched;
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit(10000);

                var keywords = fam.ProcessNames.Concat(fam.ServiceNames).Concat(fam.UninstallKeywords)
                    .Where(k => !string.IsNullOrWhiteSpace(k) && k.Length >= 3)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                using var reader = new StringReader(output);
                string line;
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                while ((line = reader.ReadLine()) != null)
                {
                    if (!line.StartsWith("\"", StringComparison.Ordinal)) continue;
                    int endQ = line.IndexOf('"', 1);
                    if (endQ <= 1) continue;
                    string taskName = line.Substring(1, endQ - 1).Trim();
                    if (string.IsNullOrEmpty(taskName) || taskName.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string low = taskName.ToLowerInvariant();
                    if (WhitelistKeywords.Any(w => low.Contains(w.ToLowerInvariant()))) continue;
                    if (keywords.Any(kw => low.Contains(kw.ToLowerInvariant())) && seen.Add(taskName))
                        matched.Add(taskName);
                }
            }
            catch { }
            return matched;
        }

        private static bool DeleteScheduledTask(string taskName)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = $"/delete /tn \"{taskName}\" /f",
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                using var p = Process.Start(psi);
                p?.WaitForExit(8000);
                return p != null && p.ExitCode == 0;
            }
            catch { return false; }
        }

        private static List<(RegistryKey Hive, string SubPath, string ValueName)> FindMatchingStartupEntries(BloatwareFamily fam)
        {
            var matched = new List<(RegistryKey, string, string)>();
            var keywords = fam.ProcessNames.Concat(fam.ServiceNames).Concat(fam.UninstallKeywords)
                .Where(k => !string.IsNullOrWhiteSpace(k) && k.Length >= 3)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var runKeys = new (RegistryKey Hive, string SubPath)[]
            {
                (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"),
                (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce"),
                (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"),
                (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce"),
                (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run")
            };

            foreach (var (hive, subPath) in runKeys)
            {
                try
                {
                    using var k = hive.OpenSubKey(subPath, false);
                    if (k == null) continue;
                    foreach (var valName in k.GetValueNames())
                    {
                        string valData = (k.GetValue(valName) as string ?? string.Empty);
                        string combined = $"{valName} {valData}".ToLowerInvariant();
                        if (WhitelistKeywords.Any(w => combined.Contains(w.ToLowerInvariant()))) continue;
                        if (keywords.Any(kw => combined.Contains(kw.ToLowerInvariant())))
                            matched.Add((hive, subPath, valName));
                    }
                }
                catch { }
            }
            return matched;
        }

        private static bool DeleteStartupEntry(RegistryKey hive, string subPath, string valueName)
        {
            try
            {
                using var k = hive.OpenSubKey(subPath, true);
                if (k == null) return false;
                k.DeleteValue(valueName, false);
                return true;
            }
            catch { return false; }
        }

        private static List<string> FindMatchingStartupShortcuts(BloatwareFamily fam)
        {
            var matched = new List<string>();
            var keywords = fam.ProcessNames.Concat(fam.ServiceNames).Concat(fam.UninstallKeywords)
                .Where(k => !string.IsNullOrWhiteSpace(k) && k.Length >= 3)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            foreach (var dir in new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Startup),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup)
            })
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                try
                {
                    foreach (var f in Directory.GetFiles(dir))
                    {
                        string name = Path.GetFileName(f).ToLowerInvariant();
                        if (WhitelistKeywords.Any(w => name.Contains(w.ToLowerInvariant()))) continue;
                        if (keywords.Any(kw => name.Contains(kw.ToLowerInvariant())))
                            matched.Add(f);
                    }
                }
                catch { }
            }
            return matched;
        }

        private static void RunScDelete(string serviceName)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "sc.exe",
                    Arguments = $"delete \"{serviceName}\"",
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                using var p = Process.Start(psi);
                p?.WaitForExit(8000);
            }
            catch { }
        }

        private static void RunUninstallCommand(string rawCmd)
        {
            try
            {
                string fileName;
                string args = string.Empty;
                string trimmed = rawCmd.Trim();
                if (trimmed.StartsWith("\"", StringComparison.Ordinal))
                {
                    int endQuote = trimmed.IndexOf('"', 1);
                    if (endQuote > 1)
                    {
                        fileName = trimmed.Substring(1, endQuote - 1);
                        args = trimmed.Substring(endQuote + 1).Trim();
                    }
                    else
                    {
                        fileName = trimmed.Trim('"');
                    }
                }
                else
                {
                    var m = Regex.Match(trimmed, @"^([^\s]+\.exe)\s*(.*)$", RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        fileName = m.Groups[1].Value;
                        args = m.Groups[2].Value;
                    }
                    else
                    {
                        fileName = "cmd.exe";
                        args = $"/c {trimmed}";
                    }
                }

                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = args,
                    UseShellExecute = true
                };
                using var p = Process.Start(psi);
                p?.WaitForExit(120000);
            }
            catch { }
        }

        private static void TryDeleteDirectoryForce(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path) || IsUnsafeRootPath(path)) return;
            try
            {
                var di = new DirectoryInfo(path);
                if ((di.Attributes & FileAttributes.ReparsePoint) != 0) return;

                foreach (var f in di.EnumerateFiles())
                {
                    try
                    {
                        File.SetAttributes(f.FullName, FileAttributes.Normal);
                        File.Delete(f.FullName);
                    }
                    catch { }
                }
                foreach (var sub in di.EnumerateDirectories())
                {
                    TryDeleteDirectoryForce(sub.FullName);
                }
                try
                {
                    di.Attributes = FileAttributes.Normal;
                    di.Delete(false);
                }
                catch { }
            }
            catch { }
        }
    }
}
