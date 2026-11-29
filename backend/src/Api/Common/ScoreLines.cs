namespace Api.Common;

/// <summary>รายการคะแนนหนึ่งรายการของนักเรียนหนึ่งคน · มาจาก query ของหน้าที่นักเรียนดู</summary>
public sealed record ItemRow(int Id, string Name, decimal MaxScore, decimal? RawMaxScore, bool ShowRaw,
    decimal? Value, decimal? RawValue, bool Absent);

/// <summary>คะแนนจริงก่อนคิดเป็น (เช่น 34 / 40) แสดงเป็นบรรทัดรองใต้คะแนน · ไม่นับในรวมเสมอ</summary>
public sealed record RawScore(decimal MaxScore, decimal? Value);

/// <summary>
/// หนึ่งบรรทัดที่นักเรียนเห็น = การสอบหนึ่งครั้ง
/// Absent = ขาดสอบ (ไม่นับในรวม) · Raw = คะแนนจริง เฉพาะรายการที่ครูเปิดให้เห็น
/// </summary>
public sealed record ScoreLine(int Id, string Name, decimal MaxScore, decimal? Value, bool Absent, RawScore? Raw);

public static class ScoreLines
{
    public static List<ScoreLine> From(IEnumerable<ItemRow> items) =>
        items.Select(i => new ScoreLine(
                i.Id,
                i.Name,
                i.MaxScore,
                i.Absent ? null : i.Value,
                i.Absent,
                i.ShowRaw && i.RawMaxScore is { } rawMax ? new RawScore(rawMax, i.Absent ? null : i.RawValue) : null))
            .ToList();

    /// คะแนนรวม · นับเฉพาะรายการที่มีคะแนนแล้ว (ยังไม่สอบ / ขาดสอบ ไม่นับ) · คะแนนจริงไม่นับเพราะเป็นสอบเดียวกัน
    public static (decimal Total, decimal Full) Totals(IReadOnlyList<ScoreLine> lines)
    {
        var counted = lines.Where(l => l.Value is not null).ToList();
        return (counted.Sum(l => l.Value!.Value), counted.Sum(l => l.MaxScore));
    }
}
