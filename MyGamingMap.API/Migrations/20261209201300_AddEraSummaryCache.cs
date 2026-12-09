using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyGamingMap.API.Migrations;

public partial class AddEraSummaryCache : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "era_summary_cache",
            columns: table => new
            {
                map_hash = table.Column<string>(
                    type: "character varying(64)",
                    maxLength: 64,
                    nullable: false),
                job_id = table.Column<Guid>(
                    type: "uuid",
                    nullable: false),
                status = table.Column<string>(
                    type: "character varying(16)",
                    maxLength: 16,
                    nullable: false),
                results_json = table.Column<string>(
                    type: "jsonb",
                    nullable: true),
                created_at = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
                updated_at = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_era_summary_cache", x => x.map_hash);
            });

        migrationBuilder.CreateIndex(
            name: "ix_era_summary_cache_job_id",
            table: "era_summary_cache",
            column: "job_id",
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "era_summary_cache");
    }
}
