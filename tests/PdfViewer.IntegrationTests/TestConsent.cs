using PdfViewer.Core.Limits;

namespace PdfViewer.IntegrationTests;

/// <summary>Consents for opening files in tests (decision 108).</summary>
internal static class TestConsent
{
    /// <summary>A consent that fails the test if it is asked: ordinary files must open without a question.</summary>
    public static ResourceConsent NoQuestions() =>
        new(verdict => throw new Xunit.Sdk.XunitException("unexpected question: " + verdict.Reason));

    /// <summary>Records every question and answers it with <paramref name="answer"/>.</summary>
    public static ResourceConsent Recording(List<string> questions, bool answer) => new(verdict =>
    {
        questions.Add(verdict.Reason);
        return answer;
    });
}
