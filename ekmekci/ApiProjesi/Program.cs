using ApiProjesi.Models;
using Microsoft.EntityFrameworkCore;


var builder = WebApplication.CreateBuilder(args);

// Veritabanı bağlantısı
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite("Data Source=merkezKasa.db"));

var app = builder.Build();

// 1. Durum Testi
app.MapGet("/mesaj", () => "API servisi basariyla calisiyor.");

// 2. Yeni Kayıt Ekleme (POST)
app.MapPost("/hesap/ekle", async (HesapKaydi yeniKayit, AppDbContext db) =>
{
    db.HesapKayitlari.Add(yeniKayit);
    await db.SaveChangesAsync();
    return Results.Ok(yeniKayit);
});

// 3. Tüm Kayıtları Listeleme (GET)
app.MapGet("/hesap/liste", async (AppDbContext db) =>
{
    return await db.HesapKayitlari.ToListAsync();
});

app.Run();