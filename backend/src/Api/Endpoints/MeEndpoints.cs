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

        // ชื่อเต็ม + ชื่อเล่น โชว์หัวหน้าคะแนน เด็กจะได้เห็นว่าเข้าถูกคน (ชื่อใน cookie มีแค่ชื่อ-นามสกุล)
        g.MapGet("/profile", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var studentId = user.UserId();
            var profile = await db.Students
                .Where(s => s.Id == studentId)
                .Select(s => new { s.Title, s.FirstName, s.LastName, s.Nickname, s.StudentCode })
                .FirstOrDefaultAsync();
            return profile is null ? Problems.NotFound("ข้อมูลนักเรียน") : Results.Ok(profile);
        });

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
                    // รายการที่ครูตั้งไว้ว่าดูคนเดียว เด็กไม่เห็น
                    Items = e.Classroom.Items
                        .Where(i => !i.TeacherOnly)
                        .OrderBy(i => i.SortOrder).ThenBy(i => i.Id)
                        .Select(i => new
                        {
                            i.Id,
                            i.Name,
                            i.MaxScore,
                            i.RawMaxScore,
                            i.ShowRaw,
                            Score = db.Scores.FirstOrDefault(s => s.ItemId == i.Id && s.StudentId == studentId),
                        })
                        .ToList(),
                })
                .ToListAsync();

            return Results.Ok(enrollments.Select(e => new
            {
                e.ClassroomId,
                e.Classroom,
                e.Term,
                e.No,
                Items = ScoreLines.From(e.Items.Select(i => new ItemRow(i.Id, i.Name, i.MaxScore, i.RawMaxScore, i.ShowRaw,
                    i.Score?.Value, i.Score?.RawValue, i.Score?.Absent ?? false))),
            }));
        });
    }
}
