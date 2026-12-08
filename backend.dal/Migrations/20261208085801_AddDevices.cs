using Microsoft.EntityFrameworkCore.Migrations;

using System;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace backend.dal.Migrations
{
    /// <inheritdoc />
    public partial class AddDevices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CompatibleDevices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Manufacturer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Protocol = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompatibleDevices", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Devices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HouseholdId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoomId = table.Column<Guid>(type: "uuid", nullable: true),
                    CompatibleDeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Devices_CompatibleDevices_CompatibleDeviceId",
                        column: x => x.CompatibleDeviceId,
                        principalTable: "CompatibleDevices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Devices_Households_HouseholdId",
                        column: x => x.HouseholdId,
                        principalTable: "Households",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Devices_Rooms_RoomId",
                        column: x => x.RoomId,
                        principalTable: "Rooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.InsertData(
                table: "CompatibleDevices",
                columns: new[] { "Id", "IsActive", "Manufacturer", "Name", "Protocol", "Type" },
                values: new object[,]
                {
                    { new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000001"), true, "Lumina", "Ampoule connectée blanche", "Zigbee", "Light" },
                    { new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000002"), true, "Lumina", "Ampoule couleur RGB", "Wifi", "Light" },
                    { new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000003"), true, "Volta", "Volet roulant motorisé", "ZWave", "Shutter" },
                    { new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000004"), true, "Sensia", "Capteur température et humidité", "Zigbee", "Sensor" },
                    { new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000005"), true, "Sensia", "Sonde extérieure température et humidité", "Matter", "Sensor" },
                    { new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000006"), true, "Plugo", "Prise connectée avec mesure", "Mqtt", "Plug" },
                    { new Guid("8f1f5c2e-0001-4a6b-9c1d-000000000007"), true, "Calora", "Thermostat intelligent", "Matter", "Thermostat" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Devices_CompatibleDeviceId",
                table: "Devices",
                column: "CompatibleDeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_Devices_HouseholdId_Name",
                table: "Devices",
                columns: new[] { "HouseholdId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Devices_RoomId",
                table: "Devices",
                column: "RoomId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Devices");

            migrationBuilder.DropTable(
                name: "CompatibleDevices");
        }
    }
}
