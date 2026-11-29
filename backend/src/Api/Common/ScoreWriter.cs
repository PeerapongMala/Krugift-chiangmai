using Api.Data;

namespace Api.Common;

/// <summary>
/// สถานะของคะแนนหนึ่งช่อง · Value = คิดเป็นแล้ว (นับในรวม) · RawValue = คะแนนจริง · Absent = ขาดสอบ
/// ขาดสอบ = ไม่มีคะแนนทั้งสองค่า เด็กเห็นป้าย "ขาดสอบ" และไม่ถูกนับในคะแนนรวม
/// </summary>
public readonly record struct ScoreState(decimal? Value, decimal? RawValue, bool Absent)
{
    public static readonly ScoreState Missing = new(null, null, false);
    public static readonly ScoreState AbsentState = new(null, null, true);

    public static ScoreState Of(Score score) => new(score.Value, score.RawValue, score.Absent);
}

/// <summary>
/// ทางเดียวที่อนุญาตให้แก้คะแนน (Value / RawValue / Absent)
/// กฎโปรเจกต์: แก้คะแนนทุกครั้งต้องเขียน ScoreAudit — รวมไว้ที่นี่จะได้ลืมไม่ได้
/// </summary>
public static class ScoreWriter
{
    /// <summary>
    /// เขียนสถานะใหม่ + บันทึก audit ถ้ามีอะไรเปลี่ยนจริง
    /// ไม่เรียก SaveChanges ให้ ผู้เรียกรวบบันทึกทีเดียวตอนจบ (กรอกทั้งตารางจะได้เป็น transaction เดียว)
    /// </summary>
    /// <returns>true ถ้ามีการเปลี่ยนแปลง</returns>
    public static bool Set(AppDbContext db, Score score, ScoreState next, int teacherId, DateTime now)
    {
        var old = ScoreState.Of(score);
        if (old == next) return false;

        db.ScoreAudits.Add(new ScoreAudit
        {
            ItemId = score.ItemId,
            StudentId = score.StudentId,
            OldValue = old.Value,
            NewValue = next.Value,
            OldRawValue = old.RawValue,
            NewRawValue = next.RawValue,
            OldAbsent = old.Absent,
            NewAbsent = next.Absent,
            TeacherId = teacherId,
            At = now,
        });
        score.Value = next.Value;
        score.RawValue = next.RawValue;
        score.Absent = next.Absent;
        return true;
    }

    /// หา Score เดิม ถ้ายังไม่มีให้สร้างแถวใหม่ (คะแนนว่าง) — ตารางคะแนนเริ่มจากไม่มีแถว
    public static Score GetOrCreate(AppDbContext db, int itemId, int studentId)
    {
        var existing = db.Scores.Local.FirstOrDefault(s => s.ItemId == itemId && s.StudentId == studentId)
                       ?? db.Scores.Find(itemId, studentId);
        if (existing is not null) return existing;

        var created = new Score { ItemId = itemId, StudentId = studentId };
        db.Scores.Add(created);
        return created;
    }
}

/// <summary>คิดคะแนนจริงเป็นคะแนนเก็บ · ใช้ตอนครูแก้คะแนนจริงในเว็บ (ตอนนำเข้าไม่คิดเอง ยึดค่าตามไฟล์ครู)</summary>
public static class ScoreMath
{
    public const int MaxDecimals = 2;

    /// ROUND(จริง × เต็มคิดเป็น / เต็มจริง, ทศนิยม) ปัดครึ่งขึ้น เหมือนที่ Excel แสดงให้ครูเห็น · ไม่เกินคะแนนเต็ม
    public static decimal Scale(decimal raw, decimal rawMax, decimal max, int decimals)
    {
        var scaled = Math.Round(raw * max / rawMax, Math.Clamp(decimals, 0, MaxDecimals), MidpointRounding.AwayFromZero);
        return Math.Min(scaled, max);
    }

    /// ทศนิยมที่ใช้จริงในชุดคะแนน (0-2) · ใช้เดาค่า Decimals จากคะแนนในไฟล์ครูหรือคะแนนเดิม
    public static int DecimalsOf(IEnumerable<decimal> values) =>
        values.Select(v => v == Math.Round(v) ? 0 : v == Math.Round(v, 1) ? 1 : MaxDecimals)
            .DefaultIfEmpty(0)
            .Max();
}
