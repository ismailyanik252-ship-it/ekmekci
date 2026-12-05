param(
    [switch]$SadeceWindows,
    [switch]$SadeceAndroid
)

$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$kok = Split-Path -Parent $MyInvocation.MyCommand.Path
$proje = Join-Path $kok 'ekmekci_test\ekmekci\ekmekci.csproj'

if (-not (Test-Path $proje)) {
    throw "Test klon projesi bulunamadı: $proje"
}

$derleWindows = -not $SadeceAndroid
$derleAndroid = -not $SadeceWindows

if ($derleWindows) {
    Write-Host "`n[1/2] Windows TEST klonu derleniyor..." -ForegroundColor Cyan
    $winHedef = Join-Path $kok 'Ekmekci_Test_Windows'
    dotnet publish $proje `
        -f net11.0-windows10.0.19041.0 `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:WindowsAppSDKSelfContained=true `
        -p:WindowsPackageType=None `
        -o $winHedef

    if ($LASTEXITCODE -ne 0) { throw "Windows TEST derlemesi başarısız oldu." }
    Write-Host "Windows TEST hazır: $winHedef\ekmekci_test.exe" -ForegroundColor Green
}

if ($derleAndroid) {
    Write-Host "`n[2/2] Android TEST APK derleniyor..." -ForegroundColor Cyan
    dotnet publish $proje `
        -f net11.0-android `
        -c Release `
        -p:AndroidPackageFormat=apk

    if ($LASTEXITCODE -ne 0) { throw "Android TEST derlemesi başarısız oldu." }

    $apkAdaylar = @(
        (Join-Path $kok 'ekmekci_test\ekmekci\bin\Release\net11.0-android\publish\com.companyname.ekmekci.test-Signed.apk'),
        (Join-Path $kok 'ekmekci_test\ekmekci\bin\Release\net11.0-android\com.companyname.ekmekci.test-Signed.apk')
    )
    $bulunanApk = $apkAdaylar | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $bulunanApk) {
        $bulunanApk = Get-ChildItem (Join-Path $kok 'ekmekci_test\ekmekci\bin\Release\net11.0-android') -Recurse -Filter '*-Signed.apk' |
            Sort-Object LastWriteTime -Descending |
            Select-Object -First 1 -ExpandProperty FullName
    }
    if (-not $bulunanApk) { throw "İmzalı test APK dosyası bulunamadı." }

    $apkHedef = Join-Path $kok 'Ekmekci_Test.apk'
    Copy-Item $bulunanApk $apkHedef -Force
    Write-Host "Android TEST APK hazır: $apkHedef" -ForegroundColor Green
}

Write-Host "`nTEST klonu derleme işlemi tamamlandı." -ForegroundColor Yellow
