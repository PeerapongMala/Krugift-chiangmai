using Api.Auth;
using Api.Common;
using Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Api.Endpoints;

/// Classroom = ชื่อห้อง (เช่น ม.1/1) ไม่ใช่ id · ห้องชื่อเดียวกันในหลายภาคเรียนเลือกครั้งเดียว ได้ผลทุกวิชา
public record QuickScoreRequest(string Classroom, int No, string StudentCode);

/// <summary>
/// ดูคะแนนด่วนโดยไม่ต้องล็อกอิน — เลือกห้อง + เลขที่ แล้วพิมพ์รหัสนักเรียน
///
/// ข้อแลกเปลี่ยนที่ตกลงกับครูแล้ว: ทั้ง 3 อย่างเพื่อนร่วมห้องรู้กันได้ จึงดูคะแนนเพื่อนได้
/// ระดับเดียวกับประกาศคะแนนติดบอร์ด · แลกกับความเร็วที่ครูขอ
/// รั้วที่ใส่ไว้: อ่านอย่างเดียว · ผิดตรงไหนก็ตอบข้อความเดียวกัน · rate limit ·
/// ไม่สร้าง cookie · ครูปิดได้รายภาคเรียน (Term.PublicScores)
/// ไม่มี dropdown ชื่อ เพราะจะทำให้ใครก็เปิดดูรายชื่อเด็กทั้งห้องได้โดยไม่ต้องรู้อะไรเลย
/// </summary>
public static class PublicEndpoints
{
    // ตั้งใจใช้ข้อความเดียวทุกกรณี ไม่บอกว่าผิดช่องไหน กันคนไล่เดาทีละช่อง
    const string Mismatch = "ข้อมูลไม่ตรงกับในระบบ กรุณาตรวจสอบห้อง เลขที่ และรหัสนักเรียนอีกครั้ง";

    const string TooManyWrong = "กรอกผิดหลายครั้งเกินไป กรุณารอสักครู่แล้วลองใหม่";

    public static void MapPublic(this WebApplication app)
    {
        var g = app.MapGroup("/api/public");

        // ห้องสำหรับ dropdown พร้อมเลขที่ที่มีจริง · ไม่ส่งชื่อนักเรียนออกไปเด็ดขาด
        // รวมห้องชื่อเดียวกันของทุกภาคเรียนที่เปิดอยู่เป็นตัวเลือกเดียว เด็กคนเดียวกันอยู่ ม.1/6 ทั้งสองวิชา
        // ไม่ต้องให้เด็กรู้ว่าตัวเองอยู่ "ภาคเรียน" ไหน · ผลลัพธ์แยกให้เป็นรายวิชาเอง
        g.MapGet("/classrooms", async (AppDbContext db) =>
        {
            var rooms = await db.Classrooms
                .Where(c => c.Term.PublicScores)
                .Select(c => new { c.Name, Nos = c.Enrollments.Select(e => e.No).ToList() })
                .ToListAsync();

            return Results.Ok(rooms
                .GroupBy(r => r.Name)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => new { Name = g.Key, Nos = g.SelectMany(r => r.Nos).Distinct().Order().ToList() }));
        }).RequireRateLimiting(AuthSetup.PublicLimit);

