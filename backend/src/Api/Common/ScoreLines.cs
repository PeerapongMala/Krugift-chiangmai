using Api.Import;

namespace Api.Common;

/// <summary>รายการคะแนนหนึ่งรายการของนักเรียนหนึ่งคน ก่อนจับคู่ · มาจาก query ของหน้าที่นักเรียนดู</summary>
public sealed record ItemRow(int Id, string Name, decimal MaxScore, string SourceKey, decimal? Value);

/// <summary>คะแนนจริงก่อนหาร (เช่น 34 / 40) ที่แสดงเป็นบรรทัดรองใต้คะแนนที่หารแล้ว · ไม่นับในรวมเสมอ</summary>
public sealed record RawScore(decimal MaxScore, decimal? Value);

/// <summary>
/// หนึ่งบรรทัดที่นักเรียนเห็น
/// IsRaw = คะแนนดิบที่หาคู่ไม่เจอ แสดงเป็นบรรทัดของตัวเองแต่ไม่นับในรวม
/// Raw = คะแนนจริงของการสอบเดียวกัน ที่ครูเปิดให้เห็น
/// </summary>
public sealed record ScoreLine(int Id, string Name, decimal MaxScore, bool IsRaw, decimal? Value, RawScore? Raw);

/// <summary>
/// รวมคะแนนดิบเข้ากับคู่ที่หารแล้วให้เป็นบรรทัดเดียว
/// ไฟล์ครูมีสอบครั้งเดียว 2 คอลัมน์ (H คะแนนจริงเต็ม 40 · I หารแล้วเต็ม 5) ระบบเก็บเป็น 2 รายการ
/// ถ้าแสดงแยก 2 การ์ด นักเรียนอ่านเป็นคะแนน 2 ชิ้นแล้วงงว่าทำไมรวมได้แค่ 5
/// จับคู่ด้วย SourceKey ที่ parser ตั้งไว้: คะแนนดิบ = SourceKey ของคู่ + " (คะแนนดิบ)"
/// ชั่วคราวจนกว่าจะรื้อเป็น "1 การสอบ = 1 รายการ" (โน้ต 10 งานรอบหน้า ข้อ 1)
/// </summary>
public static class ScoreLines
{
    static readonly string RawSuffix = " " + TeacherBookParser.RawMarker;

    static bool IsRawKey(string sourceKey) => sourceKey.Contains(TeacherBookParser.RawMarker);

    public static List<ScoreLine> Fold(IReadOnlyList<ItemRow> items)
    {
        var scaledKeys = items
            .Where(i => i.SourceKey.Length > 0 && !IsRawKey(i.SourceKey))
            .Select(i => i.SourceKey)
            .ToHashSet();

        // คะแนนดิบที่เจอคู่ · key = SourceKey ของคู่ที่หารแล้ว
        var rawByPair = items
            .Where(i => i.SourceKey.EndsWith(RawSuffix, StringComparison.Ordinal))
            .Select(i => (Pair: i.SourceKey[..^RawSuffix.Length], Item: i))
            .Where(x => scaledKeys.Contains(x.Pair))
            .GroupBy(x => x.Pair)
            .ToDictionary(g => g.Key, g => g.First().Item);

        var folded = rawByPair.Values.Select(i => i.Id).ToHashSet();

        return items
            .Where(i => !folded.Contains(i.Id))
            .Select(i => new ScoreLine(
                i.Id,
                i.Name,
                i.MaxScore,
                IsRawKey(i.SourceKey),
                i.Value,
                !IsRawKey(i.SourceKey) && rawByPair.TryGetValue(i.SourceKey, out var raw)
                    ? new RawScore(raw.MaxScore, raw.Value)
                    : null))
            .ToList();
    }
}
