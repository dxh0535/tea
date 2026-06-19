param(
    [ValidateSet("all", "api", "admin", "member", "consultant", "promotion")]
    [string]$Only = "all",
    [switch]$SkipBuild,
    [switch]$SkipWarmup
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)

$root = "D:\codex\tea"
$logsDir = Join-Path $root "tools\logs"
$dotnetHome = Join-Path $root ".dotnet-home"

if (-not (Test-Path $logsDir)) {
    New-Item -ItemType Directory -Path $logsDir | Out-Null
}

if (-not (Test-Path $dotnetHome)) {
    New-Item -ItemType Directory -Path $dotnetHome | Out-Null
}

$env:DOTNET_CLI_HOME = $dotnetHome

$services = @(
    @{
        Name = "API"
        Port = 5188
        Url = "http://localhost:5188/api/bootstrap"
        ProjectPath = "D:\codex\tea\src\TeaHealth.Api\TeaHealth.Api.csproj"
        WorkingDirectory = "D:\codex\tea\src\TeaHealth.Api\bin\Debug\net10.0"
        DllPath = "D:\codex\tea\src\TeaHealth.Api\bin\Debug\net10.0\TeaHealth.Api.dll"
        Log = (Join-Path $logsDir "api.log")
        ErrorLog = (Join-Path $logsDir "api-error.log")
    },
    @{
        Name = "admin"
        Port = 5173
        Url = "http://localhost:5173/index.html"
        WorkingDirectory = "D:\codex\tea\apps\tea-web"
        Command = "npm run serve"
        Log = (Join-Path $logsDir "admin.log")
    },
    @{
        Name = "member"
        Port = 5174
        Url = "http://localhost:5174/index.html"
        WorkingDirectory = "D:\codex\tea\apps\tea-member-mobile"
        Command = "npm run serve"
        Log = (Join-Path $logsDir "member.log")
    },
    @{
        Name = "consultant"
        Port = 5175
        Url = "http://localhost:5175/index.html"
        WorkingDirectory = "D:\codex\tea\apps\tea-consultant"
        Command = "npm run serve"
        Log = (Join-Path $logsDir "consultant.log")
    },
    @{
        Name = "promotion"
        Port = 5176
        Url = "http://localhost:5176/index.html"
        WorkingDirectory = "D:\codex\tea\apps\tea-promotion-h5"
        Command = "npm run serve"
        Log = (Join-Path $logsDir "promotion.log")
    }
)

$targetServices = if ($Only -eq "all") {
    $services
}
else {
    $services | Where-Object { $_.Name -ieq $Only -or ($Only -eq "api" -and $_.Name -eq "API") }
}

if (-not $targetServices) {
    throw "No service matched -Only $Only"
}

function Get-PortProcessIds {
    param(
        [int]$Port
    )

    $lines = netstat -ano -p tcp | Select-String -Pattern "[:\.]$Port\s+.*\sLISTENING\s"
    if (-not $lines) {
        return @()
    }

    return $lines |
        ForEach-Object {
            $parts = ($_ -replace '^\s+', '') -split '\s+'
            if ($parts.Length -ge 5) { [int]$parts[-1] }
        } |
        Where-Object { $_ -gt 0 } |
        Select-Object -Unique
}

function Stop-ServicePort {
    param(
        [int]$Port
    )

    $processIds = Get-PortProcessIds -Port $Port
    foreach ($processId in $processIds) {
        try {
            Stop-Process -Id $processId -Force -ErrorAction Stop
        }
        catch {
            Write-Host "Failed to stop process $processId on port ${Port}: $($_.Exception.Message)" -ForegroundColor Yellow
        }
    }
}

function Stop-ApiProcesses {
    $processes = Get-CimInstance Win32_Process -Filter "Name = 'dotnet.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -like "*TeaHealth.Api.dll*" -or $_.CommandLine -like "*TeaHealth.Api.csproj*" }

    foreach ($process in $processes) {
        try {
            Stop-Process -Id $process.ProcessId -Force -ErrorAction Stop
            Write-Host "Stopped API process $($process.ProcessId)" -ForegroundColor DarkCyan
        }
        catch {
            Write-Host "Failed to stop API process $($process.ProcessId): $($_.Exception.Message)" -ForegroundColor Yellow
        }
    }
}

function Build-Api {
    param(
        [hashtable]$Service
    )

    Write-Host "Building API..." -ForegroundColor Cyan
    $buildLog = Join-Path $logsDir "api-build.log"
    if (Test-Path $buildLog) {
        Clear-Content -Path $buildLog
    }

    $dotnetPath = (Get-Command dotnet).Source
    Push-Location $root
    try {
        $buildOutput = & $dotnetPath build $Service.ProjectPath --no-restore /m:1 2>&1
        $buildExitCode = $LASTEXITCODE
    }
    finally {
        Pop-Location
    }

    $buildOutput | Out-File -FilePath $buildLog -Encoding utf8

    if ($buildExitCode -ne 0) {
        Write-Host "API build failed. Check log: $buildLog" -ForegroundColor Red
        if (Test-Path $buildLog) {
            Get-Content -Tail 80 $buildLog
        }
        throw "API build failed with exit code $buildExitCode"
    }

    if (-not (Test-Path $Service.DllPath)) {
        throw "API DLL not found after build: $($Service.DllPath)"
    }

    Write-Host "API build completed." -ForegroundColor Green
}

