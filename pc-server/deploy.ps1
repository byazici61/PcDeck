# PcDeck sunucusunu derleyip dist klasörüne kurar ve yeniden başlatır.
# Çalışan kopya (yönetici olarak çalışıyor olsa bile) yerel kapatma isteğiyle kapatılır.
# "Windows ile başlat" yönetici modunda açıldıysa (zamanlanmış görev), yeniden yönetici olarak başlar.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$staging = Join-Path $root 'dist-new'

if (-not $env:DOTNET_ROOT) { $env:DOTNET_ROOT = 'D:\DevTools\dotnet' }
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'; $env:DOTNET_NOLOGO = '1'

& (Join-Path $root 'tools\get-presentmon.ps1')

Write-Host 'Derleniyor...'
dotnet publish (Join-Path $root 'PcDeck.Server.csproj') -c Release -r win-x64 --self-contained true -o $staging | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Derleme başarısız' }

$cfgPath = Join-Path $dist 'data\config.json'
if (Get-Process PcDeck -ErrorAction SilentlyContinue) {
    Write-Host 'Çalışan PcDeck kapatılıyor...'
    $cfg = Get-Content $cfgPath -Raw | ConvertFrom-Json
    try {
        Invoke-RestMethod -Method Post -Uri "http://127.0.0.1:$($cfg.port)/local/shutdown" `
            -Headers @{ 'X-PcDeck-Key' = $cfg.localKey } -TimeoutSec 5 | Out-Null
    } catch {
        throw "PcDeck kapatılamadı ($($_.Exception.Message)). Tepsiden Çıkış yapıp tekrar deneyin."
    }
    $deadline = (Get-Date).AddSeconds(20)
    while ((Get-Process PcDeck -ErrorAction SilentlyContinue) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
    if (Get-Process PcDeck -ErrorAction SilentlyContinue) { throw 'PcDeck 20 saniyede kapanmadı' }
}

Write-Host 'Dosyalar kopyalanıyor...'
Get-ChildItem $staging | Where-Object Name -ne 'data' | Copy-Item -Destination $dist -Recurse -Force
Remove-Item -Recurse -Force $staging

schtasks.exe /Query /TN PcDeck 2>$null | Out-Null
if ($LASTEXITCODE -eq 0) {
    Write-Host 'Yönetici olarak başlatılıyor (zamanlanmış görev)...'
    schtasks.exe /Run /TN PcDeck | Out-Null
} else {
    Write-Host 'Normal modda başlatılıyor...'
    Start-Process -FilePath (Join-Path $dist 'PcDeck.exe') -WorkingDirectory $dist
}
Write-Host 'Tamam.'
