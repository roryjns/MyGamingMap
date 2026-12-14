using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyGamingMap.API.Migrations
{
    /// <inheritdoc />
    public partial class AddProcessedPsnGamesCache : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "data_revision",
                table: "psn_player_data_cache",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "played_games_head_json",
                table: "psn_player_data_cache",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "played_games_total_count",
                table: "psn_player_data_cache",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "processed_games_json",
                table: "psn_player_data_cache",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "processed_games_version",
                table: "psn_player_data_cache",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "trophy_titles_head_json",
                table: "psn_player_data_cache",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "trophy_titles_total_count",
                table: "psn_player_data_cache",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "data_revision",
                table: "psn_player_data_cache");

            migrationBuilder.DropColumn(
                name: "played_games_head_json",
                table: "psn_player_data_cache");

            migrationBuilder.DropColumn(
                name: "played_games_total_count",
                table: "psn_player_data_cache");

            migrationBuilder.DropColumn(
                name: "processed_games_json",
                table: "psn_player_data_cache");

            migrationBuilder.DropColumn(
                name: "processed_games_version",
                table: "psn_player_data_cache");

            migrationBuilder.DropColumn(
                name: "trophy_titles_head_json",
                table: "psn_player_data_cache");

            migrationBuilder.DropColumn(
                name: "trophy_titles_total_count",
                table: "psn_player_data_cache");
        }
    }
}
