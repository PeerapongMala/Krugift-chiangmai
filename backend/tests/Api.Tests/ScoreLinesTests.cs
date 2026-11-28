using Api.Common;

namespace Api.Tests;

public class ScoreLinesTests
{
    // SourceKey ตามที่ parser ตั้ง: คอลัมน์ที่หารแล้ว = ชื่อสอบ · คะแนนดิบ = ชื่อสอบ + " (คะแนนดิบ)"
    static ItemRow Scaled(int id, decimal? value) => new(id, "สอบ 1 คะแนน 5%", 5m, "สอบ 1", value);
    static ItemRow Raw(int id, decimal? value) => new(id, "สอบ 1 คะแนนจริง", 40m, "สอบ 1 (คะแนนดิบ)", value);

    [Fact]
    public void คะแนนจริงที่ครูเปิดให้เห็น_รวมเป็นบรรทัดเดียวกับคู่ที่หารแล้ว()
    {
        var lines = ScoreLines.Fold([Scaled(1, 4.3m), Raw(2, 34m)]);

        var line = Assert.Single(lines);
        Assert.Equal(1, line.Id);
        Assert.Equal(4.3m, line.Value);
        Assert.False(line.IsRaw);
        Assert.Equal(new RawScore(40m, 34m), line.Raw);
    }

    [Fact]
    public void คะแนนจริงมาก่อนคู่ในลำดับ_ก็ยังรวมกันได้()
    {
        var lines = ScoreLines.Fold([Raw(2, 34m), Scaled(1, 4.3m)]);

        Assert.Equal(new RawScore(40m, 34m), Assert.Single(lines).Raw);
    }

    [Fact]
    public void ครูซ่อนคะแนนจริงไว้_ไม่มีบรรทัดรอง()
    {
        // รายการ TeacherOnly ถูกกรองออกก่อนถึง Fold แล้ว เหลือแค่คู่ที่หารแล้ว
        var line = Assert.Single(ScoreLines.Fold([Scaled(1, 4.3m)]));

        Assert.Null(line.Raw);
    }

    [Fact]
    public void คะแนนจริงที่หาคู่ไม่เจอ_ยังแสดงเป็นบรรทัดของตัวเองและบอกว่าเป็นคะแนนดิบ()
    {
        // เช่น ครูซ่อนคู่ที่หารแล้ว แต่เปิดคะแนนจริงไว้ · ต้องไม่หายไปเฉย ๆ และต้องไม่ถูกนับในรวม
        var line = Assert.Single(ScoreLines.Fold([Raw(2, 34m)]));

        Assert.True(line.IsRaw);
        Assert.Null(line.Raw);
    }

    [Fact]
    public void รายการที่ไม่ได้มาจากไฟล์_และรายการคอลัมน์เดียว_ไม่ถูกแตะ()
    {
        var lines = ScoreLines.Fold(
        [
            new ItemRow(5, "งานพิเศษ", 10m, "", 8m),
            new ItemRow(6, "สอบกลางภาค", 20m, "สอบกลางภาค", 19m),
            Scaled(1, 4.3m),
            Raw(2, 34m),
        ]);

        Assert.Equal([5, 6, 1], lines.Select(l => l.Id));
        Assert.All(lines.Take(2), l => Assert.Null(l.Raw));
    }

    [Fact]
    public void ยังไม่มีคะแนน_บรรทัดรองก็ว่างตาม()
    {
        var line = Assert.Single(ScoreLines.Fold([Scaled(1, null), Raw(2, null)]));

        Assert.Equal(new RawScore(40m, null), line.Raw);
    }
}
