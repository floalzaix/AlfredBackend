using Microsoft.EntityFrameworkCore.Migrations;

using System;

#nullable disable

namespace backend.dal.Migrations
{
    /// <inheritdoc />
    public partial class AddDeviceColorSupport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "SupportsColor",
                table: "CompatibleDevices",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.UpdateData(
                table: "CompatibleDevices",
                keyColumn: "Id",
                keyValue: new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000001"),
                column: "SupportsColor",
                value: false);

            migrationBuilder.UpdateData(
                table: "CompatibleDevices",
                keyColumn: "Id",
                keyValue: new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000002"),
                column: "SupportsColor",
                value: true);

            migrationBuilder.UpdateData(
                table: "CompatibleDevices",
                keyColumn: "Id",
                keyValue: new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000003"),
                column: "SupportsColor",
                value: false);

            migrationBuilder.UpdateData(
                table: "CompatibleDevices",
                keyColumn: "Id",
                keyValue: new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000004"),
                column: "SupportsColor",
                value: false);

            migrationBuilder.UpdateData(
                table: "CompatibleDevices",
                keyColumn: "Id",
                keyValue: new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000005"),
                column: "SupportsColor",
                value: false);

            migrationBuilder.UpdateData(
                table: "CompatibleDevices",
                keyColumn: "Id",
                keyValue: new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000006"),
                column: "SupportsColor",
                value: false);

            migrationBuilder.UpdateData(
                table: "CompatibleDevices",
                keyColumn: "Id",
                keyValue: new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000007"),
                column: "SupportsColor",
                value: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SupportsColor",
                table: "CompatibleDevices");
        }
    }
}