        g.MapPost("/scores", async (QuickScoreRequest req, AppDbContext db, LookupLockout lockout, HttpContext http) =>
        {
            // นับเฉพาะครั้งที่กรอกผิด ไม่ใช่ทุกคำขอ เด็กทั้งห้องที่ออกเน็ต IP เดียวกันจะได้เปิดพร้อมกันได้
            var ip = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var now = DateTime.UtcNow;
            if (lockout.IsLocked(ip, now))
                return Results.Problem(TooManyWrong, statusCode: StatusCodes.Status429TooManyRequests);

            IResult Wrong()
            {
                lockout.RecordFailure(ip, now);
                return Problems.Invalid(Mismatch);
            }

            var code = req.StudentCode?.Trim() ?? "";
            if (Validate.StudentCode(code) is not null) return Wrong();

            var room = req.Classroom?.Trim() ?? "";
            if (room.Length == 0) return Wrong();

            // ทุกภาคเรียนที่เปิดอยู่ซึ่ง ห้อง + เลขที่ + รหัส ตรงกันครบ · ภาคเรียนใหม่สุดขึ้นก่อน
            // เด็กที่ย้ายห้องหรือเปลี่ยนเลขที่ระหว่างเทอม จะเห็นเฉพาะวิชาที่ตรงกับที่กรอก (ล็อกอินดูได้ครบ)
            var enrollments = await db.Enrollments
                .Where(e =>
                    e.Classroom.Name == room
                    && e.No == req.No
                    && e.Student.StudentCode == code
                    && e.Classroom.Term.PublicScores)
                .OrderByDescending(e => e.Classroom.Term.CreatedAt)
                .Select(e => new
                {
                    e.StudentId,
                    e.ClassroomId,
                    Term = e.Classroom.Term.Name,
                    Name = e.Student.FirstName + " " + e.Student.LastName,
                })
                .ToListAsync();
            if (enrollments.Count == 0) return Wrong();

            // กรอกถูกแล้วล้างยอดที่เคยผิดทิ้ง เด็กที่พิมพ์พลาดไปสองสามทีจะได้ไม่มียอดค้าง
            lockout.Clear(ip);

            var studentId = enrollments[0].StudentId;
            var classroomIds = enrollments.Select(e => e.ClassroomId).ToList();
            var items = await db.Items
                // รายการที่ครูดูคนเดียวไม่โผล่ในหน้าสาธารณะเช่นกัน
                .Where(i => classroomIds.Contains(i.ClassroomId) && !i.TeacherOnly)
                .OrderBy(i => i.SortOrder).ThenBy(i => i.Id)
                .Select(i => new
                {
                    i.Id,
                    i.ClassroomId,
                    i.Name,
                    i.MaxScore,
                    i.SourceKey,
                    Value = db.Scores
                        .Where(s => s.ItemId == i.Id && s.StudentId == studentId)
                        .Select(s => s.Value)
                        .FirstOrDefault(),
                })
                .ToListAsync();

            return Results.Ok(new
            {
                enrollments[0].Name,
                Classroom = room,
                // เลขที่ที่คนกรอกเข้ามาเอง ส่งกลับไปแสดงบนหน้าผล จะได้มั่นใจว่าเปิดถูกคน
                req.No,
                Terms = enrollments.Select(e =>
                {
                    // คะแนนจริงที่ครูเปิดให้เห็นถูกรวมเป็นบรรทัดรองของคู่ที่หารแล้ว (ScoreLines) ไม่แยกการ์ด
                    var mine = ScoreLines.Fold(items
                        .Where(i => i.ClassroomId == e.ClassroomId)
                        .Select(i => new ItemRow(i.Id, i.Name, i.MaxScore, i.SourceKey, i.Value))
                        .ToList());
                    // รวมเฉพาะรายการที่มีคะแนนแล้ว รายการที่ครูยังไม่ได้สอบไม่ถูกนับเป็นคะแนนที่หายไป
                    // ไม่นับคะแนนดิบที่หาคู่ไม่เจอ เพราะเป็นคะแนนสอบเดียวกับคู่ที่หารแล้ว นับด้วยจะนับซ้ำ
                    var counted = mine.Where(i => i.Value != null && !i.IsRaw).ToList();
                    return new
                    {
                        e.Term,
                        // ไม่ส่ง Id ออกหน้าสาธารณะ หน้านี้ไม่มีปุ่มสอบถาม
                        Items = mine.Select(i => new { i.Name, i.MaxScore, i.IsRaw, i.Value, i.Raw }),
                        Total = counted.Sum(i => i.Value ?? 0),
                        Full = counted.Sum(i => i.MaxScore),
                    };
                }),
            });
        }).RequireRateLimiting(AuthSetup.PublicLimit);
    }
}
