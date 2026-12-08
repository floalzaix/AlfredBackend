using System;
using Microsoft.EntityFrameworkCore.Migrations;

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
