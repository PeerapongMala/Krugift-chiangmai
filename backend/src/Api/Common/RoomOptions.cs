using Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Api.Common;

/// <summary>ตัวเลือกห้องหนึ่งห้องพร้อมเลขที่ที่มีจริง · ไม่มีชื่อนักเรียนเด็ดขาด</summary>
public sealed record RoomOption(string Name, List<int> Nos);

/// <summary>
/// รายการห้องสำหรับ combobox ห้อง + เลขที่ (หน้าดูคะแนนด่วน และหน้าเชื่อมบัญชีครั้งแรก)
/// รวมห้องชื่อเดียวกันของทุกภาคเรียนเป็นตัวเลือกเดียว เด็กคนเดียวกันอยู่ ม.1/6 ทั้งสองวิชา
/// ไม่ต้องให้เด็กรู้ว่าตัวเองอยู่ "ภาคเรียน" ไหน
/// </summary>
public static class RoomOptions
{
    public static async Task<List<RoomOption>> ListAsync(IQueryable<Classroom> classrooms)
    {
        var rooms = await classrooms
            .Select(c => new { c.Name, Nos = c.Enrollments.Select(e => e.No).ToList() })
            .ToListAsync();

        return rooms
            .GroupBy(r => r.Name)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new RoomOption(g.Key, g.SelectMany(r => r.Nos).Distinct().Order().ToList()))
            .ToList();
    }
}
