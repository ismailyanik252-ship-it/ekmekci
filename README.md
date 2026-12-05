# Ekmekçi — Fırın Servis, Cari Takip ve Ana Kasa

Offline-First (.NET 11 MAUI + SQLite + Supabase) fırın dağıtım, cari hesap, tarihli zam, tedarikçi/çalışan/gider takibi ve rol bazlı bulut senkronizasyon uygulaması.

## İndirme (Son Sürüm)
Güncel Android APK (`Ekmekci.apk`) ve bağımsız Windows paketi (`Ekmekci_Windows.zip`) **[Releases](https://github.com/ismailyanik252-ship-it/ekmekci/releases/latest)** sayfasında yayınlanır.

- **Android:** Mevcut uygulamayı silmeden yeni `Ekmekci.apk` dosyasını açıp **Güncelle** demeniz yeterlidir.
- **Windows:** Uygulamayı kapatıp yeni `Ekmekci_Windows.zip` içindeki klasörü eskisinin üzerine yazabilirsiniz (veritabanı `AppData` altında tutulduğu için veriler silinmez).

## Geliştirme ve Test Akışı (Test Klonu → Canlı)
Yeni özellikler ve güncellemeler doğrudan canlı projeye (`ekmekci/`) değil, önce **Test Klonu** (`ekmekci_test/`) üzerine eklenir ve test edilir:

- **Klon Kimliği:** `Ekmekçi TEST` (`com.companyname.ekmekci.test`, `ekmekci_test.exe`, `ekmekci_test.db`) — canlı uygulamanın yanına güvenle kurulabilir, verileri ve güncelleme kanalı (`android_test` / `windows_test`) canlıdan ayrıdır.
- **Test Klonunu Derleme:** `.\test_derle.ps1` → `Ekmekci_Test.apk` ve `Ekmekci_Test_Windows\ekmekci_test.exe` üretir.
- **Test Onaylandıktan Sonra Canlıya Aktarma:**
  1. Değişiklikleri önizle: `.\canliya_aktar.ps1 -Onizle`
  2. Canlı koda aktar: `.\canliya_aktar.ps1`
  3. Canlı sürüm numarasını artırıp (`ekmekci\ekmekci\ekmekci.csproj`) APK + Windows + Yama paketlerini derleyip GitHub Releases + Supabase `uygulama_surum` tablosuna yükle.
