# Windows C 盘深度清理与无损压缩工具

本工具集成 **Dism++ 核心清理类目**、**五大通讯与办公软件专项缓存清理**（微信 / QQ / 企业微信 / 华为 WeLink / 飞书）以及 **大型静态程序目录无损 LZX 透明压缩**。其中 Dism++ 的**「系统相关」**类目单独设计为可自由勾选的可选项，严格保护聊天记录数据库与个人业务文件。

## 文件说明

- **`一键清理C盘.bat`**：双击启动器（自动请求管理员 UAC 授权并打开交互式清理菜单，可右键发送到桌面快捷方式）。
- **`Clean-CDrive.ps1`**：PowerShell 核心清理与无损压缩脚本，支持交互式多级菜单与命令行参数调用。

## 功能模块（对齐 Dism++ 分类）

直接双击 **`一键清理C盘.bat`**，即可按编号使用以下模块：

1. **`[1]` 常规与 Dism++『缓存文件』清理**：
   - **Dism++ 缓存文件全类目**：Windows 下载缓存（`SoftwareDistribution\Download`）、传递优化缓存（Delivery Optimization）、Terminal Server Client 远程桌面缓存、PDB 调试符号缓存、.NET 程序集临时缓存、Windows 预读取文件（`Prefetch`）、缩略图缓存（免重启模式）、WinINet 网页缓存。
   - **日常软件与开发缓存**：系统与用户 `Temp`、自动通配所有 `*-updater` 软件更新器残留、`uv` / `pip` / `npm` / `go-build` 缓存、Edge 膨胀日志（`ExtensionActivityEdge`）及常见网盘/多媒体软件网页缓存。
2. **`[2]` 通讯办公软件清理（微信 / QQ / 企业微信 / WeLink / 飞书）**：
   - **微信（兼容 4.0 `xwechat` 与经典 3.x `WeChat`）**：清理运行日志、崩溃转储、升级残留、内置浏览器与小程序包缓存，以及自动识别默认/自定义路径下的账号 `cache` / `temp`（保留 `db_storage` / `msg` / `FileStorage\File`）。
   - **QQ（兼容新版 NTQQ 与经典版 QQ）**：清理内置网页与 `Partitions` 分区缓存、崩溃报告、日志及 `nt_temp` / `Image\Cache`（保留 `nt_db` / `Msg*.db` / `FileRecv`）。
   - **企业微信（`WXWork`）**：清理 `upgrade` / `patch` 历史升级补丁包、运行日志、CEF 网页缓存及账号 `Cache` / `WXWorkCefCache`（保留 `Data` 聊天库与 `WeDrive` 微盘数据）。
   - **华为 WeLink**：清理运行日志、`update` 历史更新包、内置网页缓存及 H5 微应用临时目录。
   - **飞书（`LarkShell` / `Feishu`）**：清理 `aha` 内核下多维表格与离线网页缓存（`Service Worker\CacheStorage` / `Cache` / `Code Cache`）、`sdk_storage\log` 日志及沙箱下载缓存（保留消息索引数据库）。
3. **`[3]` Dism++『过期文件』深度清理**：
   - **被取代的 WinSxS 组件**（`DISM /StartComponentCleanup /ResetBase`）、**以前的 Dism++ 组件与旧版系统升级残留**（`Windows.old` / `$Windows.~BT` / `$Windows.~WS` / `Dism++` 临时目录），以及自动识别并删除 `DriverStore` 中**已被新版取代且未绑定硬件**的旧版冗余驱动包。
4. **`[4]` Dism++『系统相关』清理（可选项子菜单，自由多选勾选）**：
   - `1` **Windows 报告**（`WER`）：Windows 错误报告、应用崩溃转储 `CrashDumps`、系统蓝屏 `Minidump` / `MEMORY.DMP`。
   - `2` **Windows 事件**（`Events`）：Windows 事件查看器日志（`winevt\Logs`）及 `CBS` / `DISM` / `SetupAPI` 历史日志。
   - `3` **Windows 更新安装记录**（`WUHistory`）：清空 `SoftwareDistribution\DataStore` 更新历史记录列表。
   - `4` **损坏的 Appx**（`BrokenAppx`）：清理 `WindowsApps\Deleted*` 卸载残留及 UWP 应用 `TempState` 暂存区。
   - `5` **系统还原点**（`RestorePoints`）：清空 C 盘 VSS 卷影副本与历史系统还原点。
   - `6` **缩略图缓存深度清理**（`ExplorerThumb`）：短暂重启 `explorer.exe` 以彻底释放锁定的缩略图与图标缓存。
5. **`[5]` 增量 LZX 无损压缩**：对大型静态程序目录（`AMD\ROCm`、`Microsoft Office`、`DriverStore`、`Programs`、`Python`、`Xiaomi MiMo`、微信/企微插件、飞书沙箱基础运行时等）在软件升级后新增的未压缩文件执行无损透明压缩。
6. **`[6]` 一键全套标准优化**：依次执行 `1 + 2 + 3 + 5`，并在启动前提示是否按需附加第 `4` 项中的「系统相关」可选项。
7. **`[7]` 预演扫描模式**：只读扫描所有模块与「系统相关」可选项的实时可释放大小，不删除任何文件。
8. **`[8]` 专项清理显卡着色器缓存** / **`[9]` 清空系统回收站**。

## 命令行调用示例

```powershell
# 只读预演扫描所有模块与系统相关可选项（不删除文件）
powershell -ExecutionPolicy Bypass -File ".\Clean-CDrive.ps1" -Mode DryRun

# 仅清理五大通讯与办公软件缓存
powershell -ExecutionPolicy Bypass -File ".\Clean-CDrive.ps1" -Mode IM

# 按需执行指定的「系统相关」可选项（如仅清理 Windows 报告、Windows 事件与损坏的 Appx）
powershell -ExecutionPolicy Bypass -File ".\Clean-CDrive.ps1" -Mode SysRelated -SysOptions WER,Events,BrokenAppx

# 管理员下静默执行全套清理与增量压缩（不触碰系统还原点与事件记录）
powershell -ExecutionPolicy Bypass -File ".\Clean-CDrive.ps1" -Mode Full
```
