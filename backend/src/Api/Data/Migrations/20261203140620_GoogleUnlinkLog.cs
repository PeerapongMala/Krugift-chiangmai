using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class GoogleUnlinkLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GoogleUnlinks",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false, comment: "รหัสภายในระบบ")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    StudentId = table.Column<int>(type: "integer", nullable: false, comment: "นักเรียนที่ถูกยกเลิกการเชื่อม (Students.Id)"),
                    GoogleSub = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, comment: "บัญชี Google ที่เคยเชื่อม (Google subject id) · ใช้กู้คืน"),
                    GoogleEmail = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, comment: "อีเมลของบัญชีนั้น · null = เชื่อมก่อนระบบเริ่มเก็บอีเมล"),
                    LastLoginAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "เวลาล็อกอินล่าสุดก่อนถูกยกเลิก (UTC)"),
                    TeacherId = table.Column<int>(type: "integer", nullable: false, comment: "ครูที่กดยกเลิก (Teachers.Id · อาจถูกลบไปแล้ว)"),
                    UnlinkedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "เวลาที่ยกเลิก (UTC)"),
                    RestoredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "เวลาที่กู้คืน (UTC) · null = ยังไม่กู้")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GoogleUnlinks", x => x.Id);
                },
                comment: "ประวัติการยกเลิกการเชื่อมบัญชี Google ของนักเรียน · ใช้กู้คืนการเชื่อม · ตั้งใจไม่มี FK");

            migrationBuilder.CreateIndex(
                name: "IX_GoogleUnlinks_StudentId",
                table: "GoogleUnlinks",
                column: "StudentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GoogleUnlinks");
        }
    }
}
