using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WhatsAppEnterpriseBot.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantActivationToken : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ActivationToken",
                table: "Tenants",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ActivationToken",
                table: "Tenants");
        }
    }
}
