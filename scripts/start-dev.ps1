# Build một lần rồi chạy Gateway, EMR, PHA, PAY (và Angular). Nhấn Ctrl+C để dừng tất cả.
param([switch]$NoFrontend)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$backend = Join-Path $root 'backend'
if (-not (Test-Path "$backend\config\local.json")) { throw 'Chua co backend\config\local.json. Hay sao chep tu local.example.json va dien thong tin MySQL.' }

dotnet build "$backend\His.slnx" -v q -nologo
if ($LASTEXITCODE -ne 0) { throw 'Build that bai.' }

$logs = Join-Path $root 'logs'
New-Item -ItemType Directory -Force $logs | Out-Null
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$apps = @(
    @{ Name = 'Emr.Api';     Dir = 'src\Services\Emr\Emr.Api';  Port = 5101 },
    @{ Name = 'Pha.Api';     Dir = 'src\Services\Pha\Pha.Api';  Port = 5102 },
    @{ Name = 'Pay.Api';     Dir = 'src\Services\Pay\Pay.Api';  Port = 5103 },
    @{ Name = 'His.Gateway'; Dir = 'src\Gateway\His.Gateway';   Port = 5100 }
)
$running = @()
try {
    foreach ($a in $apps) {
        $dir = Join-Path $backend $a.Dir
        $running += Start-Process "$dir\bin\Debug\net10.0\$($a.Name).exe" -ArgumentList "--urls=http://localhost:$($a.Port)" `
            -WorkingDirectory $dir -NoNewWindow -PassThru `
            -RedirectStandardOutput "$logs\$($a.Name).log" -RedirectStandardError "$logs\$($a.Name).err.log"
    }
    foreach ($a in $apps) {
        $deadline = (Get-Date).AddSeconds(60)
        while ($true) {
            try { Invoke-WebRequest "http://localhost:$($a.Port)/health" -UseBasicParsing -TimeoutSec 2 | Out-Null; break }
            catch { if ((Get-Date) -gt $deadline) { throw "$($a.Name) khong khoi dong duoc, xem $logs\$($a.Name).log" }; Start-Sleep -Milliseconds 300 }
        }
        Write-Host "$($a.Name) san sang: http://localhost:$($a.Port)"
    }
    if (-not $NoFrontend) { Push-Location "$root\frontend"; try { npm start } finally { Pop-Location } }
    else { Write-Host 'Backend san sang. Ctrl+C de dung.'; while (-not ($running | Where-Object HasExited)) { Start-Sleep 1 }; throw 'Mot service da dung, xem thu muc logs.' }
}
finally {
    $running | Where-Object { -not $_.HasExited } | ForEach-Object { Stop-Process -Id $_.Id -Force }
}
