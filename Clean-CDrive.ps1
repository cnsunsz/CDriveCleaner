<#
.SYNOPSIS
    Windows C 盘综合清理与无损 LZX 透明压缩工具

.DESCRIPTION
    集成日常缓存清理、应用升级包残留清理、系统冗余驱动与 WinSxS 组件清理、
    以及大型静态程序目录的增量 LZX 透明压缩。严格保护聊天记录与业务数据。

.PARAMETER Mode
    运行模式：
    - Interactive : 交互式菜单模式（默认）
    - Quick       : 常规快速清理（缓存、临时文件、更新器残留、内置网页缓存）
    - System      : 系统深度清理（旧版冗余驱动、系统更新缓存、DISM WinSxS 清理）
    - Compress    : 大型程序目录增量 LZX 透明压缩
    - Full        : 一键全套执行（Quick + System + Compress）
    - Shader      : 清理 AMD / DirectX 显卡着色器缓存
    - DryRun      : 仅扫描预估可清理空间，不实际删除或修改文件
#>

[CmdletBinding()]
param(
    [ValidateSet("Interactive", "Quick", "System", "Compress", "Full", "Shader", "DryRun")]
    [string]$Mode = "Interactive"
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
    安全清空文件夹内的所有子项（正在被进程占用的文件自动跳过，支持预演模式）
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
    安全清理单个或通配文件（支持预演模式）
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
    模块 1：常规快速清理（临时文件、更新器残留、包管理器缓存、桌面软件缓存与升级包）
#>
function Invoke-QuickClean {
    param([switch]$WhatIfMode)
    Write-Host "`n>>> [模块 1] 正在执行常规缓存与升级残留清理..." -ForegroundColor Cyan
    $results = New-Object System.Collections.Generic.List[object]

    # 1. 系统与用户临时文件
    $targets = @(
        @{ Label = "用户临时文件 (Local\Temp)"; Path = "$env:LOCALAPPDATA\Temp" },
        @{ Label = "Windows 临时文件 (Windows\Temp)"; Path = "C:\Windows\Temp" },
        @{ Label = "Windows INetCache"; Path = "$env:LOCALAPPDATA\Microsoft\Windows\INetCache" },
        @{ Label = "程序崩溃转储 (CrashDumps)"; Path = "$env:LOCALAPPDATA\CrashDumps" },
        @{ Label = "Windows 错误报告 (WER)"; Path = "C:\ProgramData\Microsoft\Windows\WER\ReportArchive" },
        @{ Label = "Windows 错误报告队列 (WER)"; Path = "C:\ProgramData\Microsoft\Windows\WER\ReportQueue" },

        # 2. 开发工具包管理器缓存
        @{ Label = "Python uv 缓存"; Path = "$env:LOCALAPPDATA\uv\cache" },
        @{ Label = "Python pip 缓存"; Path = "$env:LOCALAPPDATA\pip\Cache" },
        @{ Label = "Node npm 缓存 (Local)"; Path = "$env:LOCALAPPDATA\npm-cache" },
        @{ Label = "Node npm 缓存 (Roaming)"; Path = "$env:APPDATA\npm-cache" },
        @{ Label = "Go 编译缓存 (go-build)"; Path = "$env:LOCALAPPDATA\go-build" },
        @{ Label = "GoogleUpdater 组件缓存"; Path = "$env:LOCALAPPDATA\Google\GoogleUpdater\crx_cache" },

        # 3. 办公与桌面软件隐藏升级包/日志/视频与网页缓存（严禁触碰聊天记录）
        @{ Label = "企业微信历史升级包 (WXWork\upgrade)"; Path = "$env:APPDATA\Tencent\WXWork\upgrade" },
        @{ Label = "华为 WeLink 运行日志"; Path = "$env:APPDATA\WeLink\log" },
        @{ Label = "华为 WeLink 历史更新包"; Path = "$env:APPDATA\WeLink\update" },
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

    # 4. 自动通配扫描 AppData\Local 下所有 *-updater 软件更新器残留
    Get-ChildItem -LiteralPath $env:LOCALAPPDATA -Directory -Force | Where-Object { $_.Name -like '*-updater' } | ForEach-Object {
        $r = Clear-SafeDirectory -Path $_.FullName -Label "更新器残留 ($($_.Name))" -WhatIfMode:$WhatIfMode
        if ($null -ne $r) { $results.Add($r) }
    }

    # 5. 资源管理器缩略图缓存
    $thumbRes = Clear-SafeFiles -Directory "$env:LOCALAPPDATA\Microsoft\Windows\Explorer" -Filter "thumbcache_*.db" -Label "资源管理器缩略图缓存" -WhatIfMode:$WhatIfMode
    if ($null -ne $thumbRes) { $results.Add($thumbRes) }

    # 6. Microsoft Edge 缓存与膨胀的 ExtensionActivityEdge 日志（仅在未运行 Edge 时清理，保护当前浏览会话）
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
        Write-Host ("  常规清理小计: {0} MB ({1} GB)" -f [math]::Round($sumMB, 2), [math]::Round($sumMB / 1024, 2)) -ForegroundColor Green
    } else {
        Write-Host "  当前非常干净，无超过 100 KB 的常规缓存需要清理。" -ForegroundColor Green
    }
}

<#
.SYNOPSIS
    模块 2：系统深度清理（自动识别并移除已被新版取代的旧版冗余驱动 + 系统更新缓存 + WinSxS 组件清理）
#>
function Invoke-SystemClean {
    param([switch]$WhatIfMode)
    Write-Host "`n>>> [模块 2] 正在执行 Windows 系统级冗余清理..." -ForegroundColor Cyan
    if (-not (Test-IsAdmin)) {
        Write-Host "  [跳过] 系统级深度清理需要管理员权限，请通过『一键清理C盘.bat』或管理员终端运行。" -ForegroundColor Yellow
        return
    }

    # 1. 自动排查 DriverStore 中“存在同名新版驱动正在使用、且自身未绑定任何硬件”的旧版冗余驱动包
    Write-Host "  -> 正在扫描 DriverStore 中已被新版取代的旧版冗余驱动..." -ForegroundColor Gray
    $activeInfs = @{}
    Get-CimInstance Win32_PnPSignedDriver | Where-Object { $_.InfName -like 'oem*.inf' } | ForEach-Object {
        $activeInfs[$_.InfName.ToLower()] = $true
    }

    $allDrivers = Get-WindowsDriver -Online
    # 记录当前正在使用的 OriginalInf 名称集合（确保只清理已有新版在用的同名旧驱动包）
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
        $wuMB = [math]::Round((Get-PathSizeBytes "C:\Windows\SoftwareDistribution\Download") / 1MB, 2)
        $logMB = [math]::Round((Get-PathSizeBytes "C:\Windows\Logs") / 1MB, 2)
        Write-Host "  [预演] Windows 更新下载缓存: $wuMB MB | Windows\Logs: $logMB MB" -ForegroundColor Gray
        return
    }

    # 2. Windows 更新下载缓存与归档日志
    Write-Host "  -> 正在清理 Windows 更新下载缓存与历史日志..." -ForegroundColor Gray
    $wuSvc = Get-Service -Name wuauserv -ErrorAction SilentlyContinue
    $wasRunning = ($wuSvc -and $wuSvc.Status -eq 'Running')
    if ($wasRunning) { Stop-Service -Name wuauserv -Force -ErrorAction SilentlyContinue }
    $null = Clear-SafeDirectory -Path "C:\Windows\SoftwareDistribution\Download" -Label "Windows 更新下载缓存"
    if ($wasRunning) { Start-Service -Name wuauserv -ErrorAction SilentlyContinue }
    Get-ChildItem -LiteralPath "C:\Windows\Logs" -Recurse -File -Force -ErrorAction SilentlyContinue | ForEach-Object {
        Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue
    }

    # 3. DISM WinSxS 组件存储清理
    Write-Host "  -> 正在执行 DISM WinSxS 组件存储清理（可能需要 1~3 分钟，请稍候）..." -ForegroundColor Gray
    & dism.exe /Online /Cleanup-Image /StartComponentCleanup /ResetBase
}

