using System.Security.Claims;
using Api.Auth;
using Api.Common;
using Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace Api.Endpoints;

/// ใช้รหัสนักเรียนอย่างเดียว (หน้าเว็บให้พิมพ์ซ้ำ 2 ช่องกันพิมพ์ผิด ตรวจฝั่งหน้าเว็บ)
public record ClaimRequest(string StudentCode);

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
                // บันทึกทุกครั้งที่ล็อกอิน คนที่เชื่อมไว้ก่อนระบบเก็บอีเมลจะได้มีอีเมลตั้งแต่ล็อกอินรอบถัดไป
                var studentEmail = StoredEmail(ext.Principal);
                if (studentEmail is not null && student.GoogleEmail != studentEmail)
                {
                    student.GoogleEmail = studentEmail;
                    await db.SaveChangesAsync();
                }

                await SignIn(http, AuthSetup.Student, student.Id, $"{student.FirstName} {student.LastName}");
                return Results.Redirect("/student");
            }

            return Results.Redirect("/claim"); // เก็บ External cookie ไว้ใช้ตอน claim
        });

        // ผูกบัญชี Google กับนักเรียนครั้งแรก — รหัสนักเรียนอย่างเดียว
        // เดิมต้องตรงห้อง + เลขที่ด้วย เอาออก (พ.ย. 2569): เลขที่เปลี่ยนได้กลางปี เด็กจะเชื่อมไม่ได้ทั้งที่รหัสถูก
        // ข้อเสียที่ยอมรับ: เพื่อนที่รู้รหัสผูกก่อนได้ → เจ้าตัวจะเจอข้อความ "ถูกเชื่อมกับบัญชีอื่นแล้ว" และครูกดยกเลิกการเชื่อมให้ได้
        // กันคนไล่เดาด้วย LookupLockout ที่นับเฉพาะครั้งที่กรอกผิด (ต่อบัญชี Google) ไม่ใช่ rate limit ทุกคำขอ
        // เพราะทั้งโรงเรียนออกเน็ต IP เดียวกัน ครูให้ทั้งห้องเชื่อมพร้อมกัน คนที่ 11 จะโดนบล็อกทั้งที่กรอกถูก
        g.MapPost("/claim", async (ClaimRequest req, HttpContext http, AppDbContext db, LookupLockout lockout) =>
        {
            var ext = await http.AuthenticateAsync(AuthSetup.External);
            if (!ext.Succeeded) return Results.Unauthorized();
            var sub = ext.Principal.FindFirstValue(ClaimTypes.NameIdentifier)!;

            // นับต่อบัญชี Google ไม่ใช่ต่อ IP: ครูให้ทั้งห้อง 45 คนเชื่อมพร้อมกันในคาบผ่าน Wi‑Fi โรงเรียน
            // ถ้านับต่อ IP เด็กพิมพ์ผิดรวมกันครบ 10 ครั้งจะบล็อกทั้งห้อง · ต่อบัญชี คนพิมพ์ผิดโดนบล็อกแค่ตัวเอง
            // คนเดาต้องสมัคร Google ใหม่ทุก 10 ครั้ง · prefix แยกจากยอดของหน้าดูคะแนนด่วน
            var lockKey = "claim:" + sub;
            var now = DateTime.UtcNow;
            if (lockout.IsLocked(lockKey, now))
                return Results.Problem("กรอกผิดหลายครั้งเกินไป กรุณารอสักครู่แล้วลองใหม่", statusCode: StatusCodes.Status429TooManyRequests);

            if (Validate.StudentCode(req.StudentCode) is { } error) return Problems.Invalid(error);
            var code = req.StudentCode.Trim();

            var student = await db.Students.FirstOrDefaultAsync(s => s.StudentCode == code);
            if (student is null)
            {
                lockout.RecordFailure(lockKey, now);
                return Problems.Invalid("ไม่พบรหัสนักเรียนนี้ในระบบ กรุณาตรวจสอบอีกครั้ง");
            }

            // กรอกถูกแล้วล้างยอดที่ผิดของบัญชีนี้ทิ้ง
            lockout.Clear(lockKey);

            // ถ้ามีบัญชีอื่นผูกไว้ก่อน อาจมีคนใช้รหัสของเจ้าตัว
            if (student.GoogleSub is not null && student.GoogleSub != sub)
                return Problems.Conflict("ข้อมูลนี้ถูกเชื่อมกับบัญชีอื่นแล้ว หากไม่ได้ดำเนินการเอง กรุณาติดต่อผู้ดูแลระบบ");

            if (await db.Students.AnyAsync(s => s.GoogleSub == sub && s.Id != student.Id))
                return Problems.Conflict("บัญชี Google นี้ถูกเชื่อมกับข้อมูลนักเรียนอื่นแล้ว");

            student.GoogleSub = sub;
            student.GoogleEmail = StoredEmail(ext.Principal);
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

    // คอลัมน์ยาวได้ 200 ตัว อีเมลที่ยาวกว่านั้นข้ามไป ไม่ให้การล็อกอินพังเพราะบันทึกไม่ลง
    static string? StoredEmail(ClaimsPrincipal principal) =>
        principal.FindFirstValue(ClaimTypes.Email)?.ToLowerInvariant() is { Length: <= Limits.NameLength } email
            ? email
            : null;

    static async Task SignIn(HttpContext http, string role, int id, string name, bool isOwner = false)
    {
        await http.SignOutAsync(AuthSetup.External);
        await http.SignInAsync(role, id, name, isOwner);
    }
}
