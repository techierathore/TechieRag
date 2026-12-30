using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using TechieRag.Models;
using TechieRag.VectorStores;
using Xunit;

namespace TechieRag.Tests.VectorStores.Live;

/// <summary>
/// REQ-RAG-152 / BRD-210: a new test database serves the live tests in whatever order they start.
/// </summary>
/// <remarks>
/// Live PostgreSQL run 52772674280 (30 Dec 2026) was red by chance: the database a run makes had no pgvector yet, so a
/// test that works in a schema of its own could put the extension there and take it away again when it dropped the
/// schema. The test here plays that order on a database of its own, step by step, so it does not depend on chance.
/// </remarks>
[Trait("Category", LivePostgresFactAttribute.CategoryName)]
public sealed class LiveTestDatabaseTests
{
    /// <summary>
    /// The first store opens a new database in a schema of its own, a second one starts beside it on the default
    /// schema, and the first schema is dropped: the extension is in <c>public</c> throughout, and the second store
    /// starts, stores and searches.
    /// </summary>
    /// <returns>A task that completes when both stores are done.</returns>
    [LivePostgresFact(DisplayName = "REQ-RAG-152 NewTestDatabaseServesTestsInAnyOrder")]
    public async Task NewTestDatabaseServesTestsInAnyOrder()
    {
        var database = TestDatabase.CreatePostgres()!;
        await using var plain = NewDataSource(database);
        Assert.Equal("public", await ReadExtensionSchemaAsync(plain));
        await ExecuteAsync(plain, "CREATE SCHEMA firstcomer");

        await using (var first = NewStore(database, "firstcomer,public"))
        {
            await first.InitializeAsync();
            await using var second = NewStore(database, searchPath: null);
            await second.InitializeAsync();
            await second.UpsertAsync(new TextChunk { DocumentId = "doc", Text = "kept", Vector = [1f, 0f, 0f] });

            await ExecuteAsync(plain, "DROP SCHEMA firstcomer CASCADE");

            Assert.Equal("kept", Assert.Single(await second.SearchAsync([1f, 0f, 0f], topK: 5)).Chunk.Text);
        }

        Assert.Equal("public", await ReadExtensionSchemaAsync(plain));
    }

    private static NpgsqlDataSource NewDataSource(string database) =>
        NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(database) { Pooling = false });

    private static PgVectorStore NewStore(string database, string? searchPath) => new(
        new NpgsqlConnectionStringBuilder(database) { SearchPath = searchPath, Pooling = false }.ConnectionString,
        NullLogger<PgVectorStore>.Instance,
        vectorDimension: 3);

    private static async Task ExecuteAsync(NpgsqlDataSource source, string sql)
    {
        await using var command = source.CreateCommand(sql);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Reads the schema that holds pgvector, or null when the database does not have it.</summary>
    private static async Task<string?> ReadExtensionSchemaAsync(NpgsqlDataSource source)
    {
        await using var command = source.CreateCommand(
            "SELECT n.nspname FROM pg_extension e JOIN pg_namespace n ON n.oid = e.extnamespace WHERE e.extname = 'vector'");
        return await command.ExecuteScalarAsync() as string;
    }
}
