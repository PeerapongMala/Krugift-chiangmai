using System.Security.Claims;
using Api.Auth;
using Api.Common;
using Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace Api.Endpoints;

/// Classroom = ชื่อห้อง (เช่น ม.1/1) เหมือนหน้าดูคะแนนด่วน · ต้องตรงครบทั้ง 3 อย่างถึงผูกได้
public record ClaimRequest(string Classroom, int No, string StudentCode);

public static class AuthEndpoints
{
    public static void MapAuth(this WebApplication app)
    {
        var g = app.MapGroup("/api/auth");

        g.MapGet("/me", async (HttpContext http) =>
        {
            if (http.User.Identity?.IsAuthenticated == true)
                return Results.Ok(new
                {
                    role = http.User.FindFirstValue(ClaimTypes.Role),
                    name = http.User.FindFirstValue(ClaimTypes.Name),
                    isOwner = http.User.IsOwner(),
                });

            // ล็อกอิน Google แล้วแต่ยังไม่ได้ผูกกับนักเรียน
            var ext = await http.AuthenticateAsync(AuthSetup.External);
            return ext.Succeeded
                ? Results.Ok(new { role = "pending", name = ext.Principal.FindFirstValue(ClaimTypes.Email), isOwner = false })
                : Results.Unauthorized();
        });

        g.MapGet("/google", async (HttpContext http, IAuthenticationSchemeProvider schemes) =>
        {
            if (await schemes.GetSchemeAsync("Google") is null)
                return Results.Problem("ยังไม่ได้ตั้งค่า Google login", statusCode: 503);

            // ล้าง cookie ชั่วคราวของรอบก่อน กันสถานะค้างจากการล็อกอินที่ทำไม่จบ
            await http.SignOutAsync(AuthSetup.External);
            return Results.Challenge(new AuthenticationProperties { RedirectUri = "/api/auth/google/done" }, ["Google"]);
        });

        g.MapGet("/google/done", async (HttpContext http, AppDbContext db) =>
        {
            var ext = await http.AuthenticateAsync(AuthSetup.External);
            if (!ext.Succeeded) return Results.Redirect("/login?error=google");

            var email = ext.Principal.FindFirstValue(ClaimTypes.Email)?.ToLowerInvariant();
            var sub = ext.Principal.FindFirstValue(ClaimTypes.NameIdentifier)!;

            var teacher = email is null ? null : await db.Teachers.FirstOrDefaultAsync(t => t.Email == email);
            if (teacher is not null)
            {
                // เก็บชื่อจาก Google ไว้แสดงผล จะได้ไม่ต้องโชว์อีเมลเปล่า ๆ
                var displayName = ext.Principal.FindFirstValue(ClaimTypes.Name);
                if (!string.IsNullOrWhiteSpace(displayName) && teacher.Name != displayName)
                {
                    teacher.Name = displayName;
                    await db.SaveChangesAsync();
                }

                await SignIn(http, AuthSetup.Teacher, teacher.Id,
                    teacher.Name is "" ? teacher.Email : teacher.Name, teacher.Role is TeacherRole.Owner);
                return Results.Redirect("/teacher");
            }

            var student = await db.Students.FirstOrDefaultAsync(s => s.GoogleSub == sub);
            if (student is not null)
            {
                await SignIn(http, AuthSetup.Student, student.Id, $"{student.FirstName} {student.LastName}");
                return Results.Redirect("/student");
            }

            return Results.Redirect("/claim"); // เก็บ External cookie ไว้ใช้ตอน claim
        });

        // ห้อง + เลขที่ สำหรับหน้าเชื่อมบัญชี · ทุกภาคเรียน ไม่ขึ้นกับสวิตช์ดูคะแนนด่วน
        // ครูปิดดูคะแนนด่วนแล้ว เด็กก็ยังต้องเชื่อมบัญชีได้ · เปิดให้เฉพาะคนที่ผ่าน Google มาแล้ว
        g.MapGet("/claim/classrooms", async (HttpContext http, AppDbContext db) =>
        {
            var ext = await http.AuthenticateAsync(AuthSetup.External);
            return ext.Succeeded ? Results.Ok(await RoomOptions.ListAsync(db.Classrooms)) : Results.Unauthorized();
        });

        // ผูกบัญชี Google กับนักเรียนครั้งแรก — ห้อง + เลขที่ + รหัสนักเรียน ต้องตรงครบ
        // รหัสอย่างเดียวไม่พอ: เพื่อนที่รู้รหัสจะผูกก่อนแล้วเห็นคะแนนได้ตลอด ส่วนเจ้าตัวผูกไม่ได้
        // พิมพ์รหัสผิดไปตรงกับคนอื่นก็ผูกไม่ได้ เพราะห้อง/เลขที่ไม่ตรง จึงไม่ต้องให้พิมพ์รหัสซ้ำ
        // กันคนไล่เดาด้วย LookupLockout ที่นับเฉพาะครั้งที่กรอกผิด (ต่อบัญชี Google) ไม่ใช่ rate limit ทุกคำขอ
        // เพราะทั้งโรงเรียนออกเน็ต IP เดียวกัน ครูให้ทั้งห้องเชื่อมพร้อมกัน คนที่ 11 จะโดนบล็อกทั้งที่กรอกถูก
        g.MapPost("/claim", async (ClaimRequest req, HttpContext http, AppDbContext db, LookupLockout lockout) =>
        {
            var ext = await http.AuthenticateAsync(AuthSetup.External);
            if (!ext.Succeeded) return Results.Unauthorized();
            var sub = ext.Principal.FindFirstValue(ClaimTypes.NameIdentifier)!;

            // นับต่อบัญชี Google ไม่ใช่ต่อ IP: ครูให้ทั้งห้อง 45 คนเชื่อมพร้อมกันในคาบผ่าน Wi‑Fi โรงเรียน
            // ถ้านับต่อ IP เด็กพิมพ์ผิดรวมกันครบ 10 ครั้งจะบล็อกทั้งห้อง · ต่อบัญชี คนพิมพ์ผิดโดนบล็อกแค่ตัวเอง
            // คนเดาต้องสมัคร Google ใหม่ทุก 10 ครั้ง และต้องตรงทั้งห้อง + เลขที่ + รหัส · prefix แยกจากยอดของหน้าดูคะแนนด่วน
            var lockKey = "claim:" + sub;
            var now = DateTime.UtcNow;
            if (lockout.IsLocked(lockKey, now))
                return Results.Problem("กรอกผิดหลายครั้งเกินไป กรุณารอสักครู่แล้วลองใหม่", statusCode: StatusCodes.Status429TooManyRequests);

            if (Validate.StudentCode(req.StudentCode) is { } error) return Problems.Invalid(error);
            var code = req.StudentCode.Trim();
            var room = req.Classroom?.Trim() ?? "";

            // ผิดตรงไหนก็ตอบข้อความเดียวกัน ไม่บอกว่าผิดช่องไหน กันคนไล่เดาทีละช่อง
            var student = room.Length == 0 ? null : await db.Enrollments
                .Where(e => e.Classroom.Name == room && e.No == req.No && e.Student.StudentCode == code)
                .Select(e => e.Student)
                .FirstOrDefaultAsync();
            if (student is null)
            {
                lockout.RecordFailure(lockKey, now);
                return Problems.Invalid("ข้อมูลไม่ตรงกับในระบบ กรุณาตรวจสอบห้อง เลขที่ และรหัสนักเรียนอีกครั้ง หรือติดต่อครู");
            }

            // กรอกถูกครบแล้วล้างยอดที่ผิดของบัญชีนี้ทิ้ง
            lockout.Clear(lockKey);

            // ถึงตรงนี้ได้แปลว่ากรอกถูกครบ 3 อย่าง · ถ้ามีบัญชีอื่นผูกไว้ก่อน อาจมีคนใช้รหัสของเจ้าตัว
            if (student.GoogleSub is not null && student.GoogleSub != sub)
                return Problems.Conflict("ข้อมูลนี้เชื่อมกับบัญชี Google อื่นไปแล้ว ถ้าคุณไม่ได้เป็นคนเชื่อม กรุณาแจ้งครูทันที");

            if (await db.Students.AnyAsync(s => s.GoogleSub == sub && s.Id != student.Id))
                return Problems.Conflict("บัญชี Google นี้เชื่อมกับนักเรียนคนอื่นไปแล้ว");

            student.GoogleSub = sub;
            await db.SaveChangesAsync();
            await SignIn(http, AuthSetup.Student, student.Id, $"{student.FirstName} {student.LastName}");
            return Results.Ok(new { role = AuthSetup.Student });
        }).RequireRateLimiting(AuthSetup.PublicLimit);

        g.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            await http.SignOutAsync(AuthSetup.External);
            return Results.NoContent();
        });

        if (app.Environment.IsDevelopment())
        {
            // ใช้ทดสอบบนเครื่องโดยไม่ต้องตั้ง Google OAuth — มีเฉพาะ Development
            g.MapPost("/dev-login", async (string email, HttpContext http, AppDbContext db) =>
            {
                var t = await db.Teachers.FirstOrDefaultAsync(x => x.Email == email.ToLowerInvariant());
                if (t is null) return Results.NotFound();
                await SignIn(http, AuthSetup.Teacher, t.Id, t.Email, t.Role is TeacherRole.Owner);
                return Results.Ok(new { role = AuthSetup.Teacher });
            });

            // ทดสอบสิทธิ์ฝั่งนักเรียนโดยไม่ต้องมีบัญชี Google
            g.MapPost("/dev-login-student", async (string studentCode, HttpContext http, AppDbContext db) =>
            {
                var s = await db.Students.FirstOrDefaultAsync(x => x.StudentCode == studentCode);
                if (s is null) return Results.NotFound();
                await SignIn(http, AuthSetup.Student, s.Id, $"{s.FirstName} {s.LastName}");
                return Results.Ok(new { role = AuthSetup.Student });
            });
        }
    }

    static async Task SignIn(HttpContext http, string role, int id, string name, bool isOwner = false)
    {
        await http.SignOutAsync(AuthSetup.External);
        await http.SignInAsync(role, id, name, isOwner);
    }
}
