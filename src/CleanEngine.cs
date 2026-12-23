using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace CDriveCleaner
{
    /// <summary>
    /// 纯内存零残留扫描、清理与无损 LZX 透明压缩引擎。
    /// 支持 C 盘全模块清理与可选的其他本地磁盘（D:/E:/F: 等）垃圾扫描，全程零临时文件写入。
    /// </summary>
    public static class CleanEngine
    {
        // ==================== 矢量几何图标 Path 数据 ====================
        private const string IconSparkles = "M12,2 L14.2,8.8 L21,11 L14.2,13.2 L12,20 L9.8,13.2 L3,11 L9.8,8.8 Z M19,16 L20,19 L23,20 L20,21 L19,24 L18,21 L15,20 L18,19 Z";
        private const string IconChat     = "M4,4 H20 A2,2 0 0,1 22,6 V16 A2,2 0 0,1 20,18 H8 L2,22 V6 A2,2 0 0,1 4,4 Z M7,9 H17 V11 H7 Z M7,13 H13 V15 H7 Z";
        private const string IconClock    = "M12,2 A10,10 0 1,0 22,12 A10,10 0 0,0 12,2 Z M12.8,7 V12.2 L16.5,14.4 L15.7,15.7 L11.2,13 V7 Z";
        private const string IconGear     = "M12,8 A4,4 0 1,0 16,12 A4,4 0 0,0 12,8 Z M19.4,13 A7.7,7.7 0 0,0 19.4,11 L21.5,9.3 L19.5,5.8 L17,6.8 A7.5,7.5 0 0,0 15.3,5.8 L14.9,3.1 H10.9 L10.5,5.8 A7.5,7.5 0 0,0 8.8,6.8 L6.3,5.8 L4.3,9.3 L6.4,11 A7.7,7.7 0 0,0 6.4,13 L4.3,14.7 L6.3,18.2 L8.8,17.2 A7.5,7.5 0 0,0 10.5,18.2 L10.9,20.9 H14.9 L15.3,18.2 A7.5,7.5 0 0,0 17,17.2 L19.5,18.2 L21.5,14.7 Z";
        private const string IconArchive  = "M4,3 H20 A2,2 0 0,1 22,5 V8 H2 V5 A2,2 0 0,1 4,3 Z M3,10 H21 V19 A2,2 0 0,1 19,21 H5 A2,2 0 0,1 3,19 Z M9,13 V15 H15 V13 Z";
        private const string IconShield   = "M12,2 L4,5.5 V11.5 C4,16.8 7.4,21.6 12,23 C16.6,21.6 20,16.8 20,11.5 V5.5 Z M10.5,16.5 L6.8,12.8 L8.2,11.4 L10.5,13.7 L15.8,8.4 L17.2,9.8 Z";
        private const string IconTrash    = "M9,3 H15 L16,5 H21 V7 H3 V5 H8 Z M5,9 H19 L18,20 A2,2 0 0,1 16,22 H8 A2,2 0 0,1 6,20 Z";
        private const string IconChip     = "M7,7 H17 V17 H7 Z M9,2 H11 V5 H9 Z M13,2 H15 V5 H13 Z M9,19 H11 V22 H9 Z M13,19 H15 V22 H13 Z M2,9 H5 V11 H2 Z M2,13 H5 V15 H2 Z M19,9 H22 V11 H19 Z M19,13 H22 V15 H19 Z";
        private const string IconDrive    = "M4,5 H20 A2,2 0 0,1 22,7 V17 A2,2 0 0,1 20,19 H4 A2,2 0 0,1 2,17 V7 A2,2 0 0,1 4,5 Z M5,14 A1.5,1.5 0 1,0 8,14 A1.5,1.5 0 0,0 5,14 Z M11,13 H19 V15 H11 Z";

        private static readonly string[] ChromiumCacheSubNames =
        {
            "Cache",
            "Code Cache",
            "CodeCache",
            "GPUCache",
            "DawnCache",
            "DawnGraphiteCache",
            "DawnWebGPUCache",
            "GrShaderCache",
            "ShaderCache",
            "GraphiteDawnCache",
            @"Service Worker\CacheStorage",
            @"Service Worker\ScriptCache"
        };

        // ==================== Win32 原生硬链接与文件唯一 ID API ====================
        [StructLayout(LayoutKind.Sequential)]
        private struct BY_HANDLE_FILE_INFORMATION
        {
            public uint dwFileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastWriteTime;
            public uint dwVolumeSerialNumber;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
            public uint nNumberOfLinks;
            public uint nFileIndexHigh;
            public uint nFileIndexLow;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CreateHardLinkW(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(
            string lpFileName,
            uint dwDesiredAccess,
            FileShare dwShareMode,
            IntPtr lpSecurityAttributes,
            FileMode dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(
            Microsoft.Win32.SafeHandles.SafeFileHandle hFile,
            out BY_HANDLE_FILE_INFORMATION lpFileInformation);

        private const uint FILE_READ_ATTRIBUTES = 0x0080;
        private const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;

        // ==================== Win32 回收站原生 API（支持指定盘符，零 COM 残留） ====================
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct SHQUERYRBINFO
        {
            public int cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHQueryRecycleBinW(string pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHEmptyRecycleBinW(IntPtr hwnd, string pszRootPath, uint dwFlags);

        private const uint SHERB_NOCONFIRMATION = 0x00000001;
        private const uint SHERB_NOPROGRESSUI   = 0x00000002;
        private const uint SHERB_NOSOUND        = 0x00000004;

        /// <summary>
        /// 检查当前进程是否以管理员权限运行
        /// </summary>
        public static bool IsAdministrator()
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 获取 C 盘当前总容量、已用与可用空间（毫秒级属性读取，不遍历目录）
        /// </summary>
        public static DiskSpaceInfo GetCDriveSpace() => GetDriveSpace("C");

        /// <summary>
        /// 获取指定盘符空间信息
        /// </summary>
        public static DiskSpaceInfo GetDriveSpace(string driveLetterOrRoot)
        {
            try
            {
                var di = new DriveInfo(driveLetterOrRoot);
                if (!di.IsReady) return new DiskSpaceInfo { DriveName = di.Name.TrimEnd('\\') };
                double total = di.TotalSize / (1024.0 * 1024.0 * 1024.0);
                double free = di.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                return new DiskSpaceInfo
                {
                    DriveName = di.Name.TrimEnd('\\'),
                    TotalGB = Math.Round(total, 2),
                    FreeGB = Math.Round(free, 2),
                    UsedGB = Math.Round(total - free, 2)
                };
            }
            catch
            {
                return new DiskSpaceInfo();
            }
        }

        /// <summary>
        /// 获取本机除 C 盘外的所有就绪状态本地固定磁盘（例如 D:\, E:\）
        /// </summary>
        public static List<DriveInfo> GetOtherFixedDrives()
        {
            var res = new List<DriveInfo>();
            try
            {
                foreach (var d in DriveInfo.GetDrives())
                {
                    if (d.IsReady &&
                        (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) &&
                        !d.Name.StartsWith("C:", StringComparison.OrdinalIgnoreCase))
                    {
                        // 仅纳入本地固定硬盘（排除光驱/网络映射盘）
                        if (d.DriveType == DriveType.Fixed)
                            res.Add(d);
                    }
                }
            }
            catch { }
            return res;
        }

        /// <summary>
        /// 构建全套清理与无损压缩目录清单（仅组装路径规则，不执行耗时磁盘扫描，确保启动瞬开）
        /// </summary>
        public static List<CleanItemViewModel> BuildCatalog()
        {
            var list = new List<CleanItemViewModel>();
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roamingApp = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string myDocs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string publicDocs = Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments);

            // 用于收集自动探测到的位于非 C 盘的 IM 自定义数据缓存路径（归入「其他磁盘清理」可选项）
            var nonCDriveImCaches = new Dictionary<string, List<(string AppTag, string Path)>>(StringComparer.OrdinalIgnoreCase);

            // =========================================================================
            // 一、常规与 Dism++『缓存文件』模块（默认开启 IsSelected = true）
            // =========================================================================
            list.Add(new CleanItemViewModel
            {
                Id = "dism_wu_download",
                Title = "[Dism++] Windows 下载缓存",
                Subtitle = @"清理 SoftwareDistribution\Download 系统更新安装包缓存（自动维护更新服务状态）",
                Category = CleanCategory.GeneralCache,
                IconBg = "#007AFF",
                IconPath = IconSparkles,
                RequireAdmin = true,
                IsSelected = true,
                SpecialKind = SpecialActionKind.WindowsUpdateDownload,
                TargetPaths = new List<string> { @"C:\Windows\SoftwareDistribution\Download" }
            });

            list.Add(new CleanItemViewModel
            {
                Id = "dism_delivery_opt",
                Title = "[Dism++] 传递优化缓存 (Delivery Optimization)",
                Subtitle = "清理 Windows 更新 P2P 传递优化缓存与日志",
                Category = CleanCategory.GeneralCache,
                IconBg = "#32ADE6",
                IconPath = IconSparkles,
                RequireAdmin = true,
                IsSelected = true,
                SpecialKind = SpecialActionKind.DeliveryOptimization,
                TargetPaths = new List<string>
                {
                    @"C:\Windows\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache",
                    @"C:\Windows\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Logs",
                    @"C:\Windows\SoftwareDistribution\DeliveryOptimization"
                }
            });

            list.Add(new CleanItemViewModel
            {
                Id = "dism_rdp_cache",
                Title = "[Dism++] Terminal Server Client 缓存",
                Subtitle = "清理远程桌面连接 (RDP) 产生的本地位图缓存",
                Category = CleanCategory.GeneralCache,
                IconBg = "#5856D6",
                IconPath = IconSparkles,
                IsSelected = true,
                TargetPaths = new List<string> { Path.Combine(localApp, @"Microsoft\Terminal Server Client\Cache") }
            });

            list.Add(new CleanItemViewModel
            {
                Id = "dism_pdb_cache",
                Title = "[Dism++] PDB 调试符号缓存文件",
                Subtitle = @"清理 Symbols 与 SymbolCache 本地调试符号缓存",
                Category = CleanCategory.GeneralCache,
                IconBg = "#5AC8FA",
                IconPath = IconSparkles,
                IsSelected = true,
                TargetPaths = new List<string>
                {
                    @"C:\Symbols",
                    @"C:\Windows\Symbols",
                    Path.Combine(localApp, "Symbols"),
                    Path.Combine(localApp, @"Temp\SymbolCache")
                }
            });

            var dotnetPaths = new List<string> { @"C:\Windows\assembly\temp", @"C:\Windows\assembly\tmp" };
            foreach (var d in SafeGetDirs(@"C:\Windows\assembly", "NativeImages_*"))
                dotnetPaths.Add(Path.Combine(d, "Temp"));
            foreach (var fw in SafeGetDirs(@"C:\Windows\Microsoft.NET", "Framework*"))
                foreach (var ver in SafeGetDirs(fw, "*"))
                    dotnetPaths.Add(Path.Combine(ver, "Temporary ASP.NET Files"));
            foreach (var clr in SafeGetDirs(Path.Combine(localApp, "Microsoft"), "CLR_*"))
                dotnetPaths.Add(Path.Combine(clr, "UsageLogs"));

            list.Add(new CleanItemViewModel
            {
                Id = "dism_dotnet_cache",
                Title = "[Dism++] .NET 程序集缓存",
                Subtitle = "清理 .NET NativeImages 临时区、ASP.NET 临时编译文件与 CLR UsageLogs",
                Category = CleanCategory.GeneralCache,
                IconBg = "#5856D6",
                IconPath = IconChip,
                IsSelected = true,
                TargetPaths = DeduplicateExisting(dotnetPaths)
            });

            list.Add(new CleanItemViewModel
            {
                Id = "dism_prefetch",
                Title = "[Dism++] Windows 预读取文件 (Prefetch)",
                Subtitle = @"清理 C:\Windows\Prefetch 旧程序启动预读缓存",
                Category = CleanCategory.GeneralCache,
                IconBg = "#007AFF",
                IconPath = IconClock,
                RequireAdmin = true,
                IsSelected = true,
                TargetPaths = new List<string> { @"C:\Windows\Prefetch" }
            });

            list.Add(new CleanItemViewModel
            {
                Id = "dism_thumb_safe",
                Title = "[Dism++] 缩略图缓存 (免重启 Explorer 模式)",
                Subtitle = "清理未锁定的 thumbcache_*.db（如需重启 Explorer 彻底清理可在「系统相关」开启）",
                Category = CleanCategory.GeneralCache,
                IconBg = "#34C759",
                IconPath = IconSparkles,
                IsSelected = true,
                SpecialKind = SpecialActionKind.ThumbnailNoRestart,
                TargetPaths = new List<string> { Path.Combine(localApp, @"Microsoft\Windows\Explorer") },
                FilePattern = "thumbcache_*.db"
            });

            list.Add(new CleanItemViewModel
            {
                Id = "dism_wininet",
                Title = "[Dism++] WinINet 网页缓存",
                Subtitle = "清理用户与系统账户下的 INetCache 与 IE 兼容网页缓存（保留 Cookies）",
                Category = CleanCategory.GeneralCache,
                IconBg = "#32ADE6",
                IconPath = IconSparkles,
                IsSelected = true,
                TargetPaths = DeduplicateExisting(new[]
                {
                    Path.Combine(localApp, @"Microsoft\Windows\INetCache"),
                    Path.Combine(localApp, @"Microsoft\Windows\IECompatCache"),
                    Path.Combine(localApp, @"Microsoft\Windows\IECompatUaCache"),
                    @"C:\Windows\System32\config\systemprofile\AppData\Local\Microsoft\Windows\INetCache",
                    @"C:\Windows\SysWOW64\config\systemprofile\AppData\Local\Microsoft\Windows\INetCache"
                })
            });

            list.Add(new CleanItemViewModel
            {
                Id = "sys_user_temp",
                Title = "用户与系统临时文件夹 (Temp)",
                Subtitle = @"清理 AppData\Local\Temp 与 C:\Windows\Temp（正在占用的文件自动安全跳过）",
                Category = CleanCategory.GeneralCache,
                IconBg = "#FF9500",
                IconPath = IconTrash,
                IsSelected = true,
                TargetPaths = DeduplicateExisting(new[] { Path.Combine(localApp, "Temp"), @"C:\Windows\Temp" })
            });

            list.Add(new CleanItemViewModel
            {
                Id = "app_updaters",
                Title = "软件自动更新器残留 (*-updater)",
                Subtitle = "自动通配清理 Electron / 桌面软件下载遗留的历史安装包",
                Category = CleanCategory.GeneralCache,
                IconBg = "#FF9500",
                IconPath = IconArchive,
                IsSelected = true,
                TargetPaths = SafeGetDirs(localApp, "*-updater")
            });

            list.Add(new CleanItemViewModel
            {
                Id = "dev_pkg_caches",
                Title = "开发工具与包管理器缓存 (uv / pip / npm / Go)",
                Subtitle = "清理 Python uv/pip、Node.js npm、Go 编译缓存与 GoogleUpdater 组件缓存",
                Category = CleanCategory.GeneralCache,
                IconBg = "#34C759",
                IconPath = IconChip,
                IsSelected = true,
                TargetPaths = DeduplicateExisting(new[]
                {
                    Path.Combine(localApp, @"uv\cache"),
                    Path.Combine(localApp, @"pip\Cache"),
                    Path.Combine(localApp, "npm-cache"),
                    Path.Combine(roamingApp, "npm-cache"),
                    Path.Combine(localApp, "go-build"),
                    Path.Combine(localApp, @"Google\GoogleUpdater\crx_cache")
                })
            });

            string edgeDefault = Path.Combine(localApp, @"Microsoft\Edge\User Data\Default");
            list.Add(new CleanItemViewModel
            {
                Id = "edge_browser_cache",
                Title = "Microsoft Edge 网页缓存与膨胀扩展日志",
                Subtitle = "清理 ExtensionActivityEdge 膨胀日志与网页/代码缓存（Edge 运行时自动保护跳过）",
                Category = CleanCategory.GeneralCache,
                IconBg = "#007AFF",
                IconPath = IconSparkles,
                IsSelected = true,
                SpecialKind = SpecialActionKind.EdgeBrowserCache,
                TargetPaths = DeduplicateExisting(new[]
                {
                    Path.Combine(edgeDefault, "Cache"),
                    Path.Combine(edgeDefault, "Code Cache"),
                    Path.Combine(edgeDefault, "GPUCache"),
                    Path.Combine(localApp, @"Microsoft\Edge\User Data\component_crx_cache")
                })
            });

            list.Add(new CleanItemViewModel
            {
                Id = "desktop_media_caches",
                Title = "常见桌面、网盘与多媒体软件缓存",
                Subtitle = "涵盖 PikPak 视频缓存、Outlook 网页缓存、123云盘、夸克网盘、Steam、网易云、小米 AI 搜索等",
                Category = CleanCategory.GeneralCache,
                IconBg = "#AF52DE",
                IconPath = IconSparkles,
                IsSelected = true,
                TargetPaths = DeduplicateExisting(new[]
                {
                    Path.Combine(roamingApp, @"PikPak\Profiles\player-cache"),
                    Path.Combine(roamingApp, @"PikPak\Cache"),
                    Path.Combine(localApp, @"Microsoft\Olk\EBWebView\Default\Cache"),
                    Path.Combine(localApp, @"Microsoft\Olk\EBWebView\Default\Code Cache"),
                    Path.Combine(localApp, @"Microsoft\Olk\logs"),
                    Path.Combine(roamingApp, @"123pan\Cache"),
                    Path.Combine(roamingApp, @"123pan\Code Cache"),
                    Path.Combine(localApp, @"Steam\htmlcache"),
                    Path.Combine(localApp, @"QuarkCloudDrive\User Data\Default\Cache"),
                    Path.Combine(localApp, @"QuarkCloudDrive\User Data\GrShaderCache"),
                    Path.Combine(roamingApp, @"Guangyapan\Cache"),
                    Path.Combine(roamingApp, @"Comfy Desktop\Cache"),
                    Path.Combine(roamingApp, @"Grok Bot\Code Cache"),
                    Path.Combine(roamingApp, @"Xiaomi MiMo\Code Cache"),
                    Path.Combine(localApp, @"NetEase\CloudMusic\cacheresource"),
                    Path.Combine(roamingApp, @"thunder\Cache"),
                    Path.Combine(roamingApp, @"CC\Logs"),
                    Path.Combine(roamingApp, @"EA\AC\Cache"),
                    @"C:\ProgramData\MI\AIService\search\cache"
                })
            });

            // =========================================================================
            // 二、五大通讯与办公软件专项缓存模块（C 盘默认开启；非 C 盘迁移路径归入其他盘可选项）
            // =========================================================================
            BuildWeChatItems(list, roamingApp, myDocs, nonCDriveImCaches);
            BuildQQItems(list, roamingApp, myDocs, publicDocs, nonCDriveImCaches);
            BuildWXWorkItems(list, roamingApp, myDocs, nonCDriveImCaches);
            BuildWeLinkItems(list, roamingApp, localApp);
            BuildFeishuItems(list, roamingApp, localApp);

            // =========================================================================
            // 三、Dism++『过期文件』模块（默认开启 IsSelected = true）
            // =========================================================================
            var oldSysPaths = new List<string>
            {
                @"C:\Windows.old",
                @"C:\$Windows.~BT",
                @"C:\$Windows.~WS",
                @"C:\$SysReset",
                @"C:\$HardLinkBackup",
                @"C:\Windows\Panther\NewOS",
                @"C:\Windows\WinSxS\Temp\PendingDeletes"
            };
            oldSysPaths.AddRange(SafeGetDirs(Path.Combine(localApp, "Temp"), "Dism++*"));
            foreach (var dismDir in SafeGetDirs(@"C:\", "*Dism++*"))
            {
                oldSysPaths.Add(Path.Combine(dismDir, @"Config\Temp"));
                oldSysPaths.Add(Path.Combine(dismDir, "Logs"));
            }

            list.Add(new CleanItemViewModel
            {
                Id = "exp_old_dism_sys",
                Title = "[过期文件] 以前的 Dism++ 组件与旧系统残留",
                Subtitle = @"清理 Dism++ 临时组件、$HardLinkBackup 备份残留、Windows.old、$Windows.~BT 及 WinSxS PendingDeletes",
                Category = CleanCategory.ExpiredFiles,
                IconBg = "#FF9500",
                IconPath = IconClock,
                RequireAdmin = true,
                IsSelected = true,
                TargetPaths = DeduplicateExisting(oldSysPaths)
            });

            list.Add(new CleanItemViewModel
            {
                Id = "exp_redundant_drivers",
                Title = "[过期文件] 已被新版取代的冗余旧驱动包",
                Subtitle = @"自动比对硬件绑定状态，仅移除 DriverStore 中已有同名新版在用且未绑定设备的旧驱动",
                Category = CleanCategory.ExpiredFiles,
                IconBg = "#007AFF",
                IconPath = IconChip,
                RequireAdmin = true,
                IsSelected = true,
                SpecialKind = SpecialActionKind.RedundantDrivers
            });

            list.Add(new CleanItemViewModel
            {
                Id = "exp_winsxs_resetbase",
                Title = "[过期文件] 被取代的 WinSxS 组件 (DISM ResetBase)",
                Subtitle = "调用 DISM /StartComponentCleanup /ResetBase 清理已被新补丁取代的旧组件备份",
                Category = CleanCategory.ExpiredFiles,
                IconBg = "#5856D6",
                IconPath = IconArchive,
                RequireAdmin = true,
                IsSelected = true,
                SpecialKind = SpecialActionKind.WinSxSResetBase
            });

            // =========================================================================
            // 四、Dism++『系统相关』与高阶可选项（默认全部关闭 IsSelected = false）
            // =========================================================================
            list.Add(new CleanItemViewModel
            {
                Id = "opt_wer_reports",
                Title = "[系统相关] Windows 报告",
                Subtitle = "清理 Windows 错误报告 (WER)、应用崩溃转储 (CrashDumps) 与蓝屏 Minidump / MEMORY.DMP",
                Category = CleanCategory.SystemOptional,
                IconBg = "#FF3B30",
                IconPath = IconGear,
                IsSelected = false,
                TargetPaths = DeduplicateExisting(new[]
                {
                    @"C:\ProgramData\Microsoft\Windows\WER\ReportArchive",
                    @"C:\ProgramData\Microsoft\Windows\WER\ReportQueue",
                    @"C:\ProgramData\Microsoft\Windows\WER\Temp",
                    Path.Combine(localApp, @"Microsoft\Windows\WER\ReportArchive"),
                    Path.Combine(localApp, @"Microsoft\Windows\WER\ReportQueue"),
                    Path.Combine(localApp, @"Microsoft\Windows\WER\ERC"),
                    Path.Combine(localApp, "CrashDumps"),
                    @"C:\Windows\Minidump",
                    @"C:\Windows\LiveKernelReports",
                    @"C:\Windows\MEMORY.DMP"
                })
            });

            var evtPaths = new List<string> { @"C:\Windows\System32\winevt\Logs", @"C:\Windows\Logs" };
            evtPaths.AddRange(SafeGetFiles(@"C:\Windows\Panther", "*.log"));
            evtPaths.AddRange(SafeGetFiles(@"C:\Windows\inf", "setupapi.*.log"));

            list.Add(new CleanItemViewModel
            {
                Id = "opt_win_events",
                Title = "[系统相关] Windows 事件",
                Subtitle = "清空事件查看器日志通道 (winevt\\Logs) 及 CBS / DISM / SetupAPI 历史安装日志",
                Category = CleanCategory.SystemOptional,
                IconBg = "#FF9500",
                IconPath = IconGear,
                RequireAdmin = true,
                IsSelected = false,
                SpecialKind = SpecialActionKind.WindowsEventLogs,
                TargetPaths = DeduplicateExisting(evtPaths)
            });

            list.Add(new CleanItemViewModel
            {
                Id = "opt_wu_history",
                Title = "[系统相关] Windows 更新安装记录",
                Subtitle = @"重置 SoftwareDistribution\DataStore（会清空系统设置中的历史更新显示列表）",
                Category = CleanCategory.SystemOptional,
                IconBg = "#007AFF",
                IconPath = IconClock,
                RequireAdmin = true,
                IsSelected = false,
                SpecialKind = SpecialActionKind.WindowsUpdateHistory,
                TargetPaths = new List<string> { @"C:\Windows\SoftwareDistribution\DataStore" }
            });

            var appxTempPaths = new List<string>
            {
                @"C:\Program Files\WindowsApps\Deleted",
                @"C:\Program Files\WindowsApps\DeletedAllUserPackages"
            };
            foreach (var pkg in SafeGetDirs(Path.Combine(localApp, "Packages"), "*"))
            {
                appxTempPaths.Add(Path.Combine(pkg, "TempState"));
                appxTempPaths.Add(Path.Combine(pkg, @"AC\Temp"));
                appxTempPaths.Add(Path.Combine(pkg, @"AC\INetCache"));
            }

            list.Add(new CleanItemViewModel
            {
                Id = "opt_broken_appx",
                Title = "[系统相关] 损坏的 Appx 与 UWP 暂存区",
                Subtitle = @"清理 WindowsApps\Deleted* 卸载残留目录及 UWP 应用 TempState 临时暂存文件",
                Category = CleanCategory.SystemOptional,
                IconBg = "#AF52DE",
                IconPath = IconGear,
                IsSelected = false,
                TargetPaths = DeduplicateExisting(appxTempPaths)
            });

            list.Add(new CleanItemViewModel
            {
                Id = "opt_restore_points",
                Title = "[系统相关] 系统还原点",
                Subtitle = "删除 C 盘所有 VSS 卷影副本与历史系统还原点（删除后无法回退到旧还原点）",
                Category = CleanCategory.SystemOptional,
                IconBg = "#FF3B30",
                IconPath = IconClock,
                RequireAdmin = true,
                IsSelected = false,
                SpecialKind = SpecialActionKind.SystemRestorePoints
            });

            list.Add(new CleanItemViewModel
            {
                Id = "opt_explorer_thumb",
                Title = "[系统相关] 缩略图缓存深度清理 (短暂重启 Explorer)",
                Subtitle = "自动重启 explorer.exe 以释放并彻底清空被系统锁定的 thumbcache / iconcache 数据库",
                Category = CleanCategory.SystemOptional,
                IconBg = "#32ADE6",
                IconPath = IconSparkles,
                IsSelected = false,
                SpecialKind = SpecialActionKind.ExplorerThumbnailDeep,
                TargetPaths = new List<string> { Path.Combine(localApp, @"Microsoft\Windows\Explorer") }
            });

            list.Add(new CleanItemViewModel
            {
                Id = "opt_safe_hardlink_merge",
                Title = "[可选专项] 安全硬链接去重合并 (用户静态包目录)",
                Subtitle = "仅在同权限用户静态目录 (Programs / WinGet / Python) 内对 >=256KB 相同动态库建立硬链接去重（不碰系统目录）",
                Category = CleanCategory.SystemOptional,
                IconBg = "#5856D6",
                IconPath = IconArchive,
                IsSelected = false,
                SpecialKind = SpecialActionKind.SafeHardLinkMerge,
                TargetPaths = DeduplicateExisting(new[]
                {
                    Path.Combine(localApp, "Programs"),
                    Path.Combine(localApp, @"Microsoft\WinGet\Packages"),
                    Path.Combine(localApp, "Python")
                })
            });

            list.Add(new CleanItemViewModel
            {
                Id = "opt_gpu_shader",
                Title = "[可选专项] AMD / DirectX 显卡着色器缓存",
                Subtitle = "清理 AMD DxcCache / DxCache / VkCache 与 Direct3D D3DSCache（首次进游戏会重新编译）",
                Category = CleanCategory.SystemOptional,
                IconBg = "#FF2D55",
                IconPath = IconChip,
                IsSelected = false,
                TargetPaths = DeduplicateExisting(new[]
                {
                    Path.Combine(localApp, @"AMD\DxcCache"),
                    Path.Combine(localApp, @"AMD\DxCache"),
                    Path.Combine(localApp, @"AMD\OglCache"),
                    Path.Combine(localApp, @"AMD\VkCache"),
                    Path.Combine(localApp, "D3DSCache")
                })
            });

            list.Add(new CleanItemViewModel
            {
                Id = "opt_recycle_bin_c",
                Title = "[可选专项] 清空 C 盘系统回收站",
                Subtitle = "彻底清空 C 盘回收站内已删除的文件",
                Category = CleanCategory.SystemOptional,
                DriveRoot = @"C:\",
                IconBg = "#8E8E93",
                IconPath = IconTrash,
                IsSelected = false,
                SpecialKind = SpecialActionKind.RecycleBinDrive
            });

            // =========================================================================
            // 五、其他本地磁盘（D:/E:/F: 等）垃圾扫描可选项（默认全部关闭 IsSelected = false）
            // =========================================================================
            BuildOtherDrivesItems(list, nonCDriveImCaches);

            // =========================================================================
            // 六、国内常见推广/流氓软件卸载与残留清理（默认全部关闭 IsSelected = false）
            // =========================================================================
            list.AddRange(BloatwareScanner.BuildFamilyCatalogItems());

            // =========================================================================
            // 六、无损 LZX 透明压缩模块
            // =========================================================================
            var compressCandidates = new (string Title, string Path, bool Admin)[]
            {
                (@"系统驱动备份仓库 (DriverStore\FileRepository)", @"C:\Windows\System32\DriverStore\FileRepository", true),
                (@"AMD ROCm AI 计算库 (Program Files\AMD\ROCm)", @"C:\Program Files\AMD\ROCm", true),
                (@"AMD 显卡控制中心 (Program Files\AMD\CNext)", @"C:\Program Files\AMD\CNext", true),
                (@"Microsoft Office 程序目录", @"C:\Program Files\Microsoft Office", true),
                (@"Microsoft Edge / WebView2 运行库 (x86)", @"C:\Program Files (x86)\Microsoft", true),
                (@"小米电脑管家程序目录 (Program Files\MI)", @"C:\Program Files\MI", true),
                (@"用户级独立安装程序目录 (AppData\Local\Programs)", Path.Combine(localApp, "Programs"), false),
                (@"WinGet 便携软件包目录 (WinGet\Packages)", Path.Combine(localApp, @"Microsoft\WinGet\Packages"), false),
                (@"Python 本地运行环境 (AppData\Local\Python)", Path.Combine(localApp, "Python"), false),
                (@"Xiaomi MiMo 运行时组件 (Roaming\Xiaomi MiMo)", Path.Combine(roamingApp, "Xiaomi MiMo"), false),
                (@"微信内置插件运行库 (xwechat\xplugin)", Path.Combine(roamingApp, @"Tencent\xwechat\xplugin"), false),
                (@"企业微信小程序与文档转换组件 (WXWork Plugins)", Path.Combine(roamingApp, @"Tencent\WXWork\wwmapp"), false),
                (@"飞书沙箱基础运行环境 (LarkShell\sandbox_runtime\bases)", Path.Combine(roamingApp, @"LarkShell\sandbox_runtime\bases"), false)
            };

            int compIdx = 0;
            foreach (var c in compressCandidates)
            {
                if (!Directory.Exists(c.Path)) continue;
                compIdx++;
                list.Add(new CleanItemViewModel
                {
                    Id = $"lzx_comp_{compIdx}",
                    Title = c.Title,
                    Subtitle = $"{c.Path}（仅增量压缩新写入的未压缩文件，零性能损耗）",
                    Category = CleanCategory.LzxCompression,
                    IconBg = "#5856D6",
                    IconPath = IconArchive,
                    RequireAdmin = c.Admin,
                    IsSelected = true,
                    SpecialKind = SpecialActionKind.LzxCompressDir,
                    TargetPaths = new List<string> { c.Path }
                });
            }

            foreach (var item in list)
                item.ResetToPendingScan();

            return list;
        }

        // ==================== 其他本地磁盘（非 C 盘）可选垃圾扫描项构建 ====================

        private static void BuildOtherDrivesItems(
            List<CleanItemViewModel> list,
            Dictionary<string, List<(string AppTag, string Path)>> nonCDriveImCaches)
        {
            foreach (var drive in GetOtherFixedDrives())
            {
                string root = drive.Name; // 例如 "D:\"
                string drvTag = root.TrimEnd('\\'); // 例如 "D:"
                char drvLetter = char.ToUpperInvariant(root[0]);

                // 1. 该盘系统回收站
                list.Add(new CleanItemViewModel
                {
                    Id = $"other_{drvLetter}_recycle",
                    Title = $"[{drvTag} 盘] 系统回收站 ($RECYCLE.BIN)",
                    Subtitle = $"清空 {drvTag} 盘回收站中已删除的文件",
                    Category = CleanCategory.OtherDrives,
                    DriveRoot = root,
                    IconBg = "#8E8E93",
                    IconPath = IconTrash,
                    IsSelected = false,
                    SpecialKind = SpecialActionKind.RecycleBinDrive
                });

                // 2. 该盘常见临时目录、系统升级残留与开发/游戏缓存
                var tempAndCacheDirs = new List<string>
                {
                    Path.Combine(root, "Temp"),
                    Path.Combine(root, "tmp"),
                    Path.Combine(root, "msdownld.tmp"),
                    Path.Combine(root, "Config.Msi"),
                    Path.Combine(root, "$Windows.~BT"),
                    Path.Combine(root, "$Windows.~WS"),
                    Path.Combine(root, "$HardLinkBackup"),
                    Path.Combine(root, "npm-cache"),
                    Path.Combine(root, "pip-cache"),
                    Path.Combine(root, "uv-cache"),
                    Path.Combine(root, "NuGetScratch"),
                    Path.Combine(root, @".gradle\caches"),
                    Path.Combine(root, @".cargo\registry\cache"),
                    Path.Combine(root, @"Steam\appcache\httpcache"),
                    Path.Combine(root, @"Steam\logs"),
                    Path.Combine(root, @"Steam\dumps"),
                    Path.Combine(root, @"Steam\steamapps\shadercache"),
                    Path.Combine(root, @"SteamLibrary\steamapps\shadercache"),
                    Path.Combine(root, @"WeGame\logs")
                };
                foreach (var dismDir in SafeGetDirs(root, "*Dism++*"))
                {
                    tempAndCacheDirs.Add(Path.Combine(dismDir, @"Config\Temp"));
                    tempAndCacheDirs.Add(Path.Combine(dismDir, "Logs"));
                }
                foreach (var foundDir in SafeGetDirs(root, "FOUND.*"))
                {
                    if (Regex.IsMatch(Path.GetFileName(foundDir), @"^FOUND\.\d{3}$", RegexOptions.IgnoreCase))
                        tempAndCacheDirs.Add(foundDir);
                }

                list.Add(new CleanItemViewModel
                {
                    Id = $"other_{drvLetter}_temp_caches",
                    Title = $"[{drvTag} 盘] 临时文件夹、开发缓存与游戏平台日志缓存",
                    Subtitle = $"扫描 {drvTag} 盘下的 Temp / tmp、Windows 升级残留、Dism++ 临时文件、Steam/WeGame 日志与开发缓存",
                    Category = CleanCategory.OtherDrives,
                    DriveRoot = root,
                    IconBg = "#007AFF",
                    IconPath = IconDrive,
                    IsSelected = false,
                    TargetPaths = DeduplicateExisting(tempAndCacheDirs)
                });

                // 3. 迁移至该盘的通讯与办公软件缓存（微信 / QQ / 企业微信 自定义数据路径下的纯缓存）
                if (nonCDriveImCaches.TryGetValue(drvTag, out var migratedList) && migratedList.Count > 0)
                {
                    var appNames = string.Join(" / ", migratedList.Select(m => m.AppTag).Distinct());
                    list.Add(new CleanItemViewModel
                    {
                        Id = $"other_{drvLetter}_im_migrated",
                        Title = $"[{drvTag} 盘] 自定义迁移至该盘的通讯办公缓存 ({appNames})",
                        Subtitle = $"清理迁移到 {drvTag} 盘的 {appNames} 临时与网页渲染缓存（100% 保护聊天数据库与接收文件）",
                        Category = CleanCategory.OtherDrives,
                        DriveRoot = root,
                        IconBg = "#34C759",
                        IconPath = IconShield,
                        IsSelected = false,
                        TargetPaths = migratedList.Select(m => m.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                    });
                }

                // 4. 该盘软件目录浅层离散垃圾扫描（.tmp / .dmp 崩溃转储 / Thumbs.db / CrashDumps）
                var shallowScanRoots = new List<string> { root };
                foreach (var commonAppRoot in new[]
                {
                    Path.Combine(root, "Program Files"),
                    Path.Combine(root, "Program Files (x86)"),
                    Path.Combine(root, "Programs"),
                    Path.Combine(root, "Software"),
                    Path.Combine(root, "Apps"),
                    Path.Combine(root, "Games")
                })
                {
                    if (Directory.Exists(commonAppRoot))
                        shallowScanRoots.Add(commonAppRoot);
                }

                list.Add(new CleanItemViewModel
                {
                    Id = $"other_{drvLetter}_shallow_junk",
                    Title = $"[{drvTag} 盘] 应用程序崩溃转储与临时残留文件 (*.dmp / *.tmp / Thumbs.db)",
                    Subtitle = $"受控浅层扫描 {drvTag} 盘根目录与常用软件目录下的崩溃转储包、.tmp 临时文件及 CrashDumps（不触碰个人文档）",
                    Category = CleanCategory.OtherDrives,
                    DriveRoot = root,
                    IconBg = "#FF9500",
                    IconPath = IconDrive,
                    IsSelected = false,
                    SpecialKind = SpecialActionKind.OtherDriveShallowJunk,
                    TargetPaths = shallowScanRoots
                });
            }
        }

        // ==================== 五大通讯与办公软件目录探测 ====================

        private static void BuildWeChatItems(
            List<CleanItemViewModel> list,
            string roamingApp,
            string myDocs,
            Dictionary<string, List<(string AppTag, string Path)>> nonCDriveImCaches)
        {
            var logsAndUpdates = DeduplicateExisting(new[]
            {
                Path.Combine(roamingApp, @"Tencent\xwechat\log"),
                Path.Combine(roamingApp, @"Tencent\xwechat\crashinfo"),
                Path.Combine(roamingApp, @"Tencent\xwechat\update"),
                Path.Combine(roamingApp, @"Tencent\WeChat\log"),
                Path.Combine(roamingApp, @"Tencent\WeChat\patch"),
                Path.Combine(roamingApp, @"Tencent\WeChat\crashinfo")
            });

            var webCaches = new List<string>
            {
                Path.Combine(roamingApp, @"Tencent\xwechat\radium\cache"),
                Path.Combine(roamingApp, @"Tencent\WeChat\XWeb\Cache")
            };
            webCaches.AddRange(ExpandChromiumProfiles(SafeGetDirs(Path.Combine(roamingApp, @"Tencent\xwechat\radium\web\profiles"), "*")));
            foreach (var u in SafeGetDirs(Path.Combine(roamingApp, @"Tencent\xwechat\radium\users"), "*"))
            {
                webCaches.Add(Path.Combine(u, @"applet\packages"));
                webCaches.Add(Path.Combine(u, @"applet\codecache"));
            }

            list.Add(new CleanItemViewModel
            {
                Id = "im_wechat_app",
                Title = "[微信] 运行日志、内置网页与小程序包缓存",
                Subtitle = "兼容微信 4.0 (xwechat) 与 3.x：清理日志、崩溃转储、网页缓存及小程序临时包",
                Category = CleanCategory.IMApps,
                IconBg = "#34C759",
                IconPath = IconChat,
                IsSelected = true,
                TargetPaths = DeduplicateExisting(logsAndUpdates.Concat(webCaches))
            });

            var wxRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                Path.Combine(myDocs, "xwechat_files"),
                Path.Combine(myDocs, "WeChat Files")
            };
            foreach (var ini in SafeGetFiles(Path.Combine(roamingApp, @"Tencent\xwechat\config"), "*.ini"))
            {
                try
                {
                    string txt = File.ReadAllText(ini, Encoding.UTF8).Trim();
                    if (Directory.Exists(txt))
                    {
                        wxRoots.Add(txt);
                        string sub = Path.Combine(txt, "xwechat_files");
                        if (Directory.Exists(sub)) wxRoots.Add(sub);
                    }
                }
                catch { }
            }
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Tencent\WeChat");
                string regPath = key?.GetValue("FileSavePath") as string;
                if (!string.IsNullOrWhiteSpace(regPath) && !regPath.Equals("MyDocument:", StringComparison.OrdinalIgnoreCase) && Directory.Exists(regPath))
                {
                    wxRoots.Add(regPath);
                    string sub = Path.Combine(regPath, "WeChat Files");
                    if (Directory.Exists(sub)) wxRoots.Add(sub);
                }
            }
            catch { }

            var skipNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "All Users", "all_users", "Applet", "WMPF", "Backup" };
            var accCaches = new List<string>();
            foreach (var root in wxRoots)
            {
                if (!Directory.Exists(root)) continue;
                foreach (var acc in SafeGetDirs(root, "*"))
                {
                    string name = Path.GetFileName(acc);
                    if (skipNames.Contains(name)) continue;
                    accCaches.Add(Path.Combine(acc, "cache"));
                    accCaches.Add(Path.Combine(acc, "temp"));
                    accCaches.Add(Path.Combine(acc, "apm_record"));
                    accCaches.Add(Path.Combine(acc, @"FileStorage\Cache"));
                    accCaches.Add(Path.Combine(acc, @"FileStorage\Temp"));
                    accCaches.Add(Path.Combine(acc, @"FileStorage\Sns\Cache"));
                    accCaches.Add(Path.Combine(acc, @"FileStorage\CustomEmotion\Temp"));
                }
            }

            RouteImAccountCaches(list, "im_wechat_acc", "微信", "[微信] 账号临时文件与图片视频解码缓存",
                "仅清理账号下 cache / temp 临时解码数据，100% 保留聊天记录数据库与接收文件", "#34C759", accCaches, nonCDriveImCaches);
        }

        private static void BuildQQItems(
            List<CleanItemViewModel> list,
            string roamingApp,
            string myDocs,
            string publicDocs,
            Dictionary<string, List<(string AppTag, string Path)>> nonCDriveImCaches)
        {
            var qqWeb = new List<string>
            {
                Path.Combine(roamingApp, @"QQ\log"),
                Path.Combine(roamingApp, @"QQ\Crashpad\reports"),
                Path.Combine(roamingApp, @"Tencent\QQ\STemp"),
                Path.Combine(roamingApp, @"Tencent\QQ\Temp"),
                Path.Combine(roamingApp, @"Tencent\QQ\webkit_cache")
            };
            qqWeb.AddRange(ExpandChromiumProfiles(new[] { Path.Combine(roamingApp, "QQ") }));
            qqWeb.AddRange(ExpandChromiumProfiles(SafeGetDirs(Path.Combine(roamingApp, @"QQ\Partitions"), "*")));

            list.Add(new CleanItemViewModel
            {
                Id = "im_qq_app",
                Title = "[QQ] 内置网页、分区缓存与崩溃日志",
                Subtitle = "兼容新版 NTQQ 与经典版 QQ：清理内置浏览器 Partitions 缓存与日志（保留聊天记录与 FileRecv）",
                Category = CleanCategory.IMApps,
                IconBg = "#007AFF",
                IconPath = IconChat,
                IsSelected = true,
                TargetPaths = DeduplicateExisting(qqWeb)
            });

            var qqRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.Combine(myDocs, "Tencent Files") };
            string qqIni = Path.Combine(publicDocs, @"Tencent\QQ\UserDataInfo.ini");
            if (File.Exists(qqIni))
            {
                try
                {
                    foreach (var line in File.ReadAllLines(qqIni))
                    {
                        if (line.StartsWith("UserDataSavePath=", StringComparison.OrdinalIgnoreCase))
                        {
                            string p = line.Substring("UserDataSavePath=".Length).Trim();
                            if (Directory.Exists(p))
                            {
                                qqRoots.Add(p);
                                string sub = Path.Combine(p, "Tencent Files");
                                if (Directory.Exists(sub)) qqRoots.Add(sub);
                            }
                        }
                    }
                }
                catch { }
            }

            var qqAccCaches = new List<string>();
            foreach (var root in qqRoots)
            {
                if (!Directory.Exists(root)) continue;
                foreach (var uinDir in SafeGetDirs(root, "*"))
                {
                    if (!Regex.IsMatch(Path.GetFileName(uinDir), @"^\d+$")) continue;
                    qqAccCaches.Add(Path.Combine(uinDir, @"nt_qq\nt_temp"));
                    qqAccCaches.Add(Path.Combine(uinDir, @"nt_qq\nt_data\Log"));
                    qqAccCaches.Add(Path.Combine(uinDir, @"Image\Cache"));
                    qqAccCaches.Add(Path.Combine(uinDir, @"Video\Cache"));
                    qqAccCaches.Add(Path.Combine(uinDir, @"Audio\Cache"));
                    qqAccCaches.Add(Path.Combine(uinDir, "AppWebCache"));
                }
            }

            RouteImAccountCaches(list, "im_qq_acc", "QQ", "[QQ] 账号临时文件与运行日志",
                "清理账号下 nt_temp 与历史缓存（保护 nt_db 聊天库、原图与接收文件）", "#007AFF", qqAccCaches, nonCDriveImCaches);
        }

        private static void BuildWXWorkItems(
            List<CleanItemViewModel> list,
            string roamingApp,
            string myDocs,
            Dictionary<string, List<(string AppTag, string Path)>> nonCDriveImCaches)
        {
            var wxwApp = new List<string>
            {
                Path.Combine(roamingApp, @"Tencent\WXWork\upgrade"),
                Path.Combine(roamingApp, @"Tencent\WXWork\patch"),
                Path.Combine(roamingApp, @"Tencent\WXWork\Log"),
                Path.Combine(roamingApp, @"Tencent\WXWork\radium\cache")
            };
            wxwApp.AddRange(ExpandChromiumProfiles(new[]
            {
                Path.Combine(roamingApp, @"Tencent\WXWork\cef"),
                Path.Combine(roamingApp, @"Tencent\WXWork\compatible_cef")
            }));

            list.Add(new CleanItemViewModel
            {
                Id = "im_wxwork_app",
                Title = "[企业微信] 历史升级包、补丁残留与运行日志",
                Subtitle = @"清理 WXWork\upgrade、patch 升级安装包、Log 日志及 CEF 内核缓存",
                Category = CleanCategory.IMApps,
                IconBg = "#32ADE6",
                IconPath = IconChat,
                IsSelected = true,
                TargetPaths = DeduplicateExisting(wxwApp)
            });

            var wxwRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.Combine(myDocs, "WXWork") };
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Tencent\WXWork");
                string regPath = key?.GetValue("DataLocationPath") as string;
                if (!string.IsNullOrWhiteSpace(regPath) && Directory.Exists(regPath))
                    wxwRoots.Add(regPath);
            }
            catch { }

            var wxwAcc = new List<string>();
            foreach (var root in wxwRoots)
            {
                if (!Directory.Exists(root)) continue;
                wxwAcc.AddRange(ExpandChromiumProfiles(new[] { root, Path.Combine(root, "Default") }));
                wxwAcc.AddRange(ExpandChromiumProfiles(SafeGetDirs(Path.Combine(root, "Profiles"), "*")));
                foreach (var acc in SafeGetDirs(root, "*"))
                {
                    if (!Regex.IsMatch(Path.GetFileName(acc), @"^\d{10,}$")) continue;
                    wxwAcc.Add(Path.Combine(acc, "Cache"));
                    wxwAcc.Add(Path.Combine(acc, "WXWorkCefCache"));
                    wxwAcc.Add(Path.Combine(acc, "Temp"));
                }
            }

            RouteImAccountCaches(list, "im_wxwork_acc", "企业微信", "[企业微信] 账号缓存与网页渲染缓存",
                "清理账号下 Cache 与 WXWorkCefCache（严格保护 Data 聊天记录与 WeDrive 微盘文件）", "#32ADE6", wxwAcc, nonCDriveImCaches);
        }

        private static void BuildWeLinkItems(List<CleanItemViewModel> list, string roamingApp, string localApp)
        {
            var wlPaths = new List<string>
            {
                Path.Combine(roamingApp, @"WeLink\log"),
                Path.Combine(roamingApp, @"WeLink\update"),
                Path.Combine(roamingApp, @"WeLink\appdata\h5\temp"),
                Path.Combine(roamingApp, @"WeLink\Crashpad\reports")
            };
            wlPaths.AddRange(ExpandChromiumProfiles(new[]
            {
                Path.Combine(roamingApp, "WeLink"),
                Path.Combine(localApp, "WeLink")
            }));
            wlPaths.AddRange(ExpandChromiumProfiles(SafeGetDirs(Path.Combine(roamingApp, @"WeLink\Partitions"), "*")));

            list.Add(new CleanItemViewModel
            {
                Id = "im_welink",
                Title = "[华为 WeLink] 运行日志、历史更新包与网页缓存",
                Subtitle = "清理 WeLink 日志、update 历史升级包、内置浏览器缓存及 H5 临时目录",
                Category = CleanCategory.IMApps,
                IconBg = "#5856D6",
                IconPath = IconChat,
                IsSelected = true,
                TargetPaths = DeduplicateExisting(wlPaths)
            });
        }

        private static void BuildFeishuItems(List<CleanItemViewModel> list, string roamingApp, string localApp)
        {
            var fsWeb = new List<string>();
            foreach (var baseDir in new[]
            {
                Path.Combine(roamingApp, "LarkShell"),
                Path.Combine(localApp, "LarkShell"),
                Path.Combine(roamingApp, "Feishu"),
                Path.Combine(localApp, "Feishu")
            })
            {
                if (!Directory.Exists(baseDir)) continue;
                fsWeb.AddRange(ExpandChromiumProfiles(new[]
                {
                    baseDir,
                    Path.Combine(baseDir, "Default"),
                    Path.Combine(baseDir, "IronDefault")
                }));
                fsWeb.Add(Path.Combine(baseDir, "component_crx_cache"));

                foreach (var u in SafeGetDirs(Path.Combine(baseDir, @"aha\users"), "*"))
                {
                    fsWeb.AddRange(ExpandChromiumProfiles(SafeGetDirs(u, "profile_*")));
                    fsWeb.AddRange(ExpandChromiumProfiles(SafeGetDirs(Path.Combine(u, "PartitionsV2"), "*")));
                }
            }

            var fsLogs = new[]
            {
                Path.Combine(roamingApp, @"LarkShell\sdk_storage\log"),
                Path.Combine(roamingApp, @"LarkShell\logs"),
                Path.Combine(roamingApp, @"LarkShell\Crashpad\reports"),
                Path.Combine(roamingApp, @"LarkShell\sandbox_runtime\downloads"),
                Path.Combine(roamingApp, @"LarkShell\sandbox_runtime\.cache"),
                Path.Combine(roamingApp, @"LarkShell\dynamic_resource_download"),
                Path.Combine(localApp, @"Feishu\logs"),
                Path.Combine(localApp, @"LarkShell\logs")
            };

            list.Add(new CleanItemViewModel
            {
                Id = "im_feishu",
                Title = "[飞书] 多维表格离线网页缓存、日志与沙箱下载缓存",
                Subtitle = @"清理 aha 内核网页与 ServiceWorker 离线缓存、sdk_storage\log 及沙箱下载包（保留消息索引库）",
                Category = CleanCategory.IMApps,
                IconBg = "#00C7BE",
                IconPath = IconChat,
                IsSelected = true,
                TargetPaths = DeduplicateExisting(fsWeb.Concat(fsLogs))
            });
        }

        /// <summary>
        /// 将位于 C 盘的 IM 账号缓存放入「通讯与办公软件」默认列表，将自定义到其他盘的账号缓存归入「其他磁盘清理」可选项
        /// </summary>
        private static void RouteImAccountCaches(
            List<CleanItemViewModel> list,
            string baseId,
            string appTag,
            string baseTitle,
            string subtitle,
            string iconBg,
            IEnumerable<string> rawPaths,
            Dictionary<string, List<(string AppTag, string Path)>> nonCDriveImCaches)
        {
            var valid = DeduplicateExisting(rawPaths);
            if (valid.Count == 0) return;

            var cPaths = new List<string>();
            foreach (var p in valid)
            {
                string drv = (p.Length >= 2 && p[1] == ':') ? p.Substring(0, 2).ToUpperInvariant() : "C:";
                if (drv == "C:")
                {
                    cPaths.Add(p);
                }
                else
                {
                    if (!nonCDriveImCaches.TryGetValue(drv, out var bucket))
                    {
                        bucket = new List<(string, string)>();
                        nonCDriveImCaches[drv] = bucket;
                    }
                    bucket.Add((appTag, p));
                }
            }

            if (cPaths.Count > 0)
            {
                list.Add(new CleanItemViewModel
                {
                    Id = $"{baseId}_C",
                    Title = baseTitle,
                    Subtitle = subtitle,
                    Category = CleanCategory.IMApps,
                    DriveRoot = @"C:\",
                    IconBg = iconBg,
                    IconPath = IconShield,
                    IsSelected = true,
                    TargetPaths = cPaths
                });
            }
        }

        // ==================== 扫描逻辑（纯内存只读，线程安全） ====================

        /// <summary>
        /// 纯内存计算单个条目的当前可释放字节数（线程安全，不直接跨线程修改 UI 属性）
        /// </summary>
        public static long ComputeItemBytes(CleanItemViewModel item, out List<string> detectedMetaList)
        {
            detectedMetaList = null;
            long bytes = 0;
            switch (item.SpecialKind)
            {
                case SpecialActionKind.WinSxSResetBase:
                    bytes = 0;
                    break;

                case SpecialActionKind.RecycleBinDrive:
                    bytes = QueryRecycleBinBytes(item.DriveRoot);
                    break;

                case SpecialActionKind.SystemRestorePoints:
                    bytes = QueryShadowStorageBytes();
                    break;

                case SpecialActionKind.RedundantDrivers:
                    var drivers = FindRedundantDrivers();
                    detectedMetaList = drivers.Select(d => d.Inf).ToList();
                    bytes = drivers.Sum(d => d.SizeBytes);
                    break;

                case SpecialActionKind.OtherDriveShallowJunk:
                    bytes = ScanOtherDriveShallowJunk(item.TargetPaths, out var junkFiles);
                    detectedMetaList = junkFiles;
                    break;

                case SpecialActionKind.SafeHardLinkMerge:
                    bytes = FindDuplicateFilesForHardLink(item.TargetPaths, out _);
                    break;

                case SpecialActionKind.BloatwareResidue:
                    bytes = BloatwareScanner.ScanFamilyResidueBytes(item, out int extraCnt);
                    item.ResidueExtraCount = extraCnt;
                    break;

                case SpecialActionKind.BloatwareAppUninstall:
                    bytes = item.AppEntry?.EstimatedBytes ?? 0;
                    break;

                case SpecialActionKind.GenericAppUninstall:
                    bytes = item.AppEntry?.EstimatedBytes ?? 0;
                    break;

                case SpecialActionKind.EdgeBrowserCache:
                    bytes = SumPathsBytes(item.TargetPaths);
                    string edgeDef = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Edge\User Data\Default");
                    foreach (var f in SafeGetFiles(edgeDef, "ExtensionActivityEdge*"))
                        bytes += SafeFileLength(f);
                    break;

                case SpecialActionKind.ThumbnailNoRestart:
                    foreach (var dir in item.TargetPaths)
                        foreach (var f in SafeGetFiles(dir, "thumbcache_*.db"))
                            bytes += SafeFileLength(f);
                    break;

                case SpecialActionKind.ExplorerThumbnailDeep:
                    foreach (var dir in item.TargetPaths)
                    {
                        foreach (var f in SafeGetFiles(dir, "thumbcache_*.db")) bytes += SafeFileLength(f);
                        foreach (var f in SafeGetFiles(dir, "iconcache_*.db")) bytes += SafeFileLength(f);
                    }
                    break;

                default:
                    if (!string.IsNullOrEmpty(item.FilePattern))
                    {
                        foreach (var dir in item.TargetPaths)
                            foreach (var f in SafeGetFiles(dir, item.FilePattern))
                                bytes += SafeFileLength(f);
                    }
                    else
                    {
                        bytes = SumPathsBytes(item.TargetPaths);
                    }
                    break;
            }

            return bytes;
        }

        /// <summary>
        /// 受控深度的其他磁盘离散垃圾文件扫描（仅扫 <= 3 层目录下的 .dmp / .tmp / Thumbs.db 及 CrashDumps，高速且不碰个人文档）
        /// </summary>
        private static long ScanOtherDriveShallowJunk(List<string> roots, out List<string> detectedFiles)
        {
            detectedFiles = new List<string>();
            if (roots == null || roots.Count == 0) return 0;

            var skipDirNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "$RECYCLE.BIN",
                "System Volume Information",
                "Recovery",
                "Windows",
                "$Windows.~BT",
                "$Windows.~WS",
                "Temp",
                "tmp",
                ".git",
                "node_modules"
            };

            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long totalBytes = 0;

            foreach (var root in roots)
            {
                if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
                bool isDriveRoot = root.Length <= 3 && root.EndsWith(@":\", StringComparison.Ordinal);
                int maxDepth = isDriveRoot ? 1 : 3;

                var stack = new Stack<(string Dir, int Depth)>();
                stack.Push((root, 0));

                while (stack.Count > 0 && detectedFiles.Count < 4000)
                {
                    var (curr, depth) = stack.Pop();
                    try
                    {
                        var di = new DirectoryInfo(curr);
                        if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;

                        foreach (var f in di.EnumerateFiles())
                        {
                            try
                            {
                                if ((f.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                                string ext = f.Extension;
                                bool isJunk =
                                    ext.Equals(".dmp", StringComparison.OrdinalIgnoreCase) ||
                                    ext.Equals(".mdmp", StringComparison.OrdinalIgnoreCase) ||
                                    ext.Equals(".tmp", StringComparison.OrdinalIgnoreCase) ||
                                    f.Name.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase);

                                if (isJunk && seenPaths.Add(f.FullName))
                                {
                                    totalBytes += f.Length;
                                    detectedFiles.Add(f.FullName);
                                }
                            }
                            catch { }
                        }

                        if (depth >= maxDepth) continue;

                        foreach (var sub in di.EnumerateDirectories())
                        {
                            try
                            {
                                if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                                if (skipDirNames.Contains(sub.Name)) continue;

                                if (sub.Name.Equals("CrashDumps", StringComparison.OrdinalIgnoreCase) ||
                                    sub.Name.Equals("CrashReports", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (seenPaths.Add(sub.FullName))
                                    {
                                        totalBytes += GetPathSizeBytes(sub.FullName);
                                        detectedFiles.Add(sub.FullName);
                                    }
                                    continue;
                                }

                                // 盘符根目录仅扫顶层离散 .dmp/.tmp 与 CrashDumps，不跨进私人业务文件夹深搜
                                if (!isDriveRoot)
                                    stack.Push((sub.FullName, depth + 1));
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
            }

            return totalBytes;
        }

        // ==================== 执行清理与压缩逻辑 ====================

        /// <summary>
        /// 执行单个已勾选条目的清理或 LZX 压缩，返回释放/节省字节数及执行日志文本
        /// </summary>
        public static (long FreedBytes, string ResultBadge, string LogLine) ExecuteItem(CleanItemViewModel item, Action<string> progressCallback = null)
        {
            bool isAdmin = IsAdministrator();
            if (item.RequireAdmin && !isAdmin)
            {
                return (0, "需管理员权限", $"[跳过] {item.Title}：当前非管理员权限");
            }

            switch (item.SpecialKind)
            {
                case SpecialActionKind.LzxCompressDir:
                    return ExecuteLzxCompress(item, progressCallback);

                case SpecialActionKind.WindowsUpdateDownload:
                    return ExecuteWithServicePause(item.TargetPaths, new[] { "wuauserv" }, item.Title);

                case SpecialActionKind.WindowsUpdateHistory:
                    return ExecuteWithServicePause(item.TargetPaths, new[] { "usosvc", "wuauserv" }, item.Title);

                case SpecialActionKind.DeliveryOptimization:
                {
                    long before = SumPathsBytes(item.TargetPaths);
                    RunProcessSilent("powershell.exe", "-NoProfile -Command \"Delete-DeliveryOptimizationCache -Force -ErrorAction SilentlyContinue\"", 30000);
                    ClearDirectoriesContent(item.TargetPaths);
                    long after = SumPathsBytes(item.TargetPaths);
                    long freed = Math.Max(0, before - after);
                    return (freed, "已清理", $"[完成] {item.Title}：释放 {CleanItemViewModel.FormatRawBytes(freed)}");
                }

                case SpecialActionKind.EdgeBrowserCache:
                {
                    if (Process.GetProcessesByName("msedge").Length > 0)
                    {
                        return (0, "Edge运行中跳过", $"[保护跳过] {item.Title}：检测到 Edge 正在运行，未关闭浏览器会话");
                    }
                    long before = SumPathsBytes(item.TargetPaths);
                    string edgeDef = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Edge\User Data\Default");
                    foreach (var f in SafeGetFiles(edgeDef, "ExtensionActivityEdge*"))
                    {
                        before += SafeFileLength(f);
                        TryDeleteFile(f);
                    }
                    ClearDirectoriesContent(item.TargetPaths);
                    long after = SumPathsBytes(item.TargetPaths);
                    foreach (var f in SafeGetFiles(edgeDef, "ExtensionActivityEdge*"))
                        after += SafeFileLength(f);
                    long freed = Math.Max(0, before - after);
                    return (freed, "已清理", $"[完成] {item.Title}：释放 {CleanItemViewModel.FormatRawBytes(freed)}");
                }

                case SpecialActionKind.ThumbnailNoRestart:
                {
                    long before = 0, after = 0;
                    foreach (var dir in item.TargetPaths)
                    {
                        foreach (var f in SafeGetFiles(dir, "thumbcache_*.db"))
                        {
                            before += SafeFileLength(f);
                            TryDeleteFile(f);
                        }
                        foreach (var f in SafeGetFiles(dir, "thumbcache_*.db"))
                            after += SafeFileLength(f);
                    }
                    long freed = Math.Max(0, before - after);
                    return (freed, "已清理", $"[完成] {item.Title}：释放 {CleanItemViewModel.FormatRawBytes(freed)}");
                }

                case SpecialActionKind.ExplorerThumbnailDeep:
                {
                    long before = 0, after = 0;
                    foreach (var dir in item.TargetPaths)
                    {
                        foreach (var f in SafeGetFiles(dir, "thumbcache_*.db").Concat(SafeGetFiles(dir, "iconcache_*.db")))
                            before += SafeFileLength(f);
                    }
                    progressCallback?.Invoke("正在短暂重启 explorer.exe 释放缩略图数据库锁...");
                    foreach (var p in Process.GetProcessesByName("explorer"))
                    {
                        try { p.Kill(); p.WaitForExit(2000); } catch { }
                    }
                    Thread.Sleep(600);
                    foreach (var dir in item.TargetPaths)
                    {
                        foreach (var f in SafeGetFiles(dir, "thumbcache_*.db").Concat(SafeGetFiles(dir, "iconcache_*.db")))
                            TryDeleteFile(f);
                    }
                    if (Process.GetProcessesByName("explorer").Length == 0)
                    {
                        try { Process.Start("explorer.exe"); } catch { }
                    }
                    foreach (var dir in item.TargetPaths)
                    {
                        foreach (var f in SafeGetFiles(dir, "thumbcache_*.db").Concat(SafeGetFiles(dir, "iconcache_*.db")))
                            after += SafeFileLength(f);
                    }
                    long freed = Math.Max(0, before - after);
                    return (freed, "已深度清理", $"[完成] {item.Title}：释放 {CleanItemViewModel.FormatRawBytes(freed)}");
                }

                case SpecialActionKind.RedundantDrivers:
                {
                    var drivers = FindRedundantDrivers();
                    if (drivers.Count == 0)
                        return (0, "无冗余驱动", $"[完成] {item.Title}：当前无被取代的旧驱动包");

                    long freed = 0;
                    int deleted = 0;
                    foreach (var drv in drivers)
                    {
                        progressCallback?.Invoke($"正在移除旧版冗余驱动 {drv.Inf} ({drv.OriginalInf})...");
                        var (code, _) = RunProcessSilent("pnputil.exe", $"/delete-driver {drv.Inf} /uninstall", 30000);
                        if (code == 0)
                        {
                            freed += drv.SizeBytes;
                            deleted++;
                        }
                    }
                    return (freed, $"已移除 {deleted} 个", $"[完成] {item.Title}：成功移除 {deleted} 个旧驱动包，释放约 {CleanItemViewModel.FormatRawBytes(freed)}");
                }

                case SpecialActionKind.WinSxSResetBase:
                {
                    progressCallback?.Invoke("正在执行 DISM WinSxS 被取代组件清理（可能需要 1~3 分钟）...");
                    DiskSpaceInfo bDisk = GetCDriveSpace();
                    var (code, _) = RunProcessSilent("dism.exe", "/Online /Cleanup-Image /StartComponentCleanup /ResetBase /Quiet", 600000);
                    DiskSpaceInfo aDisk = GetCDriveSpace();
                    long freed = Math.Max(0, (long)((aDisk.FreeGB - bDisk.FreeGB) * 1024 * 1024 * 1024));
                    string badge = code == 0 ? "清理完成" : $"完成(Code:{code})";
                    return (freed, badge, $"[完成] {item.Title}：DISM 返回码 {code}");
                }

                case SpecialActionKind.WindowsEventLogs:
                {
                    long before = SumPathsBytes(item.TargetPaths);
                    progressCallback?.Invoke("正在清空 Windows 事件查看器日志通道...");
                    var (_, channelsOut) = RunProcessSilent("wevtutil.exe", "el", 20000);
                    if (!string.IsNullOrWhiteSpace(channelsOut))
                    {
                        using var reader = new StringReader(channelsOut);
                        string ch;
                        while ((ch = reader.ReadLine()) != null)
                        {
                            if (!string.IsNullOrWhiteSpace(ch))
                                RunProcessSilent("wevtutil.exe", $"cl \"{ch.Trim()}\"", 5000);
                        }
                    }
                    ClearDirectoriesContent(item.TargetPaths);
                    long after = SumPathsBytes(item.TargetPaths);
                    long freed = Math.Max(0, before - after);
                    return (freed, "已清空", $"[完成] {item.Title}：释放 {CleanItemViewModel.FormatRawBytes(freed)}");
                }

                case SpecialActionKind.SystemRestorePoints:
                {
                    long before = QueryShadowStorageBytes();
                    if (before <= 0)
                        return (0, "无还原点占用", $"[完成] {item.Title}：当前无系统还原点占用");

                    progressCallback?.Invoke("正在清理 C 盘系统还原点与卷影副本...");
                    RunProcessSilent("vssadmin.exe", "delete shadows /for=C: /all /quiet", 60000);
                    long after = QueryShadowStorageBytes();
                    long freed = Math.Max(0, before - after);
                    return (freed, "已清理", $"[完成] {item.Title}：释放 {CleanItemViewModel.FormatRawBytes(freed)}");
                }

                case SpecialActionKind.RecycleBinDrive:
                {
                    string drvRoot = string.IsNullOrWhiteSpace(item.DriveRoot) ? @"C:\" : item.DriveRoot;
                    long before = QueryRecycleBinBytes(drvRoot);
                    if (before > 0)
                        SHEmptyRecycleBinW(IntPtr.Zero, drvRoot, SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND);
                    long after = QueryRecycleBinBytes(drvRoot);
                    long freed = Math.Max(0, before - after);
                    return (freed, "已清空", $"[完成] {item.Title}：释放 {CleanItemViewModel.FormatRawBytes(freed)}");
                }

                case SpecialActionKind.OtherDriveShallowJunk:
                {
                    List<string> targets = (item.DetectedJunkFiles != null && item.DetectedJunkFiles.Count > 0)
                        ? item.DetectedJunkFiles
                        : null;
                    if (targets == null)
                    {
                        ScanOtherDriveShallowJunk(item.TargetPaths, out targets);
                    }
                    if (targets == null || targets.Count == 0)
                        return (0, "非常干净", $"[跳过] {item.Title}：未发现残留崩溃或临时文件");

                    long before = SumPathsBytes(targets);
                    ClearDirectoriesContent(targets);
                    long after = SumPathsBytes(targets);
                    long freed = Math.Max(0, before - after);
                    item.DetectedJunkFiles.Clear();
                    return (freed, "已清理", $"[完成] {item.Title}：释放 {CleanItemViewModel.FormatRawBytes(freed)}");
                }

                case SpecialActionKind.SafeHardLinkMerge:
                {
                    progressCallback?.Invoke("正在校验重复静态文件哈希并建立安全硬链接...");
                    long savable = FindDuplicateFilesForHardLink(item.TargetPaths, out var pairs);
                    if (pairs.Count == 0 || savable <= 0)
                        return (0, "无重复文件", $"[完成] {item.Title}：未发现可合并的同权限重复动态库");

                    long actualSaved = 0;
                    int mergedCount = 0;
                    foreach (var pair in pairs)
                    {
                        progressCallback?.Invoke($"正在合并硬链接 ({mergedCount + 1}/{pairs.Count})：{Path.GetFileName(pair.Duplicate)}");
                        if (TryReplaceWithHardLinkAtomic(pair.Primary, pair.Duplicate))
                        {
                            actualSaved += pair.Size;
                            mergedCount++;
                        }
                    }
                    string badge = mergedCount > 0 ? $"已合并 {mergedCount} 个" : "占用中跳过";
                    return (actualSaved, badge, $"[完成] {item.Title}：成功合并 {mergedCount}/{pairs.Count} 个重复文件，释放约 {CleanItemViewModel.FormatRawBytes(actualSaved)}");
                }

                case SpecialActionKind.BloatwareResidue:
                    return BloatwareScanner.ExecuteFamilyResidueClean(item, progressCallback);

                case SpecialActionKind.BloatwareAppUninstall:
                    return BloatwareScanner.ExecuteAppUninstallAndClean(item.AppEntry, progressCallback);

                case SpecialActionKind.GenericAppUninstall:
                    return BloatwareScanner.ExecuteGenericAppUninstallAndClean(item.AppEntry, progressCallback);

                default:
                {
                    long before = SumPathsBytes(item.TargetPaths);
                    if (before < 50 * 1024)
                        return (0, "非常干净", $"[跳过] {item.Title}：当前无需要清理的缓存");

                    int skipped = ClearDirectoriesContent(item.TargetPaths);
                    long after = SumPathsBytes(item.TargetPaths);
                    long freed = Math.Max(0, before - after);
                    string badge = (freed < 50 * 1024 && skipped > 0) ? "占用中跳过" : "已清理";
                    return (freed, badge, $"[完成] {item.Title}：释放 {CleanItemViewModel.FormatRawBytes(freed)}");
                }
            }
        }

        private static (long SavedBytes, string Badge, string Log) ExecuteLzxCompress(CleanItemViewModel item, Action<string> progressCallback)
        {
            string dir = item.TargetPaths.FirstOrDefault();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                return (0, "目录不存在", $"[跳过] {item.Title}：目录不存在");

            progressCallback?.Invoke($"正在增量 LZX 压缩：{dir} ...");
            DiskSpaceInfo bDisk = GetCDriveSpace();
            var (_, output) = RunProcessSilent("compact.exe", $"/c /s:\"{dir}\" /exe:lzx /i /q", 600000);
            DiskSpaceInfo aDisk = GetCDriveSpace();

            long saved = Math.Max(0, (long)((aDisk.FreeGB - bDisk.FreeGB) * 1024 * 1024 * 1024));
            string ratio = "已压缩";
            var m = Regex.Match(output ?? string.Empty, @"([\d\.]+)\s+(?:to\s+1|:\s*1)");
            if (m.Success) ratio = $"压缩比 {m.Groups[1].Value}:1";

            return (saved, ratio, $"[LZX 压缩] {item.Title} -> {ratio}");
        }

        private static (long FreedBytes, string Badge, string Log) ExecuteWithServicePause(List<string> paths, string[] serviceNames, string title)
        {
            long before = SumPathsBytes(paths);
            var runningServices = new List<string>();
            foreach (var sName in serviceNames)
            {
                try
                {
                    using var sc = new ServiceController(sName);
                    if (sc.Status == ServiceControllerStatus.Running)
                    {
                        runningServices.Add(sName);
                        sc.Stop();
                        sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(8));
                    }
                }
                catch { }
            }

            ClearDirectoriesContent(paths);

            foreach (var sName in runningServices)
            {
                try
                {
                    using var sc = new ServiceController(sName);
                    if (sc.Status == ServiceControllerStatus.Stopped)
                        sc.Start();
                }
                catch { }
            }

            long after = SumPathsBytes(paths);
            long freed = Math.Max(0, before - after);
            return (freed, "已清理", $"[完成] {title}：释放 {CleanItemViewModel.FormatRawBytes(freed)}");
        }

        // ==================== 安全同权限硬链接去重引擎 ====================

        /// <summary>
        /// 获取文件在 NTFS 卷上的唯一物理标识（卷序列号 + 64 位 FileIndex），用于跳过已硬链接在一起的文件
        /// </summary>
        private static bool TryGetFileUniqueId(string filePath, out ulong volumeId, out ulong fileIndex)
        {
            volumeId = 0;
            fileIndex = 0;
            try
            {
                using var handle = CreateFileW(
                    filePath,
                    FILE_READ_ATTRIBUTES,
                    FileShare.ReadWrite | FileShare.Delete,
                    IntPtr.Zero,
                    FileMode.Open,
                    FILE_FLAG_BACKUP_SEMANTICS,
                    IntPtr.Zero);

                if (handle.IsInvalid) return false;
                if (!GetFileInformationByHandle(handle, out var info)) return false;

                volumeId = info.dwVolumeSerialNumber;
                fileIndex = ((ulong)info.nFileIndexHigh << 32) | info.nFileIndexLow;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string ComputeFileSha256(string filePath)
        {
            try
            {
                using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sha = System.Security.Cryptography.SHA256.Create();
                byte[] hash = sha.ComputeHash(fs);
                return BitConverter.ToString(hash).Replace("-", string.Empty);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 仅在同权限用户静态目录内查找内容完全相同且尚未硬链接合并的二进制文件（>= 256 KB）
        /// </summary>
        private static long FindDuplicateFilesForHardLink(List<string> roots, out List<(string Primary, string Duplicate, long Size)> pairs)
        {
            pairs = new List<(string Primary, string Duplicate, long Size)>();
            if (roots == null || roots.Count == 0) return 0;

            var allowedExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                ".dll", ".pyd", ".lib", ".so", ".wasm", ".pak", ".bin"
            };

            const long minSize = 256L * 1024;
            var bySize = new Dictionary<long, List<string>>();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var root in roots)
            {
                if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
                var stack = new Stack<string>();
                stack.Push(root);
                while (stack.Count > 0)
                {
                    string curr = stack.Pop();
                    try
                    {
                        var di = new DirectoryInfo(curr);
                        if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;

                        foreach (var f in di.EnumerateFiles())
                        {
                            try
                            {
                                if ((f.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                                if (f.Length < minSize) continue;
                                if (!allowedExts.Contains(f.Extension)) continue;
                                if (!seenPaths.Add(f.FullName)) continue;

                                if (!bySize.TryGetValue(f.Length, out var bucket))
                                {
                                    bucket = new List<string>();
                                    bySize[f.Length] = bucket;
                                }
                                bucket.Add(f.FullName);
                            }
                            catch { }
                        }

                        foreach (var sub in di.EnumerateDirectories())
                        {
                            try
                            {
                                if ((sub.Attributes & FileAttributes.ReparsePoint) == 0)
                                    stack.Push(sub.FullName);
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
            }

            long totalSavable = 0;
            foreach (var kvp in bySize)
            {
                if (kvp.Value.Count < 2) continue;
                long fileSize = kvp.Key;

                // 按卷 + 完整 SHA-256 分组，并排除已经指向同一物理 FileIndex 的硬链接文件
                var hashGroups = new Dictionary<string, (string Primary, ulong PrimaryVol, ulong PrimaryIdx, HashSet<string> LinkedIds)>(StringComparer.OrdinalIgnoreCase);

                foreach (var path in kvp.Value)
                {
                    if (!TryGetFileUniqueId(path, out ulong vol, out ulong fIdx)) continue;
                    string idKey = $"{vol}:{fIdx}";

                    string hash = ComputeFileSha256(path);
                    if (string.IsNullOrEmpty(hash)) continue;
                    string groupKey = $"{vol}|{hash}";

                    if (!hashGroups.TryGetValue(groupKey, out var grp))
                    {
                        var linked = new HashSet<string>(StringComparer.Ordinal) { idKey };
                        hashGroups[groupKey] = (path, vol, fIdx, linked);
                    }
                    else
                    {
                        if (grp.LinkedIds.Add(idKey))
                        {
                            pairs.Add((grp.Primary, path, fileSize));
                            totalSavable += fileSize;
                        }
                    }
                }
            }

            return totalSavable;
        }

        /// <summary>
        /// 原子化同目录硬链接替换（先创建临时硬链接，成功后再替换原文件，失败自动回滚，零残留过渡文件）
        /// </summary>
        private static bool TryReplaceWithHardLinkAtomic(string primaryPath, string duplicatePath)
        {
            if (!File.Exists(primaryPath) || !File.Exists(duplicatePath)) return false;
            if (!TryGetFileUniqueId(primaryPath, out ulong pVol, out ulong pIdx)) return false;
            if (!TryGetFileUniqueId(duplicatePath, out ulong dVol, out ulong dIdx)) return false;
            if (pVol != dVol || pIdx == dIdx) return false;

            string dir = Path.GetDirectoryName(duplicatePath);
            if (string.IsNullOrEmpty(dir)) return false;

            string token = Guid.NewGuid().ToString("N").Substring(0, 8);
            string tempLink = Path.Combine(dir, $".cdl_hl_{token}.tmp");
            string backupFile = Path.Combine(dir, $".cdl_bak_{token}.tmp");
            bool movedOriginalToBackup = false;

            try
            {
                if (!CreateHardLinkW(tempLink, primaryPath, IntPtr.Zero))
                    return false;

                File.Move(duplicatePath, backupFile);
                movedOriginalToBackup = true;

                File.Move(tempLink, duplicatePath);
                TryDeleteFile(backupFile);
                return true;
            }
            catch
            {
                if (movedOriginalToBackup && !File.Exists(duplicatePath) && File.Exists(backupFile))
                {
                    try { File.Move(backupFile, duplicatePath); } catch { }
                }
                return false;
            }
            finally
            {
                if (File.Exists(tempLink)) TryDeleteFile(tempLink);
                if (movedOriginalToBackup && File.Exists(duplicatePath) && File.Exists(backupFile)) TryDeleteFile(backupFile);
            }
        }

        // ==================== 底层系统查询与文件操作辅助方法 ====================

        private sealed class RedundantDriverInfo
        {
            public string Inf { get; set; }
            public string OriginalInf { get; set; }
            public long SizeBytes { get; set; }
        }

        private static List<RedundantDriverInfo> FindRedundantDrivers()
        {
            var result = new List<RedundantDriverInfo>();
            if (!IsAdministrator()) return result;

            try
            {
                var activeInfs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var searcher = new ManagementObjectSearcher("SELECT InfName FROM Win32_PnPSignedDriver WHERE InfName LIKE 'oem%.inf'"))
                using (var collection = searcher.Get())
                {
                    foreach (ManagementObject mo in collection)
                    {
                        string inf = mo["InfName"] as string;
                        if (!string.IsNullOrWhiteSpace(inf))
                            activeInfs.Add(inf.Trim());
                    }
                }

                string repoRoot = @"C:\Windows\System32\DriverStore\FileRepository";
                var repoDirs = Directory.Exists(repoRoot) ? Directory.GetDirectories(repoRoot) : Array.Empty<string>();

                var (_, pnpOut) = RunProcessSilent("pnputil.exe", "/enum-drivers", 25000);
                if (string.IsNullOrWhiteSpace(pnpOut)) return result;

                var parsed = new List<(string PublishedInf, string OriginalInf)>();
                string curPub = null;
                using (var reader = new StringReader(pnpOut))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        var mInf = Regex.Match(line, @":\s*(oem\d+\.inf)\s*$", RegexOptions.IgnoreCase);
                        if (mInf.Success)
                        {
                            curPub = mInf.Groups[1].Value.Trim();
                            continue;
                        }
                        if (curPub != null)
                        {
                            var mOrig = Regex.Match(line, @":\s*([a-zA-Z0-9_\-\.]+\.inf)\s*$", RegexOptions.IgnoreCase);
                            if (mOrig.Success && !mOrig.Groups[1].Value.Equals(curPub, StringComparison.OrdinalIgnoreCase))
                            {
                                parsed.Add((curPub, mOrig.Groups[1].Value.Trim()));
                                curPub = null;
                            }
                        }
                    }
                }

                var activeOrigNames = new HashSet<string>(
                    parsed.Where(p => activeInfs.Contains(p.PublishedInf)).Select(p => p.OriginalInf),
                    StringComparer.OrdinalIgnoreCase);

                foreach (var p in parsed)
                {
                    if (!activeInfs.Contains(p.PublishedInf) && activeOrigNames.Contains(p.OriginalInf))
                    {
                        string prefix = p.OriginalInf + "_";
                        string matchedRepo = repoDirs.FirstOrDefault(d => Path.GetFileName(d).StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
                        long sz = matchedRepo != null ? GetPathSizeBytes(matchedRepo) : 0;
                        result.Add(new RedundantDriverInfo
                        {
                            Inf = p.PublishedInf,
                            OriginalInf = p.OriginalInf,
                            SizeBytes = sz
                        });
                    }
                }
            }
            catch { }

            return result;
        }

        private static long QueryRecycleBinBytes(string rootDrive)
        {
            try
            {
                var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO)) };
                int hr = SHQueryRecycleBinW(rootDrive, ref info);
                return hr == 0 && info.i64Size > 0 ? info.i64Size : 0;
            }
            catch
            {
                return 0;
            }
        }

        private static long QueryShadowStorageBytes()
        {
            if (!IsAdministrator()) return 0;
            try
            {
                var (_, vssOut) = RunProcessSilent("vssadmin.exe", "list shadowstorage /for=C:", 15000);
                if (!string.IsNullOrWhiteSpace(vssOut))
                {
                    var m = Regex.Match(vssOut, @"(?:Used Shadow Copy Storage space|已用卷影副本存储空间)[^\d]*([\d\.]+)\s*(Bytes|KB|MB|GB|TB)", RegexOptions.IgnoreCase);
                    if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double val))
                    {
                        return m.Groups[2].Value.ToUpperInvariant() switch
                        {
                            "TB" => (long)(val * 1024.0 * 1024 * 1024 * 1024),
                            "GB" => (long)(val * 1024.0 * 1024 * 1024),
                            "MB" => (long)(val * 1024.0 * 1024),
                            "KB" => (long)(val * 1024.0),
                            _ => (long)val
                        };
                    }
                }
            }
            catch { }
            return 0;
        }

        private static (int ExitCode, string Output) RunProcessSilent(string fileName, string arguments, int timeoutMs)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using var proc = new Process { StartInfo = psi };
                var sb = new StringBuilder();
                proc.OutputDataReceived += (_, e) =>
                {
                    if (e.Data != null)
                    {
                        lock (sb) { sb.AppendLine(e.Data); }
                    }
                };
                proc.ErrorDataReceived += (_, _) => { };

                if (!proc.Start()) return (-1, string.Empty);
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();

                bool exited = proc.WaitForExit(timeoutMs);
                if (exited)
                {
                    proc.WaitForExit();
                }
                else
                {
                    try { proc.Kill(); } catch { }
                }
                lock (sb)
                {
                    return (exited ? proc.ExitCode : -1, sb.ToString());
                }
            }
            catch
            {
                return (-1, string.Empty);
            }
        }

        public static long SumPathsBytes(IEnumerable<string> paths)
        {
            if (paths == null) return 0;
            long sum = 0;
            foreach (var p in paths)
                sum += GetPathSizeBytes(p);
            return sum;
        }

        public static long GetPathSizeBytes(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return 0;
            try
            {
                if (File.Exists(path))
                {
                    var fi = new FileInfo(path);
                    return (fi.Attributes & FileAttributes.ReparsePoint) != 0 ? 0 : fi.Length;
                }
                if (!Directory.Exists(path)) return 0;

                long total = 0;
                var stack = new Stack<string>();
                stack.Push(path);
                while (stack.Count > 0)
                {
                    string curr = stack.Pop();
                    try
                    {
                        var di = new DirectoryInfo(curr);
                        if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;

                        foreach (var f in di.EnumerateFiles())
                        {
                            try
                            {
                                if ((f.Attributes & FileAttributes.ReparsePoint) == 0)
                                    total += f.Length;
                            }
                            catch { }
                        }
                        foreach (var sub in di.EnumerateDirectories())
                        {
                            try
                            {
                                if ((sub.Attributes & FileAttributes.ReparsePoint) == 0)
                                    stack.Push(sub.FullName);
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
                return total;
            }
            catch
            {
                return 0;
            }
        }

        private static int ClearDirectoriesContent(IEnumerable<string> paths)
        {
            int skipped = 0;
            if (paths == null) return 0;
            foreach (var path in paths)
            {
                if (string.IsNullOrWhiteSpace(path)) continue;
                try
                {
                    if (File.Exists(path))
                    {
                        if (!TryDeleteFile(path)) skipped++;
                        continue;
                    }
                    if (!Directory.Exists(path)) continue;
                    var rootDi = new DirectoryInfo(path);
                    if ((rootDi.Attributes & FileAttributes.ReparsePoint) != 0) continue;

                    foreach (var f in rootDi.EnumerateFiles())
                    {
                        if (!TryDeleteFile(f.FullName)) skipped++;
                    }
                    foreach (var sub in rootDi.EnumerateDirectories())
                    {
                        skipped += DeleteDirectoryTreeSafe(sub);
                    }
                }
                catch
                {
                    skipped++;
                }
            }
            return skipped;
        }

        private static int DeleteDirectoryTreeSafe(DirectoryInfo dir)
        {
            int skipped = 0;
            try
            {
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) return 0;
                foreach (var f in dir.EnumerateFiles())
                {
                    if (!TryDeleteFile(f.FullName)) skipped++;
                }
                foreach (var sub in dir.EnumerateDirectories())
                {
                    skipped += DeleteDirectoryTreeSafe(sub);
                }
                try
                {
                    dir.Attributes = FileAttributes.Normal;
                    dir.Delete(false);
                }
                catch
                {
                    skipped++;
                }
            }
            catch
            {
                skipped++;
            }
            return skipped;
        }

        private static bool TryDeleteFile(string filePath)
        {
            try
            {
                File.SetAttributes(filePath, FileAttributes.Normal);
                File.Delete(filePath);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static long SafeFileLength(string filePath)
        {
            try { return new FileInfo(filePath).Length; }
            catch { return 0; }
        }

        private static List<string> ExpandChromiumProfiles(IEnumerable<string> profileDirs)
        {
            var res = new List<string>();
            foreach (var prof in profileDirs)
            {
                if (string.IsNullOrWhiteSpace(prof) || !Directory.Exists(prof)) continue;
                foreach (var sub in ChromiumCacheSubNames)
                {
                    string p = Path.Combine(prof, sub);
                    if (Directory.Exists(p)) res.Add(p);
                }
            }
            return res;
        }

        private static List<string> SafeGetDirs(string parent, string pattern)
        {
            try
            {
                if (Directory.Exists(parent))
                    return Directory.GetDirectories(parent, pattern).ToList();
            }
            catch { }
            return new List<string>();
        }

        private static List<string> SafeGetFiles(string parent, string pattern)
        {
            try
            {
                if (Directory.Exists(parent))
                    return Directory.GetFiles(parent, pattern).ToList();
            }
            catch { }
            return new List<string>();
        }

        private static List<string> DeduplicateExisting(IEnumerable<string> paths)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = new List<string>();
            if (paths == null) return list;
            foreach (var raw in paths)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string norm = raw.TrimEnd('\\');
                if (seen.Add(norm) && (Directory.Exists(norm) || File.Exists(norm)))
                    list.Add(norm);
            }
            return list;
        }
    }
}
