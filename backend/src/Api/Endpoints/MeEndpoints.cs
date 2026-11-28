using System.Security.Claims;
using Api.Auth;
using Api.Common;
using Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Api.Endpoints;

/// ข้อมูลของนักเรียนที่ล็อกอินอยู่ · studentId มาจาก cookie claim เท่านั้น ไม่รับ id จาก URL หรือ body
public static class MeEndpoints
{
    public static void MapMe(this WebApplication app)
    {
        var g = app.MapGroup("/api/me").RequireAuthorization(AuthSetup.Student);

        // คะแนนทุกห้องที่ลงชื่อไว้ เรียงจากภาคเรียนล่าสุด
        g.MapGet("/scores", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var studentId = user.UserId();

            var enrollments = await db.Enrollments
                .Where(e => e.StudentId == studentId)
                .OrderByDescending(e => e.Classroom.Term.CreatedAt)
                .ThenBy(e => e.Classroom.Name)
                .Select(e => new
                {
                    e.ClassroomId,
                    Classroom = e.Classroom.Name,
                    Term = e.Classroom.Term.Name,
                    e.No,
                    // รายการที่ครูตั้งไว้ว่าดูคนเดียว (เช่น คะแนนดิบก่อนคิดเป็นคะแนนเก็บ) เด็กไม่เห็น
                    Items = e.Classroom.Items
                        .Where(i => !i.TeacherOnly)
                        .OrderBy(i => i.SortOrder).ThenBy(i => i.Id)
                        .Select(i => new ItemRow(
                            i.Id,
                            i.Name,
                            i.MaxScore,
                            i.SourceKey,
                            db.Scores
                                .Where(s => s.ItemId == i.Id && s.StudentId == studentId)
                                .Select(s => s.Value)
                                .FirstOrDefault()))
                        .ToList(),
                })
                .ToListAsync();

            // คะแนนจริงที่ครูเปิดให้เห็นถูกรวมเป็นบรรทัดรองของคู่ที่หารแล้ว (ScoreLines) ไม่แยกการ์ด
            return Results.Ok(enrollments.Select(e => new
            {
                e.ClassroomId,
                e.Classroom,
                e.Term,
                e.No,
                Items = ScoreLines.Fold(e.Items),
            }));
        });
    }
}
