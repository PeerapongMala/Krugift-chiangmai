using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class MergeRawItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "Value",
                table: "Scores",
                type: "numeric(6,2)",
                precision: 6,
                scale: 2,
                nullable: true,
                comment: "คะแนนที่ได้ (คิดเป็นแล้ว) · null = ยังไม่ได้กรอก · ห้ามเกินคะแนนเต็ม (ตรวจในแอป)",
                oldClrType: typeof(decimal),
                oldType: "numeric(6,2)",
                oldPrecision: 6,
                oldScale: 2,
                oldNullable: true,
                oldComment: "คะแนนที่ได้ · null = ยังไม่ได้กรอก · ห้ามเกินคะแนนเต็ม (ตรวจในแอป)");

            migrationBuilder.AddColumn<bool>(
                name: "Absent",
                table: "Scores",
                type: "boolean",
                nullable: false,
                defaultValue: false,
                comment: "ขาดสอบ · Value/RawValue เป็น null · ไม่นับในคะแนนรวม");

            migrationBuilder.AddColumn<decimal>(
                name: "RawValue",
                table: "Scores",
                type: "numeric(6,2)",
                precision: 6,
                scale: 2,
                nullable: true,
                comment: "คะแนนจริงก่อนคิดเป็น (เช่น 34 จาก 40) · ใช้กับรายการที่มี RawMaxScore · null = ไม่มี");

            migrationBuilder.AddColumn<bool>(
                name: "NewAbsent",
                table: "ScoreAudits",
                type: "boolean",
                nullable: false,
                defaultValue: false,
                comment: "ขาดสอบหลังแก้");

            migrationBuilder.AddColumn<decimal>(
                name: "NewRawValue",
                table: "ScoreAudits",
                type: "numeric(6,2)",
                precision: 6,
                scale: 2,
                nullable: true,
                comment: "คะแนนจริงหลังแก้");

            migrationBuilder.AddColumn<bool>(
                name: "OldAbsent",
                table: "ScoreAudits",
                type: "boolean",
                nullable: false,
                defaultValue: false,
                comment: "ขาดสอบก่อนแก้");

            migrationBuilder.AddColumn<decimal>(
                name: "OldRawValue",
                table: "ScoreAudits",
                type: "numeric(6,2)",
                precision: 6,
                scale: 2,
                nullable: true,
                comment: "คะแนนจริงก่อนแก้");

            migrationBuilder.AddColumn<int>(
                name: "Decimals",
                table: "Items",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                comment: "ทศนิยมของคะแนนที่คิดเป็น ใช้ตอนครูแก้คะแนนจริงในเว็บแล้วระบบคิดให้ (0-2)");

            migrationBuilder.AddColumn<decimal>(
                name: "RawMaxScore",
                table: "Items",
                type: "numeric(6,2)",
                precision: 6,
                scale: 2,
                nullable: true,
                comment: "คะแนนจริงเต็ม (เช่น 40) ก่อนคิดเป็น MaxScore · null = รายการคอลัมน์เดียว · ไม่นับในคะแนนรวม");

            migrationBuilder.AddColumn<bool>(
                name: "ShowRaw",
                table: "Items",
                type: "boolean",
                nullable: false,
                defaultValue: false,
                comment: "true = นักเรียนเห็นคะแนนจริงเป็นบรรทัดรองใต้คะแนนที่คิดเป็นแล้ว");

            // ---------- รวมคู่เดิม: รายการคะแนนดิบ → RawMaxScore/RawValue ของรายการที่หารแล้ว ----------
            // คู่ = ห้องเดียวกัน และ SourceKey ของคะแนนดิบ = SourceKey ของคู่ + " (คะแนนดิบ)" (ตามที่ parser เดิมตั้ง)
            // คะแนนไม่หาย · คำถามย้ายไปผูกกับรายการรวม · ประวัติย้ายตามมาเป็นประวัติคะแนนจริง
            // ShowRaw = เดิมครูเปิดให้นักเรียนเห็นรายการคะแนนดิบไว้หรือไม่ (คงสิ่งที่ครูตั้งไว้)
            // คะแนนดิบที่หาคู่ไม่เจอ (ไม่ควรมี) ปล่อยไว้เป็นรายการเดี่ยวเหมือนเดิม
            migrationBuilder.Sql("""
                CREATE TEMP TABLE raw_pairs AS
                SELECT r."Id" AS raw_id, s."Id" AS item_id, r."MaxScore" AS raw_max, NOT r."TeacherOnly" AS show_raw
                FROM "Items" r
                JOIN "Items" s ON s."ClassroomId" = r."ClassroomId"
                              AND s."SourceKey" <> ''
                              AND r."SourceKey" = s."SourceKey" || ' (คะแนนดิบ)';
                """);
            migrationBuilder.Sql("""
                UPDATE "Items" s SET "RawMaxScore" = p.raw_max, "ShowRaw" = p.show_raw
                FROM raw_pairs p WHERE s."Id" = p.item_id;
                """);
            migrationBuilder.Sql("""
                INSERT INTO "Scores" ("ItemId", "StudentId", "Value", "RawValue", "Absent")
                SELECT p.item_id, sc."StudentId", NULL, sc."Value", false
                FROM "Scores" sc JOIN raw_pairs p ON sc."ItemId" = p.raw_id
                WHERE sc."Value" IS NOT NULL
                ON CONFLICT ("ItemId", "StudentId") DO UPDATE SET "RawValue" = EXCLUDED."RawValue";
                """);
            migrationBuilder.Sql("""
                UPDATE "Appeals" a SET "ItemId" = p.item_id FROM raw_pairs p WHERE a."ItemId" = p.raw_id;
                """);
            // ประวัติของคะแนนดิบเดิมกลายเป็นประวัติคะแนนจริง · Old/NewValue ว่างทั้งคู่ = ครั้งนั้นไม่ได้แก้คะแนนที่คิดเป็น
            migrationBuilder.Sql("""
                UPDATE "ScoreAudits" a
                SET "ItemId" = p.item_id, "OldRawValue" = a."OldValue", "NewRawValue" = a."NewValue",
                    "OldValue" = NULL, "NewValue" = NULL
                FROM raw_pairs p WHERE a."ItemId" = p.raw_id;
                """);
            migrationBuilder.Sql("""
                DELETE FROM "Scores" WHERE "ItemId" IN (SELECT raw_id FROM raw_pairs);
                DELETE FROM "Items" WHERE "Id" IN (SELECT raw_id FROM raw_pairs);
                """);
            // ทศนิยมของคะแนนที่คิดเป็น เดาจากคะแนนที่มีอยู่ (เทอม 1 ปัดเป็นจำนวนเต็มแล้ว = 0 · เทอม 2 = 1)
            migrationBuilder.Sql("""
                UPDATE "Items" i SET "Decimals" = d.dec
                FROM (
                    SELECT "ItemId", MAX(CASE WHEN "Value" = trunc("Value") THEN 0
                                              WHEN "Value" = round("Value", 1) THEN 1 ELSE 2 END) AS dec
                    FROM "Scores" WHERE "Value" IS NOT NULL GROUP BY "ItemId"
                ) d
                WHERE i."Id" = d."ItemId" AND i."RawMaxScore" IS NOT NULL;
                """);
            migrationBuilder.Sql("DROP TABLE raw_pairs;");
        }

        /// <inheritdoc />
        // ย้อนได้แค่โครงตาราง · การรวมคู่ย้อนกลับไม่ได้ (คะแนนจริงจะหายไปกับคอลัมน์) ถ้าต้องย้อนจริงให้กู้จาก backup ของ Neon
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Absent",
                table: "Scores");

            migrationBuilder.DropColumn(
                name: "RawValue",
                table: "Scores");

            migrationBuilder.DropColumn(
                name: "NewAbsent",
                table: "ScoreAudits");

            migrationBuilder.DropColumn(
                name: "NewRawValue",
                table: "ScoreAudits");

            migrationBuilder.DropColumn(
                name: "OldAbsent",
                table: "ScoreAudits");

            migrationBuilder.DropColumn(
                name: "OldRawValue",
                table: "ScoreAudits");

            migrationBuilder.DropColumn(
                name: "Decimals",
                table: "Items");

            migrationBuilder.DropColumn(
                name: "RawMaxScore",
                table: "Items");

            migrationBuilder.DropColumn(
                name: "ShowRaw",
                table: "Items");

            migrationBuilder.AlterColumn<decimal>(
                name: "Value",
                table: "Scores",
                type: "numeric(6,2)",
                precision: 6,
                scale: 2,
                nullable: true,
                comment: "คะแนนที่ได้ · null = ยังไม่ได้กรอก · ห้ามเกินคะแนนเต็ม (ตรวจในแอป)",
                oldClrType: typeof(decimal),
                oldType: "numeric(6,2)",
                oldPrecision: 6,
                oldScale: 2,
                oldNullable: true,
                oldComment: "คะแนนที่ได้ (คิดเป็นแล้ว) · null = ยังไม่ได้กรอก · ห้ามเกินคะแนนเต็ม (ตรวจในแอป)");
        }
    }
}
