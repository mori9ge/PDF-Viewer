using System.Reflection;
using Xunit.Sdk;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// A <see cref="FactAttribute"/> that is reported as skipped, with a reason, when this machine lacks one of the
/// requirements (decision 138). Never return early from a test instead: that counts as passed.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequiresFactAttribute : FactAttribute
{
    public RequiresFactAttribute(params TestRequirement[] requirements) => Skip = TestMachine.SkipReason(requirements);
}

/// <summary>Like <see cref="RequiresFactAttribute"/> for a <see cref="TheoryAttribute"/>.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequiresTheoryAttribute : TheoryAttribute
{
    public RequiresTheoryAttribute(params TestRequirement[] requirements) => Skip = TestMachine.SkipReason(requirements);
}

/// <summary>A <see cref="FactAttribute"/> on a generated file in <c>samples/</c>; skipped with a reason when it is missing.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class SampleFactAttribute : FactAttribute
{
    public SampleFactAttribute(string name) =>
        Skip = TestRequirements.SampleSkipReason(name, SearchSamples.TryFind(name) is not null, TestMachine.OnGitHubRunner);
}

/// <summary>One theory row with the name of a generated file in <c>samples/</c>; only this row is skipped when it is missing.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class SampleDataAttribute : DataAttribute
{
    private readonly string _name;

    public SampleDataAttribute(string name)
    {
        _name = name;
        Skip = TestRequirements.SampleSkipReason(name, SearchSamples.TryFind(name) is not null, TestMachine.OnGitHubRunner);
    }

    public override IEnumerable<object[]> GetData(MethodInfo testMethod) => new[] { new object[] { _name } };
}

/// <summary>A <see cref="FactAttribute"/> that runs only when an environment variable asks for it (any value, or exactly one).</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class OnRequestFactAttribute : FactAttribute
{
    public OnRequestFactAttribute(string variable, string purpose, string? expected = null) =>
        Skip = TestRequirements.OnRequestSkipReason(variable, Environment.GetEnvironmentVariable(variable), purpose, expected);
}
