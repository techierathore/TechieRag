namespace TechieRag.Local.Runtime;

/// <summary>
/// Makes a generator with JSON guidance when the native build supports it, and without when it does not
/// (REQ-RAG-174, Sevak TR-RAG-067).
/// </summary>
/// <remarks>
/// <para>A GenAI native build without guidance support reports it in one of two places. The Windows and
/// Linux builds throw from <c>GeneratorParams.SetGuidance</c>. The iOS and Mac Catalyst builds accept
/// <c>SetGuidance</c> and throw from the <c>Generator</c> constructor instead. Both are caught here: the
/// process remembers that guidance is unavailable, and the parameters and the generator are made again
/// without it. From then on every call skips guidance and relies on the provider's JSON instruction and
/// strict parsing, which is what every other provider does.</para>
/// <para>Any other error, or a guidance error on a call that asked for no guidance, is thrown unchanged.</para>
/// </remarks>
internal sealed class GuidanceFallback
{
    private volatile bool unavailable;

    /// <summary>Gets the instance the loaded models share: one native build per process.</summary>
    public static GuidanceFallback Shared { get; } = new();

    /// <summary>Gets whether this native build turned out to lack guidance support.</summary>
    public bool Unavailable => unavailable;

    /// <summary>Gets whether an exception is the native build saying it has no guidance support.</summary>
    /// <param name="exception">The exception.</param>
    /// <returns>True for a guidance error.</returns>
    public static bool IsGuidanceError(Exception exception) =>
        exception.Message.Contains("guidance", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Makes the parameters and the generator, with guidance when <paramref name="jsonSchema"/> is set and
    /// the build supports it, else without.
    /// </summary>
    /// <typeparam name="TParams">The generator parameters.</typeparam>
    /// <typeparam name="TGenerator">The generator.</typeparam>
    /// <param name="jsonSchema">The JSON schema to guide the answer by, or null.</param>
    /// <param name="createParameters">Makes the parameters without guidance.</param>
    /// <param name="setGuidance">Sets the JSON schema guidance on the parameters.</param>
    /// <param name="createGenerator">Makes the generator from the parameters.</param>
    /// <param name="isGuidanceError">Whether an exception is a guidance error from the native build.</param>
    /// <returns>The parameters and the generator; the caller disposes both, the generator first.</returns>
    public (TParams Parameters, TGenerator Generator) Create<TParams, TGenerator>(
        string? jsonSchema,
        Func<TParams> createParameters,
        Action<TParams, string> setGuidance,
        Func<TParams, TGenerator> createGenerator,
        Func<Exception, bool> isGuidanceError)
        where TParams : IDisposable
    {
        ArgumentNullException.ThrowIfNull(createParameters);
        ArgumentNullException.ThrowIfNull(setGuidance);
        ArgumentNullException.ThrowIfNull(createGenerator);
        ArgumentNullException.ThrowIfNull(isGuidanceError);

        if (jsonSchema is not null && !unavailable)
        {
            var guided = createParameters();
            try
            {
                setGuidance(guided, jsonSchema);
                return (guided, createGenerator(guided));
            }
            catch (Exception exception) when (isGuidanceError(exception))
            {
                unavailable = true;
                guided.Dispose();
            }
            catch
            {
                guided.Dispose();
                throw;
            }
        }

        var plain = createParameters();
        try
        {
            return (plain, createGenerator(plain));
        }
        catch
        {
            plain.Dispose();
            throw;
        }
    }
}
