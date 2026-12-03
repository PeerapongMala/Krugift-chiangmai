using System.Security.Claims;
using Api.Auth;
using Api.Common;
using Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Api.Endpoints;

public record AddStudentRequest(string StudentCode, string? Title, string FirstName, string LastName, string? Nickname, int No);

public record EditStudentRequest(string? Title, string FirstName, string LastName, string? Nickname, int No);

/// นักเรียนในห้องเรียน · นักเรียนล็อกอินด้วย Google แล้วผูกกับรหัสนักเรียนเอง ครูไม่ต้องแจกรหัสอะไร
public static class StudentEndpoints
{
    public static void MapStudents(this WebApplication app)
    {
        var g = app.MapGroup("/api").RequireAuthorization(AuthSetup.Teacher);

        g.MapGet("/classrooms/{id:int}/students", async (int id, ClaimsPrincipal user, AppDbContext db) =>
        {
            if (await db.FindClassroom(user, id) is null) return Problems.NotFound("ห้องเรียนนี้");

            return Results.Ok(await db.EnrollmentsOf(user)
                .Where(e => e.ClassroomId == id)
                .OrderBy(e => e.No)
                .Select(e => new
                {
                    e.StudentId,
                    e.No,
                    e.Student.StudentCode,
                    e.Student.Title,
                    e.Student.FirstName,
                    e.Student.LastName,
                    e.Student.Nickname,
                    // ครูจะได้รู้ว่าใครยังไม่เคยเข้าระบบ จะได้ตามได้ถูกคน
                    HasGoogle = e.Student.GoogleSub != null,
                    // เห็นว่าเชื่อมกับอีเมลไหน ถ้ามีเพื่อนเชื่อมรหัสแทนจะได้รู้ว่าเป็นใคร
                    e.Student.GoogleEmail,
                    e.Student.LastLoginAt,
                    // ยกเลิกการเชื่อมครั้งล่าสุดที่ยังไม่กู้ · โชว์เฉพาะตอนนี้ไม่ได้เชื่อมอยู่ ครูจะได้กดกู้คืนได้
                    Unlinked = e.Student.GoogleSub != null
                        ? null
                        : db.GoogleUnlinks
                            .Where(u => u.StudentId == e.StudentId && u.RestoredAt == null)
                            .OrderByDescending(u => u.UnlinkedAt)
                            .Select(u => new { Email = u.GoogleEmail, At = u.UnlinkedAt })
                            .FirstOrDefault(),
                })
                .ToListAsync());
        });

        g.MapPost("/classrooms/{id:int}/students", async (int id, AddStudentRequest req, ClaimsPrincipal user, AppDbContext db) =>
        {
            var error = Validate.StudentCode(req.StudentCode)
                        ?? Validate.OptionalName(req.Title, "คำนำหน้า")
                        ?? Validate.Name(req.FirstName, "ชื่อนักเรียน")
                        ?? Validate.Name(req.LastName, "นามสกุลนักเรียน")
                        ?? Validate.OptionalName(req.Nickname, "ชื่อเล่น")
                        ?? Validate.No(req.No);
            if (error is not null) return Problems.Invalid(error);

            if (await db.FindClassroom(user, id) is null) return Problems.NotFound("ห้องเรียนนี้");

            if (await db.Enrollments.AnyAsync(e => e.ClassroomId == id && e.No == req.No))
                return Problems.Conflict($"มีนักเรียนเลขที่ {req.No} ในห้องนี้แล้ว");

            // รหัสนักเรียน unique ทั้งโรงเรียนและใช้ข้ามภาคเรียน ถ้ามีอยู่แล้วให้ดึงคนเดิมมาเข้าห้อง
            // ไม่สร้างซ้ำ ไม่งั้นประวัติคะแนนของเด็กคนเดียวจะแตกเป็นหลายคน
            var code = req.StudentCode.Trim();
            var student = await db.Students.FirstOrDefaultAsync(s => s.StudentCode == code);

            if (student is null)
            {
                student = new Student
                {
                    StudentCode = code,
                    Title = req.Title?.Trim() ?? "",
                    FirstName = req.FirstName.Trim(),
                    LastName = req.LastName.Trim(),
                    Nickname = req.Nickname?.Trim() ?? "",
                };
                db.Students.Add(student);
                await db.SaveChangesAsync();
            }
            else if (await db.Enrollments.AnyAsync(e => e.ClassroomId == id && e.StudentId == student.Id))
            {
                return Problems.Conflict("นักเรียนรหัสนี้อยู่ในห้องนี้แล้ว");
            }

            db.Enrollments.Add(new Enrollment { ClassroomId = id, StudentId = student.Id, No = req.No });
            await db.SaveChangesAsync();

            return Results.Ok(new
            {
                StudentId = student.Id,
                student.StudentCode,
                student.Title,
                student.FirstName,
                student.LastName,
                student.Nickname,
                req.No,
                HasGoogle = student.GoogleSub != null,
                student.GoogleEmail,
                student.LastLoginAt,
            });
        });

        // ต้องระบุห้องด้วย เพราะนักเรียนคนเดียวอยู่ได้หลายห้องและมีเลขที่คนละตัวในแต่ละห้อง
        g.MapPatch("/classrooms/{classroomId:int}/students/{id:int}",
            async (int classroomId, int id, EditStudentRequest req, ClaimsPrincipal user, AppDbContext db) =>
        {
            var error = Validate.OptionalName(req.Title, "คำนำหน้า")
                        ?? Validate.Name(req.FirstName, "ชื่อนักเรียน")
                        ?? Validate.Name(req.LastName, "นามสกุลนักเรียน")
                        ?? Validate.OptionalName(req.Nickname, "ชื่อเล่น")
                        ?? Validate.No(req.No);
            if (error is not null) return Problems.Invalid(error);

            var enrollment = await db.EnrollmentsOf(user)
                .Include(e => e.Student)
                .FirstOrDefaultAsync(e => e.ClassroomId == classroomId && e.StudentId == id);
            if (enrollment is null) return Problems.NotFound("นักเรียนคนนี้ในห้องนี้");

            if (await db.Enrollments.AnyAsync(e =>
                    e.ClassroomId == classroomId && e.No == req.No && e.StudentId != id))
                return Problems.Conflict($"มีนักเรียนเลขที่ {req.No} ในห้องนี้แล้ว");

            enrollment.Student.Title = req.Title?.Trim() ?? "";
            enrollment.Student.FirstName = req.FirstName.Trim();
            enrollment.Student.LastName = req.LastName.Trim();
            enrollment.Student.Nickname = req.Nickname?.Trim() ?? "";
            enrollment.No = req.No;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        g.MapDelete("/classrooms/{classroomId:int}/students/{studentId:int}",
            async (int classroomId, int studentId, ClaimsPrincipal user, AppDbContext db) =>
            {
                var enrollment = await db.EnrollmentsOf(user)
                    .FirstOrDefaultAsync(e => e.ClassroomId == classroomId && e.StudentId == studentId);
                if (enrollment is null) return Problems.NotFound("นักเรียนคนนี้ในห้องนี้");

                // เอาออกจากห้องเท่านั้น ไม่ลบตัวนักเรียน เพราะยังมีคะแนนภาคเรียนอื่นผูกอยู่
                db.Enrollments.Remove(enrollment);
                await db.SaveChangesAsync();
                return Results.NoContent();
            });

        // ยกเลิกการผูกบัญชี Google — ใช้ตอนเด็กผูกผิดบัญชี หรือมีคนอื่นเผลอไปผูกรหัสของเด็กคนนี้
        g.MapPost("/students/{id:int}/unlink", async (int id, ClaimsPrincipal user, AppDbContext db) =>
        {
            var enrollment = await db.EnrollmentsOf(user)
                .Include(e => e.Student)
                .FirstOrDefaultAsync(e => e.StudentId == id);
            if (enrollment is null) return Problems.NotFound("นักเรียนคนนี้");

            if (enrollment.Student.GoogleSub is not { } sub)
                return Problems.Invalid("นักเรียนคนนี้ยังไม่ได้เชื่อมบัญชี Google");

            var student = enrollment.Student;
            db.GoogleUnlinks.Add(new GoogleUnlink
            {
                StudentId = student.Id,
                GoogleSub = sub,
                GoogleEmail = student.GoogleEmail,
                LastLoginAt = student.LastLoginAt,
                TeacherId = user.UserId(),
            });
            student.GoogleSub = null;
            student.GoogleEmail = null;
            student.LastLoginAt = null;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // กู้คืนการเชื่อมจากประวัติ ใช้ตอนครูกดยกเลิกผิดคน
        g.MapPost("/students/{id:int}/relink", async (int id, ClaimsPrincipal user, AppDbContext db) =>
        {
            var enrollment = await db.EnrollmentsOf(user)
                .Include(e => e.Student)
                .FirstOrDefaultAsync(e => e.StudentId == id);
            if (enrollment is null) return Problems.NotFound("นักเรียนคนนี้");

            var student = enrollment.Student;
            if (student.GoogleSub is not null)
                return Problems.Conflict("นักเรียนคนนี้เชื่อมบัญชี Google อยู่แล้ว ต้องยกเลิกการเชื่อมก่อนจึงจะกู้คืนได้");

            var log = await db.GoogleUnlinks
                .Where(u => u.StudentId == id && u.RestoredAt == null)
                .OrderByDescending(u => u.UnlinkedAt)
                .FirstOrDefaultAsync();
            if (log is null) return Problems.NotFound("ประวัติการเชื่อมของนักเรียนคนนี้");

            // ระหว่างนั้นบัญชีเดิมอาจไปเชื่อมกับนักเรียนคนอื่นแล้ว (เช่น คนที่เข้าผิดไปเชื่อมรหัสของตัวเอง)
            if (await db.Students.AnyAsync(s => s.GoogleSub == log.GoogleSub))
                return Problems.Conflict("บัญชี Google นี้เชื่อมกับนักเรียนคนอื่นไปแล้ว กู้คืนไม่ได้");

            student.GoogleSub = log.GoogleSub;
            student.GoogleEmail = log.GoogleEmail;
            student.LastLoginAt = log.LastLoginAt;
            log.RestoredAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }
}
