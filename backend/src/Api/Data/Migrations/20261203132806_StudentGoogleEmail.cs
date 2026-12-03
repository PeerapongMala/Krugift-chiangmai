using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class StudentGoogleEmail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GoogleEmail",
                table: "Students",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true,
                comment: "อีเมลของบัญชี Google ที่เชื่อมไว้ (อัปเดตทุกครั้งที่ล็อกอิน) · null = ยังไม่เชื่อม หรือเชื่อมก่อนระบบเริ่มเก็บอีเมล");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GoogleEmail",
                table: "Students");
        }
    }
}
