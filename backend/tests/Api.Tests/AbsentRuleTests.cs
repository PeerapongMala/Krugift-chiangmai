using Api.Common;
using Api.Import;

namespace Api.Tests;

public class AbsentRuleTests
{
    static readonly BookItem Paired = new(8, "สอบ 1 (อัตราส่วน)", 5m, 7, 40m);
    static readonly BookItem Single = new(4, "สอบกลางภาค", 20m);

    static BookScore Cell(decimal? value, decimal? raw) => new(0, 0, value, raw);

    [Fact]
    public void คะแนนจริงเป็นศูนย์ครั้งแรก_ตีเป็นขาดสอบ()
    {
        Assert.Equal(ScoreState.AbsentState, AbsentRule.Decide(Paired, Cell(0, 0), old: null, realZero: false));
    }

    [Fact]
    public void ครูเอาติ๊กออก_ได้ศูนย์จริง()
    {
        Assert.Equal(new ScoreState(0, 0, false), AbsentRule.Decide(Paired, Cell(0, 0), old: null, realZero: true));
    }

    [Fact]
    public void ไฟล์ยังเป็นศูนย์และเคยตัดสินแล้ว_คงของเดิม()
    {
        Assert.Null(AbsentRule.Decide(Paired, Cell(0, 0), ScoreState.AbsentState, realZero: false));
        Assert.Null(AbsentRule.Decide(Paired, Cell(0, 0), new ScoreState(0, 0, false), realZero: false));
    }

    [Fact]
    public void สอบย้อนหลังได้คะแนน_ยกเลิกขาดสอบ()
    {
        Assert.Equal(new ScoreState(3.5m, 28, false), AbsentRule.Decide(Paired, Cell(3.5m, 28), ScoreState.AbsentState, realZero: false));
    }

    [Fact]
    public void รายการคอลัมน์เดียวศูนย์ยังเป็นศูนย์()
    {
        Assert.Equal(new ScoreState(0, null, false), AbsentRule.Decide(Single, Cell(0, null), old: null, realZero: false));
    }
}

public class ScoreMathTests
{
    [Theory]
    [InlineData(34, 40, 5, 1, 4.3)]   // 4.25 ปัดครึ่งขึ้น
    [InlineData(33, 40, 5, 1, 4.1)]   // 4.125
    [InlineData(32.5, 45, 10, 0, 7)]  // 7.22
    [InlineData(43, 40, 10, 0, 10)]   // เกินเต็ม ตัดเหลือเต็ม
    public void คิดคะแนนจริงเป็นคะแนนเก็บ(double raw, double rawMax, double max, int decimals, double expected)
    {
        Assert.Equal((decimal)expected, ScoreMath.Scale((decimal)raw, (decimal)rawMax, (decimal)max, decimals));
    }

    [Fact]
    public void เดาทศนิยมจากคะแนนที่มี()
    {
        Assert.Equal(0, ScoreMath.DecimalsOf([7m, 8.00m]));
        Assert.Equal(1, ScoreMath.DecimalsOf([4.3m, 5m]));
        Assert.Equal(2, ScoreMath.DecimalsOf([7.22m, 4.3m]));
        Assert.Equal(0, ScoreMath.DecimalsOf([]));
    }
}
