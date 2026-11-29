using System.Security.Claims;
using Api.Auth;
using Api.Common;
using Api.Data;
using Api.Import;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Api.Endpoints;

/// <summary>
/// นำเข้า "ไฟล์ครู" — ไฟล์เดียวหลายชีท ชีทละห้อง ในชีทมีทั้งรายชื่อและคะแนนทุกรายการ
/// preview: ตรวจทุกชีท ไม่เขียนอะไร · commit: ตรวจซ้ำเฉพาะชีทที่ครูเลือก ผิดจุดเดียวไม่บันทึกอะไรเลย
/// สร้างห้องเรียน นักเรียน รายการคะแนน และคะแนน ให้ครบในครั้งเดียว (ห้องชื่อเดิมถือว่าเป็นห้องเดียวกัน)
/// </summary>
public static class BookImportEndpoints
{
    const long MultipartOverhead = 64 * 1024;
    const string ChooseFile = "กรุณาเลือกไฟล์ Excel (.xlsx)";

    static readonly RequestSizeLimitAttribute UploadLimit = new(Limits.ImportMaxBytes + MultipartOverhead);

    public static void MapBookImport(this WebApplication app)
    {
        var g = app.MapGroup("/api/terms/{termId:int}/import/book").RequireAuthorization(AuthSetup.Teacher);

        g.MapPost("/preview", async (int termId, HttpRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            if (!await db.TermsOf(user).AnyAsync(t => t.Id == termId)) return Problems.NotFound("ภาคเรียนนี้");

            var (book, problem) = await ReadUpload(request);
            if (problem is not null) return problem;

            var parsed = ParseAll(book!, sheets: null, RoundRequested(request));
            var existing = await LoadExisting(db, termId, parsed.Plans);
            var review = AbsentReview(parsed.Plans, existing);
            return Results.Ok(new
            {
                parsed.Sheets,
                parsed.ErrorCount,
                Errors = parsed.Errors.Take(Limits.ImportMaxErrors),
                Absent = review.Candidates,
                Returns = review.Returns,
            });
        }).WithMetadata(UploadLimit);

        g.MapPost("/commit", async (int termId, HttpRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            if (!await db.TermsOf(user).AnyAsync(t => t.Id == termId)) return Problems.NotFound("ภาคเรียนนี้");

            var (book, problem) = await ReadUpload(request);
            if (problem is not null) return problem;

            var chosen = request.Form["sheets"].ToString()
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
            if (chosen.Count == 0) return Problems.Invalid("กรุณาเลือกชีทที่จะนำเข้าอย่างน้อย 1 ชีท");

            var missing = chosen.Where(name => book!.All(s => s.Name != name)).ToList();
            if (missing.Count > 0) return Problems.Invalid($"ไม่พบชีท {string.Join(", ", missing)} ในไฟล์นี้");

            var parsed = ParseAll(book!, chosen, RoundRequested(request));
            if (parsed.ErrorCount > 0)
                return Problems.Invalid($"ไฟล์ยังมีจุดที่ต้องแก้ {parsed.ErrorCount} จุด ไม่ได้บันทึกอะไรเลย กรุณากดตรวจไฟล์อีกครั้ง");

            if (RealZeros(request) is not { } realZeros) return Problems.Invalid("ข้อมูลขาดสอบไม่ถูกต้อง กรุณากดตรวจไฟล์อีกครั้ง");

            try
            {
                await Commit(db, user, termId, parsed.Plans, realZeros, RoundRequested(request));
            }
            catch (DbUpdateException)
            {
                return Problems.Conflict("ข้อมูลถูกแก้พร้อมกัน ไม่ได้บันทึกอะไรเลย กรุณากดตรวจไฟล์อีกครั้ง");
            }

            return Results.Ok(new { Summary = new BookPlan(parsed.Plans).Summary });
        }).WithMetadata(UploadLimit);
    }

    record SheetReport(string Name, string Classroom, int Students, int Items, IReadOnlyList<string> ItemNames, int Scores, bool IsRoomSheet, int ErrorCount);

    record ParsedBook(List<SheetReport> Sheets, List<ImportError> Errors, int ErrorCount, List<BookSheetPlan> Plans);

    /// ตรวจทุกชีท (หรือเฉพาะชีทที่เลือก) · ชีทที่ไม่ใช่ตารางห้องเรียน เช่น ชีทสรุป ข้ามไปเฉย ๆ ไม่ใช่จุดผิด
    /// ครูติ๊ก "ปัดคะแนนเป็นจำนวนเต็ม" บนหน้านำเข้า · ส่งมากับ multipart เหมือนช่องอื่น
    static bool RoundRequested(HttpRequest request) =>
        request.Form["round"].ToString().Equals("true", StringComparison.OrdinalIgnoreCase);

