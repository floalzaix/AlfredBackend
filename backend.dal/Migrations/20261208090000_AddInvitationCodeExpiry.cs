using Microsoft.EntityFrameworkCore.Migrations;

using System;

#nullable disable

namespace backend.dal.Migrations
{
    /// <inheritdoc />
    public partial class AddInvitationCodeExpiry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "InvitationCodeExpiresAt",
                table: "Households",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "InvitationCodeExpiresAt",
                table: "Households");
        }
    }
}
