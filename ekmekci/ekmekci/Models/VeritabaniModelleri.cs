using SQLite;

namespace ekmekci.Models;

// =========================================================================
// İŞLETME, ROL, YETKİ VE BULUT SENKRONİZASYON MODELLERİ
// =========================================================================

public class IsletmeAyar
{
    [PrimaryKey]
    public int Id { get; set; } = 1;
    public string IsletmeId { get; set; } = string.Empty; // Benzersiz fırın GUID
    public string FirinAdi { get; set; } = string.Empty;
    public string ServisKodu { get; set; } = string.Empty; // Personel kodu veya eski genel kod
    public string PersonelId { get; set; } = string.Empty; // personel_hesap.sync_id (Patron için boş)
    public string PatronPinHash { get; set; } = string.Empty;
    public string OturumToken { get; set; } = string.Empty; // Supabase RLS doğrulama token'ı
    public string Rol { get; set; } = "Patron"; // "Patron", "Servisci" veya "Kasiyer"
    public string KullaniciAdi { get; set; } = "Patron";

    // Servisçi yetkileri (10 adet)
    public bool YetkiSatisIade { get; set; } = true;
    public bool YetkiTahsilat { get; set; } = true;
    public bool YetkiKusuratSil { get; set; } = true;
    public bool YetkiGecmisDegistir { get; set; } = true;
    public bool YetkiKontrolRapor { get; set; } = true;
    public bool YetkiMusteriYonetim { get; set; } = true;
    public bool YetkiDevredenBorc { get; set; } = true;
    public bool YetkiFiyatDegistir { get; set; } = true;
    public bool YetkiZamYap { get; set; } = true;
    public bool YetkiUrunYonetim { get; set; } = true;

    // Kasiyer yetkileri (12 adet — YetkiKusuratSil & YetkiGecmisDegistir ortak)
    public bool YetkiTezgahGelir { get; set; } = true;
    public bool YetkiGelenUrun { get; set; } = true;
    public bool YetkiTedarikciOdeme { get; set; } = true;
    public bool YetkiTedarikciYonetim { get; set; } = true;
    public bool YetkiTedarikciFiyat { get; set; } = true;
    public bool YetkiKasaUrunYonetim { get; set; } = true;
    public bool YetkiCalisan { get; set; } = true;
    public bool YetkiGider { get; set; } = true;
    public bool YetkiVeresiye { get; set; } = true;
    public bool YetkiKasaKontrol { get; set; } = true;

    // Ücretsiz Supabase bulut bağlantı ayarları
    public string SupabaseUrl { get; set; } = string.Empty;
    public string SupabaseAnonKey { get; set; } = string.Empty;
    public DateTime? SonEsitlemeTarihi { get; set; }
    public DateTime? SonLogEsitlemeUtc { get; set; }
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;

    [Ignore] public bool PatronMu => Rol == "Patron";
    [Ignore] public bool ServisciMu => Rol == "Servisci";
    [Ignore] public bool KasiyerMu => Rol == "Kasiyer";
}

public class PersonelHesap
{
    [PrimaryKey]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    public string IsletmeId { get; set; } = string.Empty;
    public string Rol { get; set; } = "Servisci"; // "Servisci" veya "Kasiyer"
    public string Ad { get; set; } = string.Empty;
    public string Kod { get; set; } = string.Empty;
    public bool OturumAktif { get; set; }
    public bool AktifMi { get; set; } = true;

    // Servisçi yetkileri (10)
    public bool YetkiSatisIade { get; set; } = true;
    public bool YetkiTahsilat { get; set; } = true;
    public bool YetkiKusuratSil { get; set; } = true;
    public bool YetkiGecmisDegistir { get; set; } = true;
    public bool YetkiKontrolRapor { get; set; } = true;
    public bool YetkiMusteriYonetim { get; set; } = true;
    public bool YetkiDevredenBorc { get; set; } = true;
    public bool YetkiFiyatDegistir { get; set; } = true;
    public bool YetkiZamYap { get; set; } = true;
    public bool YetkiUrunYonetim { get; set; } = true;

