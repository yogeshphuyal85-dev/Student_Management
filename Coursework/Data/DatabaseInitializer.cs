using System.Diagnostics;
using Dapper;

namespace Coursework.Data;

public sealed class DatabaseInitializer(DatabaseConnectionFactory factory)
{
    private static readonly string Migration = ReadMigration();

    private static string ReadMigration()
    {
        using var stream = typeof(DatabaseInitializer).Assembly
            .GetManifestResourceStream("Coursework.Data.Migration001.sql")
            ?? throw new InvalidOperationException("Migration 001 is missing. Repair the application installation.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    public void Initialize() => Initialize(Migration);

    internal void Initialize(string migrationSql)
    {
        using var db = factory.Open();
        // An immediate transaction serializes the version check and migration.
        // Disposal rolls back any uncommitted schema and version changes.
        using var tx = db.BeginTransaction();
        int ReadVersion() => db.ExecuteScalar<int>("PRAGMA user_version", transaction: tx);
        var foreignKeys = db.ExecuteScalar<int>("PRAGMA foreign_keys", transaction: tx);
        if (foreignKeys != 1)
            throw new InvalidOperationException("SQLite foreign keys are disabled. Check the SQLite provider.");

        var version = ReadVersion();
        if (version == 0)
        {
            if (db.ExecuteScalar<int>("SELECT EXISTS(SELECT 1 FROM sqlite_schema)", transaction: tx) != 0)
                throw UnexpectedSchema("Version 0 is not empty");

            db.Execute(migrationSql, transaction: tx);
            version = ReadVersion();
        }

        if (version != 1)
            throw UnexpectedSchema($"Unsupported database version {version}");

        // SQLite stores each CREATE statement without the terminating semicolon.
        // Compare complete definitions including columns, REFERENCES and trigger bodies.
        var expected = Migration.Split("\nCREATE ").Skip(1)
            .Select(part => "CREATE " + part.Split("\nPRAGMA ")[0].TrimEnd().TrimEnd(';'))
            .Order(StringComparer.Ordinal);
        var actual = db.Query<string>("""
            SELECT sql FROM sqlite_schema WHERE name NOT GLOB 'sqlite_*'
            """, transaction: tx)
            .Select(sql => sql.ReplaceLineEndings("\n"))
            .Order(StringComparer.Ordinal);
        var tables = db.Query<string>("""
            SELECT name FROM sqlite_schema WHERE type='table' AND name NOT GLOB 'sqlite_*' ORDER BY name
            """, transaction: tx).ToArray();

        if (tables.Length != 6 || !actual.SequenceEqual(expected))
            throw UnexpectedSchema("The schema differs from migration 001");

#if DEBUG
        var path = db.QuerySingle<string>("SELECT file FROM pragma_database_list WHERE name='main'", transaction: tx);
        Debug.WriteLine($"grades.db3={path}, user_version={version}, foreign_keys={foreignKeys}, tables={string.Join(", ", tables)}");
#endif
        tx.Commit();
    }

    private static InvalidOperationException UnexpectedSchema(string reason) =>
        new($"{reason}. Back up grades.db3 and check that the application and database versions match.");
}
