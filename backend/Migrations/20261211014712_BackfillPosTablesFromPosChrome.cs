using KasseAPI_Final.Services.PosTables;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KasseAPI_Final.Migrations
{
    /// <summary>
    /// Seeds pos_tables from posChrome once. Schema lives in AddPosTables.
    /// Down removes every pos_tables row; Phase A has no other writer.
    /// </summary>
    public partial class BackfillPosTablesFromPosChrome : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(PosTableBackfillSql.InsertMissing);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(PosTableBackfillSql.DeleteAll);
        }
    }
}
