using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bpm.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class SeniorityAndCategory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ExtraDays",
                table: "LeaveTypes",
                type: "TEXT",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Grant",
                table: "LeaveTypes",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "Manual");

            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "Forms",
                type: "TEXT",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateOnly>(
                name: "SeniorityDate",
                table: "Employees",
                type: "TEXT",
                nullable: true);

            // 內建流程的請假、銷假表單先幫忙分好類
            migrationBuilder.Sql("UPDATE Forms SET Category = '人事' WHERE FlowVersionId IN (-1, -2)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExtraDays",
                table: "LeaveTypes");

            migrationBuilder.DropColumn(
                name: "Grant",
                table: "LeaveTypes");

            migrationBuilder.DropColumn(
                name: "Category",
                table: "Forms");

            migrationBuilder.DropColumn(
                name: "SeniorityDate",
                table: "Employees");
        }
    }
}