    // Kasiyer yetkileri (12 — YetkiKusuratSil & YetkiGecmisDegistir ortak)
    public bool YetkiTezgahGelir { get; set; } = true;
    public bool YetkiGelenUrun { get; set; } = true;
    public bool YetkiTedarikciOdeme { get; set; } = true;
    public bool YetkiTedarikciYonetim { get; set; } = true;
    public bool YetkiTedarikciFiyat { get; set; } = true;
    public bool YetkiKasaUrunYonetim { get; set; } = true;
    public bool YetkiCalisan { get; set; } = true;
    public bool YetkiGider { get; set; } = true;
    public bool YetkiVeresiye { get; set; } = true;
    public bool YetkiKasaKontrol { get; set; } = true;

    public DateTime? SonGirisTarihi { get; set; }
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

public class DegisiklikBildirimi
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    public string YapanKisi { get; set; } = string.Empty;
    public string Rol { get; set; } = string.Empty; // "Patron", "Servisci", "Kasiyer"
    public string Modul { get; set; } = "Servis"; // "Servis", "AnaKasa", "Sistem"
    public bool KritikMi { get; set; } = true; // Geçmiş gün / fiyat / zam / küsürat silme -> true
    public DateTime IslemTarihi { get; set; } = DateTime.Now;
    [Indexed]
    public string HedefTarih { get; set; } = string.Empty; // "yyyy-MM-dd"
    public string Kategori { get; set; } = string.Empty; // "Satış", "İade", "Tahsilat", "Küsürat", "Tezgah", "Gelen Ürün" vb.
    public string Baslik { get; set; } = string.Empty;
    public string EskiDeger { get; set; } = string.Empty;
    public string YeniDeger { get; set; } = string.Empty;
    public bool OkunduMu { get; set; }
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

public class SyncSilinenKayit
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    public string TabloAdi { get; set; } = string.Empty;
    public string SyncId { get; set; } = string.Empty;
    public DateTime SilinmeTarihi { get; set; } = DateTime.UtcNow;
}

// =========================================================================
// SERVİS MODELLERİ
// =========================================================================

// 1. ÜRÜN ÇEŞİTLERİ (Ekmekler, Unlu Mamuller vb.)
public class UrunCesidi
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    public string Ad { get; set; } = string.Empty;
    public bool AktifMi { get; set; } = true;
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// 2. ÜRÜNLER
public class Urun
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    public string Ad { get; set; } = string.Empty;
    public int CesitId { get; set; }
    public bool AktifMi { get; set; } = true;
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// 3. MÜŞTERİ GRUPLARI (Mahalle Bakkalları, ŞOK Grubu vb.)
public class MusteriGrubu
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    public string Ad { get; set; } = string.Empty;
    public bool AktifMi { get; set; } = true;
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// 4. MÜŞTERİLER (Dükkanlar)
public class Musteri
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    public string Ad { get; set; } = string.Empty;
    public int GrupId { get; set; }
    public int SiraNo { get; set; } // Yukarı/aşağı taşıma sırası
    public decimal DevredenBorc { get; set; }
    public bool AktifMi { get; set; } = true;
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// 5. MÜŞTERİ - ÜRÜN AYARLARI (Hangi dükkan hangi ürünü kaça alıyor, iade var mı?)
public class MusteriUrunAyar
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    [Indexed]
    public int MusteriId { get; set; }
    [Indexed]
    public int UrunId { get; set; }
    public bool AktifMi { get; set; }
    public bool IadeAlinirMi { get; set; }
    public decimal OzelFiyat { get; set; }
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// 6. GÜNLÜK SATIŞ VE İADE KAYITLARI (Fiyat dondurmalı)
public class GunlukSatis
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    [Indexed]
    public string Tarih { get; set; } = string.Empty; // "yyyy-MM-dd"
    [Indexed]
    public int MusteriId { get; set; }
    [Indexed]
    public int UrunId { get; set; }
    public int VerilenAdet { get; set; }
    public string VerilenDetay { get; set; } = string.Empty; // Örn: "10+5+8"
    public int IadeAdet { get; set; }
    public decimal BirimFiyat { get; set; } // O günkü dondurulmuş fiyat
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// 7. TAHSİLATLAR (Nakit / IBAN ayrımlı)
public class Tahsilat
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    [Indexed]
    public string Tarih { get; set; } = string.Empty; // "yyyy-MM-dd"
    [Indexed]
    public int MusteriId { get; set; }
    public decimal Tutar { get; set; }
    public decimal KusuratSilinen { get; set; } // Kasa tutarına girmez, sadece müşteri cari borcundan düşer
    public string OdemeTipi { get; set; } = "Nakit"; // "Nakit" veya "IBAN"
    public string Not { get; set; } = string.Empty;
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;

    [Ignore] public decimal CariDusum => Tutar + KusuratSilinen;
}

