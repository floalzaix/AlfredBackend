using Microsoft.EntityFrameworkCore.Migrations;

using System;

#nullable disable

namespace backend.dal.Migrations
{
    /// <inheritdoc />
    public partial class AddRoutines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Routines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HouseholdId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    TriggerType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ScheduleTime = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    ScheduleDays = table.Column<int>(type: "integer", nullable: false),
                    TriggerDeviceId = table.Column<Guid>(type: "uuid", nullable: true),
                    TriggerReadingKey = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    TriggerOperator = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    TriggerValue = table.Column<double>(type: "double precision", nullable: true),
                    ThresholdWasMet = table.Column<bool>(type: "boolean", nullable: true),
                    LastScheduledFor = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Routines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Routines_Devices_TriggerDeviceId",
                        column: x => x.TriggerDeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Routines_Households_HouseholdId",
                        column: x => x.HouseholdId,
                        principalTable: "Households",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RoutineActions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RoutineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Power = table.Column<bool>(type: "boolean", nullable: true),
                    Brightness = table.Column<int>(type: "integer", nullable: true),
                    Color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    Position = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoutineActions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RoutineActions_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RoutineActions_Routines_RoutineId",
                        column: x => x.RoutineId,
                        principalTable: "Routines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RoutineConditions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RoutineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    Type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReadingKey = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Operator = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    Value = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    From = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    To = table.Column<TimeOnly>(type: "time without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoutineConditions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RoutineConditions_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_RoutineConditions_Routines_RoutineId",
                        column: x => x.RoutineId,
                        principalTable: "Routines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RoutineRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RoutineId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Origin = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TriggeredByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Results = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoutineRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RoutineRuns_Routines_RoutineId",
                        column: x => x.RoutineId,
                        principalTable: "Routines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RoutineActions_DeviceId",
                table: "RoutineActions",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_RoutineActions_RoutineId",
                table: "RoutineActions",
                column: "RoutineId");

            migrationBuilder.CreateIndex(
                name: "IX_RoutineConditions_DeviceId",
                table: "RoutineConditions",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_RoutineConditions_RoutineId",
                table: "RoutineConditions",
                column: "RoutineId");

            migrationBuilder.CreateIndex(
                name: "IX_RoutineRuns_RoutineId_StartedAt",
                table: "RoutineRuns",
                columns: new[] { "RoutineId", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Routines_HouseholdId",
                table: "Routines",
                column: "HouseholdId");

            migrationBuilder.CreateIndex(
                name: "IX_Routines_TriggerDeviceId",
                table: "Routines",
                column: "TriggerDeviceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RoutineActions");

            migrationBuilder.DropTable(
                name: "RoutineConditions");

            migrationBuilder.DropTable(
                name: "RoutineRuns");

            migrationBuilder.DropTable(
                name: "Routines");
        }
    }
}
