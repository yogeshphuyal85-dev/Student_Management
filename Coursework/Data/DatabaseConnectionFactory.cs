using Microsoft.Data.Sqlite;

namespace Coursework.Data;

public sealed class DatabaseConnectionFactory(string path)
{
    public SqliteConnection Open()
    {
        if (!Path.IsPathFullyQualified(path))
            throw new ArgumentException("An absolute database path is required.", nameof(path));

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            ForeignKeys = true,
            Pooling = false
        }.ToString());
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
