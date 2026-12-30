using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using TechieRag.VectorStores;

namespace TechieRag.Tests.VectorStores.Live;

/// <summary>A schema of its own on the live server, dropped with everything in it when disposed.</summary>
/// <remarks>
/// For a live test whose result depends on every row of a table (a count, an index built on an empty table): the test
/// classes run at the same time and share the tables of the <c>public</c> schema.
/// </remarks>
internal sealed class LiveTestSchema : IAsyncDisposable
{
    private readonly string name;

    private LiveTestSchema(string name) => this.name = name;

    /// <summary>Creates a new empty schema.</summary>
    /// <returns>The schema.</returns>
    public static async Task<LiveTestSchema> CreateAsync()
    {
        var schema = new LiveTestSchema("trtest" + Guid.NewGuid().ToString("N")[..12]);
        await schema.ExecuteAsync($"CREATE SCHEMA {schema.name}");
        return schema;
    }

    /// <summary>A store whose tables live in this schema.</summary>
    /// <param name="dimension">The width of its vectors.</param>
    /// <param name="indexOnly">Whether the planner is told not to scan the table directly.</param>
    /// <returns>The store; the caller initialises it.</returns>
    public PgVectorStore NewStore(int dimension, bool indexOnly = false)
    {
        var builder = new NpgsqlConnectionStringBuilder(TestDatabase.ConnectionString!)
        {
            SearchPath = name + ",public",
            Pooling = false
        };
        if (indexOnly)
        {
            builder.Options = "-c enable_seqscan=off";
        }

        return new PgVectorStore(builder.ConnectionString, NullLogger<PgVectorStore>.Instance, dimension);
    }

    /// <summary>Runs one statement inside this schema.</summary>
    /// <param name="sql">The statement.</param>
    /// <returns>A task.</returns>
    public async Task ExecuteAsync(string sql)
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Gets the access method of an index in this schema.</summary>
    /// <param name="indexName">The index name, lower case.</param>
    /// <returns>For example <c>hnsw</c>, or null when there is no such index.</returns>
    public async Task<string?> IndexMethodAsync(string indexName)
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT am.amname FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            JOIN pg_am am ON am.oid = c.relam
            WHERE n.nspname = @Schema AND c.relname = @Index
            """;
        command.Parameters.AddWithValue("Schema", name);
        command.Parameters.AddWithValue("Index", indexName);
        return await command.ExecuteScalarAsync() as string;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync() => await ExecuteAsync($"DROP SCHEMA IF EXISTS {name} CASCADE");

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var builder = new NpgsqlConnectionStringBuilder(TestDatabase.ConnectionString!)
        {
            SearchPath = name + ",public",
            Pooling = false
        };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        return connection;
    }
}
