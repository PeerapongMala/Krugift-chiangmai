using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class StudentLastLogin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LastLoginAt",
                table: "Students",
                type: "timestamp with time zone",
                nullable: true,
                comment: "เวลาที่ล็อกอินด้วย Google ครั้งล่าสุด (UTC) · null = ยังไม่เคย หรือล็อกอินก่อนระบบเริ่มเก็บ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastLoginAt",
                table: "Students");
        }
    }
}
