using System.Security.Claims;
using Api.Auth;
using Api.Common;
using Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Api.Endpoints;

/// <summary>
/// แก้คะแนนหนึ่งช่อง
///   Absent = true      → ขาดสอบ (ไม่สนค่าอื่น)
///   RawValue มีค่า     → คะแนนจริง · Value ว่าง = ให้ระบบคิดเป็นให้ตามทศนิยมของรายการ · Value มีค่า = ครูพิมพ์ทับเอง
///   ทั้งคู่ว่าง         → ล้างช่องเป็นว่าง
/// Expected* = ค่าที่ครูเห็นอยู่บนหน้าจอตอนกดแก้ · ถ้าไม่ตรงกับในฐานข้อมูลจะตอบ 409 แทนที่จะทับของคนอื่นเงียบ ๆ
/// </summary>
public record SetScoreRequest(
    int ItemId,
    int StudentId,
    decimal? Value,
    decimal? Expected,
    decimal? RawValue = null,
    bool Absent = false,
    decimal? ExpectedRaw = null,
    bool ExpectedAbsent = false);

/// ตารางคะแนน · แก้ทีละช่องและเขียน ScoreAudit ทุกครั้งตามกฎโปรเจกต์
public static class ScoreEndpoints
{
    public static void MapScores(this WebApplication app)
    {
        var g = app.MapGroup("/api").RequireAuthorization(AuthSetup.Teacher);

        // ตารางทั้งห้องในคำขอเดียว ฝั่งเว็บจะได้ไม่ต้องยิงทีละช่อง
        g.MapGet("/classrooms/{id:int}/scores", async (int id, ClaimsPrincipal user, AppDbContext db) =>
        {
            var classroom = await db.FindClassroom(user, id);
            if (classroom is null) return Problems.NotFound("ห้องเรียนนี้");

            var items = await db.ItemsOf(user)
                .Where(i => i.ClassroomId == id)
                .OrderBy(i => i.SortOrder).ThenBy(i => i.Id)
                .Select(i => new { i.Id, i.Name, i.MaxScore, i.TeacherOnly, i.RawMaxScore, i.Decimals })
                .ToListAsync();

            var students = await db.EnrollmentsOf(user)
                .Where(e => e.ClassroomId == id)
                .OrderBy(e => e.No)
                .Select(e => new { e.StudentId, e.No, e.Student.StudentCode, e.Student.FirstName, e.Student.LastName })
                .ToListAsync();

            var itemIds = items.Select(i => i.Id).ToList();
            var scores = await db.Scores
                .Where(s => itemIds.Contains(s.ItemId) && (s.Value != null || s.RawValue != null || s.Absent))
                .Select(s => new { s.ItemId, s.StudentId, s.Value, s.RawValue, s.Absent })
                .ToListAsync();

            // termId ไว้ให้หน้าเว็บลิงก์ไปจัดการรายการคะแนนของภาคเรียนได้ตอนที่ห้องยังไม่มีรายการ
            return Results.Ok(new { classroom.TermId, items, students, scores });
        });

        g.MapPut("/scores", async (SetScoreRequest req, ClaimsPrincipal user, AppDbContext db) =>
        {
            var item = await db.FindItem(user, req.ItemId);
            if (item is null) return Problems.NotFound("รายการคะแนนนี้");

            // นักเรียนต้องอยู่ในห้องเดียวกับรายการนี้ ไม่งั้นจะให้คะแนนข้ามห้องได้
            var enrolled = await db.EnrollmentsOf(user)
                .AnyAsync(e => e.ClassroomId == item.ClassroomId && e.StudentId == req.StudentId);
            if (!enrolled) return Problems.NotFound("นักเรียนคนนี้ในห้องนี้");

            var (next, error) = NextState(item, req);
            if (error is not null) return Problems.Invalid(error);

            var score = await db.Scores.FirstOrDefaultAsync(s => s.ItemId == req.ItemId && s.StudentId == req.StudentId);
            var current = score is null ? ScoreState.Missing : ScoreState.Of(score);

            // กันครูสองคนแก้ช่องเดียวกันพร้อมกันแล้วคนหลังทับคนแรกโดยไม่มีใครรู้
            if (current != new ScoreState(req.Expected, req.ExpectedRaw, req.ExpectedAbsent))
                return Problems.Conflict($"คะแนนช่องนี้ถูกแก้ไปแล้วเป็น {Describe(current)} กรุณารีเฟรชแล้วลองใหม่");

            if (score is null)
            {
                score = new Score { ItemId = req.ItemId, StudentId = req.StudentId };
                db.Scores.Add(score);
            }

            if (ScoreWriter.Set(db, score, next, user.UserId(), DateTime.UtcNow)) await db.SaveChangesAsync();

            return Results.Ok(new { req.ItemId, req.StudentId, score.Value, score.RawValue, score.Absent });
        });

        // ประวัติการแก้คะแนนของช่องหนึ่ง — ไว้ใช้ตอนเด็กท้วงว่าคะแนนไม่ตรง
        g.MapGet("/scores/audits", async (int itemId, int studentId, ClaimsPrincipal user, AppDbContext db) =>
        {
            if (await db.FindItem(user, itemId) is null) return Problems.NotFound("รายการคะแนนนี้");

            var audits = await db.ScoreAudits
                .Where(a => a.ItemId == itemId && a.StudentId == studentId)
                .OrderByDescending(a => a.At)
                .Take(50)
                .ToListAsync();

            // ScoreAudit ตั้งใจไม่มี FK เพื่อให้ประวัติอยู่ต่อแม้ลบครูหรือรายการไปแล้ว จึงต้องหาชื่อครูเอง
            var teacherIds = audits.Select(a => a.TeacherId).Distinct().ToList();
            var teachers = await db.Teachers
                .Where(t => teacherIds.Contains(t.Id))
                .ToDictionaryAsync(t => t.Id, t => t.Name == "" ? t.Email : t.Name);

            return Results.Ok(audits.Select(a => new
            {
                a.Id,
                a.OldValue,
                a.NewValue,
                a.OldRawValue,
                a.NewRawValue,
                a.OldAbsent,
                a.NewAbsent,
                a.At,
                By = teachers.GetValueOrDefault(a.TeacherId, "ครูที่ถูกลบไปแล้ว"),
            }));
        });
    }

