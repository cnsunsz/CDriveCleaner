<#
.SYNOPSIS
    Windows C 盘综合深度清理与无损 LZX 透明压缩工具

.DESCRIPTION
    集成日常与 Dism++ 缓存文件清理、五大通讯办公软件（微信 / QQ / 企业微信 / WeLink / 飞书）专项缓存清理、
    Dism++ 过期文件（被取代的 WinSxS 组件 / 旧版冗余驱动 / 旧系统与 Dism++ 残留）清理、
    Dism++ 系统相关可选项（Windows 报告 / Windows 事件 / 更新安装记录 / 损坏的 Appx / 系统还原点 / 重启 Explorer 清缩略图），
    以及大型静态程序目录的增量 LZX 透明压缩。严格保护聊天记录数据库与个人业务文件。

.PARAMETER Mode
    运行模式：
    - Interactive : 交互式菜单模式（默认）
    - Quick       : 日常快速清理（常规与 Dism++ 缓存文件 + 五大通讯办公软件缓存）
    - IM          : 仅清理五大通讯办公软件缓存（微信 / QQ / 企业微信 / WeLink / 飞书）
    - Expired     : 仅清理过期文件（旧版冗余驱动、Dism++ 与旧系统残留、DISM WinSxS 被取代组件）
    - SysRelated  : 清理「系统相关」可选项（配合 -SysOptions 指定具体子项，默认不盲目全清）
    - Compress    : 大型程序目录增量 LZX 透明压缩
    - Full        : 一键全套标准优化（Quick + IM + Expired + Compress；若附加 -SysOptions 则一并执行指定系统相关项）
    - Shader      : 清理 AMD / DirectX 显卡着色器缓存
    - DryRun      : 仅扫描预估所有模块（含可选项）可清理空间，不实际删除或修改文件

.PARAMETER SysOptions
    当运行「系统相关」可选项时指定要执行的项目（可多选，逗号分隔）：
    - WER           : Windows 报告（错误报告 WER、应用崩溃 CrashDumps、蓝屏 Minidump / MEMORY.DMP）
    - Events        : Windows 事件（事件查看器日志 winevt\Logs 及 CBS/DISM/SetupAPI 历史日志）
    - WUHistory     : Windows 更新安装记录（SoftwareDistribution\DataStore 更新历史记录库）
    - BrokenAppx    : 损坏的 Appx（WindowsApps\Deleted* 残留及 UWP 应用 TempState 暂存区）
    - RestorePoints : 系统还原点（C 盘 VSS 卷影副本与系统还原点）
    - ExplorerThumb : 重启 Explorer 以彻底清理被锁定的缩略图缓存
    - All           : 执行以上全部「系统相关」可选项
#>

[CmdletBinding()]
param(
    [ValidateSet("Interactive", "Quick", "IM", "Expired", "SysRelated", "Compress", "Full", "Shader", "DryRun")]
    [string]$Mode = "Interactive",

    [string[]]$SysOptions = @()
)

$ErrorActionPreference = 'SilentlyContinue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

<#
.SYNOPSIS
    检查当前会话是否具备管理员权限
