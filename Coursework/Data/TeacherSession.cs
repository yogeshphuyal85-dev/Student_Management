using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using Dapper;
using Microsoft.AspNetCore.Identity;

namespace Coursework.Data;

internal sealed class Teacher
{
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string RecoveryHash { get; set; } = "";
}

public sealed class TeacherSession(DatabaseConnectionFactory factory)
{
    private readonly PasswordHasher<Teacher> hasher = new();
    private int failures;
    private DateTimeOffset blockedUntil;
    public bool SignedIn { get; private set; }
    public bool Locked { get; private set; }

    public bool NeedsSetup()
    {
        using var db = factory.Open();
        return db.ExecuteScalar<int>("SELECT COUNT(*) FROM Teacher") == 0;
    }

    public void RequireAccess()
    {
        if (!SignedIn) throw new UnauthorizedAccessException("Sign in to continue.");
    }

    public void SignOut()
    {
        SignedIn = false;
        Locked = false;
    }

    public void Lock()
    {
        RequireAccess();
        SignedIn = false;
        Locked = true;
    }

    private static void ValidatePassword(string password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length is < 12 or > 128)
            throw new ValidationException("Use 12 to 128 characters for the password.");
    }

    private string SetSecrets(Teacher teacher, string password)
    {
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
        teacher.PasswordHash = hasher.HashPassword(teacher, password);
        teacher.RecoveryHash = hasher.HashPassword(teacher, code);
        return code;
    }

    public string Setup(string username, string password)
    {
        var teacher = new Teacher { Username = Rules.Required(username, "Username") };
        ValidatePassword(password);
        using var db = factory.Open();
        using var tx = db.BeginTransaction();
        if (db.ExecuteScalar<int>("SELECT COUNT(*) FROM Teacher", transaction: tx) != 0)
            throw new ValidationException("An account already exists. Sign in instead.");
        var code = SetSecrets(teacher, password);
        db.Execute("INSERT INTO Teacher VALUES (1, @Username, @PasswordHash, @RecoveryHash)", teacher, tx);
        tx.Commit();
        SignOut();
        return code;
    }

    private void Verify(Teacher? teacher, string secret, bool recovery = false, string? username = null)
    {
        if (DateTimeOffset.UtcNow < blockedUntil)
            throw new ValidationException("Too many attempts. Wait 30 seconds and try again.");

        if (teacher == null || hasher.VerifyHashedPassword(teacher,
                recovery ? teacher.RecoveryHash : teacher.PasswordHash, secret) == PasswordVerificationResult.Failed
            || (username != null && !teacher.Username.Equals(username.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            if (++failures >= 5)
            {
                blockedUntil = DateTimeOffset.UtcNow.AddSeconds(30);
                failures = 0;
            }
            throw new ValidationException("Could not verify your details. Try again.");
        }
        failures = 0;
    }

    public void SignIn(string username, string password)
    {
        using var db = factory.Open();
        Verify(db.QuerySingleOrDefault<Teacher>("SELECT * FROM Teacher"), password, username: username ?? "");
        Locked = false;
        SignedIn = true;
    }

    public void ChangePassword(string current, string replacement)
    {
        RequireAccess();
        ValidatePassword(replacement);
        using var db = factory.Open();
        using var tx = db.BeginTransaction();
        var teacher = db.QuerySingle<Teacher>("SELECT * FROM Teacher", transaction: tx);
        Verify(teacher, current);
        if (current == replacement) throw new ValidationException("Choose a different password.");
        teacher.PasswordHash = hasher.HashPassword(teacher, replacement);
        db.Execute("UPDATE Teacher SET PasswordHash=@PasswordHash WHERE TeacherId=1", teacher, tx);
        tx.Commit();
        SignOut();
    }

    public string Reset(string code, string replacement)
    {
        ValidatePassword(replacement);
        using var db = factory.Open();
        using var tx = db.BeginTransaction();
        var teacher = db.QuerySingle<Teacher>("SELECT * FROM Teacher", transaction: tx);
        Verify(teacher, code.Trim(), recovery: true);
        if (hasher.VerifyHashedPassword(teacher, teacher.PasswordHash, replacement) != PasswordVerificationResult.Failed)
            throw new ValidationException("Choose a different password.");
        var next = SetSecrets(teacher, replacement);
        db.Execute("UPDATE Teacher SET PasswordHash=@PasswordHash, RecoveryHash=@RecoveryHash WHERE TeacherId=1", teacher, tx);
        tx.Commit();
        SignOut();
        return next;
    }
}
