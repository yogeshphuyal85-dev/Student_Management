using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.Data.Sqlite;
using SkiaSharp;

namespace Coursework.Data;

public sealed class Student
{
    public int StudentId { get; set; }
    public string StudentNo { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public byte[]? Photo { get; set; }
    public bool IsActive { get; set; } = true;
    public int ClassGroupId { get; set; }
}

public static class Portrait
{
    public const int Limit = 2 * 1024 * 1024;
    public const string Error = "Select a valid JPEG or PNG up to 2 MB and 2048 × 2048 pixels.";

    public static byte[] Decode(byte[] data)
    {
        if (data.Length is 0 or > Limit) throw new ValidationException(Error);
        using var stream = new MemoryStream(data);
        using var codec = SKCodec.Create(stream);
        if (codec == null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png)
            || codec.Info.Width is < 1 or > 2048 || codec.Info.Height is < 1 or > 2048)
            throw new ValidationException(Error);

        using var bitmap = new SKBitmap(codec.Info.Width, codec.Info.Height);
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
            throw new ValidationException(Error);
        using var normalized = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        if (normalized == null || normalized.Size > Limit) throw new ValidationException(Error);
        return normalized.ToArray();
    }
}

public sealed class StudentService(DatabaseConnectionFactory factory, TeacherSession session)
{
    private const string Current = """
        FROM Student s JOIN Enrollment e ON e.StudentId=s.StudentId AND e.IsCurrent=1
        """;

    public List<Student> List(bool includeInactive = false)
    {
        session.RequireAccess();
        using var db = factory.Open();
        return db.Query<Student>("SELECT s.StudentId,StudentNo,FullName,IsActive,ClassGroupId " +
            Current + " WHERE IsActive=1 OR @includeInactive ORDER BY FullName, StudentNo", new { includeInactive }).ToList();
    }

    public Student Get(int id)
    {
        session.RequireAccess();
        using var db = factory.Open();
        return db.QuerySingleOrDefault<Student>("SELECT s.*,e.ClassGroupId " + Current +
            " WHERE s.StudentId=@id", new { id }) ?? throw new ValidationException("Student unavailable.");
    }

    public int Save(Student student)
    {
        session.RequireAccess();
        student.StudentNo = Rules.Required(student.StudentNo, "Student number");
        student.FullName = Rules.Required(student.FullName, "Full name");
        Rules.Positive(student.ClassGroupId, "Class group");
        student.Email = student.Email?.Trim();
        student.Phone = student.Phone?.Trim();
        if (!string.IsNullOrEmpty(student.Email) && !Regex.IsMatch(student.Email, @"^[^\s@]+@[^\s@]+\.[^\s@.]+$"))
            throw new ValidationException("Enter a valid email address.");
        if (!string.IsNullOrEmpty(student.Phone) && (!Regex.IsMatch(student.Phone, @"^\+?[0-9][0-9 -]*[0-9]$")
            || student.Phone.Count(char.IsDigit) is < 7 or > 15))
            throw new ValidationException("Enter 7 to 15 digits, optionally with spaces, hyphens or a leading +.");
        if (student.Photo != null) student.Photo = Portrait.Decode(student.Photo);

        using var db = factory.Open();
        using var tx = db.BeginTransaction();
        int id = student.StudentId;
        try
        {
            if (id == 0)
                id = db.QuerySingle<int>("""
                    INSERT INTO Student(StudentNo,FullName,Email,Phone,Photo)
                    VALUES(@StudentNo,@FullName,@Email,@Phone,@Photo) RETURNING StudentId
                    """, student, tx);
            else
                Rules.Changed(db.Execute("""
                    UPDATE Student SET StudentNo=@StudentNo, FullName=@FullName, Email=@Email,
                        Phone=@Phone, Photo=@Photo WHERE StudentId=@StudentId
                    """, student, tx));
        }
        catch (SqliteException ex) when (ex.SqliteExtendedErrorCode == 2067)
        {
            throw new ValidationException("That student number is already registered.");
        }

        var enrollment = new { id, student.ClassGroupId };
        db.Execute("""
            UPDATE Enrollment SET IsCurrent=0 WHERE StudentId=@id AND IsCurrent=1 AND ClassGroupId<>@ClassGroupId;
            INSERT INTO Enrollment(StudentId,ClassGroupId) VALUES(@id,@ClassGroupId)
            ON CONFLICT(StudentId,ClassGroupId) DO UPDATE SET IsCurrent=1
            """, enrollment, tx);
        tx.Commit();
        return id;
    }

    public void SetActive(int id, bool active)
    {
        session.RequireAccess();
        using var db = factory.Open();
        Rules.Changed(db.Execute("UPDATE Student SET IsActive=@active WHERE StudentId=@id", new { id, active }));
    }
}
