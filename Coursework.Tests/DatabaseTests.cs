using System.ComponentModel.DataAnnotations;
using Coursework.Data;
using Dapper;
using Microsoft.Data.Sqlite;
using SkiaSharp;
using Xunit;

namespace Coursework.Tests;

public sealed class DatabaseTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("Grades-");
    private readonly DatabaseConnectionFactory factory;
    private readonly DatabaseInitializer initializer;
    private readonly TeacherSession session;
    private readonly StudentService students;
    private readonly GroupService groups;
    private readonly SubjectService subjects;
    private readonly string password = Guid.NewGuid().ToString();
    private readonly string next = Guid.NewGuid().ToString();

    public DatabaseTests()
    {
        factory = new(Path.Combine(directory.FullName, "app", "grades.db3"));
        initializer = new(factory);
        session = new(factory);
        students = new(factory, session);
        groups = new(factory, session);
        subjects = new(factory, session);
    }

    public void Dispose() => directory.Delete(true);

    private string Login()
    {
        initializer.Initialize();
        var code = session.Setup(" Instructor ", password);
        session.SignIn("instructor", password);
        return code;
    }

    private int Group(string section = "A") => groups.GetOrCreate(new ClassGroup
        { Programme = "CS", AcademicYear = "2026", Section = section });

    private static Student Sample(int id) => new() { StudentNo = " Ab1 ", FullName = " Alex Example ", ClassGroupId = id };
    private static Subject Course(int id) => new() { Code = " Cs1 ", Title = "Applied IT", ClassGroupId = id };
    private static Assessment Part(int id, string name, int weight) => new()
        { SubjectId = id, Name = name, WeightPercent = weight };

    [Fact]
    public void EmptyFileAndRestart()
    {
        initializer.Initialize();
        Assert.True(session.NeedsSetup());
        using (var db = factory.Open())
        {
            Assert.Equal(1, db.ExecuteScalar<int>("PRAGMA foreign_keys"));
            db.Execute("INSERT INTO Student(StudentNo, FullName) VALUES(@No,@Name)", new { No = "Ab1", Name = "Example" });
        }
        initializer.Initialize();
        using var reopened = factory.Open();
        Assert.Equal(1, reopened.ExecuteScalar<int>("PRAGMA foreign_keys"));
        Assert.Equal(1, reopened.ExecuteScalar<int>("PRAGMA user_version"));
        Assert.Equal(6, reopened.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_schema WHERE type='table'"));
        Assert.Equal("Example", reopened.QuerySingle<string>("SELECT FullName FROM Student"));
        Assert.Equal(2067, Assert.Throws<SqliteException>(() => reopened.Execute(
            "INSERT INTO Student(StudentNo,FullName) VALUES(@No,@Name)", new { No = "AB1", Name = "Other" })).SqliteExtendedErrorCode);
        Assert.Equal(787, Assert.Throws<SqliteException>(() => reopened.Execute("""
            INSERT INTO Assessment(SubjectId,Name,MaxMarks,WeightPercent) VALUES(@SubjectId,@Name,@MaxMarks,@WeightPercent)
            """, Part(123, "Orphan", 40))).SqliteExtendedErrorCode);
    }

    [Fact]
    public void InvalidMigrationRollsBack()
    {
        Assert.Throws<InvalidOperationException>(() => initializer.Initialize("CREATE TABLE Partial(Id INTEGER); PRAGMA user_version=1;"));
        using (var db = factory.Open())
        {
            Assert.Equal(0, db.ExecuteScalar<int>("PRAGMA user_version"));
            Assert.Equal(0, db.ExecuteScalar<int>("SELECT count(*) FROM sqlite_schema"));
        }
        initializer.Initialize();
    }

    [Theory]
    [InlineData("CREATE TABLE Existing(Id INTEGER)", false)]
    [InlineData("PRAGMA user_version=2", true)]
    [InlineData("DROP INDEX UX_CurrentEnrollment", true)]
    [InlineData("DROP TRIGGER LimitWeightUpdate", true)]
    [InlineData("ALTER TABLE Student DROP COLUMN Photo", true)]
    [InlineData("DROP TABLE Assessment", true)]
    [InlineData("CREATE TABLE Extra(Id INTEGER)", true)]
    public void UnexpectedDatabaseIsUntouched(string sql, bool initialize)
    {
        if (initialize) initializer.Initialize();
        using var db = factory.Open();
        db.Execute(sql);
        string Schema() => db.ExecuteScalar<int>("PRAGMA user_version") +
            db.QuerySingle<string>("SELECT group_concat(sql) FROM sqlite_schema");
        var before = Schema();
        Assert.Throws<InvalidOperationException>(initializer.Initialize);
        Assert.Equal(before, Schema());
    }

    [Fact]
    public void SetupSignInAndThrottle()
    {
        Assert.Throws<SqliteException>(() => session.NeedsSetup());
        initializer.Initialize();
        Assert.Throws<ValidationException>(() => session.Setup(" ", password));
        var code = session.Setup(" Instructor ", password);
        Assert.False(session.NeedsSetup());
        Assert.False(session.SignedIn);
        Assert.Throws<ValidationException>(() => session.Setup("Other", next));
        using var db = factory.Open();
        var teacher = db.QuerySingle<Teacher>("SELECT * FROM Teacher WHERE TeacherId=1");
        Assert.Equal("Instructor", teacher.Username);
        Assert.NotEqual(password, teacher.PasswordHash);
        Assert.NotEqual(code, teacher.RecoveryHash);
        for (var i = 0; i < 5; i++)
            Assert.Throws<ValidationException>(() => session.SignIn("Instructor", next));
        Assert.Throws<ValidationException>(() => session.SignIn("Instructor", password));
        Assert.False(session.SignedIn);
    }

    [Fact]
    public void AccessIsRevokedOnLockLogoutAndRestart()
    {
        void Denied()
        {
            Assert.False(session.SignedIn);
            Assert.Throws<UnauthorizedAccessException>(() => students.List());
            Assert.Throws<UnauthorizedAccessException>(() => students.Save(Sample(1)));
            Assert.Throws<UnauthorizedAccessException>(() => groups.List());
            Assert.Throws<UnauthorizedAccessException>(() => subjects.Components(1));
            Assert.Throws<UnauthorizedAccessException>(() => subjects.RemoveSubject(1));
            Assert.Throws<UnauthorizedAccessException>(() => session.ChangePassword(password, next));
        }
        Denied();
        Login();
        session.Lock();
        Denied();
        Assert.True(session.Locked);
        Assert.Throws<ValidationException>(() => session.SignIn("Instructor", next));
        session.SignIn("Instructor", password);
        Assert.True(session.SignedIn);
        session.SignOut();
        Denied();
        Assert.False(new TeacherSession(factory).SignedIn);
    }

    [Fact]
    public void ChangeAndRecoveryRequireFreshSignInAndRotateCode()
    {
        var code = Login();
        Assert.Throws<ValidationException>(() => session.ChangePassword(next, password));
        session.ChangePassword(password, next);
        Assert.False(session.SignedIn);
        Assert.Throws<ValidationException>(() => session.SignIn("Instructor", password));
        session.SignIn("Instructor", next);
        session.SignOut();
        Assert.Throws<ValidationException>(() => session.Reset(next, password));
        var rotated = session.Reset(code, password);
        Assert.NotEqual(code, rotated);
        Assert.False(session.SignedIn);
        Assert.Throws<ValidationException>(() => session.Reset(code, next));
        Assert.Throws<ValidationException>(() => session.SignIn("Instructor", next));
        session.SignIn("Instructor", password);
        session.SignOut();
        session.Reset(rotated, next);
        session.SignIn("Instructor", next);
    }

    [Fact]
    public void RegistrationsTransfersAndStatusPersist()
    {
        Login();
        var a = Group();
        Assert.Equal(a, Group(" a "));
        var b = Group("B");
        var id = students.Save(Sample(a));
        var duplicate = Sample(a);
        duplicate.StudentNo = "  AB1 ";
        Assert.Throws<ValidationException>(() => students.Save(duplicate));
        var edit = students.Get(id);
        Assert.Equal("Ab1", edit.StudentNo);
        edit.FullName = "Example Two";
        edit.ClassGroupId = b;
        students.Save(edit);
        Assert.Equal(b, students.Get(id).ClassGroupId);
        edit.ClassGroupId = a;
        students.Save(edit);
        students.SetActive(id, false);
        Assert.Empty(students.List());
        Assert.False(Assert.Single(students.List(true)).IsActive);
        students.SetActive(id, true);
        initializer.Initialize();
        var reopened = new TeacherSession(factory);
        reopened.SignIn("Instructor", password);
        var row = Assert.Single(new StudentService(factory, reopened).List());
        Assert.Equal("Example Two", row.FullName);
        Assert.Equal(a, row.ClassGroupId);
        using var db = factory.Open();
        Assert.Equal(2, db.ExecuteScalar<int>("SELECT count(*) FROM Enrollment"));
        Assert.Equal(1, db.ExecuteScalar<int>("SELECT sum(IsCurrent) FROM Enrollment"));
    }

    [Fact]
    public void EnrollmentFailureRollsBackStudentAndMove()
    {
        Login();
        Assert.Throws<SqliteException>(() => students.Save(Sample(999)));
        var a = Group();
        var id = students.Save(Sample(a));
        var edit = students.Get(id);
        edit.FullName = "Changed";
        edit.ClassGroupId = 999;
        Assert.Throws<SqliteException>(() => students.Save(edit));
        Assert.Equal("Alex Example", students.Get(id).FullName);
        Assert.Equal(a, students.Get(id).ClassGroupId);
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    public void PicturesAreValidatedPreservedAndRemoved(SKEncodedImageFormat format)
    {
        Login();
        var row = Sample(Group());
        using var bitmap = new SKBitmap(12, 12);
        bitmap.Erase(SKColors.Navy);
        using var encoded = bitmap.Encode(format, 90);
        row.Photo = encoded.ToArray();
        var id = students.Save(row);
        Assert.Null(Assert.Single(students.List()).Photo);
        var edit = students.Get(id);
        Assert.NotNull(edit.Photo);
        edit.Email = "test@example.com";
        students.Save(edit);
        Assert.Equal(row.Photo, students.Get(id).Photo);
        edit.Photo = null;
        students.Save(edit);
        Assert.Null(students.Get(id).Photo);
        edit.Photo = [1, 2, 3];
        Assert.Throws<ValidationException>(() => students.Save(edit));
        Assert.Throws<ValidationException>(() => Portrait.Decode(new byte[Portrait.Limit + 1]));
    }

    [Fact]
    public void RejectInvalidStudentAndGroup()
    {
        Login();
        Assert.Throws<ValidationException>(() => Group("  "));
        var row = Sample(Group());
        row.Phone = "123abc";
        Assert.Throws<ValidationException>(() => students.Save(row));
        row.Phone = null;
        row.Email = "bad@";
        Assert.Throws<ValidationException>(() => students.Save(row));
        row.Email = null;
        row.StudentNo = " ";
        Assert.Throws<ValidationException>(() => students.Save(row));
        Assert.Empty(students.List());
    }

    [Fact]
    public void SubjectsMarksWeightsAndRestrictedRemoval()
    {
        Login();
        int group = Group();
        students.Save(Sample(group));
        int id = subjects.Save(Course(group));
        var duplicate = Course(group);
        duplicate.Code = "CS1";
        Assert.Throws<ValidationException>(() => subjects.Save(duplicate));
        subjects.Save(Course(Group("B")));
        var edit = Assert.Single(subjects.List(group));
        edit.Credits = 0;
        Assert.Throws<ValidationException>(() => subjects.Save(edit));
        edit.Credits = 3;
        subjects.Save(edit);
        var project = Part(id, "Project", 40);
        project.MaxMarks = 0;
        Assert.Throws<ValidationException>(() => subjects.Save(project));
        project.MaxMarks = 80;
        subjects.Save(project);
        Assert.Throws<ValidationException>(() => subjects.Save(Part(id, " project ", 5)));
        Assert.Throws<ValidationException>(() => subjects.Save(Part(id, "Exam", 61)));
        subjects.Save(Part(id, "Exam", 60));
        var exam = subjects.Components(id).Last();
        exam.WeightPercent = 59;
        subjects.Save(exam);
        exam.WeightPercent = 60;
        subjects.Save(exam);
        exam.WeightPercent = 61;
        Assert.Throws<ValidationException>(() => subjects.Save(exam));
        Assert.Throws<ValidationException>(() => subjects.RemoveSubject(id));
        initializer.Initialize();
        var parts = subjects.Components(id);
        Assert.Equal(new[] { 80, 100 }, parts.Select(p => p.MaxMarks));
        Assert.Equal(new[] { 40, 60 }, parts.Select(p => p.WeightPercent));
        Assert.Equal(3, Assert.Single(subjects.List(group)).Credits);
        foreach (var part in parts) subjects.RemoveAssessment(part.AssessmentId);
        subjects.RemoveSubject(id);
        Assert.Empty(subjects.List(group));
    }

    [Fact]
    public void TriggersEnforceInsertAndUpdateIndependently()
    {
        Login();
        var id = subjects.Save(Course(Group()));
        using var db = factory.Open();
        void Add(string name, int weight) => db.Execute("""
            INSERT INTO Assessment(SubjectId,Name,MaxMarks,WeightPercent) VALUES(@SubjectId,@Name,@MaxMarks,@WeightPercent)
            """, Part(id, name, weight));
        Add("Project", 40);
        Assert.Equal(1811, Assert.Throws<SqliteException>(() => Add("Exam", 61)).SqliteExtendedErrorCode);
        Add("Exam", 60);
        Assert.Equal(1811, Assert.Throws<SqliteException>(() => db.Execute(
            "UPDATE Assessment SET WeightPercent=@weight WHERE Name=@name", new { weight = 61, name = "Exam" })).SqliteExtendedErrorCode);
        Assert.Equal(100, db.ExecuteScalar<int>("SELECT SUM(WeightPercent) FROM Assessment"));
    }
}
