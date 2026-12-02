using Microsoft.EntityFrameworkCore;

namespace ApiProjesi.Models;

public class AppDbContext : DbContext
{
    public DbSet<HesapKaydi> HesapKayitlari { get; set; }

    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }
}