// =========================================================================
// ANA KASA MODELLERİ
// =========================================================================

// 8. GÜNLÜK TEZGAH GELİRİ (Seçenek A: Nakit / POS / IBAN toplamları)
public class GunlukKasaGelir
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    [Indexed]
    public string Tarih { get; set; } = string.Empty; // "yyyy-MM-dd"
    public decimal TezgahNakit { get; set; }
    public decimal TezgahPos { get; set; }
    public decimal TezgahIban { get; set; }
    public string Not { get; set; } = string.Empty;
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// 9. TEDARİKÇİLER (Dışarıdan ürün getiren firmalar / servisçiler)
public class Tedarikci
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    public string Ad { get; set; } = string.Empty;
    public int SiraNo { get; set; }
    public decimal DevredenBorc { get; set; }
    public bool AktifMi { get; set; } = true;
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// 9B. KASA ÜRÜN ÇEŞİTLERİ (Ana Kasa - Dışarıdan gelen ürün grupları)
public class KasaUrunCesidi
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    public string Ad { get; set; } = string.Empty;
    public bool AktifMi { get; set; } = true;
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// 9C. KASA ÜRÜNLERİ (Açma, Poğaça, Simit, Börek vb. merkezi gelen ürün kataloğu)
public class KasaUrun
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    public string Ad { get; set; } = string.Empty;
    public int CesitId { get; set; }
    public bool AktifMi { get; set; } = true;
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// 9D. TEDARİKÇİ - ÜRÜN AYARLARI (Hangi tedarikçi hangi ürünü kaça getiriyor, iade var mı?)
public class TedarikciUrunAyar
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    [Indexed]
    public int TedarikciId { get; set; }
    [Indexed]
    public int KasaUrunId { get; set; }
    public bool AktifMi { get; set; }
    public bool IadeAlinirMi { get; set; }
    public decimal OzelFiyat { get; set; }
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// 10. TEDARİKÇİ ÜRÜNLERİ (Eski uyumluluk)
public class TedarikciUrun
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public int TedarikciId { get; set; }
    public string Ad { get; set; } = string.Empty;
    public decimal AlisFiyati { get; set; }
    public bool IadeAlinirMi { get; set; } = true;
    public bool AktifMi { get; set; } = true;
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// 11. GÜNLÜK GELEN ÜRÜN VE İADE KAYITLARI (Fiyat dondurmalı)
public class GelenUrunKayit
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    [Indexed]
    public string Tarih { get; set; } = string.Empty; // "yyyy-MM-dd"
    [Indexed]
    public int TedarikciId { get; set; }
    [Indexed]
    public int TedarikciUrunId { get; set; }
    [Indexed]
    public int KasaUrunId { get; set; }
    public int GelenAdet { get; set; }
    public string GelenDetay { get; set; } = string.Empty; // Örn: "20+10"
    public int IadeAdet { get; set; }
    public decimal BirimFiyat { get; set; } // O günkü dondurulmuş alış fiyatı
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// 12. TEDARİKÇİ ÖDEMELERİ (Nakit olanlar o günün kasasından düşer)
public class TedarikciOdeme
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    [Indexed]
    public string Tarih { get; set; } = string.Empty; // "yyyy-MM-dd"
    [Indexed]
    public int TedarikciId { get; set; }
    public decimal Tutar { get; set; }
    public decimal KusuratSilinen { get; set; } // Kasa çıkışına girmez, sadece tedarikçi cari borcundan düşer
    public string OdemeTipi { get; set; } = "Nakit"; // "Nakit" veya "IBAN"
    public string Not { get; set; } = string.Empty;
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;

    [Ignore] public decimal CariDusum => Tutar + KusuratSilinen;
}

