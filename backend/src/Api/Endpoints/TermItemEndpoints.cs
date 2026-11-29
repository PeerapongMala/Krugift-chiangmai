using System.Security.Claims;
using Api.Auth;
using Api.Common;
using Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Api.Endpoints;

/// ซ่อน/แสดงรายการคะแนนชื่อนี้ทุกห้องในภาคเรียนพร้อมกัน
public record TermItemVisibilityRequest(string Name, bool Visible);

/// เพิ่มรายการคะแนนให้ทุกห้องในภาคเรียนพร้อมกัน
public record TermItemCreateRequest(string Name, decimal MaxScore, bool TeacherOnly = false);

/// แก้ชื่อ คะแนนเต็ม หรือทศนิยมของคะแนนที่คิดเป็น ของรายการชื่อ Name ทุกห้องในภาคเรียน · Decimals null = ไม่แก้
public record TermItemUpdateRequest(string Name, string NewName, decimal MaxScore, int? Decimals = null);

/// เปิด/ปิดให้นักเรียนเห็นคะแนนจริงเป็นบรรทัดรอง · Name null = ทุกรายการที่มีคะแนนจริงในภาคเรียน
public record TermItemShowRawRequest(string? Name, bool Show);

/// <summary>
/// จัดการรายการคะแนน "ทั้งภาคเรียน" ทีเดียว แทนการไล่ทำทีละห้อง
/// ไฟล์ครูนำเข้าทีเดียว 8 ห้อง ทุกห้องจึงมีรายการชื่อเดียวกัน (จำนวนเต็ม สอบ 1, สอบกลางภาค, ...)
/// ครูคิดเป็นระดับวิชา ไม่ใช่ระดับห้อง จึงรวมรายการที่ชื่อตรงกันเป็นแถวเดียวแล้วสั่งทีเดียว
/// </summary>
public static class TermItemEndpoints
{
    public static void MapTermItems(this WebApplication app)
    {
        var g = app.MapGroup("/api/terms/{termId:int}").RequireAuthorization(AuthSetup.Teacher);

        // รายการคะแนนของทั้งภาคเรียน รวมตามชื่อ · ค่าที่ไม่ตรงกันทุกห้องส่ง null ไปให้เว็บบอกว่าคละกัน
        g.MapGet("/items", async (int termId, ClaimsPrincipal user, AppDbContext db) =>
        {
            if (await db.FindTerm(user, termId) is null) return Problems.NotFound("ภาคเรียนนี้");

            var rows = await db.ItemsOf(user)
                .Where(i => i.Classroom.TermId == termId)
                .Select(i => new
                {
                    i.Id,
                    i.Name,
                    i.MaxScore,
                    i.TeacherOnly,
                    i.SortOrder,
                    i.RawMaxScore,
                    i.ShowRaw,
                    i.Decimals,
                    Scored = db.Scores.Count(s => s.ItemId == i.Id && (s.Value != null || s.Absent)),
                    // ช่องที่ยังมีเศษ ใช้บอกครูว่ากดปัดแล้วจะเปลี่ยนกี่ช่อง
                    Fractional = db.Scores.Count(s => s.ItemId == i.Id && s.Value != null && s.Value != Math.Floor(s.Value!.Value)),
                })
                .ToListAsync();

            var groups = rows
                .GroupBy(i => i.Name)
                .Select(grp => new
                {
                    Name = grp.Key,
                    Classrooms = grp.Count(),
                    // null = คละกัน (บางห้องซ่อน บางห้องไม่ซ่อน หรือคะแนนเต็มไม่เท่ากัน)
                    Visible = grp.All(i => !i.TeacherOnly) ? true : grp.All(i => i.TeacherOnly) ? false : (bool?)null,
                    MaxScore = grp.Select(i => i.MaxScore).Distinct().Count() == 1 ? grp.First().MaxScore : (decimal?)null,
                    // คะแนนจริงเต็ม · null = รายการคอลัมน์เดียว (หรือคละกัน ซึ่งไม่ควรเกิดกับไฟล์ครู)
                    RawMaxScore = grp.Select(i => i.RawMaxScore).Distinct().Count() == 1 ? grp.First().RawMaxScore : null,
                    ShowRaw = grp.All(i => i.ShowRaw) ? true : grp.All(i => !i.ShowRaw) ? false : (bool?)null,
                    Decimals = grp.Max(i => i.Decimals),
                    ScoredCount = grp.Sum(i => i.Scored),
                    FractionalCount = grp.Sum(i => i.Fractional),
                    SortOrder = grp.Min(i => i.SortOrder),
                })
                .OrderBy(grp => grp.SortOrder)
                .ThenBy(grp => grp.Name)
                .ToList();

            return Results.Ok(groups);
        });

        // เพิ่มรายการเดียวกันให้ทุกห้องในภาคเรียน · ห้องที่มีชื่อนี้อยู่แล้วข้ามไป (นำเข้าซ้ำแล้วกดเพิ่มก็ไม่พัง)
        g.MapPost("/items", async (int termId, TermItemCreateRequest req, ClaimsPrincipal user, AppDbContext db) =>
        {
            if (Validate.Name(req.Name, "ชื่อรายการ") is { } e1) return Problems.Invalid(e1);
            if (Validate.MaxScore(req.MaxScore) is { } e2) return Problems.Invalid(e2);
            if (await db.FindTerm(user, termId) is null) return Problems.NotFound("ภาคเรียนนี้");

            var name = req.Name.Trim();
            var rooms = await db.ClassroomsOf(user)
                .Where(c => c.TermId == termId)
                .Select(c => new
                {
                    c.Id,
                    Taken = c.Items.Any(i => i.Name == name),
                    NextOrder = c.Items.Max(i => (int?)i.SortOrder) ?? 0,
                })
                .ToListAsync();
            if (rooms.Count == 0) return Problems.Invalid("ภาคเรียนนี้ยังไม่มีห้องเรียน");

            var added = rooms.Where(r => !r.Taken).ToList();
            if (added.Count == 0) return Problems.Duplicate("รายการคะแนน");

            db.Items.AddRange(added.Select(r => new AssessmentItem
            {
                ClassroomId = r.Id,
                Name = name,
                MaxScore = req.MaxScore,
                SortOrder = r.NextOrder + 1,
                TeacherOnly = req.TeacherOnly,
            }));
            await db.SaveChangesAsync();

            return Results.Ok(new { Classrooms = added.Count });
        });

        // แก้ชื่อและคะแนนเต็มพร้อมกันทุกห้อง · ลดคะแนนเต็มต่ำกว่าคะแนนที่กรอกไว้ไม่ได้ เหมือนตอนแก้ทีละห้อง
        g.MapPatch("/items", async (int termId, TermItemUpdateRequest req, ClaimsPrincipal user, AppDbContext db) =>
        {
            if (Validate.Name(req.NewName, "ชื่อรายการ") is { } e1) return Problems.Invalid(e1);
            if (Validate.MaxScore(req.MaxScore) is { } e2) return Problems.Invalid(e2);
            if (await db.FindTerm(user, termId) is null) return Problems.NotFound("ภาคเรียนนี้");

            var name = req.Name?.Trim() ?? "";
            var newName = req.NewName.Trim();
            if (name.Length == 0) return Problems.Invalid("กรุณาระบุชื่อรายการคะแนน");

            var items = await db.ItemsOf(user)
                .Where(i => i.Classroom.TermId == termId && i.Name == name)
                .ToListAsync();
            if (items.Count == 0) return Problems.NotFound("รายการคะแนนนี้ในภาคเรียนนี้");

            if (newName != name)
            {
                var roomIds = items.Select(i => i.ClassroomId).ToList();
                if (await db.Items.AnyAsync(i => roomIds.Contains(i.ClassroomId) && i.Name == newName))
                    return Problems.Duplicate("รายการคะแนน");
            }

            var ids = items.Select(i => i.Id).ToList();
            var highest = await db.Scores.Where(s => ids.Contains(s.ItemId)).MaxAsync(s => s.Value);
            if (highest > req.MaxScore)
                return Problems.Conflict($"มีคะแนนที่กรอกไว้สูงถึง {highest:0.##} ลดคะแนนเต็มต่ำกว่านั้นไม่ได้");

            if (req.Decimals is < 0 or > ScoreMath.MaxDecimals)
                return Problems.Invalid($"ทศนิยมต้องอยู่ระหว่าง 0 ถึง {ScoreMath.MaxDecimals} ตำแหน่ง");

            foreach (var item in items)
            {
                item.Name = newName;
                item.MaxScore = req.MaxScore;
                if (req.Decimals is { } decimals) item.Decimals = decimals;
            }
            await db.SaveChangesAsync();

            return Results.Ok(new { Classrooms = items.Count });
        });

        // คะแนนจริงเป็นบรรทัดรองใต้คะแนนที่นักเรียนเห็น · บางวิชาครูอยากโชว์ บางวิชาไม่ จึงตั้งต่อรายการและทั้งวิชาได้
        g.MapPatch("/items/show-raw", async (int termId, TermItemShowRawRequest req, ClaimsPrincipal user, AppDbContext db) =>
        {
            if (await db.FindTerm(user, termId) is null) return Problems.NotFound("ภาคเรียนนี้");

            var name = req.Name?.Trim();
            var changed = await db.ItemsOf(user)
                .Where(i => i.Classroom.TermId == termId && i.RawMaxScore != null && (name == null || i.Name == name))
                .ExecuteUpdateAsync(set => set.SetProperty(i => i.ShowRaw, req.Show));

            if (changed == 0) return Problems.NotFound("รายการที่มีคะแนนจริงในภาคเรียนนี้");
            return Results.Ok(new { Items = changed });
        });

        g.MapPatch("/items/visibility", async (int termId, TermItemVisibilityRequest req, ClaimsPrincipal user, AppDbContext db) =>
        {
            if (await db.FindTerm(user, termId) is null) return Problems.NotFound("ภาคเรียนนี้");

            var name = req.Name?.Trim() ?? "";
            if (name.Length == 0) return Problems.Invalid("กรุณาระบุชื่อรายการคะแนน");

            var changed = await db.ItemsOf(user)
                .Where(i => i.Classroom.TermId == termId && i.Name == name)
                .ExecuteUpdateAsync(set => set.SetProperty(i => i.TeacherOnly, !req.Visible));

            if (changed == 0) return Problems.NotFound("รายการคะแนนนี้ในภาคเรียนนี้");
            return Results.Ok(new { Classrooms = changed });
        });

        // ลบรายการชื่อนี้ทุกห้อง พร้อมคะแนนและคำถามที่ห้อยอยู่ · ใช้เก็บกวาดรายการที่นำเข้ามาผิด
        g.MapDelete("/items", async (int termId, string name, ClaimsPrincipal user, AppDbContext db) =>
        {
            if (await db.FindTerm(user, termId) is null) return Problems.NotFound("ภาคเรียนนี้");

            var wanted = name?.Trim() ?? "";
            if (wanted.Length == 0) return Problems.Invalid("กรุณาระบุชื่อรายการคะแนน");

            var ids = await db.ItemsOf(user)
                .Where(i => i.Classroom.TermId == termId && i.Name == wanted)
                .Select(i => i.Id)
                .ToListAsync();
            if (ids.Count == 0) return Problems.NotFound("รายการคะแนนนี้ในภาคเรียนนี้");

            await ItemEndpoints.DeleteItems(db, ids);
            return Results.Ok(new { Classrooms = ids.Count });
        });

        // ---------- ปัดคะแนนเป็นจำนวนเต็มทั้งภาคเรียน ----------

        // ดูก่อนว่าจะเปลี่ยนกี่ช่อง ครูจะได้ตัดสินใจก่อนกดจริง (ปัดแล้วเศษหายจากคะแนนปัจจุบัน เหลือแค่ในประวัติ)
        g.MapGet("/round-scores", async (int termId, ClaimsPrincipal user, AppDbContext db) =>
        {
            if (await db.FindTerm(user, termId) is null) return Problems.NotFound("ภาคเรียนนี้");

            var targets = await Roundable(db, user, termId).ToListAsync();
            return Results.Ok(new
            {
                Count = targets.Count(t => Rounding.ToWhole(t.Value, t.MaxScore) != t.Value),
                Items = targets
                    .Where(t => Rounding.ToWhole(t.Value, t.MaxScore) != t.Value)
                    .Select(t => t.Name).Distinct().OrderBy(n => n).ToList(),
            });
        });

        g.MapPost("/round-scores", async (int termId, ClaimsPrincipal user, AppDbContext db) =>
        {
            if (await db.FindTerm(user, termId) is null) return Problems.NotFound("ภาคเรียนนี้");

            var teacherId = user.UserId();
            var now = DateTime.UtcNow;
            var changed = 0;

            await using var tx = await db.Database.BeginTransactionAsync();

            // โหลดของจริงมาแก้ (ไม่ใช้ ExecuteUpdate) เพราะทุกช่องที่เปลี่ยนต้องมี ScoreAudit ตามกฎโปรเจกต์
            var scores = await db.ScoresOf(user)
                .Where(s => s.Item.Classroom.TermId == termId && !s.Item.TeacherOnly && s.Value != null)
                .Include(s => s.Item)
                .ToListAsync();

            foreach (var score in scores)
            {
                var whole = Rounding.ToWhole(score.Value!.Value, score.Item.MaxScore);
                if (ScoreWriter.Set(db, score, ScoreState.Of(score) with { Value = whole }, teacherId, now)) changed++;
            }

            await db.SaveChangesAsync();
            await tx.CommitAsync();

            return Results.Ok(new { Changed = changed });
        });
    }

    /// คะแนนที่ปัดได้ = เฉพาะรายการที่นักเรียนเห็น (คะแนนดิบของครูต้องคงค่าจริงไว้)
    static IQueryable<RoundTarget> Roundable(AppDbContext db, ClaimsPrincipal user, int termId) =>
        db.ScoresOf(user)
            .Where(s => s.Item.Classroom.TermId == termId && !s.Item.TeacherOnly && s.Value != null)
            .Select(s => new RoundTarget(s.Item.Name, s.Value!.Value, s.Item.MaxScore));

    record RoundTarget(string Name, decimal Value, decimal MaxScore);
}
