<#
.SYNOPSIS
  Single runner for the entire Hawli platform (Docker infra + 6 .NET services + Angular SPA).
  Press Ctrl+C to stop all application processes cleanly.
#>
$ErrorActionPreference = "Stop"
$RootDir = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $RootDir

$LogDir = Join-Path $RootDir "logs"
if (!(Test-Path $LogDir)) {
    New-Item -ItemType Directory -Path $LogDir | Out-Null
}

Write-Host "=== 1. Starting Docker infrastructure (PostgreSQL, RabbitMQ, MinIO) ===" -ForegroundColor Cyan
docker-compose up -d --build
if ($LASTEXITCODE -ne 0) {
    throw "docker-compose up failed. Ensure Docker Desktop is running."
}

Write-Host "Waiting for PostgreSQL (hawli-postgres) and RabbitMQ (hawli-rabbitmq) to become healthy..." -ForegroundColor Yellow
$infraReady = $false
for ($i = 0; $i -lt 30; $i++) {
    $null = docker exec hawli-postgres pg_isready -U hawli -d hawli_db 2>$null
    $pgOk = ($LASTEXITCODE -eq 0)
    $null = docker exec hawli-rabbitmq rabbitmq-diagnostics -q ping 2>$null
    $rmqOk = ($LASTEXITCODE -eq 0)

    if ($pgOk -and $rmqOk) {
        $infraReady = $true
        break
    }
    Start-Sleep -Seconds 2
}

if (-not $infraReady) {
    throw "PostgreSQL or RabbitMQ did not become healthy within 60 seconds."
}
Write-Host "  PostgreSQL and RabbitMQ are healthy." -ForegroundColor Green

Write-Host "=== 2. Building Hawli.sln ===" -ForegroundColor Cyan
dotnet build Hawli.sln
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build failed."
}

$processes = @()
$services = @(
    @{ Name = "UserService";         Project = "src/Services/UserService/Hawli.UserService";                 Url = "http://localhost:5010" },
    @{ Name = "PosterService";       Project = "src/Services/PosterService/Hawli.PosterService";             Url = "http://localhost:5020" },
    @{ Name = "DonatorService";      Project = "src/Services/DonatorService/Hawli.DonatorService";           Url = "http://localhost:5030" },
    @{ Name = "AdminService";        Project = "src/Services/AdminService/Hawli.AdminService";               Url = "http://localhost:5040" },
    @{ Name = "NotificationService"; Project = "src/Services/NotificationService/Hawli.NotificationService"; Url = "http://localhost:5050" },
    @{ Name = "ApiGateway";          Project = "src/Services/ApiGateway/Hawli.ApiGateway";                   Url = "http://localhost:5000" }
)

try {
    Write-Host "=== 3. Launching Backend Services (logs -> ./logs/*.log) ===" -ForegroundColor Cyan
    foreach ($svc in $services) {
        $outLog = Join-Path $LogDir "$($svc.Name).log"
        $errLog = Join-Path $LogDir "$($svc.Name).err.log"
        Write-Host ("  Starting {0} on {1}..." -f $svc.Name, $svc.Url)
        $proc = Start-Process -FilePath "dotnet" `
            -ArgumentList "run", "--no-build", "--project", $svc.Project, "--urls", $svc.Url `
            -RedirectStandardOutput $outLog -RedirectStandardError $errLog `
            -PassThru -WindowStyle Hidden
        $processes += $proc
    }

    Write-Host "Waiting for backend /health/live checks..." -ForegroundColor Yellow
    foreach ($svc in $services) {
        $healthy = $false
        for ($i = 0; $i -lt 30; $i++) {
            try {
                $resp = Invoke-WebRequest -Uri "$($svc.Url)/health/live" -UseBasicParsing -TimeoutSec 2
                if ($resp.StatusCode -eq 200) {
                    $healthy = $true
                    break
                }
            } catch {
                Start-Sleep -Seconds 1
            }
        }
        if ($healthy) {
            Write-Host ("  [OK] {0} ({1})" -f $svc.Name, $svc.Url) -ForegroundColor Green
        } else {
            Write-Host ("  [WARN] {0} did not respond on /health/live yet (check logs/{0}.err.log)" -f $svc.Name) -ForegroundColor Red
        }
    }

    Write-Host "=== 4. Launching Angular SPA (http://localhost:4200) ===" -ForegroundColor Cyan
    $ngProc = Start-Process -FilePath "npm.cmd" `
        -ArgumentList "--prefix", "frontend", "start" `
        -PassThru -NoNewWindow
    $processes += $ngProc

    Write-Host ""
    Write-Host "Hawli is running!" -ForegroundColor Green
    Write-Host "  Angular Web App : http://localhost:4200"
    Write-Host "  API Gateway     : http://localhost:5000"
    Write-Host "  RabbitMQ UI     : http://localhost:15672 (hawli / hawli_dev_password)"
    Write-Host "  MinIO Console   : http://localhost:9001  (hawli_minio / hawli_minio_password)"
    Write-Host "  Dev Admin Login : admin@hawli.org / Admin123!"
    Write-Host "  Service Logs    : .\logs\*.log"
    Write-Host ""
    Write-Host "Press Ctrl+C to stop all services." -ForegroundColor Yellow

    while ($true) {
        Start-Sleep -Seconds 2
    }
}
finally {
    Write-Host "`nStopping all Hawli processes..." -ForegroundColor Yellow
    foreach ($p in $processes) {
        if ($p -and !$p.HasExited) {
            Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
        }
    }
    Write-Host "Stopped. (Docker containers remain running; run 'docker-compose down' to stop them.)" -ForegroundColor Cyan
}