    /// แปลงคำขอเป็นสถานะใหม่ของช่อง พร้อมตรวจค่า · ตัวเลขคิดเป็นมาจาก ScoreMath ที่เดียว หน้าเว็บแค่แสดงตัวอย่าง
    static (ScoreState Next, string? Error) NextState(AssessmentItem item, SetScoreRequest req)
    {
        if (req.Absent) return (ScoreState.AbsentState, null);

        if (req.RawValue is { } raw)
        {
            if (item.RawMaxScore is not { } rawMax) return (default, "รายการนี้ไม่มีคะแนนจริง");
            if (Validate.Score(raw, rawMax) is { } rawError) return (default, rawError);

            var value = req.Value ?? ScoreMath.Scale(raw, rawMax, item.MaxScore, item.Decimals);
            return Validate.Score(value, item.MaxScore) is { } valueError
                ? (default, valueError)
                : (new ScoreState(value, raw, false), null);
        }

        return Validate.Score(req.Value, item.MaxScore) is { } error
            ? (default, error)
            : (new ScoreState(req.Value, null, false), null);
    }

    static string Describe(ScoreState s) =>
        s.Absent ? "ขาดสอบ"
        : s.Value is null && s.RawValue is null ? "ว่าง"
        : s.RawValue is { } raw ? $"{raw:0.##} → {s.Value:0.##}"
        : $"{s.Value:0.##}";
}
