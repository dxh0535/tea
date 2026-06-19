$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)

$ports = @(5173, 5174, 5175, 5176, 5188)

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
    if (-not $processIds) {
        Write-Host "port $Port is already stopped." -ForegroundColor DarkGray
        return
    }

    foreach ($processId in $processIds) {
        try {
            Stop-Process -Id $processId -Force -ErrorAction Stop
            Write-Host "stopped process $processId on port $Port" -ForegroundColor Green
        }
        catch {
            Write-Host "failed to stop process $processId on port ${Port}: $($_.Exception.Message)" -ForegroundColor Yellow
        }
    }
}

Write-Host "Stopping services..." -ForegroundColor Cyan
foreach ($port in $ports) {
    Stop-ServicePort -Port $port
}

Start-Sleep -Seconds 1

Write-Host ""
Write-Host "All target ports have been processed." -ForegroundColor Green
