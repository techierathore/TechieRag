using TechieRag.Local.Runtime;
using Xunit;

namespace TechieRag.Local.Tests;

/// <summary>
/// The built-in model's JSON call on a native build without guidance support, wherever that build reports
/// it (REQ-RAG-174 / Sevak TR-RAG-067). A fake runtime stands in for GenAI's native classes.
/// </summary>
public sealed class GuidanceFallbackTests
{
    private const string Schema = """{"type":"object"}""";
    private const string NoGuidance = "Guidance is unavailable in this build (guidance_type=\"json_schema\"). Rebuild with use_guidance=true.";

    /// <summary>
    /// The Mac Catalyst and iOS build: SetGuidance is accepted and the generator's constructor throws the
    /// guidance error. The call is made again without guidance and gets its generator, the guided
    /// parameters are disposed, and the next JSON call never asks for guidance.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-174 GuidanceErrorFromGeneratorFallsBack")]
    public void GuidanceErrorFromGeneratorFallsBack()
    {
        var fallback = new GuidanceFallback();
        var made = new List<FakeParams>();

        var first = Make(fallback, made, guidanceThrowsIn: Where.Generator);
        var second = Make(fallback, made, guidanceThrowsIn: Where.Generator);

        Assert.True(fallback.Unavailable);
        Assert.Null(first.Generator.Parameters.Schema);
        Assert.Null(second.Generator.Parameters.Schema);
        Assert.Equal(3, made.Count);
        Assert.True(made[0].Disposed);
        Assert.False(made[1].Disposed);
    }

    /// <summary>
    /// The Windows and Linux build: SetGuidance throws the guidance error itself; the call falls back the
    /// same way.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-174 GuidanceErrorFromSetGuidanceFallsBack")]
    public void GuidanceErrorFromSetGuidanceFallsBack()
    {
        var fallback = new GuidanceFallback();
        var made = new List<FakeParams>();

        var result = Make(fallback, made, guidanceThrowsIn: Where.SetGuidance);

        Assert.True(fallback.Unavailable);
        Assert.Null(result.Generator.Parameters.Schema);
        Assert.True(made[0].Disposed);
    }

    /// <summary>A build with guidance support guides the answer by the schema, once.</summary>
    [Fact(DisplayName = "REQ-RAG-174 GuidanceIsKeptWhereSupported")]
    public void GuidanceIsKeptWhereSupported()
    {
        var fallback = new GuidanceFallback();
        var made = new List<FakeParams>();

        var result = Make(fallback, made, guidanceThrowsIn: Where.Nowhere);

        Assert.False(fallback.Unavailable);
        Assert.Equal(Schema, result.Generator.Parameters.Schema);
        Assert.Single(made);
    }

    /// <summary>
    /// An error that is not about guidance is thrown unchanged, the parameters are disposed, and guidance
    /// is not given up.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-174 OtherGeneratorErrorsAreThrown")]
    public void OtherGeneratorErrorsAreThrown()
    {
        var fallback = new GuidanceFallback();
        var made = new List<FakeParams>();

        var error = Assert.Throws<InvalidOperationException>(() => fallback.Create(
            Schema,
            () => Track(made),
            static (parameters, schema) => parameters.Schema = schema,
            static FakeGenerator (_) => throw new InvalidOperationException("out of memory"),
            GuidanceFallback.IsGuidanceError));

        Assert.Equal("out of memory", error.Message);
        Assert.False(fallback.Unavailable);
        Assert.True(made[0].Disposed);
    }

    /// <summary>The guidance error is recognised by GenAI's own words, whatever their case.</summary>
    [Fact]
    public void GuidanceErrorIsRecognisedByItsWords()
    {
        Assert.True(GuidanceFallback.IsGuidanceError(new InvalidOperationException(NoGuidance)));
        Assert.False(GuidanceFallback.IsGuidanceError(new InvalidOperationException("max_length exceeded")));
    }

    private static (FakeParams Parameters, FakeGenerator Generator) Make(GuidanceFallback fallback, List<FakeParams> made, Where guidanceThrowsIn) =>
        fallback.Create(
            Schema,
            () => Track(made),
            (parameters, schema) =>
            {
                if (guidanceThrowsIn == Where.SetGuidance)
                {
                    throw new InvalidOperationException(NoGuidance);
                }

                parameters.Schema = schema;
            },
            parameters => guidanceThrowsIn == Where.Generator && parameters.Schema is not null
                ? throw new InvalidOperationException(NoGuidance)
                : new FakeGenerator(parameters),
            GuidanceFallback.IsGuidanceError);

    private static FakeParams Track(List<FakeParams> made)
    {
        var parameters = new FakeParams();
        made.Add(parameters);
        return parameters;
    }

    private enum Where
    {
        Nowhere,
        SetGuidance,
        Generator
    }

    private sealed class FakeParams : IDisposable
    {
        public string? Schema { get; set; }

        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }

    private sealed record FakeGenerator(FakeParams Parameters);
}
