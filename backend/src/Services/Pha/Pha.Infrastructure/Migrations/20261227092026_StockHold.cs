using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pha.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class StockHold : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "HeldUntil",
                table: "dispense_orders",
                type: "datetime(6)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HeldUntil",
                table: "dispense_orders");
        }
    }
}
