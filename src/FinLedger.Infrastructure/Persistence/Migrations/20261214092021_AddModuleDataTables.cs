using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinLedger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddModuleDataTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RuleKind",
                table: "ALERT_RULES",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "BudgetWarning");

            // Map the pre-existing rules onto the new evaluation kind so the
            // smart engine keeps raising the same alerts after the upgrade.
            migrationBuilder.Sql("UPDATE ALERT_RULES SET RuleKind = 'BudgetExceeded' WHERE RuleCode = 'BUDGET_EXCEEDED';");
            migrationBuilder.Sql("UPDATE ALERT_RULES SET RuleKind = 'CostSurgeQoQ' WHERE RuleCode = 'COST_SURGE_QOQ';");
            migrationBuilder.Sql("UPDATE ALERT_RULES SET RuleKind = 'PredictedOverrun' WHERE RuleCode = 'PREDICTED_OVERRUN';");
            migrationBuilder.Sql("UPDATE ALERT_RULES SET RuleKind = 'Custom' WHERE RuleCode IN ('AUDITOR_OBSERVATION', 'AUDITOR_DISCREPANCY');");
            migrationBuilder.Sql("UPDATE ALERT_RULES SET RuleKind = 'Custom' WHERE RuleCode NOT IN ('BUDGET_WARNING', 'BUDGET_EXCEEDED', 'COST_SURGE_QOQ', 'PREDICTED_OVERRUN');");

            migrationBuilder.CreateTable(
                name: "MODULE_TABLES",
                columns: table => new
                {
                    ModuleTableID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ModuleID = table.Column<int>(type: "int", nullable: false),
                    TableName = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MODULE_TABLES", x => x.ModuleTableID);
                    table.ForeignKey(
                        name: "FK_MODULE_TABLES_SYSTEM_MODULES_ModuleID",
                        column: x => x.ModuleID,
                        principalTable: "SYSTEM_MODULES",
                        principalColumn: "ModuleID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MODULE_TABLE_COLUMNS",
                columns: table => new
                {
                    ModuleTableColumnID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ModuleTableID = table.Column<int>(type: "int", nullable: false),
                    ColumnName = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    DataType = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    MaxLength = table.Column<int>(type: "int", nullable: false),
                    IsRequired = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    ReferenceTable = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ReferenceColumn = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MODULE_TABLE_COLUMNS", x => x.ModuleTableColumnID);
                    table.ForeignKey(
                        name: "FK_MODULE_TABLE_COLUMNS_MODULE_TABLES_ModuleTableID",
                        column: x => x.ModuleTableID,
                        principalTable: "MODULE_TABLES",
                        principalColumn: "ModuleTableID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MODULE_TABLE_COLUMNS_ModuleTableID_ColumnName",
                table: "MODULE_TABLE_COLUMNS",
                columns: new[] { "ModuleTableID", "ColumnName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MODULE_TABLES_ModuleID",
                table: "MODULE_TABLES",
                column: "ModuleID");

            migrationBuilder.CreateIndex(
                name: "IX_MODULE_TABLES_TableName",
                table: "MODULE_TABLES",
                column: "TableName",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MODULE_TABLE_COLUMNS");

            migrationBuilder.DropTable(
                name: "MODULE_TABLES");

            migrationBuilder.DropColumn(
                name: "RuleKind",
                table: "ALERT_RULES");
        }
    }
}
