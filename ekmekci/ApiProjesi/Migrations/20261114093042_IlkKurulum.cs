using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ApiProjesi.Migrations;

/// <inheritdoc />
public partial class _20261114093042_IlkKurulum : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "HesapKayitlari",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                MusteriAdi = table.Column<string>(type: "TEXT", nullable: false),
                IslemTuru = table.Column<string>(type: "TEXT", nullable: false),
                Tutar = table.Column<decimal>(type: "TEXT", nullable: false),
                Tarih = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_HesapKayitlari", x => x.Id);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "HesapKayitlari");
    }
}
