# Intel PresentMon (oyun FPS ölçümü) komut satırı sürümünü resmi GitHub sürüm sayfasından indirir.
# PresentMon MIT lisanslıdır: https://github.com/GameTechDev/PresentMon
param([string]$Version = '2.6.1')
$ErrorActionPreference = 'Stop'
$target = Join-Path $PSScriptRoot 'PresentMon.exe'
if (Test-Path $target) { Write-Host "PresentMon zaten var: $target"; return }

$h = @{ 'User-Agent' = 'pcdeck-setup' }
$rel = Invoke-RestMethod -Headers $h "https://api.github.com/repos/GameTechDev/PresentMon/releases/tags/v$Version"
$asset = $rel.assets | Where-Object { $_.name -match '^PresentMon-[\d.]+-x64\.exe$' } | Select-Object -First 1
if (-not $asset) { throw "PresentMon $Version x64 sürümü bulunamadı" }

Write-Host "İndiriliyor: $($asset.name)"
$tmp = "$target.download"
Invoke-WebRequest -UseBasicParsing $asset.browser_download_url -OutFile $tmp
$sig = Get-AuthenticodeSignature $tmp
if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'Intel') {
    Remove-Item $tmp -Force
    throw "İmza doğrulanamadı ($($sig.Status))"
}
Move-Item $tmp $target -Force
Write-Host "Tamam: $target (Intel imzalı)"