    // ---------- ขาดสอบ ----------
    // กฎ (ครูตกลงแล้ว): สอบที่มีคะแนนจริง ถ้าคะแนนจริงเป็น 0 = ขาดสอบ · มากกว่า 0 = ได้ตามนั้น · ว่าง = ยังไม่มีคะแนน
    // ไฟล์ครูเป็นต้นทาง แต่สิ่งที่ครูตัดสินในเว็บต้องไม่ถูกไฟล์รอบถัดไปทับ:
    //   ไฟล์ยังเป็น 0 + เคยตัดสินแล้ว (ขาดสอบ หรือ "ได้ 0 จริง") → คงไว้ ไม่ถามซ้ำ
    //   ไฟล์มีคะแนนแล้ว (สอบย้อนหลัง) → ใช้คะแนนใหม่ ยกเลิกขาดสอบ และแจ้งในหน้าตรวจไฟล์

    /// key ของช่องคะแนนในไฟล์ · ใช้ส่งไปกลับระหว่างหน้าตรวจไฟล์กับตอนบันทึก (ครูเอาติ๊กออก = ได้ 0 จริง)
    static string CellKey(string classroom, string code, string item) => $"{classroom}\n{code}\n{item}";

    /// ช่องที่จะตีเป็นขาดสอบ · ติ๊กไว้ให้ ครูเอาออกได้
    record AbsentCandidate(string Key, string Classroom, int No, string Student, string Item);

    /// ช่องที่เคยขาดสอบแต่ไฟล์รอบนี้มีคะแนนแล้ว
    record AbsentReturn(string Classroom, int No, string Student, string Item, decimal? Value, decimal? RawValue);

