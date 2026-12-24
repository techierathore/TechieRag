using Xunit;
using TechieRag.Tests;

namespace TechieRag.Agents.Tests.Live;

/// <summary>
/// A <see cref="FactAttribute"/> for a test that drives a real LM Studio server (REQ-RAG-016 / BRD-84).
/// </summary>
/// <remarks>
/// Skipped with a reason unless <see cref="ModelKey"/> names a tool-capable model loaded in LM
/// Studio; <see cref="EndpointKey"/> overrides the default <c>http://localhost:1234</c>. Both are
/// read from <c>tests/verify/testsettings.Local.json</c> because an xUnit discovery attribute runs before any
/// host exists.
/// </remarks>
public sealed class LiveLmStudioFactAttribute : FactAttribute
{
    /// <summary>The trait value these tests are filtered by.</summary>
    public const string CategoryName = "LiveLmStudio";

    /// <summary>Test setting naming the LM Studio model id to use.</summary>
    public const string ModelKey = "Live:TechieRagLiveLmStudioModel";

    /// <summary>Test setting overriding the LM Studio endpoint.</summary>
    public const string EndpointKey = "Live:TechieRagLiveLmStudioEndpoint";

    /// <summary>Initializes a new instance of the <see cref="LiveLmStudioFactAttribute"/> class.</summary>
    public LiveLmStudioFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Model))
        {
            Skip = $"Live LM Studio test. Load a tool-capable model in LM Studio and set {ModelKey} to the model id in tests/verify/testsettings.Local.json to run it.";
        }
    }

    /// <summary>Gets the configured model id, or null.</summary>
    public static string? Model => TestSettings.Get(ModelKey);

    /// <summary>Gets the configured endpoint.</summary>
    public static string Endpoint => TestSettings.Get(EndpointKey) is { Length: > 0 } value ? value : "http://localhost:1234";
}
