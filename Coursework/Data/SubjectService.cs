using System.ComponentModel.DataAnnotations;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Coursework.Data;

public sealed class Subject
{
    public int SubjectId { get; set; }
    public int ClassGroupId { get; set; }
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public int Credits { get; set; } = 1;
}

public sealed class Assessment
{
    public int AssessmentId { get; set; }
    public int SubjectId { get; set; }
    public string Name { get; set; } = "";
    public int MaxMarks { get; set; } = 100;
    public int WeightPercent { get; set; }
}

public sealed class SubjectService(DatabaseConnectionFactory factory, TeacherSession session)
{
    public List<Subject> List(int group)
    {
        session.RequireAccess();
        using var db = factory.Open();
        return db.Query<Subject>("SELECT * FROM Subject WHERE ClassGroupId=@group ORDER BY Code", new { group }).ToList();
    }

    public int Save(Subject item)
    {
        session.RequireAccess();
        item.Code = Rules.Required(item.Code, "Code");
        item.Title = Rules.Required(item.Title, "Title");
        Rules.Positive(item.ClassGroupId, "Class group");
        Rules.Positive(item.Credits, "Credits");
        using var db = factory.Open();
        try
        {
            return db.QuerySingle<int>(item.SubjectId == 0 ? """
                INSERT INTO Subject(ClassGroupId,Code,Title,Credits)
                VALUES(@ClassGroupId,@Code,@Title,@Credits) RETURNING SubjectId
                """ : """
                UPDATE Subject SET ClassGroupId=@ClassGroupId,Code=@Code,Title=@Title,Credits=@Credits
                WHERE SubjectId=@SubjectId RETURNING SubjectId
                """, item);
        }
        catch (SqliteException ex) when (ex.SqliteExtendedErrorCode == 2067)
        {
            throw new ValidationException("This class already has a subject with that code.");
        }
    }

    public void RemoveSubject(int id)
    {
        session.RequireAccess();
        using var db = factory.Open();
        if (db.Execute("""
            DELETE FROM Subject WHERE SubjectId=@id
            AND NOT EXISTS(SELECT 1 FROM Assessment WHERE SubjectId=@id)
            """, new { id }) != 1)
            throw new ValidationException("Remove the assessments before removing this subject.");
    }

    public List<Assessment> Components(int id)
    {
        session.RequireAccess();
        using var db = factory.Open();
        return db.Query<Assessment>("SELECT * FROM Assessment WHERE SubjectId=@id ORDER BY AssessmentId", new { id }).ToList();
    }

    public void Save(Assessment item)
    {
        session.RequireAccess();
        item.Name = Rules.Required(item.Name, "Assessment name");
        Rules.Positive(item.SubjectId, "Subject");
        Rules.Positive(item.MaxMarks, "Maximum marks");
        if (item.WeightPercent is < 1 or > 100)
            throw new ValidationException("Weight must be a whole percentage from 1 to 100.");

        using var db = factory.Open();
        using var tx = db.BeginTransaction();
        int allocated = db.ExecuteScalar<int>("""
            SELECT COALESCE(SUM(WeightPercent),0) FROM Assessment
            WHERE SubjectId=@SubjectId AND AssessmentId<>@AssessmentId
            """, item, tx);
        if (allocated + item.WeightPercent > 100)
            throw new ValidationException($"Only {100 - allocated}% is available for this component.");
        try
        {
            Rules.Changed(db.Execute(item.AssessmentId == 0 ? """
                INSERT INTO Assessment(SubjectId,Name,MaxMarks,WeightPercent)
                VALUES(@SubjectId,@Name,@MaxMarks,@WeightPercent)
                """ : """
                UPDATE Assessment SET Name=@Name,MaxMarks=@MaxMarks,WeightPercent=@WeightPercent
                WHERE AssessmentId=@AssessmentId AND SubjectId=@SubjectId
                """, item, tx));
            tx.Commit();
        }
        catch (SqliteException ex) when (ex.SqliteExtendedErrorCode == 2067)
        {
            throw new ValidationException("This subject already has an assessment with that name.");
        }
    }

    public void RemoveAssessment(int id)
    {
        session.RequireAccess();
        using var db = factory.Open();
        Rules.Changed(db.Execute("DELETE FROM Assessment WHERE AssessmentId=@id", new { id }));
    }
}
