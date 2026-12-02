namespace ApiProjesi.Models;

public class HesapKaydi
{
    public int Id { get; set; }
    public string MusteriAdi { get; set; } = string.Empty;
    public string IslemTuru { get; set; } = string.Empty; // Örn: "Borç", "Ödeme", "Ürün Satışı"
    public decimal Tutar { get; set; }
    public DateTime Tarih { get; set; } = DateTime.Now;
}