<#
.SYNOPSIS
    模块 3：大型静态程序目录增量 LZX 透明压缩（已压缩文件会自动跳过，仅压缩软件升级后新增的文件）
#>
function Invoke-LzxCompress {
    Write-Host "`n>>> [模块 3] 正在执行大型程序目录增量 LZX 透明压缩..." -ForegroundColor Cyan
    $isAdmin = Test-IsAdmin

    # 用户级目录（无需管理员权限）
    $userDirs = @(
        "$env:LOCALAPPDATA\Programs",
        "$env:LOCALAPPDATA\Microsoft\WinGet\Packages",
        "$env:LOCALAPPDATA\Python",
        "$env:APPDATA\Xiaomi MiMo",
        "$env:APPDATA\Tencent\xwechat\xplugin",
        "$env:APPDATA\Tencent\WXWork\wwmapp",
        "$env:APPDATA\Tencent\WXWork\wmpf_Applet",
        "$env:APPDATA\Tencent\WXWork\WxWorkDocConvert"
    )

    # 系统级程序目录（需管理员权限）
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
    模块 4（可选）：清理 AMD / DirectX 显卡着色器缓存（后续运行 3D 游戏时会自动按需重新编译）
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
    Write-Host ("完成后 C 盘状态: 已用 {0} GB / 可用 {1} GB (本次净释放: {2} GB)" -f $after.UsedGB, $after.FreeGB, $diff) -ForegroundColor Green
    Write-Host "------------------------------------------------------------`n" -ForegroundColor DarkGray
}

