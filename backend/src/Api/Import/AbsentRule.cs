using Api.Common;

namespace Api.Import;

/// <summary>
/// กฎขาดสอบตอนนำเข้าไฟล์ครู (ครูตกลงแล้ว):
///   สอบที่มีคะแนนจริง ถ้าคะแนนจริงเป็น 0 = ขาดสอบ · มากกว่า 0 = ได้ตามนั้น · ว่าง = ยังไม่มีคะแนน
///   รายการคอลัมน์เดียว 0 ยังเป็น 0 (ไม่มีคะแนนจริงให้ดู)
/// ไฟล์ครูเป็นต้นทาง แต่สิ่งที่ครูตัดสินในเว็บต้องไม่ถูกไฟล์รอบถัดไปทับ:
///   ไฟล์ยังเป็น 0 + เคยตัดสินแล้ว (ขาดสอบ หรือ "ได้ 0 จริง") → คงไว้ ไม่ถามซ้ำ
///   ไฟล์มีคะแนนแล้ว (สอบย้อนหลัง) → ใช้คะแนนใหม่ ยกเลิกขาดสอบ
/// </summary>
public static class AbsentRule
{
    /// <param name="old">สถานะเดิมในระบบ · null = ยังไม่มีช่องนี้</param>
    /// <param name="realZero">ครูเอาติ๊กขาดสอบออกในหน้าตรวจไฟล์ = ได้ 0 จริง</param>
    /// <returns>สถานะใหม่ · null = คงของเดิมไว้ ไม่แตะ</returns>
    public static ScoreState? Decide(BookItem item, BookScore row, ScoreState? old, bool realZero)
    {
        var isZeroRaw = item.HasRaw && row.RawValue == 0;
        if (!isZeroRaw) return new ScoreState(row.Value, row.RawValue, Absent: false);

        if (old is { Absent: true } || old is { RawValue: 0 }) return null;

        return realZero ? new ScoreState(row.Value, row.RawValue, Absent: false) : ScoreState.AbsentState;
    }
}
