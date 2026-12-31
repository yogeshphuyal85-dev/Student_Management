using System.ComponentModel.DataAnnotations;
using Dapper;

namespace Coursework.Data;

internal static class Rules
{
    public static string Required(string value, string field) =>
        string.IsNullOrWhiteSpace(value) ? throw new ValidationException($"{field} is required.") : value.Trim();

    public static void Positive(int value, string field)
    {
        if (value <= 0) throw new ValidationException($"{field} must be a positive whole number.");
    }

    public static void Changed(int count)
    {
        if (count != 1) throw new ValidationException("Record unavailable. Refresh and try again.");
    }
}

public sealed class ClassGroup
{
    public int ClassGroupId { get; set; }
    public string Programme { get; set; } = "";
    public int Semester { get; set; } = 1;
    public string AcademicYear { get; set; } = "";
    public string Section { get; set; } = "";
    public string Label => $"{Programme} · Semester {Semester} · {AcademicYear} · Section {Section}";
}

public sealed class GroupService(DatabaseConnectionFactory factory, TeacherSession session)
{
    public List<ClassGroup> List()
    {
        session.RequireAccess();
        using var db = factory.Open();
        return db.Query<ClassGroup>("SELECT * FROM ClassGroup WHERE TeacherId=1 ORDER BY Programme, Semester, AcademicYear, Section").ToList();
    }

    public int GetOrCreate(ClassGroup group)
    {
        session.RequireAccess();
        group.Programme = Rules.Required(group.Programme, "Programme");
        group.AcademicYear = Rules.Required(group.AcademicYear, "Academic year");
        group.Section = Rules.Required(group.Section, "Section");
        Rules.Positive(group.Semester, "Semester");
        using var db = factory.Open();
        using var tx = db.BeginTransaction();
        db.Execute("""
            INSERT INTO ClassGroup(TeacherId,Programme,Semester,AcademicYear,Section)
            VALUES(1,@Programme,@Semester,@AcademicYear,@Section) ON CONFLICT DO NOTHING
            """, group, tx);
        var id = db.QuerySingle<int>("""
            SELECT ClassGroupId FROM ClassGroup WHERE TeacherId=1 AND Programme=@Programme
              AND Semester=@Semester AND AcademicYear=@AcademicYear AND Section=@Section
            """, group, tx);
        tx.Commit();
        return id;
    }
}