// 13. ÇALIŞANLAR
public class Calisan
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    public string Ad { get; set; } = string.Empty;
    public string Gorev { get; set; } = string.Empty; // Opsiyonel not (örn: Fırıncı, Tezgahtar)
    public bool AktifMi { get; set; } = true;
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// 14. ÇALIŞAN ÖDEMELERİ VE AVANSLARI (Ödenen gün takibi + Avans ayrımı)
public class CalisanOdeme
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    [Indexed]
    public string Tarih { get; set; } = string.Empty; // "yyyy-MM-dd"
    [Indexed]
    public int CalisanId { get; set; }
    public string Tur { get; set; } = "Ödeme"; // "Ödeme" veya "Avans"
    public decimal Tutar { get; set; }
    public string OdemeTipi { get; set; } = "Nakit"; // "Nakit" veya "IBAN"
    public string Not { get; set; } = string.Empty;
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// 15. DİNAMİK GİDER KATEGORİLERİ (Alışveriş, Temizlik, Yakıt vb.)
public class GiderKategorisi
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    public string Ad { get; set; } = string.Empty;
    public bool AktifMi { get; set; } = true;
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// 16. GİDER KAYITLARI (Kategorili veya o güne özel Geçici Gider)
public class GiderKaydi
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    [Indexed]
    public string Tarih { get; set; } = string.Empty; // "yyyy-MM-dd"
    [Indexed]
    public int KategoriId { get; set; } // Geçici giderde 0
    public bool GeciciMi { get; set; } // true = sadece o güne özel geçici gider
    public string Aciklama { get; set; } = string.Empty;
    public decimal Tutar { get; set; }
    public string OdemeTipi { get; set; } = "Nakit"; // "Nakit" veya "IBAN"
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// =========================================================================
// TARİHLİ FİYAT GEÇMİŞİ MODELLERİ (ZAM YÖNETİMİ)
// =========================================================================

// 17. SERVİS MÜŞTERİ-ÜRÜN TARİHLİ FİYAT GEÇMİŞİ
public class MusteriFiyatGecmisi
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    [Indexed]
    public int MusteriId { get; set; }
    [Indexed]
    public int UrunId { get; set; }
    [Indexed]
    public string BaslangicTarihi { get; set; } = string.Empty; // "yyyy-MM-dd"
    public decimal Fiyat { get; set; }
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// 18. ANA KASA TEDARİKÇİ-ÜRÜN TARİHLİ FİYAT GEÇMİŞİ
public class TedarikciFiyatGecmisi
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    [Indexed]
    public int TedarikciId { get; set; }
    [Indexed]
    public int KasaUrunId { get; set; }
    [Indexed]
    public string BaslangicTarihi { get; set; } = string.Empty; // "yyyy-MM-dd"
    public decimal Fiyat { get; set; }
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// =========================================================================
// ANA KASA — VERESİYE DEFTERİ (GELİR/GİDERE EKLENMEZ, BAĞIMSIZ CARİ)
// =========================================================================

// 19. VERESİYE KİŞİLERİ
public class VeresiyeKisi
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    public string Ad { get; set; } = string.Empty;
    public decimal OncekiBorc { get; set; } // Başlangıç / devreden borç (₺)
    public string Not { get; set; } = string.Empty;
    public bool AktifMi { get; set; } = true;
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}

// 20. VERESİYE GÜNLÜK BORÇ VE ÖDEME HAREKETLERİ
public class VeresiyeHareket
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string SyncId { get; set; } = Guid.NewGuid().ToString("N");
    [Indexed]
    public string Tarih { get; set; } = string.Empty; // "yyyy-MM-dd"
    [Indexed]
    public int VeresiyeKisiId { get; set; }
    public string Tur { get; set; } = "Borç"; // "Borç" (TL ekleme) veya "Ödeme" (borçtan düşme)
    public decimal Tutar { get; set; }
    public string Not { get; set; } = string.Empty;
    public DateTime GuncellenmeTarihi { get; set; } = DateTime.UtcNow;
}
