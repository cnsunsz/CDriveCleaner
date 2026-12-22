# CDrive Cleaner — Windows 磁盘深度清理与无损压缩软件

**CDrive Cleaner** 是一款采用现代极简圆角界面设计的原生单文件 Windows C 盘（及可选多盘）深度清理与无损 LZX 透明压缩工具。

## 核心特性

- **现代极简圆角界面**：无边框大圆角窗体、左上角三色圆点窗口按钮、彩色分段磁盘容量条与丝滑胶囊开关（Toggle Switch）。
- **手动按需扫描（零启动卡顿）**：启动软件毫秒级瞬开，**不在启动时自动全盘扫描**，所有模块由用户手动点击「开始扫描」触发。
- **其他本地磁盘垃圾扫描（可选项）**：自动识别本机除 C 盘外的其他本地固定硬盘（如 `D:`、`E:` 等），默认全部关闭；开启顶部「扫描其他盘垃圾」胶囊开关或进入左侧「其他磁盘垃圾 (可选)」专页后，可按需扫描清理其他盘的回收站、临时目录、游戏/开发日志缓存、迁移到其他盘的微信/QQ/企业微信纯缓存，以及软件崩溃转储包（`*.dmp` / `*.tmp` / `CrashDumps`）。
- **100% 零运行时残留**：基于 Windows 10/11 原生内置 `.NET Framework 4.8` 编译为百余 KB 的纯单文件 **`CDriveCleaner.exe`**，无需附带任何 `.dll`。直接加载进内存运行，**0 `%TEMP%` 自解压文件、0 `EBWebView` 缓存目录、0 注册表垃圾、0 磁盘日志残留**。
- **五大通讯与办公软件专项清理**：支持 **微信（4.0 `xwechat` / 经典 3.x）**、**QQ（新版 NTQQ / 经典版）**、**企业微信（`WXWork`）**、**华为 WeLink**、**飞书（`LarkShell` / `Feishu`）**，100% 保护聊天记录数据库与接收的文件。
- **完整集成 Dism++ 清理类目**：涵盖 Dism++『缓存文件』8 大类目、『过期文件』（被取代的 `WinSxS` 组件 / 冗余旧驱动 / `$HardLinkBackup` 备份残留 / 旧系统残留），并将 Dism++『系统相关』（Windows 报告、事件、更新记录、损坏的 Appx、系统还原点、重启 Explorer 深度清缩略图、显卡着色器缓存、**安全同权限硬链接去重合并**）全部设为默认关闭的独立可选项。
- **无损增量 LZX 透明压缩**：对大型静态程序目录与插件运行时执行增量 LZX 压缩，已压缩文件自动跳过。

## 下载与运行

直接前往 [**GitHub Releases**](https://github.com/cnsunsz/CDriveCleaner/releases) 下载单文件 **`CDriveCleaner.exe`**，双击即可运行（零安装、零残留）。

> 仓库内同时保留命令行脚本版 `Clean-CDrive.ps1` 与 `一键清理C盘.bat`，供无界面环境或计划任务调用。

## 云端编译说明

本项目通过 [`.github/workflows/build.yml`](.github/workflows/build.yml) 使用 **GitHub Actions (`windows-latest`)** 自动完成云端编译、无头零残留自检（`--verify-headless`）与 Release 发布；本地亦可直接运行 `dotnet build src/CDriveCleaner.csproj -c Release` 构建。
