param(
    [switch]$Onizle
)

$ErrorActionPreference = 'Stop'
$kok = Split-Path -Parent $MyInvocation.MyCommand.Path
$kaynak = Join-Path $kok 'ekmekci_test\ekmekci'
$hedef = Join-Path $kok 'ekmekci\ekmekci'

if (-not (Test-Path $kaynak)) { throw "Test klonu bulunamadı: $kaynak" }
if (-not (Test-Path $hedef)) { throw "Canlı proje bulunamadı: $hedef" }

Write-Host "Test klonu ($kaynak) -> Canlı proje ($hedef)" -ForegroundColor Cyan
Write-Host "Not: ekmekci.csproj, bin, obj, .vs ve *.user dosyaları korunur (canlı kimlik etkilenmez)." -ForegroundColor DarkGray

$argsList = @(
    $kaynak, $hedef,
    '/MIR',
    '/XD', 'bin', 'obj', '.vs',
    '/XF', 'ekmekci.csproj', '*.user', '*.suo', '*.cache'
)

if ($Onizle) {
    Write-Host "`n[ÖNİZLEME MODU] Hiçbir dosya değiştirilmeyecek:`n" -ForegroundColor Yellow
    $argsList += '/L'
}

& robocopy @argsList
if ($LASTEXITCODE -ge 8) {
    throw "Dosya aktarımı sırasında robocopy hatası oluştu (Kod: $LASTEXITCODE)."
}

if (-not $Onizle) {
    Write-Host "`nTest edilen kodlar canlı projeye aktarıldı!" -ForegroundColor Green
    Write-Host "Sıradaki adımlar:" -ForegroundColor Yellow
    Write-Host "  1) Yeni NuGet paketi eklendiyse ekmekci\ekmekci\ekmekci.csproj dosyasına da ekleyin."
    Write-Host "  2) ekmekci\ekmekci\ekmekci.csproj içinde ApplicationDisplayVersion ve ApplicationVersion değerlerini artırın."
    Write-Host "  3) Canlı APK + Windows paketi + Yama paketini derleyip GitHub Releases ve Supabase uygulama_surum tablosunu güncelleyin."
}