# ==================== 主入口逻辑 ====================
if ($Mode -ne "Interactive") {
    switch ($Mode) {
        "Quick"    { Start-CleanAction { Invoke-QuickClean } }
        "System"   { Start-CleanAction { Invoke-SystemClean } }
        "Compress" { Start-CleanAction { Invoke-LzxCompress } }
        "Full"     { Start-CleanAction { Invoke-QuickClean; Invoke-SystemClean; Invoke-LzxCompress } }
        "Shader"   { Start-CleanAction { Invoke-ShaderClean } }
        "DryRun"   {
            $st = Get-CDriveStatus
            Write-Host ("当前 C 盘: 已用 {0} GB / 可用 {1} GB (预演模式，不删除任何文件)" -f $st.UsedGB, $st.FreeGB) -ForegroundColor Cyan
            Invoke-QuickClean -WhatIfMode
            Invoke-SystemClean -WhatIfMode
            Invoke-ShaderClean -WhatIfMode
        }
    }
    exit 0
}

# 交互式菜单循环
while ($true) {
    $status = Get-CDriveStatus
    $adminTag = if (Test-IsAdmin) { "管理员权限 (已就绪)" } else { "普通权限 (部分系统项受限)" }

    Write-Host "============================================================" -ForegroundColor Cyan
    Write-Host "           Windows C 盘深度清理与无损压缩工具               " -ForegroundColor Cyan
    Write-Host "============================================================" -ForegroundColor Cyan
    Write-Host (" 当前权限 : {0}" -f $adminTag) -ForegroundColor Yellow
    Write-Host (" C 盘空间 : 已用 {0} GB / 可用 {1} GB (总计 {2} GB)" -f $status.UsedGB, $status.FreeGB, $status.TotalGB) -ForegroundColor Green
    Write-Host "------------------------------------------------------------"
    Write-Host " [1] 常规快速清理 (推荐：临时文件 / 更新器残留 / 各应用隐藏缓存)"
    Write-Host " [2] 系统深度清理 (冗余旧驱动包 / 更新下载缓存 / WinSxS 组件清理)"
    Write-Host " [3] 增量 LZX 压缩 (对升级后新增的大型程序/插件文件执行无损压缩)"
    Write-Host " [4] 一键全套优化 (依次执行 1 + 2 + 3)"
    Write-Host " [5] 预演扫描模式 (只读查看当前各模块可释放大小，不删除文件)"
    Write-Host " [6] 专项清理显卡着色器缓存 (AMD DxcCache / D3DSCache，玩游戏会重建)"
    Write-Host " [7] 清空系统回收站"
    Write-Host " [0] 退出"
    Write-Host "============================================================" -ForegroundColor Cyan

    $choice = Read-Host "请输入选项编号 [0-7]"
    switch ($choice.Trim()) {
        "1" { Start-CleanAction { Invoke-QuickClean }; Read-Host "按回车键返回主菜单" | Out-Null }
        "2" { Start-CleanAction { Invoke-SystemClean }; Read-Host "按回车键返回主菜单" | Out-Null }
        "3" { Start-CleanAction { Invoke-LzxCompress }; Read-Host "按回车键返回主菜单" | Out-Null }
        "4" { Start-CleanAction { Invoke-QuickClean; Invoke-SystemClean; Invoke-LzxCompress }; Read-Host "按回车键返回主菜单" | Out-Null }
        "5" {
            Invoke-QuickClean -WhatIfMode
            Invoke-SystemClean -WhatIfMode
            Invoke-ShaderClean -WhatIfMode
            Read-Host "`n预演结束，按回车键返回主菜单" | Out-Null
        }
        "6" {
            $confirm = Read-Host "确认清理显卡着色器缓存吗？首次打开游戏可能会短暂重新编译 (y/N)"
            if ($confirm -match '^[yY]') {
                Start-CleanAction { Invoke-ShaderClean }
            }
            Read-Host "按回车键返回主菜单" | Out-Null
        }
        "7" {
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
