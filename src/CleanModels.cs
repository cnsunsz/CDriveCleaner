using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace CDriveCleaner
{
    /// <summary>
    /// 清理功能所属页面分类（对应左侧导航栏菜单项）
    /// </summary>
    public enum CleanCategory
    {
        /// <summary>常规与 Dism++ 缓存文件</summary>
        GeneralCache,
        /// <summary>五大通讯与办公软件专项缓存（微信/QQ/企业微信/WeLink/飞书 位于 C 盘部分）</summary>
        IMApps,
        /// <summary>Dism++ 过期文件与冗余组件（旧驱动/旧系统残留/被取代的 WinSxS）</summary>
        ExpiredFiles,
        /// <summary>Dism++ 系统相关与高阶可选项（默认不勾选）</summary>
        SystemOptional,
        /// <summary>其他本地磁盘（D:/E:/F: 等）垃圾与迁移缓存扫描（可选项，默认不勾选）</summary>
        OtherDrives,
        /// <summary>国内常见推广/流氓软件卸载与残留深度清理（类 Geek，默认不勾选）</summary>
        BloatwareRemoval,
        /// <summary>通用已安装软件查找、卸载与残留深度清理（全量软件列表）</summary>
        AllInstalledApps,
        /// <summary>无损 LZX 透明压缩目录</summary>
        LzxCompression
    }

    /// <summary>
    /// 特殊系统动作类型（非纯文件夹清空类）
    /// </summary>
    public enum SpecialActionKind
    {
        None,
        WindowsUpdateDownload,
        DeliveryOptimization,
        EdgeBrowserCache,
        ThumbnailNoRestart,
        RedundantDrivers,
        WinSxSResetBase,
        WindowsEventLogs,
        WindowsUpdateHistory,
        SystemRestorePoints,
        ExplorerThumbnailDeep,
        RecycleBinDrive,
        OtherDriveShallowJunk,
        SafeHardLinkMerge,
        BloatwareResidue,
        BloatwareAppUninstall,
        GenericAppUninstall,
        LzxCompressDir
    }

    /// <summary>
    /// 磁盘空间实时统计信息
    /// </summary>
    public sealed class DiskSpaceInfo
    {
        public string DriveName { get; set; } = "C:";
        public double TotalGB { get; set; }
        public double UsedGB { get; set; }
        public double FreeGB { get; set; }
    }

    /// <summary>
    /// 单个清理或压缩条目的视图模型（支持胶囊开关绑定与手动扫描状态机）
    /// </summary>
    public sealed class CleanItemViewModel : INotifyPropertyChanged
    {
        private bool _isSelected;
        private long _sizeBytes;
        private bool _hasScanned;
        private string _statusText = "待扫描";
        private string _badgeColor = "#8E8E93";
        private string _badgeBg = "#F2F2F7";

        /// <summary>唯一标识键</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>主标题</summary>
        public string Title { get; set; } = string.Empty;

        /// <summary>副标题说明</summary>
        public string Subtitle { get; set; } = string.Empty;

        /// <summary>所属分类模块</summary>
        public CleanCategory Category { get; set; }

        /// <summary>所属盘符根路径（例如 "C:\" 或 "D:\"）</summary>
        public string DriveRoot { get; set; } = @"C:\";

        /// <summary>左侧圆角图标背景色</summary>
        public string IconBg { get; set; } = "#007AFF";

        /// <summary>左侧矢量几何图标 Path 数据</summary>
        public string IconPath { get; set; } = string.Empty;

        /// <summary>是否需要管理员权限</summary>
        public bool RequireAdmin { get; set; }

        /// <summary>关联的目标文件夹或文件路径集合</summary>
        public List<string> TargetPaths { get; set; } = new List<string>();

        /// <summary>通配文件过滤（如 thumbcache_*.db），为空表示清空目录内容</summary>
        public string FilePattern { get; set; } = string.Empty;

        /// <summary>特殊执行动作标记</summary>
        public SpecialActionKind SpecialKind { get; set; } = SpecialActionKind.None;

        /// <summary>检测到的冗余驱动 INF 列表（仅 RedundantDrivers 使用）</summary>
        public List<string> RedundantDriverInfs { get; set; } = new List<string>();

        /// <summary>浅层扫描检出的离散垃圾文件列表（仅 OtherDriveShallowJunk 使用，纯内存缓存）</summary>
        public List<string> DetectedJunkFiles { get; set; } = new List<string>();

        /// <summary>检测到的残留服务/注册表项数量（仅 BloatwareResidue 使用）</summary>
        public int ResidueExtraCount { get; set; }

        /// <summary>关联的已安装软件卸载元数据（仅 BloatwareAppUninstall 使用）</summary>
        public BloatwareScanner.DetectedAppEntry AppEntry { get; set; }

        /// <summary>是否已完成过至少一次扫描</summary>
        public bool HasScanned
        {
            get => _hasScanned;
            set
            {
                if (_hasScanned != value)
                {
                    _hasScanned = value;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>胶囊 Toggle 开关选中状态</summary>
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged();
                    SelectionChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        /// <summary>扫描检出的字节数</summary>
        public long SizeBytes
        {
            get => _sizeBytes;
            set
            {
                if (_sizeBytes != value)
                {
                    _sizeBytes = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(SizeDisplay));
                }
            }
        }

        /// <summary>格式化人类可读体积文本</summary>
        public string SizeDisplay => SpecialKind == SpecialActionKind.WinSxSResetBase ? "按需回收" : FormatRawBytes(_sizeBytes);

        /// <summary>状态胶囊文字</summary>
        public string StatusText
        {
            get => _statusText;
            set { if (_statusText != value) { _statusText = value; OnPropertyChanged(); } }
        }

        /// <summary>状态胶囊前景色</summary>
        public string BadgeColor
        {
            get => _badgeColor;
            set { if (_badgeColor != value) { _badgeColor = value; OnPropertyChanged(); } }
        }

        /// <summary>状态胶囊背景色</summary>
        public string BadgeBg
        {
            get => _badgeBg;
            set { if (_badgeBg != value) { _badgeBg = value; OnPropertyChanged(); } }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        public event EventHandler SelectionChanged;

        /// <summary>
        /// 将条目重置为未扫描初始态
        /// </summary>
        public void ResetToPendingScan()
        {
            _hasScanned = false;
            _sizeBytes = 0;
            if (SpecialKind == SpecialActionKind.WinSxSResetBase)
            {
                StatusText = "DISM 组件清理";
                BadgeColor = "#007AFF";
                BadgeBg = "#E8F2FF";
            }
            else
            {
                StatusText = "待扫描";
                BadgeColor = "#8E8E93";
                BadgeBg = "#F2F2F7";
            }
            OnPropertyChanged(nameof(HasScanned));
            OnPropertyChanged(nameof(SizeBytes));
            OnPropertyChanged(nameof(SizeDisplay));
        }

        /// <summary>
        /// 根据扫描结果刷新右侧胶囊标签样式
        /// </summary>
        public void UpdateBadgeBySize()
        {
            if (!_hasScanned)
            {
                ResetToPendingScan();
                return;
            }

            if (SpecialKind == SpecialActionKind.WinSxSResetBase)
            {
                StatusText = "DISM 组件清理";
                BadgeColor = "#007AFF";
                BadgeBg = "#E8F2FF";
                return;
            }
            if (SpecialKind == SpecialActionKind.LzxCompressDir)
            {
                StatusText = _sizeBytes > 0 ? $"目录 {FormatRawBytes(_sizeBytes)}" : "空目录";
                BadgeColor = _sizeBytes > 0 ? "#5856D6" : "#8E8E93";
                BadgeBg = _sizeBytes > 0 ? "#EFEFF9" : "#F2F2F7";
                return;
            }
            if (SpecialKind == SpecialActionKind.BloatwareResidue && _sizeBytes < 100 * 1024 && ResidueExtraCount > 0)
            {
                StatusText = $"残留 {ResidueExtraCount} 项";
                BadgeColor = "#FF9500";
                BadgeBg = "#FFF4E5";
                return;
            }
            if (SpecialKind == SpecialActionKind.BloatwareAppUninstall)
            {
                StatusText = _sizeBytes > 0 ? $"已装 {FormatRawBytes(_sizeBytes)}" : "已检测到";
                BadgeColor = "#FF3B30";
                BadgeBg = "#FFECEB";
                return;
            }
            if (SpecialKind == SpecialActionKind.GenericAppUninstall)
            {
                StatusText = _sizeBytes > 0 ? FormatRawBytes(_sizeBytes) : "已安装";
                BadgeColor = "#007AFF";
                BadgeBg = "#E8F2FF";
                return;
            }

            if (_sizeBytes < 100 * 1024)
            {
                StatusText = "非常干净";
                BadgeColor = "#34C759";
                BadgeBg = "#E8F8EC";
            }
            else if (_sizeBytes >= 500L * 1024 * 1024)
            {
                StatusText = FormatRawBytes(_sizeBytes);
                BadgeColor = "#FF9500";
                BadgeBg = "#FFF4E5";
            }
            else
            {
                StatusText = FormatRawBytes(_sizeBytes);
                BadgeColor = "#007AFF";
                BadgeBg = "#E8F2FF";
            }
        }

        public static string FormatRawBytes(long bytes)
        {
            if (bytes <= 0) return "0 MB";
            double gb = bytes / (1024.0 * 1024.0 * 1024.0);
            if (gb >= 1.0) return $"{gb:F2} GB";
            double mb = bytes / (1024.0 * 1024.0);
            if (mb >= 0.1) return $"{mb:F1} MB";
            double kb = bytes / 1024.0;
            return $"{kb:F0} KB";
        }

        private void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
