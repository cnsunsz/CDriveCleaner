# Windows C 盘深度清理与无损压缩工具

本目录包含为您定制的 C 盘自动化清理与无损 LZX 透明压缩脚本，严格保护微信/企业微信聊天记录及个人业务数据。

## 文件说明

- **`一键清理C盘.bat`**：双击启动器（自动请求管理员 UAC 授权并打开交互式清理菜单，可右键发送到桌面快捷方式）。
- **`Clean-CDrive.ps1`**：PowerShell 核心清理与无损压缩脚本，支持交互式菜单与命令行静默调用。

## 快速使用

直接双击 **`一键清理C盘.bat`**，在弹出的 UAC 提示中点击**“是”**，即可按编号选择：

1. **`[1]` 常规快速清理（日常推荐）**：清理系统与用户临时文件、自动通配所有 `*-updater` 软件更新器残留、`uv` / `pip` / `npm` 缓存、企业微信/WeLink 历史升级包与日志、PikPak 视频播放缓存、Edge 膨胀扩展日志（`ExtensionActivityEdge`）及各类桌面应用内置网页缓存。
2. **`[2]` 系统深度清理**：自动识别并安全移除 `DriverStore` 中**已被新版取代且未在使用**的旧版驱动备份包、Windows 更新下载缓存、系统归档日志，并执行 `DISM /StartComponentCleanup /ResetBase` 清理 `WinSxS` 旧更新备份。
3. **`[3]` 增量 LZX 压缩**：对大型静态程序目录（如 `AMD\ROCm`、`Microsoft Office`、`DriverStore`、`Programs`、`Python`、`Xiaomi MiMo`、微信插件等）在软件更新后新增的未压缩文件执行无损 LZX 透明压缩（已压缩文件会自动跳过）。
4. **`[4]` 一键全套优化**：依次执行 `1 + 2 + 3`。
5. **`[5]` 预演扫描模式**：仅只读扫描并列出当前可清理的空间明细，不删除任何文件。
6. **`[6]` 专项清理显卡着色器缓存**：单独清理 `AMD\DxcCache`、`DxCache` 与 `D3DSCache`（默认不随一键清理自动删除，按需手动触发）。
7. **`[7]` 清空系统回收站**。

## 命令行调用（可选，适合配置计划任务）

```powershell
# 仅只读扫描预估可释放空间（不删除文件）
powershell -ExecutionPolicy Bypass -File ".\Clean-CDrive.ps1" -Mode DryRun

# 静默执行常规快速清理
powershell -ExecutionPolicy Bypass -File ".\Clean-CDrive.ps1" -Mode Quick

# 管理员下静默执行全套清理与增量压缩
powershell -ExecutionPolicy Bypass -File ".\Clean-CDrive.ps1" -Mode Full
```
