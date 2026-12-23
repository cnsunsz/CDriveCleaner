using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace CDriveCleaner
{
    /// <summary>
    /// 主窗口界面交互逻辑：
    /// 1. 启动零扫描，由用户手动点击「开始扫描」触发；
    /// 2. 支持将其他本地磁盘（D:/E: 等）的垃圾与迁移缓存作为可选项按需扫描清理；
    /// 3. 纯内存异步调度，零临时文件残留。
    /// </summary>
    public partial class MainWindow : Window
    {
        private List<CleanItemViewModel> _allItems = new List<CleanItemViewModel>();
        private List<CleanItemViewModel> _currentViewItems = new List<CleanItemViewModel>();
        private List<DriveInfo> _otherDrives = new List<DriveInfo>();
        private readonly StringBuilder _memoryLogs = new StringBuilder();

        private bool _isWorking;
        private bool _hasScannedOnce;
        private bool _suppressMasterToggleSync;
        private string _activeNav = "Overview";

        public MainWindow()
        {
            InitializeComponent();
            MaxHeight = SystemParameters.WorkArea.Height + 14;
            MaxWidth = SystemParameters.WorkArea.Width + 14;

            bool isAdmin = CleanEngine.IsAdministrator();
            AdminBadgeText.Text = isAdmin ? "● 管理员权限已就绪" : "● 普通权限 (部分系统项受限)";
            AdminBadgeText.Foreground = isAdmin
                ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(36, 138, 61))
                : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 149, 0));

            Loaded += MainWindow_Loaded;
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            // 仅初始化目录规则清单与读取分区容量元数据（毫秒级瞬开，绝不自动扫描磁盘文件）
            _otherDrives = CleanEngine.GetOtherFixedDrives();
            if (_otherDrives.Count > 0)
            {
                string names = string.Join(", ", _otherDrives.Select(d => d.Name.TrimEnd('\\')));
                OtherDrivesToggleLabel.Text = $"扫描其他盘垃圾 ({names})";
                OtherDrivesQuickPanel.Visibility = Visibility.Visible;
            }
            else
            {
                OtherDrivesQuickPanel.Visibility = Visibility.Collapsed;
            }

            _allItems = CleanEngine.BuildCatalog();
            foreach (var item in _allItems)
            {
                item.SelectionChanged += OnItemSelectionChanged;
            }

            RefreshStorageBar();
            ApplyNavigationFilter("Overview");
            AppendLog("CDrive Cleaner 已就绪（手动扫描模式 · 未自动执行任何磁盘扫描，零临时文件残留）。");
        }

        private void OnItemSelectionChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (sender is CleanItemViewModel changed && changed.Category == CleanCategory.OtherDrives)
                {
                    SyncOtherDrivesMasterToggleFromItems();
                    if (_activeNav == "Overview")
                    {
                        RebuildOverviewList();
                    }
                }
                else if (sender is CleanItemViewModel optChanged && optChanged.Category == CleanCategory.SystemOptional && _activeNav == "Overview")
                {
                    RebuildOverviewList();
                }

                UpdateActionButtonsAndSummary();
            }));
        }

        // ==================== 其他磁盘总可选开关双向同步 ====================

        private void OtherDrivesMasterToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded || _suppressMasterToggleSync) return;

            bool turnOn = OtherDrivesMasterToggle.IsChecked == true;
            _suppressMasterToggleSync = true;
            try
            {
                foreach (var item in _allItems.Where(i => i.Category == CleanCategory.OtherDrives))
                {
                    item.IsSelected = turnOn;
                }
            }
            finally
            {
                _suppressMasterToggleSync = false;
            }

            if (_activeNav == "Overview")
                RebuildOverviewList();

            UpdateActionButtonsAndSummary();
        }

        private void SyncOtherDrivesMasterToggleFromItems()
        {
            if (_suppressMasterToggleSync) return;
            var otherItems = _allItems.Where(i => i.Category == CleanCategory.OtherDrives).ToList();
            if (otherItems.Count == 0) return;

            bool anySelected = otherItems.Any(i => i.IsSelected);
            _suppressMasterToggleSync = true;
            try
            {
                OtherDrivesMasterToggle.IsChecked = anySelected;
            }
            finally
            {
                _suppressMasterToggleSync = false;
            }
        }

        // ==================== 窗口控制与无边框最大化适配 ====================

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ToggleMaximize();
                return;
            }
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void MaximizeButton_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

        private void ToggleMaximize()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private void Window_StateChanged(object sender, EventArgs e)
        {
            if (WindowState == WindowState.Maximized)
            {
                MaxHeight = SystemParameters.WorkArea.Height;
                MaxWidth = SystemParameters.WorkArea.Width;
                RootBorder.Margin = new Thickness(0);
                RootBorder.CornerRadius = new CornerRadius(0);
                SidebarBorder.CornerRadius = new CornerRadius(0);
                BottomBarBorder.CornerRadius = new CornerRadius(0);
            }
            else
            {
                RootBorder.Margin = new Thickness(16);
                RootBorder.CornerRadius = new CornerRadius(16);
                SidebarBorder.CornerRadius = new CornerRadius(16, 0, 0, 16);
                BottomBarBorder.CornerRadius = new CornerRadius(0, 0, 16, 0);
            }
        }

        // ==================== 左侧侧边栏路由切换 ====================

        private void NavRadio_Checked(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded) return;
            if (sender == NavOverview) ApplyNavigationFilter("Overview");
            else if (sender == NavGeneral) ApplyNavigationFilter("General");
            else if (sender == NavIM) ApplyNavigationFilter("IM");
            else if (sender == NavExpired) ApplyNavigationFilter("Expired");
            else if (sender == NavOptional) ApplyNavigationFilter("Optional");
            else if (sender == NavOtherDrives) ApplyNavigationFilter("OtherDrives");
            else if (sender == NavBloatware) ApplyNavigationFilter("Bloatware");
            else if (sender == NavAllApps) ApplyNavigationFilter("AllApps");
            else if (sender == NavCompress) ApplyNavigationFilter("Compress");
        }

        private void RebuildOverviewList()
        {
            _currentViewItems = _allItems.Where(i =>
                i.Category == CleanCategory.GeneralCache ||
                i.Category == CleanCategory.IMApps ||
                i.Category == CleanCategory.ExpiredFiles ||
                (i.Category == CleanCategory.SystemOptional && i.IsSelected) ||
                (i.Category == CleanCategory.OtherDrives && i.IsSelected)).ToList();
            CleanItemsList.ItemsSource = _currentViewItems;
        }

        private void ApplyNavigationFilter(string navKey)
        {
            _activeNav = navKey;
            if (LogDrawer.Visibility == Visibility.Visible)
                LogDrawer.Visibility = Visibility.Collapsed;

            EmptyListHintText.Visibility = Visibility.Collapsed;
            AppSearchBoxBorder.Visibility = navKey == "AllApps" ? Visibility.Visible : Visibility.Collapsed;

            switch (navKey)
            {
                case "General":
                    PageTitleText.Text = "常规与 Dism++ 缓存文件";
                    PageSubtitleText.Text = "涵盖 Dism++ 8 大缓存文件类目、系统临时目录、开发包缓存、更新器残留与浏览器缓存";
                    SectionHintText.Text = "以下项目均为可安全再生的纯缓存，正在被占用的文件会自动跳过";
                    _currentViewItems = _allItems.Where(i => i.Category == CleanCategory.GeneralCache).ToList();
                    break;

                case "IM":
                    PageTitleText.Text = "通讯与办公软件专项清理";
                    PageSubtitleText.Text = "支持微信 (3.x/4.0)、QQ (NTQQ/经典)、企业微信、华为 WeLink 与飞书（C 盘部分）";
                    SectionHintText.Text = "严格保护聊天记录数据库及接收文件；迁移到其他盘的账号缓存位于「其他磁盘垃圾 (可选)」";
                    _currentViewItems = _allItems.Where(i => i.Category == CleanCategory.IMApps).ToList();
                    break;

                case "Expired":
                    PageTitleText.Text = "Dism++ 过期文件与冗余组件";
                    PageSubtitleText.Text = "清理被取代的 WinSxS 组件、已被新版取代的旧版冗余驱动包及旧系统升级残留";
                    SectionHintText.Text = "仅卸载已有同名新版驱动正在使用的历史冗余驱动，不影响当前硬件正常运行";
                    _currentViewItems = _allItems.Where(i => i.Category == CleanCategory.ExpiredFiles).ToList();
                    break;

                case "Optional":
                    PageTitleText.Text = "系统相关与高阶清理 (可选项)";
                    PageSubtitleText.Text = "包含 Dism++「系统相关」类目（Windows 报告/事件/更新记录/损坏的 Appx/还原点）及显卡着色器缓存";
                    SectionHintText.Text = "以下项目默认全部关闭，请根据自身需求点亮右侧胶囊开关";
                    _currentViewItems = _allItems.Where(i => i.Category == CleanCategory.SystemOptional).ToList();
                    break;

                case "OtherDrives":
                    PageTitleText.Text = "其他磁盘垃圾扫描 (可选项)";
                    if (_otherDrives.Count > 0)
                    {
                        var driveDesc = string.Join("  |  ", _otherDrives.Select(d =>
                        {
                            var sp = CleanEngine.GetDriveSpace(d.Name);
                            return $"{sp.DriveName} 可用 {sp.FreeGB:F1} GB / 共 {sp.TotalGB:F1} GB";
                        }));
                        PageSubtitleText.Text = $"已检测到其他本地磁盘：{driveDesc}";
                    }
                    else
                    {
                        PageSubtitleText.Text = "未检测到除 C 盘外的其他本地固定磁盘";
                        EmptyListHintText.Visibility = Visibility.Visible;
                    }
                    SectionHintText.Text = "默认关闭，不自动扫描其他硬盘；可点击「扫描其他磁盘」查看体积并按需勾选清理";
                    _currentViewItems = _allItems.Where(i => i.Category == CleanCategory.OtherDrives).ToList();
                    break;

                case "Bloatware":
                    PageTitleText.Text = "推广与流氓软件清理";
                    PageSubtitleText.Text = "检测 360系、金山毒霸系、腾讯推广系、2345/壁纸/压软系已装软件、隐藏后台引擎与残留（保护微信/QQ/企微/WPS）";
                    SectionHintText.Text = "默认全部关闭；点击右下角「扫描软件与残留」查看检测结果，再勾选卸载或强清残留";
                    _currentViewItems = _allItems.Where(i => i.Category == CleanCategory.BloatwareRemoval).ToList();
                    break;

                case "AllApps":
                    PageTitleText.Text = "全部已装软件卸载与残留清理";
                    PageSubtitleText.Text = "列出电脑中所有已安装软件，支持搜索过滤、调用自带卸载器并自动清扫残留目录与注册表键";
                    SectionHintText.Text = "类 Geek 强力卸载：点击右侧「扫描全部软件」后输入关键词搜索";
                    ApplyAllAppsFilter();
                    UpdateActionButtonsAndSummary();
                    return;

                case "Compress":
                    PageTitleText.Text = "无损 LZX 透明压缩";
                    PageSubtitleText.Text = "采用 Windows 原生文件级 LZX 算法压缩大型静态程序与插件运行时，软件可直接照常运行";
                    SectionHintText.Text = "增量模式：已压缩过的文件会自动跳过，仅压缩软件升级后新增的未压缩文件";
                    _currentViewItems = _allItems.Where(i => i.Category == CleanCategory.LzxCompression).ToList();
                    break;

                default:
                    PageTitleText.Text = "智能概览";
                    PageSubtitleText.Text = "一站式管理常规与 Dism++ 缓存、五大通讯办公软件缓存及您主动勾选的可选项";
                    SectionHintText.Text = "「系统相关」与「其他磁盘垃圾」默认关闭，可在上方或左侧导航按需开启";
                    RebuildOverviewList();
                    UpdateActionButtonsAndSummary();
                    return;
            }

            CleanItemsList.ItemsSource = _currentViewItems;
            UpdateActionButtonsAndSummary();
        }

        // ==================== 全选 / 取消本页 / 日志面板 ====================

        private void SelectAllPage_Click(object sender, RoutedEventArgs e)
        {
            if (_isWorking) return;
            foreach (var item in _currentViewItems) item.IsSelected = true;
            SyncOtherDrivesMasterToggleFromItems();
            UpdateActionButtonsAndSummary();
        }

        private void ClearAllPage_Click(object sender, RoutedEventArgs e)
        {
            if (_isWorking) return;
            foreach (var item in _currentViewItems) item.IsSelected = false;
            SyncOtherDrivesMasterToggleFromItems();
            UpdateActionButtonsAndSummary();
        }

        private void ToggleLogButton_Click(object sender, RoutedEventArgs e)
        {
            LogDrawer.Visibility = LogDrawer.Visibility == Visibility.Visible
                ? Visibility.Collapsed
                : Visibility.Visible;
        }

        private void AppSearchTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            AppSearchPlaceholder.Visibility = string.IsNullOrEmpty(AppSearchTextBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
            if (_activeNav == "AllApps")
            {
                ApplyAllAppsFilter();
                UpdateActionButtonsAndSummary();
            }
        }

        private void ApplyAllAppsFilter()
        {
            string kw = (AppSearchTextBox.Text ?? string.Empty).Trim();
            var all = _allItems.Where(i => i.Category == CleanCategory.AllInstalledApps);
            if (!string.IsNullOrEmpty(kw))
            {
                all = all.Where(i =>
                    (i.Title != null && i.Title.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (i.Subtitle != null && i.Subtitle.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0));
            }
            _currentViewItems = all.ToList();
            CleanItemsList.ItemsSource = _currentViewItems;
        }

        // ==================== 手动扫描与清理执行调度 ====================

        private async void ScanButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isWorking) return;
            await RunManualScanAsync();
        }

        private async void PrimaryActionButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isWorking) return;

            // 在非 LZX 压缩页，如果当前范围尚未执行过扫描，主按钮即为「开始扫描」
            if (IsPrimaryButtonInScanMode())
            {
                await RunManualScanAsync();
                return;
            }

            await ExecuteSelectedAsync();
        }

        /// <summary>
        /// 判断当前右下角蓝色主按钮是否应处于「开始扫描」状态
        /// </summary>
        private bool IsPrimaryButtonInScanMode()
        {
            if (_activeNav == "Compress") return false;
            if (_activeNav == "OtherDrives")
            {
                return _currentViewItems.Count > 0 && _currentViewItems.All(i => !i.HasScanned);
            }
            if (_activeNav == "Bloatware")
            {
                return _currentViewItems.Count > 0 && _currentViewItems.All(i => !i.HasScanned);
            }
            if (_activeNav == "AllApps")
            {
                return !_allItems.Any(i => i.Category == CleanCategory.AllInstalledApps);
            }
            return !_hasScannedOnce;
        }

        /// <summary>
        /// 由用户手动点击触发的扫描流程（默认只扫 C 盘；仅当开启了其他盘可选项或处于其他磁盘页时才扫描其他盘）
        /// </summary>
        private async Task RunManualScanAsync()
        {
            bool includeOtherDrives =
                _activeNav == "OtherDrives" ||
                OtherDrivesMasterToggle.IsChecked == true ||
                _allItems.Any(i => i.Category == CleanCategory.OtherDrives && i.IsSelected);

            List<CleanItemViewModel> itemsToScan;
            if (_activeNav == "OtherDrives")
            {
                // 在「其他磁盘」专页点击扫描时，扫描所有其他磁盘条目供用户查看体积
                itemsToScan = _allItems.Where(i => i.Category == CleanCategory.OtherDrives).ToList();
            }
            else if (_activeNav == "Bloatware")
            {
                // 在「软件卸载与残留」专页扫描：先动态扫注册表已装可疑软件，再扫各家族残留目录/服务/注册表
                SetWorkingState(true, "正在扫描已安装的推广/壁纸软件与残留注册表...");
                var detectedApps = await Task.Run(() => BloatwareScanner.ScanInstalledBloatware());
                _allItems.RemoveAll(i => i.SpecialKind == SpecialActionKind.BloatwareAppUninstall);
                int appIdx = 0;
                foreach (var app in detectedApps)
                {
                    appIdx++;
                    string ver = string.IsNullOrEmpty(app.Version) ? "" : $" v{app.Version}";
                    string pub = string.IsNullOrEmpty(app.Publisher) ? "" : $" · {app.Publisher}";
                    var appItem = new CleanItemViewModel
                    {
                        Id = $"bloat_app_{appIdx}",
                        Title = $"[卸载软件] {app.DisplayName}{ver}",
                        Subtitle = $"路径：{(string.IsNullOrEmpty(app.InstallLocation) ? "注册表卸载项" : app.InstallLocation)}{pub}（调用卸载并清扫残留）",
                        Category = CleanCategory.BloatwareRemoval,
                        IconBg = "#FF3B30",
                        IconPath = "M9,3 H15 L16,5 H21 V7 H3 V5 H8 Z M5,9 H19 L18,20 A2,2 0 0,1 16,22 H8 A2,2 0 0,1 6,20 Z",
                        RequireAdmin = !app.IsHKCU,
                        IsSelected = false,
                        SpecialKind = SpecialActionKind.BloatwareAppUninstall,
                        AppEntry = app,
                        SizeBytes = app.EstimatedBytes,
                        HasScanned = true
                    };
                    appItem.UpdateBadgeBySize();
                    appItem.SelectionChanged += OnItemSelectionChanged;
                    _allItems.Insert(0, appItem);
                }

                itemsToScan = _allItems.Where(i => i.Category == CleanCategory.BloatwareRemoval).ToList();
                _currentViewItems = itemsToScan;
                CleanItemsList.ItemsSource = _currentViewItems;
            }
            else if (_activeNav == "AllApps")
            {
                SetWorkingState(true, "正在读取电脑中全部已安装的软件列表...");
                var apps = await Task.Run(() => BloatwareScanner.ScanAllInstalledApps());
                _allItems.RemoveAll(i => i.Category == CleanCategory.AllInstalledApps);
                int idx = 0;
                foreach (var app in apps)
                {
                    idx++;
                    string ver = string.IsNullOrEmpty(app.Version) ? "" : $" v{app.Version}";
                    string pub = string.IsNullOrEmpty(app.Publisher) ? "" : $" · {app.Publisher}";
                    var item = new CleanItemViewModel
                    {
                        Id = $"gen_app_{idx}",
                        Title = $"{app.DisplayName}{ver}",
                        Subtitle = $"{(string.IsNullOrEmpty(app.InstallLocation) ? "注册表卸载项" : app.InstallLocation)}{pub}",
                        Category = CleanCategory.AllInstalledApps,
                        IconBg = "#007AFF",
                        IconPath = "M4,4 H10 V10 H4 Z M14,4 H20 V10 H14 Z M4,14 H10 V20 H4 Z M14,14 H20 V20 H14 Z",
                        RequireAdmin = !app.IsHKCU,
                        IsSelected = false,
                        SpecialKind = SpecialActionKind.GenericAppUninstall,
                        AppEntry = app,
                        SizeBytes = app.EstimatedBytes,
                        HasScanned = true
                    };
                    item.UpdateBadgeBySize();
                    item.SelectionChanged += OnItemSelectionChanged;
                    _allItems.Add(item);
                }

                ApplyAllAppsFilter();
                AppendLog($"已扫描到 {apps.Count} 个已安装软件，可在搜索框中输入关键词过滤。");
                SetWorkingState(false, $"共扫描到 {apps.Count} 个已安装软件，勾选后点击「卸载并强清残留」");
                return;
            }
            else if (_activeNav == "Compress")
            {
                itemsToScan = _allItems.Where(i => i.Category == CleanCategory.LzxCompression).ToList();
            }
            else
            {
                itemsToScan = _allItems.Where(i =>
                    i.Category != CleanCategory.OtherDrives &&
                    i.Category != CleanCategory.BloatwareRemoval &&
                    i.Category != CleanCategory.AllInstalledApps ||
                    (i.Category == CleanCategory.OtherDrives && includeOtherDrives)).ToList();
            }

            if (itemsToScan.Count == 0)
            {
                MessageBox.Show(this, "当前页面没有可扫描的磁盘项目。", "CDrive Cleaner", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            SetWorkingState(true, "正在按您的指令执行高速只读扫描...");
            int total = itemsToScan.Count;
            int current = 0;

            await Task.Run(() =>
            {
                foreach (var item in itemsToScan)
                {
                    long sz = CleanEngine.ComputeItemBytes(item, out var metaList);
                    int step = ++current;
                    Dispatcher.Invoke(() =>
                    {
                        if (item.SpecialKind == SpecialActionKind.RedundantDrivers && metaList != null)
                            item.RedundantDriverInfs = metaList;
                        else if (item.SpecialKind == SpecialActionKind.OtherDriveShallowJunk && metaList != null)
                            item.DetectedJunkFiles = metaList;

                        item.SizeBytes = sz;
                        item.HasScanned = true;
                        item.UpdateBadgeBySize();

                        WorkProgressBar.Value = step * 100.0 / total;
                        StatusSummaryText.Text = $"正在扫描 ({step}/{total})：{item.Title}";
                    });
                }
            });

            if (_activeNav != "OtherDrives" && _activeNav != "Compress")
                _hasScannedOnce = true;
            else if (_allItems.Where(i => i.Category == CleanCategory.GeneralCache).Any(i => i.HasScanned))
                _hasScannedOnce = true;

            string scopeLog = _activeNav == "OtherDrives"
                ? "其他本地磁盘垃圾只读扫描完成。"
                : (_activeNav == "Bloatware"
                    ? "已装推广软件与 360/金山/腾讯/2345 家族残留扫描完成。"
                    : (includeOtherDrives ? "C 盘与其他已选本地磁盘只读扫描完成。" : "C 盘各模块只读扫描完成（未触碰其他磁盘）。"));

            AppendLog(scopeLog);
            RefreshStorageBar();
            SetWorkingState(false, null);
        }

        private async Task ExecuteSelectedAsync()
        {
            bool isCompressPage = _activeNav == "Compress";
            List<CleanItemViewModel> targets;

            if (isCompressPage)
            {
                targets = _allItems.Where(i => i.Category == CleanCategory.LzxCompression && i.IsSelected).ToList();
            }
            else if (_activeNav == "Overview")
            {
                targets = _allItems.Where(i => i.Category != CleanCategory.LzxCompression && i.IsSelected).ToList();
            }
            else
            {
                targets = _currentViewItems.Where(i => i.IsSelected).ToList();
            }

            if (targets.Count == 0)
            {
                MessageBox.Show(this, "请先在列表中点亮至少 1 个项目的胶囊开关。", "CDrive Cleaner", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (targets.Any(t => t.SpecialKind == SpecialActionKind.SystemRestorePoints))
            {
                var ans = MessageBox.Show(this,
                    "您勾选了「系统还原点」清理，执行后将删除 C 盘现有的历史还原点。确认继续吗？",
                    "确认清理系统还原点",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (ans != MessageBoxResult.Yes) return;
            }

            if (targets.Any(t => t.Category == CleanCategory.BloatwareRemoval || t.Category == CleanCategory.AllInstalledApps))
            {
                var ans = MessageBox.Show(this,
                    $"您已勾选 {targets.Count} 个软件卸载或残留清理项目（将调用卸载程序并清理残留目录与注册表键）。确认继续？",
                    "确认卸载并清理残留",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (ans != MessageBoxResult.Yes) return;
            }

            DiskSpaceInfo beforeDisk = CleanEngine.GetCDriveSpace();
            SetWorkingState(true, isCompressPage ? "正在准备增量 LZX 透明压缩..." : "正在按勾选项目执行安全清理...");

            int total = targets.Count;
            int done = 0;
            long totalFreedBytes = 0;

            await Task.Run(() =>
            {
                foreach (var item in targets)
                {
                    int idx = ++done;
                    Dispatcher.Invoke(() =>
                    {
                        item.StatusText = isCompressPage ? "正在压缩..." : "正在清理...";
                        item.BadgeColor = "#007AFF";
                        item.BadgeBg = "#E8F2FF";
                        WorkProgressBar.Value = (idx - 0.5) * 100.0 / total;
                        StatusSummaryText.Text = $"正在处理 ({idx}/{total})：{item.Title}";
                    });

                    var (freed, badge, logLine) = CleanEngine.ExecuteItem(item, msg =>
                    {
                        Dispatcher.BeginInvoke(new Action(() => StatusSummaryText.Text = msg));
                    });

                    totalFreedBytes += freed;
                    long remaining = item.SpecialKind == SpecialActionKind.LzxCompressDir
                        ? item.SizeBytes
                        : CleanEngine.ComputeItemBytes(item, out _);

                    Dispatcher.Invoke(() =>
                    {
                        item.SizeBytes = remaining;
                        item.HasScanned = true;
                        item.StatusText = badge;
                        item.BadgeColor = "#248A3D";
                        item.BadgeBg = "#E5F8EB";
                        WorkProgressBar.Value = idx * 100.0 / total;
                        AppendLog(logLine);
                    });
                }
            });

            DiskSpaceInfo afterDisk = CleanEngine.GetCDriveSpace();
            double cDriveDeltaGB = Math.Max(0, Math.Round(afterDisk.FreeGB - beforeDisk.FreeGB, 2));
            RefreshStorageBar();

            string doneSummary = isCompressPage
                ? $"增量 LZX 压缩已完成！C 盘净节省约 {cDriveDeltaGB:F2} GB（当前可用 {afterDisk.FreeGB:F2} GB）"
                : $"清理完成！共释放 {CleanItemViewModel.FormatRawBytes(totalFreedBytes)}（C 盘当前可用 {afterDisk.FreeGB:F2} GB）";

            AppendLog(doneSummary);
            SetWorkingState(false, doneSummary);
        }

        // ==================== UI 按钮状态与彩色分段储存空间条刷新 ====================

        private void SetWorkingState(bool working, string overrideSummary)
        {
            _isWorking = working;
            ScanButton.IsEnabled = !working;
            PrimaryActionButton.IsEnabled = !working;
            OtherDrivesMasterToggle.IsEnabled = !working;
            WorkProgressBar.Visibility = working ? Visibility.Visible : Visibility.Collapsed;
            if (working) WorkProgressBar.Value = 0;

            if (!string.IsNullOrEmpty(overrideSummary))
            {
                StatusSummaryText.Text = overrideSummary;
                if (!working) RefreshButtonsVisibilityAndLabels();
            }
            else if (!working)
            {
                UpdateActionButtonsAndSummary();
            }
        }

        private void RefreshButtonsVisibilityAndLabels()
        {
            if (_activeNav == "Compress")
            {
                ScanButton.Visibility = Visibility.Visible;
                ScanButton.Content = "扫描目录体积";
                PrimaryActionButton.Content = "开始增量 LZX 压缩";
                return;
            }

            if (IsPrimaryButtonInScanMode())
            {
                ScanButton.Visibility = Visibility.Collapsed;
                PrimaryActionButton.Content = _activeNav == "OtherDrives"
                    ? "扫描其他磁盘"
                    : (_activeNav == "Bloatware" ? "扫描软件与残留" : (_activeNav == "AllApps" ? "扫描全部软件" : "开始扫描"));
            }
            else
            {
                ScanButton.Visibility = Visibility.Visible;
                ScanButton.Content = "重新扫描";
                PrimaryActionButton.Content = _activeNav switch
                {
                    "Overview" => "一键清理已勾选项目",
                    "Optional" => "清理已勾选的可选项",
                    "OtherDrives" => "清理已勾选的其他盘垃圾",
                    "Bloatware" => "卸载并强清已勾选残留",
                    "AllApps" => "卸载并强清残留",
                    _ => "立即清理已勾选项目"
                };
            }
        }

        private void UpdateActionButtonsAndSummary()
        {
            if (_isWorking) return;
            RefreshButtonsVisibilityAndLabels();

            if (_activeNav == "Compress")
            {
                var selComp = _currentViewItems.Where(i => i.IsSelected).ToList();
                bool anyScanned = selComp.Any(i => i.HasScanned);
                string sizePart = anyScanned ? $"已扫描体积 {CleanItemViewModel.FormatRawBytes(selComp.Sum(i => i.SizeBytes))}" : "可直接执行增量压缩或先扫描目录体积";
                StatusSummaryText.Text = $"已开启 {selComp.Count} 个静态目录 · {sizePart}";
                return;
            }

            if (IsPrimaryButtonInScanMode())
            {
                if (_activeNav == "OtherDrives")
                {
                    StatusSummaryText.Text = _currentViewItems.Count == 0
                        ? "未检测到除 C 盘外的其他本地固定磁盘"
                        : "尚未扫描其他磁盘 · 请点击右侧「扫描其他磁盘」检测空间占用";
                }
                else if (_activeNav == "Bloatware")
                {
                    StatusSummaryText.Text = "尚未扫描 · 点击右侧「扫描软件与残留」检测已装推广软件与残留项";
                }
                else if (_activeNav == "AllApps")
                {
                    StatusSummaryText.Text = "尚未扫描 · 点击右侧「扫描全部软件」列出本机所有已装软件";
                }
                else
                {
                    bool incOther = OtherDrivesMasterToggle.IsChecked == true || _allItems.Any(i => i.Category == CleanCategory.OtherDrives && i.IsSelected);
                    string scopeTip = incOther ? "（已包含其他磁盘可选项）" : "（仅扫描 C 盘，可开启上方开关包含其他磁盘）";
                    StatusSummaryText.Text = $"就绪 · 请点击「开始扫描」检测可清理空间 {scopeTip}";
                }
                return;
            }

            IEnumerable<CleanItemViewModel> scope = _activeNav == "Overview"
                ? _allItems.Where(i => i.Category != CleanCategory.LzxCompression)
                : _currentViewItems;

            var selected = scope.Where(i => i.IsSelected).ToList();
            int unScannedSelected = selected.Count(i => !i.HasScanned && i.SpecialKind != SpecialActionKind.WinSxSResetBase);
            long bytes = selected.Where(i => i.HasScanned).Sum(i => i.SizeBytes);

            if (unScannedSelected > 0)
            {
                StatusSummaryText.Text = $"已勾选 {selected.Count} 项（含 {unScannedSelected} 项新开启未扫描，可点「重新扫描」更新） · 已检出 {CleanItemViewModel.FormatRawBytes(bytes)}";
            }
            else
            {
                StatusSummaryText.Text = $"已勾选 {selected.Count} 项 · 预计可释放 {CleanItemViewModel.FormatRawBytes(bytes)}";
            }
        }

        private void RefreshStorageBar()
        {
            var disk = CleanEngine.GetCDriveSpace();
            if (disk.TotalGB <= 0) return;

            DiskSummaryText.Text = $"已用 {disk.UsedGB:F2} GB / 共 {disk.TotalGB:F0} GB（可用 {disk.FreeGB:F2} GB）";
            LegendFreeText.Text = $"可用 {disk.FreeGB:F1} GB";

            bool anyCScanned = _allItems.Any(i => i.DriveRoot.StartsWith("C:", StringComparison.OrdinalIgnoreCase) && i.HasScanned);
            if (!anyCScanned)
            {
                LegendSystemText.Text = $"已用 {disk.UsedGB:F1} GB";
                LegendSafeText.Text = "C盘安全缓存 待扫描";
                LegendOptText.Text = "可选系统项 待扫描";

                ColSystemUsed.Width = new GridLength(Math.Max(1.0, disk.UsedGB), GridUnitType.Star);
                ColSafeCleanable.Width = new GridLength(0.0, GridUnitType.Star);
                ColOptCleanable.Width = new GridLength(0.0, GridUnitType.Star);
                ColFreeSpace.Width = new GridLength(Math.Max(1.0, disk.FreeGB), GridUnitType.Star);
                return;
            }

            long cSafeBytes = _allItems
                .Where(i => (i.Category == CleanCategory.GeneralCache || i.Category == CleanCategory.IMApps || i.Category == CleanCategory.ExpiredFiles)
                            && i.DriveRoot.StartsWith("C:", StringComparison.OrdinalIgnoreCase)
                            && i.HasScanned)
                .Sum(i => i.SizeBytes);

            long cOptBytes = _allItems
                .Where(i => i.Category == CleanCategory.SystemOptional && i.HasScanned)
                .Sum(i => i.SizeBytes);

            double safeGB = cSafeBytes / (1024.0 * 1024.0 * 1024.0);
            double optGB = cOptBytes / (1024.0 * 1024.0 * 1024.0);
            double sysNetGB = Math.Max(0.5, disk.UsedGB - safeGB - optGB);

            LegendSystemText.Text = $"系统与应用 {sysNetGB:F1} GB";
            LegendSafeText.Text = $"C盘安全缓存 {CleanItemViewModel.FormatRawBytes(cSafeBytes)}";
            LegendOptText.Text = $"可选系统项 {CleanItemViewModel.FormatRawBytes(cOptBytes)}";

            ColSystemUsed.Width = new GridLength(Math.Max(1.0, sysNetGB), GridUnitType.Star);
            ColSafeCleanable.Width = new GridLength(safeGB > 0.05 ? Math.Max(0.8, safeGB) : 0.0, GridUnitType.Star);
            ColOptCleanable.Width = new GridLength(optGB > 0.05 ? Math.Max(0.8, optGB) : 0.0, GridUnitType.Star);
            ColFreeSpace.Width = new GridLength(Math.Max(1.0, disk.FreeGB), GridUnitType.Star);
        }

        private void AppendLog(string message)
        {
            string line = $"[{DateTime.Now:HH:mm:ss}] {message}";
            _memoryLogs.AppendLine(line);
            MemoryLogTextBox.Text = _memoryLogs.ToString();
            MemoryLogTextBox.ScrollToEnd();
        }
    }
}
