namespace Api.Import;

// ชนิดข้อมูลของ "ไฟล์ครู" — ไฟล์จริงที่ครูใช้อยู่ 1 ไฟล์มีหลายชีท ชีทละห้อง
// ในชีทเดียวมีทั้งรายชื่อนักเรียนและคะแนนทุกรายการ หัวตารางซ้อนกันหลายชั้นและมีช่อง merge

/// ชีทหนึ่งชีทแบบดิบ · Rows เรียงตามแถวจริง (แถว 1 อยู่ตัวแรก) ช่อง merge ถูกเติมค่าให้ครบทุกช่องแล้ว
public record BookSheet(string Name, IReadOnlyList<SheetRow> Rows)
{
    /// rowNumber นับแบบ Excel (เริ่มที่ 1) · column นับจาก 0 (A = 0)
    public SheetCell Cell(int rowNumber, int column) =>
        rowNumber >= 1 && rowNumber <= Rows.Count ? Rows[rowNumber - 1][column] : SheetCell.Blank;

    public string Text(int rowNumber, int column) => Cells.HeaderText(Cell(rowNumber, column));
}

/// นักเรียนหนึ่งคนที่อ่านได้จากชีท
public record BookStudent(int Row, int No, string Code, string Title, string FirstName, string LastName, string Nickname);

/// <summary>
/// การสอบหนึ่งครั้ง = รายการเดียว · Column = คอลัมน์ที่คิดเป็นแล้ว (นับในรวม)
/// RawColumn/RawMaxScore = คอลัมน์คะแนนจริงก่อนคิดเป็น (เช่น H เต็ม 40) · null = สอบนี้มีคอลัมน์เดียว
/// </summary>
public record BookItem(int Column, string Name, decimal MaxScore, int? RawColumn = null, decimal? RawMaxScore = null)
{
    public bool HasRaw => RawColumn is not null;
}

/// คะแนนหนึ่งช่อง · ItemIndex ชี้ไปที่ลำดับใน Items ของชีทเดียวกัน · Row = ลำดับนักเรียนในชีท
/// RawValue = 0 ของสอบที่มีคะแนนจริง คือขาดสอบ (ตัดสินที่ BookImportEndpoints ไม่ใช่ที่นี่)
public record BookScore(int Row, int ItemIndex, decimal? Value, decimal? RawValue = null);

/// แผนของชีทเดียว = ห้องเรียนหนึ่งห้อง
public record BookSheetPlan(
    string SheetName,
    string ClassroomName,
    IReadOnlyList<BookStudent> Students,
    IReadOnlyList<BookItem> Items,
    IReadOnlyList<BookScore> Scores);

/// แผนรวมของทั้งไฟล์ · นำเข้าทีเดียวทุกชีทที่ครูเลือก ผิดชีทเดียวไม่บันทึกอะไรเลย
public record BookPlan(IReadOnlyList<BookSheetPlan> Sheets) : IImportPlan
{
    public IReadOnlyList<string> Summary =>
        Sheets.Select(s =>
            $"{s.ClassroomName} (ชีท {s.SheetName}): นักเรียน {s.Students.Count} คน รายการคะแนน {s.Items.Count} รายการ คะแนน {s.Scores.Count} ช่อง").ToList();

    public IReadOnlyList<ImportChange> Changes =>
        Sheets.SelectMany(s => s.Students.Select(student =>
            new ImportChange(student.Row, $"{s.ClassroomName} เลขที่ {student.No}",
                $"{student.Title}{student.FirstName} {student.LastName} ({student.Code})"))).ToList();

    public bool HasChanges => Sheets.Any(s => s.Students.Count > 0);
}