function Start-ServiceProcess {
    param(
        [hashtable]$Service
    )

    if ($Service.Name -eq "API") {
        $dotnetPath = (Get-Command dotnet).Source
        if (Test-Path $Service.Log) {
            Clear-Content -Path $Service.Log
        }
        if (Test-Path $Service.ErrorLog) {
            Clear-Content -Path $Service.ErrorLog
        }

        Start-Process `
            -FilePath $dotnetPath `
            -ArgumentList @("TeaHealth.Api.dll", "--urls", "http://localhost:5188") `
            -WorkingDirectory $Service.WorkingDirectory `
            -RedirectStandardOutput $Service.Log `
            -RedirectStandardError $Service.ErrorLog `
            -WindowStyle Hidden | Out-Null
        return
    }

    $wrapped = "cd /d `"$($Service.WorkingDirectory)`" && $($Service.Command) >> `"$($Service.Log)`" 2>&1"
    Start-Process -FilePath "cmd.exe" -ArgumentList "/c", $wrapped -WindowStyle Hidden | Out-Null
}

function Wait-ServiceReady {
    param(
        [string]$Name,
        [string]$Url,
        [string]$LogPath,
        [int]$MaxAttempts = 30
    )

    for ($attempt = 1; $attempt -le $MaxAttempts; $attempt++) {
        Start-Sleep -Seconds 1
        try {
            $response = Invoke-WebRequest -UseBasicParsing $Url -TimeoutSec 3
            if ($response.StatusCode -ge 200 -and $response.StatusCode -lt 500) {
                Write-Host "$Name is ready: $Url" -ForegroundColor Green
                return
            }
        }
        catch {
            if ($attempt -eq $MaxAttempts) {
                Write-Host "$Name failed to start. Check log: $LogPath" -ForegroundColor Red
                if (Test-Path $LogPath) {
                    Get-Content -Tail 40 $LogPath
                }
                if ($Name -eq "API") {
                    $apiErrorLog = Join-Path (Split-Path -Parent $LogPath) "api-error.log"
                    if (Test-Path $apiErrorLog) {
                        Get-Content -Tail 40 $apiErrorLog
                    }
                }
                throw
            }
        }
    }
}

function Warm-Endpoint {
    param(
        [string]$Name,
        [string]$Url
    )

    try {
        $response = Invoke-WebRequest -UseBasicParsing $Url -TimeoutSec 15
        Write-Host "Warmup ok: $Name -> $Url ($($response.StatusCode))" -ForegroundColor DarkGreen
    }
    catch {
        Write-Host "Warmup skipped: $Name -> $Url. $($_.Exception.Message)" -ForegroundColor Yellow
    }
}

Write-Host "Stopping old processes..." -ForegroundColor Cyan
if ($Only -eq "all" -or $Only -eq "api") {
    Stop-ApiProcesses
}
foreach ($service in $targetServices) {
    Stop-ServicePort -Port $service.Port
}

Start-Sleep -Seconds 1

$apiService = $targetServices | Where-Object { $_.Name -eq "API" } | Select-Object -First 1
if ($apiService -and -not $SkipBuild) {
    Build-Api -Service $apiService
}
elseif ($apiService) {
    if (-not (Test-Path $apiService.DllPath)) {
        throw "API DLL not found: $($apiService.DllPath). Re-run without -SkipBuild."
    }
    Write-Host "Skipping API build." -ForegroundColor DarkYellow
}

Write-Host "Starting services..." -ForegroundColor Cyan
foreach ($service in $targetServices) {
    Start-ServiceProcess -Service $service
}

Write-Host "Checking service health..." -ForegroundColor Cyan
foreach ($service in $targetServices) {
    Wait-ServiceReady -Name $service.Name -Url $service.Url -LogPath $service.Log
}

if (-not $SkipWarmup -and ($Only -eq "all" -or $Only -eq "api")) {
    Write-Host "Warming key endpoints..." -ForegroundColor Cyan
    Warm-Endpoint -Name "bootstrap" -Url "http://localhost:5188/api/bootstrap"
    Warm-Endpoint -Name "admin-dashboard" -Url "http://localhost:5188/api/admin/dashboard"
    Warm-Endpoint -Name "disease-management" -Url "http://localhost:5188/api/admin/extra-symptoms"
}

Write-Host ""
Write-Host "Requested services are ready:" -ForegroundColor Green
foreach ($service in $targetServices) {
    Write-Host ("{0,-10} {1}" -f $service.Name.ToLowerInvariant(), $service.Url)
}
