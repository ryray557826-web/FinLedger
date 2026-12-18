using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinLedger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddModuleCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SYSTEM_MODULES",
                columns: table => new
                {
                    ModuleID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ModuleCode = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Icon = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Version = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    IsLicensed = table.Column<bool>(type: "bit", nullable: false),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    IsBuiltIn = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    AllowedRoles = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SYSTEM_MODULES", x => x.ModuleID);
                });

            migrationBuilder.CreateTable(
                name: "MODULE_FEATURES",
                columns: table => new
                {
                    FeatureID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ModuleID = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Route = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    ExternalUrl = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    Owner = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    IsBuiltIn = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MODULE_FEATURES", x => x.FeatureID);
                    table.ForeignKey(
                        name: "FK_MODULE_FEATURES_SYSTEM_MODULES_ModuleID",
                        column: x => x.ModuleID,
                        principalTable: "SYSTEM_MODULES",
                        principalColumn: "ModuleID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MODULE_FEATURES_ModuleID_Title",
                table: "MODULE_FEATURES",
                columns: new[] { "ModuleID", "Title" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SYSTEM_MODULES_DisplayName",
                table: "SYSTEM_MODULES",
                column: "DisplayName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SYSTEM_MODULES_ModuleCode",
                table: "SYSTEM_MODULES",
                column: "ModuleCode",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MODULE_FEATURES");

            migrationBuilder.DropTable(
                name: "SYSTEM_MODULES");
        }
    }
}
