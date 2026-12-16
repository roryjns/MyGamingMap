using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MyGamingMap.API.Data;

#nullable disable

namespace MyGamingMap.API.Migrations;

[DbContext(typeof(MyGamingMapContext))]
[Migration("20261215170000_AllowDuplicateCompanyNames")]
public partial class AllowDuplicateCompanyNames : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_companies_name",
            table: "companies");

        migrationBuilder.CreateIndex(
            name: "ix_companies_name",
            table: "companies",
            column: "name");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_companies_name",
            table: "companies");

        migrationBuilder.CreateIndex(
            name: "ix_companies_name",
            table: "companies",
            column: "name",
            unique: true);
    }
}