    /// ไม่มี realZeros = ไม่มีช่องที่ครูเอาติ๊กออก · ส่งมาผิดรูปแบบ = null
    static HashSet<string>? RealZeros(HttpRequest request)
    {
        var json = request.Form["realZeros"].ToString();
        if (json.Length == 0) return [];
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<List<string>>(json)?.ToHashSet() ?? [];
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// สถานะคะแนนเดิมในระบบของทุกช่องที่ไฟล์มี · key = CellKey · ห้อง/รายการ/นักเรียนที่ยังไม่มีก็ไม่มีในนี้
    static async Task<Dictionary<string, ScoreState>> LoadExisting(AppDbContext db, int termId, List<BookSheetPlan> plans)
    {
        var rooms = plans.Select(p => p.ClassroomName).Distinct().ToList();
        var codes = plans.SelectMany(p => p.Students.Select(s => s.Code)).Distinct().ToList();

        var rows = await db.Scores
            .Where(s => s.Item.Classroom.TermId == termId && rooms.Contains(s.Item.Classroom.Name)
                        && codes.Contains(s.Student.StudentCode))
            .Select(s => new
            {
                Room = s.Item.Classroom.Name,
                Code = s.Student.StudentCode,
                s.Item.SourceKey,
                s.Item.Name,
                s.Value,
                s.RawValue,
                s.Absent,
            })
            .ToListAsync();

        var result = new Dictionary<string, ScoreState>();
        foreach (var r in rows)
        {
            // จับคู่รายการแบบเดียวกับ UpsertItems: หัวตารางในไฟล์ก่อน ถ้ายังไม่มี SourceKey ใช้ชื่อ
            var key = CellKey(r.Room, r.Code, r.SourceKey.Length > 0 ? r.SourceKey : r.Name);
            result.TryAdd(key, new ScoreState(r.Value, r.RawValue, r.Absent));
        }
        return result;
    }

    static (List<AbsentCandidate> Candidates, List<AbsentReturn> Returns) AbsentReview(
        List<BookSheetPlan> plans, Dictionary<string, ScoreState> existing)
    {
        var candidates = new List<AbsentCandidate>();
        var returns = new List<AbsentReturn>();

        foreach (var plan in plans)
        foreach (var row in plan.Scores)
        {
            var item = plan.Items[row.ItemIndex];
            var student = plan.Students[row.Row];
            var key = CellKey(plan.ClassroomName, student.Code, item.Name);
            var old = existing.TryGetValue(key, out var found) ? found : (ScoreState?)null;
            var name = $"{student.FirstName} {student.LastName}";

            if (item.HasRaw && row.RawValue == 0)
            {
                if (AbsentRule.Decide(item, row, old, realZero: false) is { Absent: true })
                    candidates.Add(new AbsentCandidate(key, plan.ClassroomName, student.No, name, item.Name));
            }
            else if (old is { Absent: true })
            {
                returns.Add(new AbsentReturn(plan.ClassroomName, student.No, name, item.Name, row.Value, row.RawValue));
            }
        }
        return (candidates, returns);
    }

    static ParsedBook ParseAll(IReadOnlyList<BookSheet> book, IReadOnlyList<string>? sheets, bool roundScores)
    {
        var reports = new List<SheetReport>();
        var allErrors = new List<ImportError>();
        var plans = new List<BookSheetPlan>();

        foreach (var sheet in book)
        {
            if (sheets is not null && !sheets.Contains(sheet.Name)) continue;

            if (!TeacherBookParser.IsRoomSheet(sheet))
            {
                reports.Add(new SheetReport(sheet.Name, "", 0, 0, [], 0, IsRoomSheet: false, ErrorCount: 0));
                continue;
            }

            var errors = new ImportErrors();
            var plan = TeacherBookParser.Parse(sheet, errors, roundScores);
            var result = errors.Result<BookPlan>(null);

            // ใส่ชื่อชีทไว้หน้าข้อความ ครูจะได้รู้ว่าจุดผิดอยู่ชีทไหน (ตารางจุดผิดบอกแค่แถวกับคอลัมน์)
            allErrors.AddRange(result.Errors.Select(e => e with { Message = $"ชีท {sheet.Name}: {e.Message}" }));

            reports.Add(new SheetReport(sheet.Name, plan?.ClassroomName ?? "", plan?.Students.Count ?? 0,
                plan?.Items.Count ?? 0, plan?.Items.Select(i => i.Name).ToList() ?? [], plan?.Scores.Count ?? 0,
                IsRoomSheet: true, result.ErrorCount));

            if (result.ErrorCount == 0 && plan is not null) plans.Add(plan);
        }

        return new ParsedBook(reports, allErrors, reports.Sum(r => r.ErrorCount), plans);
    }

    static async Task<(IReadOnlyList<BookSheet>? Book, IResult? Problem)> ReadUpload(HttpRequest request)
    {
        if (!request.HasFormContentType) return (null, Problems.Invalid(ChooseFile));

        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync();
        }
        catch (Exception)
        {
            return (null, Results.Problem(SheetReader.TooLarge, statusCode: StatusCodes.Status413PayloadTooLarge));
        }

        if (form.Files.Count != 1) return (null, Problems.Invalid(ChooseFile));
        var file = form.Files[0];
        if (file.Length == 0) return (null, Problems.Invalid("ไฟล์ว่างเปล่า"));
        if (file.Length > Limits.ImportMaxBytes)
            return (null, Results.Problem(SheetReader.TooLarge, statusCode: StatusCodes.Status413PayloadTooLarge));
        if (!Path.GetExtension(file.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            return (null, Problems.Invalid(SheetReader.NotXlsx));

        using var memory = new MemoryStream();
        await file.CopyToAsync(memory);

        var (book, error) = BookReader.Read(memory.ToArray());
        return error is not null ? (null, Problems.Invalid(error)) : (book, null);
    }

    /// เขียนทุกชีทใน transaction เดียว · ห้อง/นักเรียน/รายการที่มีอยู่แล้วใช้ของเดิม ไม่สร้างซ้ำ
    static async Task Commit(AppDbContext db, ClaimsPrincipal user, int termId, List<BookSheetPlan> plans,
        HashSet<string> realZeros, bool rounded)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var teacherId = user.UserId();
        var now = DateTime.UtcNow;
        // อ่านสถานะเดิมก่อนเขียนอะไร การตัดสินขาดสอบจะได้ตรงกับที่หน้าตรวจไฟล์โชว์
        var existing = await LoadExisting(db, termId, plans);

        foreach (var plan in plans)
        {
            var classroom = await db.Classrooms.FirstOrDefaultAsync(c => c.TermId == termId && c.Name == plan.ClassroomName);
            if (classroom is null)
            {
                classroom = new Classroom { TermId = termId, Name = plan.ClassroomName };
                db.Classrooms.Add(classroom);
                await db.SaveChangesAsync();
            }

            var students = await UpsertStudents(db, classroom.Id, plan);
            var items = await UpsertItems(db, classroom.Id, plan, rounded);
            await UpsertScores(db, plan, students, items, existing, realZeros, teacherId, now);
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    /// ไฟล์ครูเป็นตัวตั้ง: ชื่อในไฟล์ทับของเดิม (ครูแก้ในไฟล์แล้วนำเข้าใหม่ได้เลย)
    static async Task<Dictionary<string, int>> UpsertStudents(AppDbContext db, int classroomId, BookSheetPlan plan)
    {
        var codes = plan.Students.Select(s => s.Code).ToList();
        var existing = await db.Students.Where(s => codes.Contains(s.StudentCode)).ToDictionaryAsync(s => s.StudentCode);
        var enrollments = await db.Enrollments.Where(e => e.ClassroomId == classroomId).ToDictionaryAsync(e => e.StudentId);

        foreach (var row in plan.Students)
        {
            if (!existing.TryGetValue(row.Code, out var student))
            {
                student = new Student { StudentCode = row.Code, FirstName = row.FirstName, LastName = row.LastName };
                db.Students.Add(student);
                existing[row.Code] = student;
            }
            student.Title = row.Title;
            student.FirstName = row.FirstName;
            student.LastName = row.LastName;
            student.Nickname = row.Nickname;
        }
        await db.SaveChangesAsync();

        foreach (var row in plan.Students)
        {
            var studentId = existing[row.Code].Id;
            if (enrollments.TryGetValue(studentId, out var enrollment)) enrollment.No = row.No;
            else db.Enrollments.Add(new Enrollment { ClassroomId = classroomId, StudentId = studentId, No = row.No });
        }
        await db.SaveChangesAsync();

        return plan.Students.ToDictionary(s => s.Code, s => existing[s.Code].Id);
    }

    static async Task<List<AssessmentItem>> UpsertItems(AppDbContext db, int classroomId, BookSheetPlan plan, bool rounded)
    {
        var existing = await db.Items.Where(i => i.ClassroomId == classroomId).ToListAsync();
        var order = existing.Count == 0 ? 0 : existing.Max(i => i.SortOrder);
        var result = new List<AssessmentItem>(plan.Items.Count);

        for (var index = 0; index < plan.Items.Count; index++)
        {
            var row = plan.Items[index];
            // จับคู่ด้วยหัวตารางในไฟล์ก่อน ครูจะได้เปลี่ยนชื่อที่แสดงในเว็บได้โดยนำเข้าซ้ำแล้วไม่เกิดรายการใหม่
            // ถ้ายังไม่มี SourceKey (ข้อมูลที่นำเข้าก่อนมีฟีเจอร์นี้) ค่อยจับคู่ด้วยชื่อแล้วเติม SourceKey ให้
            var item = existing.FirstOrDefault(i => i.SourceKey == row.Name)
                       ?? existing.FirstOrDefault(i => i.SourceKey.Length == 0 && i.Name == row.Name);

            if (item is null)
            {
                item = new AssessmentItem
                {
                    ClassroomId = classroomId,
                    Name = row.Name,
                    SourceKey = row.Name,
                    MaxScore = row.MaxScore,
                    RawMaxScore = row.RawMaxScore,
                    SortOrder = ++order,
                    // ทศนิยมที่ครูใช้ในไฟล์ (เทอม 2 ใช้ 1 ตำแหน่ง) · ใช้ตอนครูแก้คะแนนจริงในเว็บแล้วระบบคิดให้
                    Decimals = rounded ? 0 : ScoreMath.DecimalsOf(plan.Scores
                        .Where(s => s.ItemIndex == index && s.Value is not null)
                        .Select(s => s.Value!.Value)),
                };
                db.Items.Add(item);
                existing.Add(item);
            }
            else
            {
                // ไม่แตะ Name, การซ่อน, การโชว์คะแนนจริง, ทศนิยม เพราะครูตั้งเองในเว็บ · คะแนนเต็มยึดตามไฟล์
                item.SourceKey = row.Name;
                item.MaxScore = row.MaxScore;
                item.RawMaxScore = row.RawMaxScore;
            }
            result.Add(item);
        }

        await db.SaveChangesAsync();
        return result;
    }

    static async Task UpsertScores(AppDbContext db, BookSheetPlan plan, Dictionary<string, int> students,
        List<AssessmentItem> items, Dictionary<string, ScoreState> before, HashSet<string> realZeros, int teacherId, DateTime now)
    {
        var itemIds = items.Select(i => i.Id).ToList();
        var existing = await db.Scores.Where(s => itemIds.Contains(s.ItemId)).ToDictionaryAsync(s => (s.ItemId, s.StudentId));

        foreach (var row in plan.Scores)
        {
            var bookItem = plan.Items[row.ItemIndex];
            var code = plan.Students[row.Row].Code;
            var key = CellKey(plan.ClassroomName, code, bookItem.Name);
            var old = before.TryGetValue(key, out var found) ? found : (ScoreState?)null;
            if (AbsentRule.Decide(bookItem, row, old, realZeros.Contains(key)) is not { } next) continue;

            var itemId = items[row.ItemIndex].Id;
            var studentId = students[code];
            if (!existing.TryGetValue((itemId, studentId), out var score))
            {
                score = new Score { ItemId = itemId, StudentId = studentId };
                db.Scores.Add(score);
                existing[(itemId, studentId)] = score;
            }
            ScoreWriter.Set(db, score, next, teacherId, now);
        }
    }
}
