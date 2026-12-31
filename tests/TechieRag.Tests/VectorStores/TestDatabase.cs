using Microsoft.Data.Sqlite;
using Npgsql;
using TechieRag.Tests.VectorStores.Live;

namespace TechieRag.Tests.VectorStores;

/// <summary>
/// The one way a test reaches a database: a test database of its own, never one of the owner's databases.
/// </summary>
/// <remarks>
/// <para><b>PostgreSQL.</b> <see cref="ConnectionString"/> makes one database for this test run on the configured
/// server, named <c>tft_techierag_&lt;UTC yyyyMMddHHmmss&gt;_&lt;4 hex&gt;</c> (the TechieFlow test prefix and the
/// name form its <c>tf-resources.sh new-db</c> uses, so a database a killed run leaves behind is swept by the
/// framework), and drops it when the run ends. The server connection is only used against the maintenance database
/// <c>postgres</c>, to create and drop it.</para>
/// <para><b>It holds pgvector in <c>public</c> before a test opens it.</b> A PostgreSQL database holds an extension
/// once, in one schema. Several live tests work in a schema of their own; when one of them opened a database without
/// the extension first, its store put <c>vector</c> into that schema, so the tests running beside it did not find the
/// type, and dropping the schema took the extension away. Which test opens first is chance (Live PostgreSQL run
/// 52772674280, 30 Dec 2026).</para>
/// <para><b>SQLite.</b> A test database is a file in the system temp folder; <see cref="CheckedSqlite"/> refuses
/// any other.</para>
/// <para>Both refuse the owner's databases by name (<see cref="OwnerDatabases"/>) and throw, so a wrong setting
/// stops the test before it opens anything.</para>
/// </remarks>
public static class TestDatabase
{
    /// <summary>What every database a test makes starts with (tests/verify/testsettings.json, Verify:Db:TestPrefix).</summary>
    public const string TestPrefix = "tft_techierag_";

    private const string MaintenanceDatabase = "postgres";

    private static readonly Lazy<string?> RunDatabase = new(CreatePostgres);

    /// <summary>Gets the owner's own databases, never opened by a test (Verify:Db:OwnerDatabases).</summary>
    public static IReadOnlyList<string> OwnerDatabases { get; } = ["techierag"];

    /// <summary>
    /// Gets the connection string of this run's own PostgreSQL test database, made on first use; null when no
    /// server is configured in <c>livetests.settings.json</c>.
    /// </summary>
    public static string? ConnectionString => RunDatabase.Value;

    /// <summary>Makes a new test database name.</summary>
    /// <returns>A name such as <c>tft_techierag_20261224043000_a1b2</c>.</returns>
    public static string NewName() => $"{TestPrefix}{DateTime.UtcNow:yyyyMMddHHmmss}_{Random.Shared.Next(0x10000):x4}";

    /// <summary>Makes a path for a new SQLite test database in the system temp folder.</summary>
    /// <returns>The file path; the file itself is not created.</returns>
    public static string NewSqlitePath() => Path.Combine(Path.GetTempPath(), NewName() + ".db");

    /// <summary>Throws unless a PostgreSQL database name is a test database.</summary>
    /// <param name="databaseName">The database name.</param>
    /// <returns>The same name.</returns>
    /// <exception cref="InvalidOperationException">The name is an owner database or lacks the test prefix.</exception>
    public static string Refuse(string? databaseName)
    {
        var name = databaseName ?? string.Empty;
        if (OwnerDatabases.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Refused: \"{name}\" is one of the owner's databases; a test uses a test database of its own.");
        }

        if (!name.StartsWith(TestPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Refused: \"{name}\" is not a test database; its name must start with {TestPrefix}.");
        }

        return name;
    }

    /// <summary>Throws unless a SQLite path or connection string names a file in the system temp folder.</summary>
    /// <param name="pathOrConnectionString">A file path, or a connection string with a <c>Data Source</c>.</param>
    /// <returns>The same value.</returns>
    /// <exception cref="InvalidOperationException">The file is outside the temp folder or is named like an owner database.</exception>
    public static string CheckedSqlite(string pathOrConnectionString)
    {
        var path = pathOrConnectionString.Contains('=', StringComparison.Ordinal) && !File.Exists(pathOrConnectionString)
            ? new SqliteConnectionStringBuilder(pathOrConnectionString).DataSource
            : pathOrConnectionString;
        var full = Path.GetFullPath(path);
        var temp = Path.GetFullPath(Path.GetTempPath());
        if (!full.StartsWith(temp, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Refused: {full} is not in the temp folder; a SQLite test database lives in {temp}.");
        }

        if (OwnerDatabases.Contains(Path.GetFileNameWithoutExtension(full), StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Refused: {full} is named like one of the owner's databases.");
        }

        return pathOrConnectionString;
    }

    /// <summary>
    /// Creates a new PostgreSQL test database with pgvector in its <c>public</c> schema, and arranges for it to be
    /// dropped when the run ends. A test that needs the run's database uses <see cref="ConnectionString"/>; only one
    /// that needs a database nobody has opened yet makes another here.
    /// </summary>
    /// <returns>Its connection string, or null when no server is configured.</returns>
    public static string? CreatePostgres()
    {
        var server = LiveTestSettings.PostgresConnectionString;
        if (server is null)
        {
            return null;
        }

        var name = Refuse(NewName());
        var maintenance = new NpgsqlConnectionStringBuilder(server) { Database = MaintenanceDatabase, Pooling = false }.ConnectionString;
        Run(maintenance, $"CREATE DATABASE \"{name}\"");
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Drop(maintenance, name);
        var database = new NpgsqlConnectionStringBuilder(server) { Database = name };
        Run(new NpgsqlConnectionStringBuilder(database.ConnectionString) { Pooling = false }.ConnectionString,
            "CREATE EXTENSION vector WITH SCHEMA public");
        return database.ConnectionString;
    }

    /// <summary>Drops this run's database; a failure leaves it for the framework's sweep, which knows the name form.</summary>
    private static void Drop(string maintenance, string name)
    {
        NpgsqlConnection.ClearAllPools();
        try
        {
            Run(maintenance, $"DROP DATABASE IF EXISTS \"{Refuse(name)}\" WITH (FORCE)");
        }
        catch (NpgsqlException)
        {
            // The server went away first: tf-resources.sh drops names of this form at the verify's end.
        }
    }

    private static void Run(string connectionString, string sql)
    {
        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();
        using var command = new NpgsqlCommand(sql, connection);
        command.ExecuteNonQuery();
    }
}
