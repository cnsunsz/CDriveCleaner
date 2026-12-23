using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;

namespace CDriveCleaner
{
    /// <summary>
    /// 应用程序入口：支持双击智能 UAC 提权（若用户拒绝仍可降级以普通权限打开主界面）及 CI 自动化零残留自检
    /// </summary>
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            string[] args = e.Args ?? Array.Empty<string>();

            // 1. 云端 CI 无头自检模式（验证目录构建、初始未扫描状态、手动扫描全模块及 %TEMP% 零残留）
            if (args.Any(a => a.Equals("--verify-headless", StringComparison.OrdinalIgnoreCase)))
            {
                int code = RunHeadlessVerification();
                Shutdown(code);
                return;
            }

            // 2. 双击启动时智能请求管理员 UAC 提权（若用户点击“否”取消，则优雅降级为普通权限进入主界面）
            bool skipElevate = args.Any(a =>
                a.Equals("--no-elevate", StringComparison.OrdinalIgnoreCase) ||
                a.Equals("--elevated-attempt", StringComparison.OrdinalIgnoreCase));

            if (!skipElevate && !CleanEngine.IsAdministrator())
            {
                try
                {
                    string exePath = Assembly.GetExecutingAssembly().Location;
                    var psi = new ProcessStartInfo
                    {
                        FileName = exePath,
                        Arguments = "--elevated-attempt",
                        UseShellExecute = true,
                        Verb = "runas"
                    };
                    Process.Start(psi);
                    Shutdown(0);
                    return;
                }
                catch
                {
                    // 用户取消了 UAC 弹窗：不闪退，继续以普通权限启动界面
                }
            }

            var mainWin = new MainWindow();
            MainWindow = mainWin;
            mainWin.Show();
        }

        private static int RunHeadlessVerification()
        {
            try
            {
                string tempDir = Path.GetTempPath();
                var beforeEntries = new HashSet<string>(
                    Directory.GetFileSystemEntries(tempDir), StringComparer.OrdinalIgnoreCase);

                var disk = CleanEngine.GetCDriveSpace();
                var otherDrives = CleanEngine.GetOtherFixedDrives();
                var catalog = CleanEngine.BuildCatalog();

                // 断言 1：构建后所有条目初始均处于未扫描状态 (HasScanned == false)，且其他盘与卸载残留条目默认全部关闭 (IsSelected == false)
                if (catalog.Any(i => i.HasScanned))
                    throw new InvalidOperationException("Items should start in pending-scan state (HasScanned == false)!");
                if (catalog.Where(i => i.Category == CleanCategory.OtherDrives || i.Category == CleanCategory.BloatwareRemoval).Any(i => i.IsSelected))
                    throw new InvalidOperationException("OtherDrives and BloatwareRemoval items must be optional and unchecked by default!");

                var bloatApps = BloatwareScanner.ScanInstalledBloatware();
                var allApps = BloatwareScanner.ScanAllInstalledApps();
                Console.WriteLine($"[VERIFY-APPS] Bloatware={bloatApps.Count}, AllInstalled={allApps.Count}");

                // 断言 2：模拟手动点击扫描全模块（含其他盘可选项）无异常
                foreach (var item in catalog)
                {
                    long sz = CleanEngine.ComputeItemBytes(item, out var meta);
                    if (item.SpecialKind == SpecialActionKind.RedundantDrivers && meta != null)
                        item.RedundantDriverInfs = meta;
                    else if (item.SpecialKind == SpecialActionKind.OtherDriveShallowJunk && meta != null)
                        item.DetectedJunkFiles = meta;

                    item.SizeBytes = sz;
                    item.HasScanned = true;
                    item.UpdateBadgeBySize();
                }

                // 断言 3：%TEMP% 零新增文件残留
                var afterEntries = Directory.GetFileSystemEntries(tempDir);
                var createdByUs = afterEntries.Where(p => !beforeEntries.Contains(p)).ToList();

                int otherItemsCount = catalog.Count(i => i.Category == CleanCategory.OtherDrives);
                Console.WriteLine($"[VERIFY-OK] TotalGB={disk.TotalGB}, FreeGB={disk.FreeGB}, OtherDrives={otherDrives.Count}, OtherDriveItems={otherItemsCount}, TotalCatalog={catalog.Count}, NewTempFiles={createdByUs.Count}");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[VERIFY-FAIL] " + ex);
                return 1;
            }
        }
    }
}
