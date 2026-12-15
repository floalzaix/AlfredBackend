using Microsoft.EntityFrameworkCore.Migrations;

using System;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace backend.dal.Migrations
{
    /// <inheritdoc />
    public partial class AddAppliances : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Cycle",
                table: "RoutineActions",
                type: "character varying(8)",
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Program",
                table: "RoutineActions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Target",
                table: "RoutineActions",
                type: "double precision",
                nullable: true);

            migrationBuilder.InsertData(
                table: "CompatibleDevices",
                columns: new[] { "Id", "IsActive", "Manufacturer", "Name", "Protocol", "SupportsColor", "Type" },
                values: new object[,]
                {
                    { new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000008"), true, "Frigeo", "Réfrigérateur connecté", "Wifi", false, "Fridge" },
                    { new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000009"), true, "Lavio", "Lave-linge connecté", "Wifi", false, "WashingMachine" },
                    { new Guid("8f1f5c2e-0001-4a6b-9c1d-00000000000a"), true, "Lavio", "Lave-vaisselle connecté", "Wifi", false, "Dishwasher" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "CompatibleDevices",
                keyColumn: "Id",
                keyValue: new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000008"));

            migrationBuilder.DeleteData(
                table: "CompatibleDevices",
                keyColumn: "Id",
                keyValue: new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000009"));

            migrationBuilder.DeleteData(
                table: "CompatibleDevices",
                keyColumn: "Id",
                keyValue: new Guid("8f1f5c2e-0001-4a6b-9c1d-00000000000a"));

            migrationBuilder.DropColumn(
                name: "Cycle",
                table: "RoutineActions");

            migrationBuilder.DropColumn(
                name: "Program",
                table: "RoutineActions");

            migrationBuilder.DropColumn(
                name: "Target",
                table: "RoutineActions");
        }
    }
}