#>
function Test-IsAdmin {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

<#
.SYNOPSIS
    获取 C 盘当前已用与可用空间（GB）
#>
function Get-CDriveStatus {
    $disk = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='C:'"
    return [PSCustomObject]@{
        TotalGB = [math]::Round($disk.Size / 1GB, 2)
        UsedGB  = [math]::Round(($disk.Size - $disk.FreeSpace) / 1GB, 2)
        FreeGB  = [math]::Round($disk.FreeSpace / 1GB, 2)
    }
}

<#
.SYNOPSIS
    高速统计指定路径的文件总字节数（自动跳过符号链接与目录联接点）
#>
function Get-PathSizeBytes {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return 0L }
    $item = Get-Item -LiteralPath $Path -Force -ErrorAction SilentlyContinue
    if ($null -eq $item) { return 0L }
    if (-not $item.PSIsContainer) { return [long]$item.Length }

    $sum = 0L
    $stack = New-Object System.Collections.Generic.Stack[string]
    $stack.Push($Path)
    while ($stack.Count -gt 0) {
        $curr = $stack.Pop()
        try {
            $di = New-Object System.IO.DirectoryInfo($curr)
            if (($di.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) { continue }
            foreach ($f in $di.EnumerateFiles()) { $sum += $f.Length }
            foreach ($sub in $di.EnumerateDirectories()) {
                if (($sub.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -eq 0) {
                    $stack.Push($sub.FullName)
                }
            }
        } catch {}
    }
    return $sum
}

<#
.SYNOPSIS
    安全清空单个文件夹内的所有子项（正在被进程占用的文件自动跳过，支持预演模式）
#>
function Clear-SafeDirectory {
    param(
        [string]$Path,
        [string]$Label,
        [switch]$WhatIfMode
    )
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    $before = Get-PathSizeBytes -Path $Path
    if ($before -lt 100KB) { return $null }

    if ($WhatIfMode) {
        return [PSCustomObject]@{
            Item    = $Label
            FreedMB = [math]::Round($before / 1MB, 2)
            Status  = "可清理(预演)"
        }
    }

    $skipped = 0
    Get-ChildItem -LiteralPath $Path -Force -ErrorAction SilentlyContinue | ForEach-Object {
        try {
            Remove-Item -LiteralPath $_.FullName -Recurse -Force -ErrorAction Stop
        } catch {
            $skipped++
        }
    }
    $after = Get-PathSizeBytes -Path $Path
    $freed = [math]::Max(0L, $before - $after)
    if ($freed -lt 50KB -and $skipped -gt 0) {
        $status = "跳过(正在占用或无权限)"
    } elseif ($skipped -gt 0) {
        $status = "已清理(部分占用跳过)"
    } else {
        $status = "已清理"
    }

    return [PSCustomObject]@{
        Item    = $Label
        FreedMB = [math]::Round($freed / 1MB, 2)
        Status  = $status
    }
}

<#
.SYNOPSIS
    批量聚合并清空同一类别下的多个缓存目录，自动按盘符拆分展示
#>
function Clear-GroupedDirectories {
    param(
        [string[]]$Paths,
        [string]$Label,
        [switch]$WhatIfMode
    )
    if (-not $Paths -or $Paths.Count -eq 0) { return @() }

    $uniqueMap = @{}
    foreach ($p in $Paths) {
        if ([string]::IsNullOrWhiteSpace($p)) { continue }
        $norm = $p.TrimEnd('\')
        if (-not $uniqueMap.ContainsKey($norm.ToLower()) -and (Test-Path -LiteralPath $norm)) {
            $uniqueMap[$norm.ToLower()] = $norm
        }
    }
    if ($uniqueMap.Count -eq 0) { return @() }

    $driveGroups = @{}
    foreach ($validPath in $uniqueMap.Values) {
        $drive = if ($validPath -match '^([a-zA-Z]:)') { $matches[1].ToUpper() } else { "C:" }
        if (-not $driveGroups.ContainsKey($drive)) {
            $driveGroups[$drive] = New-Object System.Collections.Generic.List[string]
        }
        $driveGroups[$drive].Add($validPath)
    }

    $outList = New-Object System.Collections.Generic.List[object]
    foreach ($drv in ($driveGroups.Keys | Sort-Object)) {
        $dirList = $driveGroups[$drv]
        $displayLabel = if ($drv -eq "C:") { $Label } else { "$Label ($drv 自定义路径)" }

        $before = 0L
        foreach ($d in $dirList) { $before += (Get-PathSizeBytes -Path $d) }
        if ($before -lt 100KB) { continue }

        if ($WhatIfMode) {
            $outList.Add([PSCustomObject]@{
                Item    = $displayLabel
                FreedMB = [math]::Round($before / 1MB, 2)
                Status  = "可清理(预演)"
            })
            continue
        }

        $skipped = 0
        foreach ($d in $dirList) {
            $itemObj = Get-Item -LiteralPath $d -Force -ErrorAction SilentlyContinue
            if ($null -eq $itemObj) { continue }
            if (-not $itemObj.PSIsContainer) {
                try { Remove-Item -LiteralPath $d -Force -ErrorAction Stop } catch { $skipped++ }
                continue
            }
            Get-ChildItem -LiteralPath $d -Force -ErrorAction SilentlyContinue | ForEach-Object {
                try {
                    Remove-Item -LiteralPath $_.FullName -Recurse -Force -ErrorAction Stop
                } catch {
                    $skipped++
                }
            }
        }

        $after = 0L
        foreach ($d in $dirList) { $after += (Get-PathSizeBytes -Path $d) }
        $freed = [math]::Max(0L, $before - $after)
        if ($freed -lt 50KB -and $skipped -gt 0) {
            $status = "跳过(正在占用或无权限)"
        } elseif ($skipped -gt 0) {
            $status = "已清理(部分占用跳过)"
        } else {
            $status = "已清理"
        }

        $outList.Add([PSCustomObject]@{
            Item    = $displayLabel
            FreedMB = [math]::Round($freed / 1MB, 2)
            Status  = $status
        })
    }
    return $outList
}

<#
.SYNOPSIS
    提取 Chromium / Electron / CEF Profile 目录下的标准纯缓存子目录列表（保留登录态与业务存储）
#>
function Get-ChromiumCacheSubDirs {
    param([string[]]$ProfileDirs)
    $cacheSubNames = @(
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
        "Service Worker\CacheStorage",
        "Service Worker\ScriptCache"
    )
    $found = New-Object System.Collections.Generic.List[string]
    foreach ($prof in $ProfileDirs) {
        if (-not (Test-Path -LiteralPath $prof)) { continue }
        foreach ($sub in $cacheSubNames) {
            $candidate = Join-Path $prof $sub
            if (Test-Path -LiteralPath $candidate) {
                $found.Add($candidate)
            }
        }
    }
    return $found.ToArray()
}

<#
.SYNOPSIS
    安全清理单个目录下的通配文件（支持预演模式）
#>
function Clear-SafeFiles {
    param(
        [string]$Directory,
        [string]$Filter,
        [string]$Label,
        [switch]$WhatIfMode
    )
    if (-not (Test-Path -LiteralPath $Directory)) { return $null }
    $files = Get-ChildItem -LiteralPath $Directory -Filter $Filter -File -Force -ErrorAction SilentlyContinue
    if (-not $files) { return $null }

    $before = 0L
    foreach ($f in $files) { $before += $f.Length }
    if ($before -lt 100KB) { return $null }

    if ($WhatIfMode) {
        return [PSCustomObject]@{
            Item    = $Label
            FreedMB = [math]::Round($before / 1MB, 2)
            Status  = "可清理(预演)"
        }
    }

    $skipped = 0
    foreach ($f in $files) {
        try { Remove-Item -LiteralPath $f.FullName -Force -ErrorAction Stop } catch { $skipped++ }
    }
    $after = 0L
    Get-ChildItem -LiteralPath $Directory -Filter $Filter -File -Force -ErrorAction SilentlyContinue | ForEach-Object { $after += $_.Length }
    $freed = [math]::Max(0L, $before - $after)

    return [PSCustomObject]@{
        Item    = $Label
        FreedMB = [math]::Round($freed / 1MB, 2)
        Status  = if ($skipped -eq 0) { "已清理" } else { "已清理(部分占用跳过)" }
    }
}

<#
.SYNOPSIS
    模块 1：常规与 Dism++『缓存文件』清理
    涵盖 Dism++ 缓存文件全类目（Windows 下载缓存、传递优化缓存、Terminal Server Client 缓存、
    PDB 缓存、.NET 程序集缓存、Windows 预读取文件、缩略图缓存、WinINet 网页缓存）以及日常临时与软件缓存。
#>
function Invoke-QuickClean {
    param([switch]$WhatIfMode)
    Write-Host "`n>>> [模块 1] 正在执行常规缓存与 Dism++『缓存文件』类目清理..." -ForegroundColor Cyan
    $results = New-Object System.Collections.Generic.List[object]
    $isAdmin = Test-IsAdmin

    # ---------------------------------------------------------
    # A. Dism++『缓存文件』标准 8 大类目
    # ---------------------------------------------------------
    # A1. Windows 下载缓存 (SoftwareDistribution\Download)
    $wuDownload = "C:\Windows\SoftwareDistribution\Download"
    if (Test-Path -LiteralPath $wuDownload) {
        if ($WhatIfMode -or -not $isAdmin) {
            $r = Clear-SafeDirectory -Path $wuDownload -Label "[Dism++] Windows 下载缓存" -WhatIfMode:$WhatIfMode
            if ($null -ne $r) { $results.Add($r) }
        } else {
            $wuSvc = Get-Service -Name wuauserv -ErrorAction SilentlyContinue
            $wasRunning = ($wuSvc -and $wuSvc.Status -eq 'Running')
            if ($wasRunning) { Stop-Service -Name wuauserv -Force -ErrorAction SilentlyContinue }
            $r = Clear-SafeDirectory -Path $wuDownload -Label "[Dism++] Windows 下载缓存"
            if ($wasRunning) { Start-Service -Name wuauserv -ErrorAction SilentlyContinue }
            if ($null -ne $r) { $results.Add($r) }
        }
    }

    # A2. 传递优化缓存 (Delivery Optimization)
    $doDirs = @(
        "C:\Windows\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache",
        "C:\Windows\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Logs",
        "C:\Windows\SoftwareDistribution\DeliveryOptimization"
    )
    if (-not $WhatIfMode -and $isAdmin -and (Get-Command Delete-DeliveryOptimizationCache -ErrorAction SilentlyContinue)) {
        try { Delete-DeliveryOptimizationCache -Force -ErrorAction SilentlyContinue | Out-Null } catch {}
    }
    foreach ($r in (Clear-GroupedDirectories -Paths $doDirs -Label "[Dism++] 传递优化缓存 (Delivery Optimization)" -WhatIfMode:$WhatIfMode)) { $results.Add($r) }

    # A3. Terminal Server Client 缓存 (远程桌面 RDP 位图缓存)
    $rdpRes = Clear-SafeDirectory -Path "$env:LOCALAPPDATA\Microsoft\Terminal Server Client\Cache" -Label "[Dism++] Terminal Server Client 远程桌面缓存" -WhatIfMode:$WhatIfMode
    if ($null -ne $rdpRes) { $results.Add($rdpRes) }

    # A4. PDB 调试符号缓存文件
    $pdbDirs = @(
        "C:\Symbols",
        "C:\Windows\Symbols",
        "$env:LOCALAPPDATA\Symbols",
        "$env:LOCALAPPDATA\Temp\SymbolCache"
    )
    foreach ($r in (Clear-GroupedDirectories -Paths $pdbDirs -Label "[Dism++] PDB 调试符号缓存文件" -WhatIfMode:$WhatIfMode)) { $results.Add($r) }

    # A5. .NET 程序集临时与编译缓存
    $dotnetDirs = New-Object System.Collections.Generic.List[string]
    $dotnetDirs.Add("C:\Windows\assembly\temp")
    $dotnetDirs.Add("C:\Windows\assembly\tmp")
    Get-ChildItem -Path "C:\Windows\assembly\NativeImages_*" -Directory -Force -ErrorAction SilentlyContinue | ForEach-Object {
        $dotnetDirs.Add((Join-Path $_.FullName "Temp"))
    }
    Get-ChildItem -Path "C:\Windows\Microsoft.NET\Framework*" -Directory -Force -ErrorAction SilentlyContinue | ForEach-Object {
        Get-ChildItem -LiteralPath $_.FullName -Directory -Force -ErrorAction SilentlyContinue | ForEach-Object {
            $dotnetDirs.Add((Join-Path $_.FullName "Temporary ASP.NET Files"))
        }
    }
    Get-ChildItem -Path "$env:LOCALAPPDATA\Microsoft\CLR_*" -Directory -Force -ErrorAction SilentlyContinue | ForEach-Object {
        $dotnetDirs.Add((Join-Path $_.FullName "UsageLogs"))
    }
    foreach ($r in (Clear-GroupedDirectories -Paths $dotnetDirs.ToArray() -Label "[Dism++] .NET 程序集临时缓存" -WhatIfMode:$WhatIfMode)) { $results.Add($r) }

    # A6. Windows 预读取文件 (Prefetch)
    $pfRes = Clear-SafeDirectory -Path "C:\Windows\Prefetch" -Label "[Dism++] Windows 预读取文件 (Prefetch)" -WhatIfMode:$WhatIfMode
    if ($null -ne $pfRes) { $results.Add($pfRes) }

    # A7. 缩略图缓存 (默认不强杀 explorer，清理未锁定项；如需重启 explorer 彻底清空可在「系统相关」可选项勾选)
    $thumbRes = Clear-SafeFiles -Directory "$env:LOCALAPPDATA\Microsoft\Windows\Explorer" -Filter "thumbcache_*.db" -Label "[Dism++] 资源管理器缩略图缓存 (免重启模式)" -WhatIfMode:$WhatIfMode
    if ($null -ne $thumbRes) { $results.Add($thumbRes) }

    # A8. WinINet 网页缓存
    $winInetDirs = @(
        "$env:LOCALAPPDATA\Microsoft\Windows\INetCache",
        "$env:LOCALAPPDATA\Microsoft\Windows\IECompatCache",
        "$env:LOCALAPPDATA\Microsoft\Windows\IECompatUaCache",
        "C:\Windows\System32\config\systemprofile\AppData\Local\Microsoft\Windows\INetCache",
        "C:\Windows\SysWOW64\config\systemprofile\AppData\Local\Microsoft\Windows\INetCache"
    )
    foreach ($r in (Clear-GroupedDirectories -Paths $winInetDirs -Label "[Dism++] WinINet 网页缓存" -WhatIfMode:$WhatIfMode)) { $results.Add($r) }

    # ---------------------------------------------------------
    # B. 系统临时文件、开发包缓存与常用桌面软件缓存
    # ---------------------------------------------------------
    $targets = @(
        @{ Label = "用户临时文件 (Local\Temp)"; Path = "$env:LOCALAPPDATA\Temp" },
        @{ Label = "Windows 临时文件 (Windows\Temp)"; Path = "C:\Windows\Temp" },
        @{ Label = "Python uv 缓存"; Path = "$env:LOCALAPPDATA\uv\cache" },
        @{ Label = "Python pip 缓存"; Path = "$env:LOCALAPPDATA\pip\Cache" },
        @{ Label = "Node npm 缓存 (Local)"; Path = "$env:LOCALAPPDATA\npm-cache" },
        @{ Label = "Node npm 缓存 (Roaming)"; Path = "$env:APPDATA\npm-cache" },
        @{ Label = "Go 编译缓存 (go-build)"; Path = "$env:LOCALAPPDATA\go-build" },
        @{ Label = "GoogleUpdater 组件缓存"; Path = "$env:LOCALAPPDATA\Google\GoogleUpdater\crx_cache" },
        @{ Label = "PikPak 播放器视频缓存"; Path = "$env:APPDATA\PikPak\Profiles\player-cache" },
        @{ Label = "PikPak 网页缓存"; Path = "$env:APPDATA\PikPak\Cache" },
        @{ Label = "新版 Outlook 网页缓存"; Path = "$env:LOCALAPPDATA\Microsoft\Olk\EBWebView\Default\Cache" },
        @{ Label = "新版 Outlook 代码缓存"; Path = "$env:LOCALAPPDATA\Microsoft\Olk\EBWebView\Default\Code Cache" },
        @{ Label = "新版 Outlook 日志"; Path = "$env:LOCALAPPDATA\Microsoft\Olk\logs" },
        @{ Label = "123云盘 Cache"; Path = "$env:APPDATA\123pan\Cache" },
        @{ Label = "123云盘 Code Cache"; Path = "$env:APPDATA\123pan\Code Cache" },
        @{ Label = "Steam 商店网页缓存"; Path = "$env:LOCALAPPDATA\Steam\htmlcache" },
        @{ Label = "夸克网盘网页缓存"; Path = "$env:LOCALAPPDATA\QuarkCloudDrive\User Data\Default\Cache" },
        @{ Label = "夸克网盘着色器缓存"; Path = "$env:LOCALAPPDATA\QuarkCloudDrive\User Data\GrShaderCache" },
        @{ Label = "光鸭盘网页缓存"; Path = "$env:APPDATA\Guangyapan\Cache" },
        @{ Label = "Comfy Desktop 缓存"; Path = "$env:APPDATA\Comfy Desktop\Cache" },
        @{ Label = "Grok Bot 代码缓存"; Path = "$env:APPDATA\Grok Bot\Code Cache" },
        @{ Label = "Xiaomi MiMo 代码缓存"; Path = "$env:APPDATA\Xiaomi MiMo\Code Cache" },
        @{ Label = "网易云音乐临时资源缓存"; Path = "$env:LOCALAPPDATA\NetEase\CloudMusic\cacheresource" },
        @{ Label = "迅雷内置网页缓存"; Path = "$env:APPDATA\thunder\Cache" },
        @{ Label = "CC 运行日志"; Path = "$env:APPDATA\CC\Logs" },
        @{ Label = "EA AntiCheat 缓存"; Path = "$env:APPDATA\EA\AC\Cache" },
        @{ Label = "小米 AI 搜索索引缓存"; Path = "C:\ProgramData\MI\AIService\search\cache" }
    )

    foreach ($t in $targets) {
        $r = Clear-SafeDirectory -Path $t.Path -Label $t.Label -WhatIfMode:$WhatIfMode
        if ($null -ne $r) { $results.Add($r) }
    }

    # 自动通配扫描 AppData\Local 下所有 *-updater 软件更新器残留
    Get-ChildItem -LiteralPath $env:LOCALAPPDATA -Directory -Force | Where-Object { $_.Name -like '*-updater' } | ForEach-Object {
        $r = Clear-SafeDirectory -Path $_.FullName -Label "更新器残留 ($($_.Name))" -WhatIfMode:$WhatIfMode
        if ($null -ne $r) { $results.Add($r) }
    }

    # Microsoft Edge 缓存与膨胀的 ExtensionActivityEdge 日志
    $edgeDefault = "$env:LOCALAPPDATA\Microsoft\Edge\User Data\Default"
    if (Test-Path -LiteralPath $edgeDefault) {
        $edgeRunning = Get-Process -Name msedge -ErrorAction SilentlyContinue
        if ($edgeRunning -and -not $WhatIfMode) {
            Write-Host "  [提示] 检测到 Edge 正在运行，已自动跳过 Edge 缓存（关闭 Edge 后重新运行即可清理）。" -ForegroundColor Yellow
        } else {
            $extRes = Clear-SafeFiles -Directory $edgeDefault -Filter "ExtensionActivityEdge*" -Label "Edge 扩展活动膨胀日志" -WhatIfMode:$WhatIfMode
            if ($null -ne $extRes) { $results.Add($extRes) }
            foreach ($ec in @(
                @{ L = "Edge 网页缓存"; P = "$edgeDefault\Cache" },
                @{ L = "Edge 代码缓存"; P = "$edgeDefault\Code Cache" },
                @{ L = "Edge GPU 缓存"; P = "$edgeDefault\GPUCache" },
                @{ L = "Edge 组件缓存"; P = "$env:LOCALAPPDATA\Microsoft\Edge\User Data\component_crx_cache" }
            )) {
                $r = Clear-SafeDirectory -Path $ec.P -Label $ec.L -WhatIfMode:$WhatIfMode
                if ($null -ne $r) { $results.Add($r) }
            }
        }
    }

    if ($results.Count -gt 0) {
        $results | Sort-Object FreedMB -Descending | Format-Table -AutoSize
        $sumMB = ($results | Measure-Object -Property FreedMB -Sum).Sum
        Write-Host ("  常规与 Dism++ 缓存清理小计: {0} MB ({1} GB)" -f [math]::Round($sumMB, 2), [math]::Round($sumMB / 1024, 2)) -ForegroundColor Green
    } else {
        Write-Host "  当前非常干净，无超过 100 KB 的常规缓存需要清理。" -ForegroundColor Green
    }
}

<#
.SYNOPSIS
    模块 2：五大通讯与办公软件专项缓存清理（微信 / QQ / 企业微信 / WeLink / 飞书）
    严格只清理日志、崩溃转储、历史升级包、内置浏览器缓存及临时缓存，绝不触碰聊天记录库与接收的文件。
#>
function Invoke-IMClean {
    param([switch]$WhatIfMode)
    Write-Host "`n>>> [模块 2] 正在执行通讯与办公软件专项缓存清理 (微信 / QQ / 企微 / WeLink / 飞书)..." -ForegroundColor Cyan
    $results = New-Object System.Collections.Generic.List[object]

    # 1. 微信 (兼容微信 4.0 xwechat 与经典版微信 3.x WeChat)
    $wxLogsAndUpdates = @(
        "$env:APPDATA\Tencent\xwechat\log",
        "$env:APPDATA\Tencent\xwechat\crashinfo",
        "$env:APPDATA\Tencent\xwechat\update",
        "$env:APPDATA\Tencent\WeChat\log",
        "$env:APPDATA\Tencent\WeChat\patch",
        "$env:APPDATA\Tencent\WeChat\crashinfo"
    )
    foreach ($r in (Clear-GroupedDirectories -Paths $wxLogsAndUpdates -Label "[微信] 运行日志、崩溃转储与升级残留" -WhatIfMode:$WhatIfMode)) { $results.Add($r) }

    $wxWebDirs = New-Object System.Collections.Generic.List[string]
    $wxWebDirs.Add("$env:APPDATA\Tencent\xwechat\radium\cache")
    $wxWebDirs.Add("$env:APPDATA\Tencent\WeChat\XWeb\Cache")
    if (Test-Path -LiteralPath "$env:APPDATA\Tencent\xwechat\radium\web\profiles") {
        $wxProfiles = Get-ChildItem -LiteralPath "$env:APPDATA\Tencent\xwechat\radium\web\profiles" -Directory -Force | Select-Object -ExpandProperty FullName
        foreach ($c in (Get-ChromiumCacheSubDirs -ProfileDirs $wxProfiles)) { $wxWebDirs.Add($c) }
    }
    if (Test-Path -LiteralPath "$env:APPDATA\Tencent\xwechat\radium\users") {
        Get-ChildItem -LiteralPath "$env:APPDATA\Tencent\xwechat\radium\users" -Directory -Force | ForEach-Object {
            $wxWebDirs.Add((Join-Path $_.FullName "applet\packages"))
            $wxWebDirs.Add((Join-Path $_.FullName "applet\codecache"))
        }
    }
    foreach ($r in (Clear-GroupedDirectories -Paths $wxWebDirs.ToArray() -Label "[微信] 内置网页与小程序包缓存" -WhatIfMode:$WhatIfMode)) { $results.Add($r) }

    $wxDataRoots = New-Object System.Collections.Generic.List[string]
    $wxDataRoots.Add("$env:USERPROFILE\Documents\xwechat_files")
    $wxDataRoots.Add("$env:USERPROFILE\Documents\WeChat Files")
    if (Test-Path -LiteralPath "$env:APPDATA\Tencent\xwechat\config") {
        Get-ChildItem -LiteralPath "$env:APPDATA\Tencent\xwechat\config" -Filter "*.ini" -File -Force | ForEach-Object {
            $cfgText = (Get-Content -LiteralPath $_.FullName -Raw -ErrorAction SilentlyContinue)
            if ($cfgText) {
                $trimmed = $cfgText.Trim()
                if (Test-Path -LiteralPath $trimmed) {
                    $wxDataRoots.Add($trimmed)
                    $subXw = Join-Path $trimmed "xwechat_files"
                    if (Test-Path -LiteralPath $subXw) { $wxDataRoots.Add($subXw) }
                }
            }
        }
    }
    if (Test-Path "HKCU:\Software\Tencent\WeChat") {
        $regSave = (Get-ItemProperty "HKCU:\Software\Tencent\WeChat" -Name "FileSavePath" -ErrorAction SilentlyContinue).FileSavePath
        if ($regSave -and $regSave -ne "MyDocument:" -and (Test-Path -LiteralPath $regSave)) {
            $wxDataRoots.Add($regSave)
            $subWf = Join-Path $regSave "WeChat Files"
            if (Test-Path -LiteralPath $subWf) { $wxDataRoots.Add($subWf) }
        }
    }

    $wxAccountCaches = New-Object System.Collections.Generic.List[string]
    foreach ($root in ($wxDataRoots | Select-Object -Unique)) {
        if (-not (Test-Path -LiteralPath $root)) { continue }
        Get-ChildItem -LiteralPath $root -Directory -Force | Where-Object { $_.Name -notin @("All Users", "all_users", "Applet", "WMPF", "Backup") } | ForEach-Object {
            $wxAccountCaches.Add((Join-Path $_.FullName "cache"))
            $wxAccountCaches.Add((Join-Path $_.FullName "temp"))
            $wxAccountCaches.Add((Join-Path $_.FullName "apm_record"))
            $wxAccountCaches.Add((Join-Path $_.FullName "FileStorage\Cache"))
            $wxAccountCaches.Add((Join-Path $_.FullName "FileStorage\Temp"))
            $wxAccountCaches.Add((Join-Path $_.FullName "FileStorage\Sns\Cache"))
            $wxAccountCaches.Add((Join-Path $_.FullName "FileStorage\CustomEmotion\Temp"))
        }
    }
    foreach ($r in (Clear-GroupedDirectories -Paths $wxAccountCaches.ToArray() -Label "[微信] 账号临时与解码缓存" -WhatIfMode:$WhatIfMode)) { $results.Add($r) }

    # 2. QQ (兼容新版 NTQQ 与经典版 QQ)
    $qqAppCaches = New-Object System.Collections.Generic.List[string]
    foreach ($c in (Get-ChromiumCacheSubDirs -ProfileDirs @("$env:APPDATA\QQ"))) { $qqAppCaches.Add($c) }
    $qqAppCaches.Add("$env:APPDATA\QQ\log")
    $qqAppCaches.Add("$env:APPDATA\QQ\Crashpad\reports")
    $qqAppCaches.Add("$env:APPDATA\Tencent\QQ\STemp")
    $qqAppCaches.Add("$env:APPDATA\Tencent\QQ\Temp")
    $qqAppCaches.Add("$env:APPDATA\Tencent\QQ\webkit_cache")
    if (Test-Path -LiteralPath "$env:APPDATA\QQ\Partitions") {
        $qqParts = Get-ChildItem -LiteralPath "$env:APPDATA\QQ\Partitions" -Directory -Force | Select-Object -ExpandProperty FullName
        foreach ($c in (Get-ChromiumCacheSubDirs -ProfileDirs $qqParts)) { $qqAppCaches.Add($c) }
    }
    foreach ($r in (Clear-GroupedDirectories -Paths $qqAppCaches.ToArray() -Label "[QQ] 内置网页、分区缓存与日志" -WhatIfMode:$WhatIfMode)) { $results.Add($r) }

    $qqDataRoots = New-Object System.Collections.Generic.List[string]
    $qqDataRoots.Add("$env:USERPROFILE\Documents\Tencent Files")
    $qqIni = "$env:PUBLIC\Documents\Tencent\QQ\UserDataInfo.ini"
    if (Test-Path -LiteralPath $qqIni) {
        foreach ($line in (Get-Content -LiteralPath $qqIni -ErrorAction SilentlyContinue)) {
            if ($line -match '^UserDataSavePath=(.+)$') {
                $customQQ = $matches[1].Trim()
                if (Test-Path -LiteralPath $customQQ) {
                    $qqDataRoots.Add($customQQ)
                    $subTf = Join-Path $customQQ "Tencent Files"
                    if (Test-Path -LiteralPath $subTf) { $qqDataRoots.Add($subTf) }
                }
            }
        }
    }
    $qqUserCaches = New-Object System.Collections.Generic.List[string]
    foreach ($root in ($qqDataRoots | Select-Object -Unique)) {
        if (-not (Test-Path -LiteralPath $root)) { continue }
        Get-ChildItem -LiteralPath $root -Directory -Force | Where-Object { $_.Name -match '^\d+$' } | ForEach-Object {
            $qqUserCaches.Add((Join-Path $_.FullName "nt_qq\nt_temp"))
            $qqUserCaches.Add((Join-Path $_.FullName "nt_qq\nt_data\Log"))
            $qqUserCaches.Add((Join-Path $_.FullName "Image\Cache"))
            $qqUserCaches.Add((Join-Path $_.FullName "Video\Cache"))
            $qqUserCaches.Add((Join-Path $_.FullName "Audio\Cache"))
            $qqUserCaches.Add((Join-Path $_.FullName "AppWebCache"))
        }
    }
    foreach ($r in (Clear-GroupedDirectories -Paths $qqUserCaches.ToArray() -Label "[QQ] 账号临时文件与运行日志" -WhatIfMode:$WhatIfMode)) { $results.Add($r) }

    # 3. 企业微信 (WXWork)
    $wxWorkUpgrades = @(
        "$env:APPDATA\Tencent\WXWork\upgrade",
        "$env:APPDATA\Tencent\WXWork\patch"
    )
    foreach ($r in (Clear-GroupedDirectories -Paths $wxWorkUpgrades -Label "[企业微信] 历史升级包与补丁残留" -WhatIfMode:$WhatIfMode)) { $results.Add($r) }

    $wxWorkLogsCef = New-Object System.Collections.Generic.List[string]
    $wxWorkLogsCef.Add("$env:APPDATA\Tencent\WXWork\Log")
    $wxWorkLogsCef.Add("$env:APPDATA\Tencent\WXWork\radium\cache")
    foreach ($c in (Get-ChromiumCacheSubDirs -ProfileDirs @("$env:APPDATA\Tencent\WXWork\cef", "$env:APPDATA\Tencent\WXWork\compatible_cef"))) {
        $wxWorkLogsCef.Add($c)
    }
    foreach ($r in (Clear-GroupedDirectories -Paths $wxWorkLogsCef.ToArray() -Label "[企业微信] 运行日志与 CEF 内核缓存" -WhatIfMode:$WhatIfMode)) { $results.Add($r) }

    $wxWorkDataRoots = New-Object System.Collections.Generic.List[string]
    $wxWorkDataRoots.Add("$env:USERPROFILE\Documents\WXWork")
    if (Test-Path "HKCU:\Software\Tencent\WXWork") {
        $regWxw = (Get-ItemProperty "HKCU:\Software\Tencent\WXWork" -Name "DataLocationPath" -ErrorAction SilentlyContinue).DataLocationPath
        if ($regWxw -and (Test-Path -LiteralPath $regWxw)) { $wxWorkDataRoots.Add($regWxw) }
    }
    $wxWorkDataCaches = New-Object System.Collections.Generic.List[string]
    foreach ($root in ($wxWorkDataRoots | Select-Object -Unique)) {
        if (-not (Test-Path -LiteralPath $root)) { continue }
        foreach ($c in (Get-ChromiumCacheSubDirs -ProfileDirs @($root, (Join-Path $root "Default")))) {
            $wxWorkDataCaches.Add($c)
        }
        if (Test-Path -LiteralPath (Join-Path $root "Profiles")) {
            $pDirs = Get-ChildItem -LiteralPath (Join-Path $root "Profiles") -Directory -Force | Select-Object -ExpandProperty FullName
            foreach ($c in (Get-ChromiumCacheSubDirs -ProfileDirs $pDirs)) { $wxWorkDataCaches.Add($c) }
        }
        Get-ChildItem -LiteralPath $root -Directory -Force | Where-Object { $_.Name -match '^\d{10,}$' } | ForEach-Object {
            $wxWorkDataCaches.Add((Join-Path $_.FullName "Cache"))
            $wxWorkDataCaches.Add((Join-Path $_.FullName "WXWorkCefCache"))
            $wxWorkDataCaches.Add((Join-Path $_.FullName "Temp"))
        }
    }
    foreach ($r in (Clear-GroupedDirectories -Paths $wxWorkDataCaches.ToArray() -Label "[企业微信] 账号缓存与网页渲染缓存" -WhatIfMode:$WhatIfMode)) { $results.Add($r) }

    # 4. 华为 WeLink
    $welinkLogsUpdates = @(
        "$env:APPDATA\WeLink\log",
        "$env:APPDATA\WeLink\update"
    )
    foreach ($r in (Clear-GroupedDirectories -Paths $welinkLogsUpdates -Label "[WeLink] 运行日志与历史更新包" -WhatIfMode:$WhatIfMode)) { $results.Add($r) }

    $welinkCaches = New-Object System.Collections.Generic.List[string]
    foreach ($c in (Get-ChromiumCacheSubDirs -ProfileDirs @("$env:APPDATA\WeLink", "$env:LOCALAPPDATA\WeLink"))) {
        $welinkCaches.Add($c)
    }
    $welinkCaches.Add("$env:APPDATA\WeLink\appdata\h5\temp")
    $welinkCaches.Add("$env:APPDATA\WeLink\Crashpad\reports")
    if (Test-Path -LiteralPath "$env:APPDATA\WeLink\Partitions") {
        $wlParts = Get-ChildItem -LiteralPath "$env:APPDATA\WeLink\Partitions" -Directory -Force | Select-Object -ExpandProperty FullName
        foreach ($c in (Get-ChromiumCacheSubDirs -ProfileDirs $wlParts)) { $welinkCaches.Add($c) }
    }
    foreach ($r in (Clear-GroupedDirectories -Paths $welinkCaches.ToArray() -Label "[WeLink] 内置网页与 H5 临时缓存" -WhatIfMode:$WhatIfMode)) { $results.Add($r) }

    # 5. 飞书 (LarkShell / Feishu)
    $feishuWebCaches = New-Object System.Collections.Generic.List[string]
    foreach ($base in @("$env:APPDATA\LarkShell", "$env:LOCALAPPDATA\LarkShell", "$env:APPDATA\Feishu", "$env:LOCALAPPDATA\Feishu")) {
        if (-not (Test-Path -LiteralPath $base)) { continue }
        foreach ($c in (Get-ChromiumCacheSubDirs -ProfileDirs @($base, (Join-Path $base "Default"), (Join-Path $base "IronDefault")))) {
            $feishuWebCaches.Add($c)
        }
        $feishuWebCaches.Add((Join-Path $base "component_crx_cache"))

        $ahaUsers = Join-Path $base "aha\users"
        if (Test-Path -LiteralPath $ahaUsers) {
            Get-ChildItem -LiteralPath $ahaUsers -Directory -Force | ForEach-Object {
                $profDirs = Get-ChildItem -LiteralPath $_.FullName -Directory -Force | Where-Object { $_.Name -like 'profile_*' } | Select-Object -ExpandProperty FullName
                foreach ($c in (Get-ChromiumCacheSubDirs -ProfileDirs $profDirs)) { $feishuWebCaches.Add($c) }

                $partV2 = Join-Path $_.FullName "PartitionsV2"
                if (Test-Path -LiteralPath $partV2) {
                    $p2Dirs = Get-ChildItem -LiteralPath $partV2 -Directory -Force | Select-Object -ExpandProperty FullName
                    foreach ($c in (Get-ChromiumCacheSubDirs -ProfileDirs $p2Dirs)) { $feishuWebCaches.Add($c) }
                }
            }
        }
    }
    foreach ($r in (Clear-GroupedDirectories -Paths $feishuWebCaches.ToArray() -Label "[飞书] 内置网页与多维表格离线缓存" -WhatIfMode:$WhatIfMode)) { $results.Add($r) }

    $feishuLogsDownloads = @(
        "$env:APPDATA\LarkShell\sdk_storage\log",
        "$env:APPDATA\LarkShell\logs",
        "$env:APPDATA\LarkShell\Crashpad\reports",
        "$env:APPDATA\LarkShell\sandbox_runtime\downloads",
        "$env:APPDATA\LarkShell\sandbox_runtime\.cache",
        "$env:APPDATA\LarkShell\dynamic_resource_download",
        "$env:LOCALAPPDATA\Feishu\logs",
        "$env:LOCALAPPDATA\LarkShell\logs"
    )
    foreach ($r in (Clear-GroupedDirectories -Paths $feishuLogsDownloads -Label "[飞书] 运行日志与沙箱下载缓存" -WhatIfMode:$WhatIfMode)) { $results.Add($r) }

    if ($results.Count -gt 0) {
        $results | Sort-Object FreedMB -Descending | Format-Table -AutoSize
        $sumMB = ($results | Measure-Object -Property FreedMB -Sum).Sum
        Write-Host ("  通讯办公软件清理小计: {0} MB ({1} GB)" -f [math]::Round($sumMB, 2), [math]::Round($sumMB / 1024, 2)) -ForegroundColor Green
    } else {
        Write-Host "  五大通讯办公软件当前非常干净，无超过 100 KB 的缓存需要清理。" -ForegroundColor Green
    }
}

<#
.SYNOPSIS
    模块 3：Dism++『过期文件』与冗余旧驱动深度清理
    包含：以前的 Dism++ 组件残留、旧版 Windows 升级临时目录、DriverStore 中已被新版取代的旧驱动包、被取代的 WinSxS 组件。
#>
function Invoke-ExpiredClean {
    param([switch]$WhatIfMode)
    Write-Host "`n>>> [模块 3] 正在执行 Dism++『过期文件』与系统冗余组件清理..." -ForegroundColor Cyan

    # 1. 以前的 Dism++ 组件缓存与旧版系统升级残留目录
    $oldSysDirs = New-Object System.Collections.Generic.List[string]
    foreach ($p in @(
        "C:\Windows.old",
        "C:\`$Windows.~BT",
        "C:\`$Windows.~WS",
        "C:\`$SysReset",
        "C:\Windows\Panther\NewOS",
        "C:\Windows\WinSxS\Temp\PendingDeletes"
    )) { $oldSysDirs.Add($p) }

    Get-ChildItem -Path "$env:LOCALAPPDATA\Temp\Dism++*" -Force -ErrorAction SilentlyContinue | ForEach-Object { $oldSysDirs.Add($_.FullName) }
    foreach ($drv in @("C:\", "D:\")) {
        Get-ChildItem -LiteralPath $drv -Filter "*Dism++*" -Directory -Depth 1 -ErrorAction SilentlyContinue | ForEach-Object {
            $oldSysDirs.Add((Join-Path $_.FullName "Config\Temp"))
            $oldSysDirs.Add((Join-Path $_.FullName "Logs"))
        }
    }
    $expRes = Clear-GroupedDirectories -Paths $oldSysDirs.ToArray() -Label "[Dism++ 过期文件] 以前的 Dism++ 组件与旧系统升级残留" -WhatIfMode:$WhatIfMode
    if ($expRes.Count -gt 0) {
        $expRes | Format-Table -AutoSize
    }

    if (-not (Test-IsAdmin)) {
        Write-Host "  [跳过] 冗余驱动包卸载与被取代的 WinSxS 组件清理需要管理员权限（请通过『一键清理C盘.bat』运行）。" -ForegroundColor Yellow
        return
    }

    # 2. 自动排查并移除 DriverStore 中已被新版取代且未绑定硬件的旧版驱动包
    Write-Host "  -> 正在扫描 DriverStore 中已被新版取代的旧版冗余驱动..." -ForegroundColor Gray
    $activeInfs = @{}
    Get-CimInstance Win32_PnPSignedDriver | Where-Object { $_.InfName -like 'oem*.inf' } | ForEach-Object {
        $activeInfs[$_.InfName.ToLower()] = $true
    }

    $allDrivers = Get-WindowsDriver -Online
    $activeOrigNames = @{}
    foreach ($d in $allDrivers) {
        $inf = ($d.Driver).ToLower()
        $origName = (Split-Path -Leaf $d.OriginalFileName).ToLower()
        if ($activeInfs[$inf]) {
            $activeOrigNames[$origName] = $true
        }
    }

    $redundantDrivers = foreach ($d in $allDrivers) {
        $inf = ($d.Driver).ToLower()
        $origName = (Split-Path -Leaf $d.OriginalFileName).ToLower()
        if (-not $activeInfs[$inf] -and $activeOrigNames[$origName]) {
            $repoDir = Split-Path -Parent $d.OriginalFileName
            $mb = [math]::Round((Get-PathSizeBytes -Path $repoDir) / 1MB, 2)
            [PSCustomObject]@{
                Inf         = $inf
                OriginalInf = $origName
                Provider    = $d.ProviderName
                Version     = $d.Version
                Date        = if ($d.Date) { $d.Date.ToString('yyyy-MM-dd') } else { "" }
                SizeMB      = $mb
            }
        }
    }

    if ($redundantDrivers) {
        $redundantDrivers | Sort-Object SizeMB -Descending | Format-Table -AutoSize
        if (-not $WhatIfMode) {
            foreach ($rd in $redundantDrivers) {
                $null = & pnputil.exe /delete-driver $rd.Inf /uninstall 2>&1
                if ($LASTEXITCODE -eq 0) {
                    Write-Host "  [已删除旧驱动] $($rd.Inf) ($($rd.OriginalInf) v$($rd.Version))" -ForegroundColor Green
                }
            }
        }
    } else {
        Write-Host "  未发现被取代的冗余旧版驱动包。" -ForegroundColor Green
    }

    if ($WhatIfMode) {
        Write-Host "  [预演] 被取代的 WinSxS 组件将在正式执行时通过 DISM /StartComponentCleanup /ResetBase 清理。" -ForegroundColor Gray
        return
    }

    # 3. 被取代的 WinSxS 组件清理
    Write-Host "  -> 正在清理被取代的 WinSxS 组件 (DISM /StartComponentCleanup /ResetBase，约需 1~3 分钟)..." -ForegroundColor Gray
    & dism.exe /Online /Cleanup-Image /StartComponentCleanup /ResetBase
}

<#
.SYNOPSIS
    查询 C 盘卷影副本（系统还原点）当前占用的字节数（需管理员权限）
#>
function Get-ShadowStorageUsedBytes {
    if (-not (Test-IsAdmin)) { return 0L }
    $vssOut = (& vssadmin.exe list shadowstorage /for=C: 2>&1 | Out-String)
    # 兼容英文与中文系统的 vssadmin 输出格式，例如: Used Shadow Copy Storage space: 1.45 GB (0%)
    if ($vssOut -match '(?:Used Shadow Copy Storage space|已用卷影副本存储空间)[^\d]*([\d\.]+)\s*(Bytes|KB|MB|GB|TB)') {
        $val = [double]$matches[1]
        $unit = $matches[2].ToUpper()
        switch ($unit) {
            "TB"    { return [long]($val * 1TB) }
            "GB"    { return [long]($val * 1GB) }
            "MB"    { return [long]($val * 1MB) }
            "KB"    { return [long]($val * 1KB) }
            default { return [long]$val }
        }
    }
    return (Get-PathSizeBytes -Path "C:\System Volume Information")
}

<#
.SYNOPSIS
    获取 Dism++『系统相关』6 个可选项的实时体积扫描快照（用于交互式菜单展示与预演）
#>
function Get-SysRelatedCatalog {
    # 1. Windows 报告 (WER + CrashDumps + Minidump + MEMORY.DMP + LiveKernelReports)
    $werPaths = @(
        "C:\ProgramData\Microsoft\Windows\WER\ReportArchive",
        "C:\ProgramData\Microsoft\Windows\WER\ReportQueue",
        "C:\ProgramData\Microsoft\Windows\WER\Temp",
        "$env:LOCALAPPDATA\Microsoft\Windows\WER\ReportArchive",
        "$env:LOCALAPPDATA\Microsoft\Windows\WER\ReportQueue",
        "$env:LOCALAPPDATA\Microsoft\Windows\WER\ERC",
        "$env:LOCALAPPDATA\CrashDumps",
        "C:\Windows\Minidump",
        "C:\Windows\LiveKernelReports",
        "C:\Windows\MEMORY.DMP"
    )
    $werBytes = 0L
    foreach ($p in $werPaths) { $werBytes += (Get-PathSizeBytes -Path $p) }

    # 2. Windows 事件 (winevt\Logs + Windows\Logs + Panther/SetupAPI 日志)
    $evtPaths = New-Object System.Collections.Generic.List[string]
    $evtPaths.Add("C:\Windows\System32\winevt\Logs")
    $evtPaths.Add("C:\Windows\Logs")
    Get-ChildItem -Path "C:\Windows\Panther\*.log" -File -Force -ErrorAction SilentlyContinue | ForEach-Object { $evtPaths.Add($_.FullName) }
    Get-ChildItem -Path "C:\Windows\inf\setupapi.*.log" -File -Force -ErrorAction SilentlyContinue | ForEach-Object { $evtPaths.Add($_.FullName) }
    $evtBytes = 0L
    foreach ($p in $evtPaths) { $evtBytes += (Get-PathSizeBytes -Path $p) }

    # 3. Windows 更新安装记录 (SoftwareDistribution\DataStore)
    $wuHistPath = "C:\Windows\SoftwareDistribution\DataStore"
    $wuHistBytes = Get-PathSizeBytes -Path $wuHistPath

    # 4. 损坏的 Appx (WindowsApps\Deleted* + UWP Packages TempState / AC\Temp)
    $appxPaths = New-Object System.Collections.Generic.List[string]
    $appxPaths.Add("C:\Program Files\WindowsApps\Deleted")
    $appxPaths.Add("C:\Program Files\WindowsApps\DeletedAllUserPackages")
    if (Test-Path -LiteralPath "$env:LOCALAPPDATA\Packages") {
        Get-ChildItem -LiteralPath "$env:LOCALAPPDATA\Packages" -Directory -Force -ErrorAction SilentlyContinue | ForEach-Object {
            $appxPaths.Add((Join-Path $_.FullName "TempState"))
            $appxPaths.Add((Join-Path $_.FullName "AC\Temp"))
            $appxPaths.Add((Join-Path $_.FullName "AC\INetCache"))
        }
    }
    $appxBytes = 0L
    foreach ($p in $appxPaths) { $appxBytes += (Get-PathSizeBytes -Path $p) }

    # 5. 系统还原点 (VSS Shadow Copies)
    $vssBytes = Get-ShadowStorageUsedBytes

    # 6. 锁定的缩略图与图标缓存 (需重启 Explorer)
    $thumbFiles = Get-ChildItem -LiteralPath "$env:LOCALAPPDATA\Microsoft\Windows\Explorer" -Include "thumbcache_*.db", "iconcache_*.db" -File -Force -ErrorAction SilentlyContinue
    $thumbBytes = 0L
    foreach ($tf in $thumbFiles) { $thumbBytes += $tf.Length }

    return @(
        [PSCustomObject]@{ Id = "1"; Key = "WER";           Name = "Windows 报告 (错误报告 WER / 应用崩溃与蓝屏转储)"; SizeMB = [math]::Round($werBytes / 1MB, 2);   NeedAdmin = $false; Paths = $werPaths },
        [PSCustomObject]@{ Id = "2"; Key = "Events";        Name = "Windows 事件 (事件查看器日志与 CBS/DISM 历史日志)"; SizeMB = [math]::Round($evtBytes / 1MB, 2);   NeedAdmin = $true;  Paths = $evtPaths.ToArray() },
        [PSCustomObject]@{ Id = "3"; Key = "WUHistory";     Name = "Windows 更新安装记录 (清空更新历史显示列表)";       SizeMB = [math]::Round($wuHistBytes / 1MB, 2); NeedAdmin = $true;  Paths = @($wuHistPath) },
        [PSCustomObject]@{ Id = "4"; Key = "BrokenAppx";    Name = "损坏的 Appx (卸载残留包与 UWP 应用暂存区)";         SizeMB = [math]::Round($appxBytes / 1MB, 2);  NeedAdmin = $false; Paths = $appxPaths.ToArray() },
        [PSCustomObject]@{ Id = "5"; Key = "RestorePoints"; Name = "系统还原点 (清空 C 盘卷影副本与历史还原点)";        SizeMB = [math]::Round($vssBytes / 1MB, 2);   NeedAdmin = $true;  Paths = @() },
        [PSCustomObject]@{ Id = "6"; Key = "ExplorerThumb"; Name = "缩略图与图标缓存深度清理 (自动短暂重启 Explorer)";  SizeMB = [math]::Round($thumbBytes / 1MB, 2); NeedAdmin = $false; Paths = @() }
    )
}

<#
.SYNOPSIS
    模块 4（可选项）：按用户勾选执行 Dism++『系统相关』类目清理
#>
function Invoke-SystemRelatedClean {
    param(
        [string[]]$SelectedKeys = @(),
        [switch]$WhatIfMode
    )
    Write-Host "`n>>> [可选项模块] Dism++『系统相关』类目..." -ForegroundColor Cyan
    $catalog = Get-SysRelatedCatalog
    $isAdmin = Test-IsAdmin

    if ($WhatIfMode) {
        $catalog | Select-Object @{N='编号';E={$_.Id}}, @{N='参数名';E={$_.Key}}, @{N='系统相关可选项';E={$_.Name}}, @{N='预估可清理(MB)';E={$_.SizeMB}}, @{N='需管理员';E={if($_.NeedAdmin){"是"}else{"否"}}} | Format-Table -AutoSize
        return
    }

    if (-not $SelectedKeys -or $SelectedKeys.Count -eq 0) {
        Write-Host "  未选择任何「系统相关」可选项，已跳过。" -ForegroundColor Gray
        return
    }

    # 支持逗号拼接传入及 All 全选展开
    $normKeys = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($k in $SelectedKeys) {
        foreach ($part in ($k -split '[,\s]+')) {
            if (-not [string]::IsNullOrWhiteSpace($part)) { $null = $normKeys.Add($part.Trim()) }
        }
    }
    if ($normKeys.Contains("All") -or $normKeys.Contains("A")) {
        foreach ($item in $catalog) { $null = $normKeys.Add($item.Key) }
    }
    # 同时兼容传入编号 1~6
    foreach ($item in $catalog) {
        if ($normKeys.Contains($item.Id)) { $null = $normKeys.Add($item.Key) }
    }

    $results = New-Object System.Collections.Generic.List[object]

    foreach ($item in $catalog) {
        if (-not $normKeys.Contains($item.Key)) { continue }

        if ($item.NeedAdmin -and -not $isAdmin) {
            $results.Add([PSCustomObject]@{ Item = $item.Name; FreedMB = 0; Status = "跳过(需管理员权限)" })
            continue
        }

        switch ($item.Key) {
            "WER" {
                foreach ($r in (Clear-GroupedDirectories -Paths $item.Paths -Label "[系统相关] Windows 报告与崩溃转储")) { $results.Add($r) }
            }
            "Events" {
                $beforeEvt = 0L
                foreach ($p in $item.Paths) { $beforeEvt += (Get-PathSizeBytes -Path $p) }
                Write-Host "  -> 正在清空 Windows 事件查看器日志通道..." -ForegroundColor Gray
                $channels = & wevtutil.exe el 2>$null
                foreach ($ch in $channels) {
                    if (-not [string]::IsNullOrWhiteSpace($ch)) {
                        & wevtutil.exe cl "$ch" 2>$null | Out-Null
                    }
                }
                $null = Clear-GroupedDirectories -Paths $item.Paths -Label "[系统相关] Windows 事件与历史日志"
                $afterEvt = 0L
                foreach ($p in $item.Paths) { $afterEvt += (Get-PathSizeBytes -Path $p) }
                $freedEvt = [math]::Round(([math]::Max(0L, $beforeEvt - $afterEvt)) / 1MB, 2)
                $results.Add([PSCustomObject]@{ Item = "[系统相关] Windows 事件与历史安装日志"; FreedMB = $freedEvt; Status = "已清理" })
            }
            "WUHistory" {
                $wuSvc = Get-Service -Name wuauserv -ErrorAction SilentlyContinue
                $usoSvc = Get-Service -Name usosvc -ErrorAction SilentlyContinue
                $wuWasRun = ($wuSvc -and $wuSvc.Status -eq 'Running')
                $usoWasRun = ($usoSvc -and $usoSvc.Status -eq 'Running')
                if ($usoWasRun) { Stop-Service -Name usosvc -Force -ErrorAction SilentlyContinue }
                if ($wuWasRun) { Stop-Service -Name wuauserv -Force -ErrorAction SilentlyContinue }
                Start-Sleep -Milliseconds 500
                $r = Clear-SafeDirectory -Path "C:\Windows\SoftwareDistribution\DataStore" -Label "[系统相关] Windows 更新安装历史记录"
                if ($wuWasRun) { Start-Service -Name wuauserv -ErrorAction SilentlyContinue }
                if ($usoWasRun) { Start-Service -Name usosvc -ErrorAction SilentlyContinue }
                if ($null -ne $r) { $results.Add($r) }
            }
            "BrokenAppx" {
                foreach ($r in (Clear-GroupedDirectories -Paths $item.Paths -Label "[系统相关] 损坏的 Appx 与 UWP 暂存区")) { $results.Add($r) }
            }
            "RestorePoints" {
                $beforeVss = Get-ShadowStorageUsedBytes
                & vssadmin.exe delete shadows /for=C: /all /quiet 2>&1 | Out-Null
                $afterVss = Get-ShadowStorageUsedBytes
                $freedVss = [math]::Round(([math]::Max(0L, $beforeVss - $afterVss)) / 1MB, 2)
                $statusVss = if ($beforeVss -eq 0) { "无还原点占用" } else { "已清理" }
                $results.Add([PSCustomObject]@{ Item = "[系统相关] 系统还原点 (VSS 卷影副本)"; FreedMB = $freedVss; Status = $statusVss })
            }
            "ExplorerThumb" {
                $expDir = "$env:LOCALAPPDATA\Microsoft\Windows\Explorer"
                $tFiles = Get-ChildItem -LiteralPath $expDir -Include "thumbcache_*.db", "iconcache_*.db" -File -Force -ErrorAction SilentlyContinue
                $bThumb = 0L
                foreach ($f in $tFiles) { $bThumb += $f.Length }
                Write-Host "  -> 正在短暂重启 explorer.exe 以释放缩略图锁..." -ForegroundColor Gray
                Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue
                Start-Sleep -Seconds 1
                Get-ChildItem -LiteralPath $expDir -Include "thumbcache_*.db", "iconcache_*.db" -File -Force -ErrorAction SilentlyContinue | ForEach-Object {
                    Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue
                }
                if (-not (Get-Process -Name explorer -ErrorAction SilentlyContinue)) {
                    Start-Process explorer.exe
                }
                $aThumb = 0L
                Get-ChildItem -LiteralPath $expDir -Include "thumbcache_*.db", "iconcache_*.db" -File -Force -ErrorAction SilentlyContinue | ForEach-Object { $aThumb += $_.Length }
                $results.Add([PSCustomObject]@{
                    Item    = "[系统相关] 缩略图与图标缓存 (已重启 Explorer)"
                    FreedMB = [math]::Round(([math]::Max(0L, $bThumb - $aThumb)) / 1MB, 2)
                    Status  = "已清理"
                })
            }
        }
    }

    if ($results.Count -gt 0) {
        $results | Format-Table -AutoSize
    } else {
        Write-Host "  所选「系统相关」项目当前无需清理（占用低于 100 KB）。" -ForegroundColor Green
    }
}

<#
.SYNOPSIS
    交互式「系统相关」可选项子菜单（实时显示每项可释放体积，支持自由多选勾选）
#>
function Show-SysRelatedSubMenu {
    $selected = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::OrdinalIgnoreCase)

    while ($true) {
        Clear-Host
        Write-Host "============================================================" -ForegroundColor Cyan
        Write-Host "        Dism++『系统相关』清理可选项 (按需自由勾选)         " -ForegroundColor Cyan
        Write-Host "============================================================" -ForegroundColor Cyan
        Write-Host " 正在扫描各项当前体积..." -ForegroundColor DarkGray
        $catalog = Get-SysRelatedCatalog

        foreach ($item in $catalog) {
            $mark = if ($selected.Contains($item.Key)) { "[√]" } else { "[ ]" }
            $adminNote = if ($item.NeedAdmin -and -not (Test-IsAdmin)) { " [需管理员]" } else { "" }
            $color = if ($selected.Contains($item.Key)) { "Green" } else { "White" }
            Write-Host ("  {0} {1} {2}  (约 {3} MB){4}" -f $item.Id, $mark, $item.Name, $item.SizeMB, $adminNote) -ForegroundColor $color
        }

        Write-Host "------------------------------------------------------------"
        Write-Host " 操作说明:" -ForegroundColor Yellow
        Write-Host "  - 输入编号(如 1 或 1,2,4) : 切换对应项目的勾选状态"
        Write-Host "  - 输入 A                  : 全选 / 取消全选"
        Write-Host "  - 输入 R                  : 立即执行已勾选的项目"
        Write-Host "  - 输入 0                  : 返回主菜单"
        Write-Host "============================================================" -ForegroundColor Cyan

        $inp = (Read-Host "请输入操作指令").Trim()
        if ($inp -eq "0") { break }
        elseif ($inp -match '^[aA]$') {
            if ($selected.Count -eq $catalog.Count) {
                $selected.Clear()
            } else {
                foreach ($c in $catalog) { $null = $selected.Add($c.Key) }
            }
        }
        elseif ($inp -match '^[rR]$') {
            if ($selected.Count -eq 0) {
                Write-Host "  请至少勾选 1 个项目后再输入 R 执行！" -ForegroundColor Red
                Start-Sleep -Seconds 1
            } else {
                $keysToRun = @($selected)
                Start-CleanAction { Invoke-SystemRelatedClean -SelectedKeys $keysToRun }
                Read-Host "按回车键返回可选项子菜单" | Out-Null
            }
        }
        else {
            $tokens = $inp -split '[,\s]+'
            foreach ($tk in $tokens) {
                $matched = $catalog | Where-Object { $_.Id -eq $tk -or $_.Key -ieq $tk } | Select-Object -First 1
                if ($matched) {
                    if ($selected.Contains($matched.Key)) {
                        $null = $selected.Remove($matched.Key)
                    } else {
                        $null = $selected.Add($matched.Key)
                    }
                }
            }
        }
    }
}

<#
.SYNOPSIS
    模块 5：大型静态程序目录增量 LZX 透明压缩（已压缩文件会自动跳过，仅压缩软件升级后新增的文件）
#>
function Invoke-LzxCompress {
    Write-Host "`n>>> [模块 5] 正在执行大型程序目录增量 LZX 透明压缩..." -ForegroundColor Cyan
    $isAdmin = Test-IsAdmin

    $userDirs = @(
        "$env:LOCALAPPDATA\Programs",
        "$env:LOCALAPPDATA\Microsoft\WinGet\Packages",
        "$env:LOCALAPPDATA\Python",
        "$env:APPDATA\Xiaomi MiMo",
        "$env:APPDATA\Tencent\xwechat\xplugin",
        "$env:APPDATA\Tencent\WXWork\wwmapp",
        "$env:APPDATA\Tencent\WXWork\wmpf_Applet",
        "$env:APPDATA\Tencent\WXWork\WxWorkDocConvert",
        "$env:APPDATA\LarkShell\sandbox_runtime\bases"
    )

    $adminDirs = @(
        "C:\Windows\System32\DriverStore\FileRepository",
        "C:\Program Files\AMD\ROCm",
        "C:\Program Files\AMD\CNext",
        "C:\Program Files\AMD\CIM",
        "C:\Program Files\Microsoft Office",
        "C:\Program Files (x86)\Microsoft",
        "C:\Program Files\MI",
        "C:\Program Files\Tencent",
        "C:\Program Files (x86)\uSmartView"
    )

    $allTargets = New-Object System.Collections.Generic.List[string]
    foreach ($d in $userDirs) { if (Test-Path -LiteralPath $d) { $allTargets.Add($d) } }
    if ($isAdmin) {
        foreach ($d in $adminDirs) { if (Test-Path -LiteralPath $d) { $allTargets.Add($d) } }
    } else {
        Write-Host "  [提示] 当前非管理员权限，仅对用户目录执行 LZX 压缩（管理员运行可同时增量压缩 Program Files 与驱动仓库）。" -ForegroundColor Yellow
    }

    foreach ($dir in $allTargets) {
        Write-Host "  -> 正在检查并增量压缩: $dir" -ForegroundColor Gray
        $out = & compact.exe /c /s:"$dir" /exe:lzx /i /q 2>&1 | Out-String
        $summary = ($out -split "`r?`n") | Where-Object { $_ -match 'files within|compression ratio' }
        if ($summary) {
            Write-Host ("     " + ($summary -join " | ")) -ForegroundColor DarkGreen
        }
    }
}

<#
.SYNOPSIS
    可选模块：清理 AMD / DirectX 显卡着色器缓存（后续运行 3D 游戏时会自动按需重新编译）
#>
function Invoke-ShaderClean {
    param([switch]$WhatIfMode)
    Write-Host "`n>>> [可选模块] 清理显卡着色器缓存 (AMD / DirectX)..." -ForegroundColor Cyan
    $shaderDirs = @(
        @{ Label = "AMD DirectX 12 着色器缓存 (DxcCache)"; Path = "$env:LOCALAPPDATA\AMD\DxcCache" },
        @{ Label = "AMD DirectX 着色器缓存 (DxCache)"; Path = "$env:LOCALAPPDATA\AMD\DxCache" },
        @{ Label = "AMD OpenGL 着色器缓存 (OglCache)"; Path = "$env:LOCALAPPDATA\AMD\OglCache" },
        @{ Label = "AMD Vulkan 着色器缓存 (VkCache)"; Path = "$env:LOCALAPPDATA\AMD\VkCache" },
        @{ Label = "Windows Direct3D 着色器缓存 (D3DSCache)"; Path = "$env:LOCALAPPDATA\D3DSCache" }
    )
    $res = foreach ($s in $shaderDirs) {
        Clear-SafeDirectory -Path $s.Path -Label $s.Label -WhatIfMode:$WhatIfMode
    }
    if ($res) {
        $res | Format-Table -AutoSize
    } else {
        Write-Host "  当前未发现可清理的显卡着色器缓存。" -ForegroundColor Green
    }
}

<#
.SYNOPSIS
    执行清理包装函数：自动记录并展示执行前后的 C 盘空间变化
#>
function Start-CleanAction {
    param([scriptblock]$Action)
    $before = Get-CDriveStatus
    Write-Host "`n------------------------------------------------------------" -ForegroundColor DarkGray
    Write-Host ("开始前 C 盘状态: 已用 {0} GB / 可用 {1} GB (总容量 {2} GB)" -f $before.UsedGB, $before.FreeGB, $before.TotalGB) -ForegroundColor White

    & $Action

    $after = Get-CDriveStatus
    $diff = [math]::Round($after.FreeGB - $before.FreeGB, 2)
    Write-Host "`n------------------------------------------------------------" -ForegroundColor DarkGray
    Write-Host ("完成后 C 盘状态: 已用 {0} GB / 可用 {1} GB (C 盘本次净释放: {2} GB)" -f $after.UsedGB, $after.FreeGB, $diff) -ForegroundColor Green
    Write-Host "------------------------------------------------------------`n" -ForegroundColor DarkGray
}

# ==================== 主入口逻辑 ====================
if ($Mode -ne "Interactive") {
    switch ($Mode) {
        "Quick"      { Start-CleanAction { Invoke-QuickClean; Invoke-IMClean } }
        "IM"         { Start-CleanAction { Invoke-IMClean } }
        "Expired"    { Start-CleanAction { Invoke-ExpiredClean } }
        "SysRelated" { Start-CleanAction { Invoke-SystemRelatedClean -SelectedKeys $SysOptions } }
        "Compress"   { Start-CleanAction { Invoke-LzxCompress } }
        "Full"       {
            Start-CleanAction {
                Invoke-QuickClean
                Invoke-IMClean
                Invoke-ExpiredClean
                if ($SysOptions -and $SysOptions.Count -gt 0) {
                    Invoke-SystemRelatedClean -SelectedKeys $SysOptions
                }
                Invoke-LzxCompress
            }
        }
        "Shader"     { Start-CleanAction { Invoke-ShaderClean } }
        "DryRun"     {
            $st = Get-CDriveStatus
            Write-Host ("当前 C 盘: 已用 {0} GB / 可用 {1} GB (预演模式，不删除任何文件)" -f $st.UsedGB, $st.FreeGB) -ForegroundColor Cyan
            Invoke-QuickClean -WhatIfMode
            Invoke-IMClean -WhatIfMode
            Invoke-ExpiredClean -WhatIfMode
            Invoke-SystemRelatedClean -WhatIfMode
            Invoke-ShaderClean -WhatIfMode
        }
    }
    exit 0
}

# 交互式主菜单循环
while ($true) {
    $status = Get-CDriveStatus
    $adminTag = if (Test-IsAdmin) { "管理员权限 (已就绪)" } else { "普通权限 (部分系统项受限)" }

    Write-Host "============================================================" -ForegroundColor Cyan
    Write-Host "           Windows C 盘深度清理与无损压缩工具               " -ForegroundColor Cyan
    Write-Host "============================================================" -ForegroundColor Cyan
    Write-Host (" 当前权限 : {0}" -f $adminTag) -ForegroundColor Yellow
    Write-Host (" C 盘空间 : 已用 {0} GB / 可用 {1} GB (总计 {2} GB)" -f $status.UsedGB, $status.FreeGB, $status.TotalGB) -ForegroundColor Green
    Write-Host "------------------------------------------------------------"
    Write-Host " [1] 常规与缓存文件清理 (Dism++ 缓存类目 / 临时文件 / 更新器残留)"
    Write-Host " [2] 通讯办公软件清理   (微信 / QQ / 企业微信 / WeLink / 飞书)"
    Write-Host " [3] 过期文件深度清理   (被取代的 WinSxS / 冗余旧驱动 / 旧系统残留)"
    Write-Host " [4] 系统相关清理 [可选] (Windows报告/事件/更新记录/损坏Appx/还原点)" -ForegroundColor Yellow
    Write-Host " [5] 增量 LZX 无损压缩  (对升级后新增的大型程序/插件执行透明压缩)"
    Write-Host " [6] 一键全套标准优化   (推荐：依次执行 1 + 2 + 3 + 5，可按需附加 4)"
    Write-Host " [7] 预演扫描模式       (只读查看所有模块与可选项体积，不删除文件)"
    Write-Host " [8] 专项清理显卡着色器缓存 (AMD DxcCache / D3DSCache)"
    Write-Host " [9] 清空系统回收站"
    Write-Host " [0] 退出"
    Write-Host "============================================================" -ForegroundColor Cyan

    $choice = Read-Host "请输入选项编号 [0-9]"
    switch ($choice.Trim()) {
        "1" { Start-CleanAction { Invoke-QuickClean }; Read-Host "按回车键返回主菜单" | Out-Null }
        "2" { Start-CleanAction { Invoke-IMClean }; Read-Host "按回车键返回主菜单" | Out-Null }
        "3" { Start-CleanAction { Invoke-ExpiredClean }; Read-Host "按回车键返回主菜单" | Out-Null }
        "4" { Show-SysRelatedSubMenu }
        "5" { Start-CleanAction { Invoke-LzxCompress }; Read-Host "按回车键返回主菜单" | Out-Null }
        "6" {
            $optAns = (Read-Host "是否同时附加「系统相关」可选项？(直接回车跳过 / 输入 A 全选附加 / 输入编号如 1,2,4 按需附加)").Trim()
            Start-CleanAction {
                Invoke-QuickClean
                Invoke-IMClean
                Invoke-ExpiredClean
                if (-not [string]::IsNullOrWhiteSpace($optAns)) {
                    Invoke-SystemRelatedClean -SelectedKeys @($optAns)
                }
                Invoke-LzxCompress
            }
            Read-Host "按回车键返回主菜单" | Out-Null
        }
        "7" {
            Invoke-QuickClean -WhatIfMode
            Invoke-IMClean -WhatIfMode
            Invoke-ExpiredClean -WhatIfMode
            Invoke-SystemRelatedClean -WhatIfMode
            Invoke-ShaderClean -WhatIfMode
            Read-Host "`n预演结束，按回车键返回主菜单" | Out-Null
        }
        "8" {
            $confirm = Read-Host "确认清理显卡着色器缓存吗？首次打开游戏可能会短暂重新编译 (y/N)"
            if ($confirm -match '^[yY]') {
                Start-CleanAction { Invoke-ShaderClean }
            }
            Read-Host "按回车键返回主菜单" | Out-Null
        }
        "9" {
            Start-CleanAction {
                Clear-RecycleBin -DriveLetter C -Force -ErrorAction SilentlyContinue
                Write-Host "  已清空 C 盘回收站。" -ForegroundColor Green
            }
            Read-Host "按回车键返回主菜单" | Out-Null
        }
        "0" { Write-Host "已退出清理工具。" -ForegroundColor Cyan; break }
        default { Write-Host "无效选项，请重新输入。" -ForegroundColor Red }
    }
    Clear-Host
}
