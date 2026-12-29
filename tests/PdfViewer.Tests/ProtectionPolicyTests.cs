using PdfViewer.Core.Security;

namespace PdfViewer.Tests;

/// <summary>Protected output (decision 113): every combination of protection, owner rights, password, operation and request.</summary>
public class ProtectionPolicyTests
{
    private const ProtectionVerdict NotProtected = ProtectionVerdict.NotProtected;
    private const ProtectionVerdict SaveProtected = ProtectionVerdict.SaveProtected;
    private const ProtectionVerdict AskUnprotected = ProtectionVerdict.AskUnprotected;
    private const ProtectionVerdict AskRightsLost = ProtectionVerdict.AskRightsLost;
    private const ProtectionVerdict Blocked = ProtectionVerdict.Blocked;

    public static IEnumerable<object[]> AllCombinations()
    {
        foreach (var isProtected in new[] { false, true })
        {
            foreach (var owner in new[] { false, true })
            {
                foreach (var password in new[] { false, true })
                {
                    foreach (var operation in Enum.GetValues<ProtectionOperation>())
                    {
                        foreach (var requested in Enum.GetValues<OutputProtection>())
                        {
                            yield return new object[] { new ProtectionState(isProtected, owner, password), operation, requested };
                        }
                    }
                }
            }
        }
    }

    // ---------------------------------------------------------------- the table

    [Theory]
    // Unprotected sources: as before, no question for any way of writing.
    [InlineData(false, true, false, ProtectionOperation.Save, OutputProtection.Unprotected, NotProtected)]
    [InlineData(false, true, false, ProtectionOperation.SaveAs, OutputProtection.Unprotected, NotProtected)]
    [InlineData(false, true, false, ProtectionOperation.Extract, OutputProtection.Unprotected, NotProtected)]
    [InlineData(false, true, false, ProtectionOperation.Drag, OutputProtection.Unprotected, NotProtected)]
    [InlineData(false, true, false, ProtectionOperation.TextExport, OutputProtection.Unprotected, NotProtected)]
    [InlineData(false, true, false, ProtectionOperation.SaveAs, OutputProtection.Protected, SaveProtected)] // "Mit Passwort schützen"
    // Protected, owner rights, password known.
    [InlineData(true, true, true, ProtectionOperation.Save, OutputProtection.Protected, SaveProtected)]
    [InlineData(true, true, true, ProtectionOperation.SaveAs, OutputProtection.Protected, SaveProtected)]
    [InlineData(true, true, true, ProtectionOperation.Extract, OutputProtection.Protected, SaveProtected)]
    [InlineData(true, true, true, ProtectionOperation.Drag, OutputProtection.Protected, SaveProtected)]
    [InlineData(true, true, true, ProtectionOperation.Save, OutputProtection.Unprotected, AskUnprotected)]
    [InlineData(true, true, true, ProtectionOperation.SaveAs, OutputProtection.Unprotected, AskUnprotected)]
    [InlineData(true, true, true, ProtectionOperation.Extract, OutputProtection.Unprotected, AskUnprotected)]
    [InlineData(true, true, true, ProtectionOperation.Drag, OutputProtection.Unprotected, Blocked)]
    [InlineData(true, true, true, ProtectionOperation.TextExport, OutputProtection.Unprotected, AskUnprotected)]
    [InlineData(true, true, true, ProtectionOperation.TextExport, OutputProtection.Protected, AskUnprotected)]
    // Protected, owner rights, no password (empty user password): protected needs a new password, a drag cannot ask for it.
    [InlineData(true, true, false, ProtectionOperation.Save, OutputProtection.Protected, SaveProtected)]
    [InlineData(true, true, false, ProtectionOperation.Extract, OutputProtection.Protected, SaveProtected)]
    [InlineData(true, true, false, ProtectionOperation.Drag, OutputProtection.Protected, Blocked)]
    [InlineData(true, true, false, ProtectionOperation.SaveAs, OutputProtection.Unprotected, AskUnprotected)]
    // Protected without owner rights: protected loses the restrictions, unprotected never.
    [InlineData(true, false, true, ProtectionOperation.Save, OutputProtection.Protected, AskRightsLost)]
    [InlineData(true, false, true, ProtectionOperation.SaveAs, OutputProtection.Protected, AskRightsLost)]
    [InlineData(true, false, true, ProtectionOperation.Extract, OutputProtection.Protected, AskRightsLost)]
    [InlineData(true, false, true, ProtectionOperation.Drag, OutputProtection.Protected, Blocked)]
    [InlineData(true, false, true, ProtectionOperation.Save, OutputProtection.Unprotected, Blocked)]
    [InlineData(true, false, true, ProtectionOperation.SaveAs, OutputProtection.Unprotected, Blocked)]
    [InlineData(true, false, true, ProtectionOperation.Extract, OutputProtection.Unprotected, Blocked)]
    [InlineData(true, false, true, ProtectionOperation.Drag, OutputProtection.Unprotected, Blocked)]
    [InlineData(true, false, true, ProtectionOperation.TextExport, OutputProtection.Unprotected, Blocked)]
    [InlineData(true, false, true, ProtectionOperation.Archive, OutputProtection.Unprotected, Blocked)]
    [InlineData(true, false, false, ProtectionOperation.Save, OutputProtection.Protected, AskRightsLost)]
    [InlineData(true, false, false, ProtectionOperation.Save, OutputProtection.Unprotected, Blocked)]
    [InlineData(true, false, false, ProtectionOperation.Drag, OutputProtection.Protected, Blocked)]
    public void Decide_FollowsTheTable(bool isProtected, bool owner, bool password, ProtectionOperation operation, OutputProtection requested, ProtectionVerdict expected) =>
        Assert.Equal(expected, ProtectionPolicy.Decide(new ProtectionState(isProtected, owner, password), operation, requested));

    // ---------------------------------------------------------------- rules over every combination

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void WithoutOwnerRights_ProtectedSourcesAreNeverWrittenUnprotected(ProtectionState state, ProtectionOperation operation, OutputProtection requested)
    {
        var verdict = ProtectionPolicy.Decide(state, operation, requested);
        if (state.IsProtected && !state.HasOwnerRights)
        {
            Assert.True(verdict is AskRightsLost or Blocked, $"{state} {operation} {requested}: {verdict}");
        }
    }

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void UnprotectedOutputOfProtectedSources_AlwaysAsks(ProtectionState state, ProtectionOperation operation, OutputProtection requested)
    {
        var verdict = ProtectionPolicy.Decide(state, operation, requested);
        if (state.IsProtected && !ProtectionPolicy.IsEncrypted(verdict))
        {
            Assert.True(verdict is AskUnprotected or Blocked, $"{state} {operation} {requested}: {verdict}");
        }
    }

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void ProtectedSources_NeverComeOutAsNotProtected(ProtectionState state, ProtectionOperation operation, OutputProtection requested)
    {
        if (state.IsProtected)
        {
            Assert.NotEqual(NotProtected, ProtectionPolicy.Decide(state, operation, requested));
        }
    }

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void UnprotectedSources_AreWrittenAsBefore(ProtectionState state, ProtectionOperation operation, OutputProtection requested)
    {
        var verdict = ProtectionPolicy.Decide(state, operation, requested);
        if (!state.IsProtected)
        {
            Assert.False(ProtectionPolicy.IsQuestion(verdict));
            Assert.NotEqual(Blocked, verdict);
            Assert.Equal(requested == OutputProtection.Protected && !ProtectionPolicy.IsNeverEncrypted(operation) ? SaveProtected : NotProtected, verdict);
            Assert.False(ProtectionPolicy.OffersChoice(state, operation));
        }
    }

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void ADrag_NeverAsksAndNeverNeedsANewPassword(ProtectionState state, ProtectionOperation operation, OutputProtection requested)
    {
        if (operation != ProtectionOperation.Drag)
        {
            return;
        }

        var verdict = ProtectionPolicy.Decide(state, operation, requested);
        Assert.False(ProtectionPolicy.IsQuestion(verdict));
        Assert.False(state.IsProtected && ProtectionPolicy.NeedsNewPassword(state, verdict));
        Assert.False(ProtectionPolicy.OffersChoice(state, operation));
    }

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void BlockedAlwaysHasAReason_AndNothingElseHasOne(ProtectionState state, ProtectionOperation operation, OutputProtection requested)
    {
        var reason = ProtectionPolicy.BlockedReason(state, operation, requested);
        if (ProtectionPolicy.Decide(state, operation, requested) == Blocked)
        {
            Assert.False(string.IsNullOrWhiteSpace(reason));
        }
        else
        {
            Assert.Equal(string.Empty, reason);
        }
    }

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void TheOwnerPassword_LiftsOnlyTheBlockOfAnUnprotectedSave(ProtectionState state, ProtectionOperation operation, OutputProtection requested)
    {
        var canUnlock = ProtectionPolicy.CanUnlockWithOwnerPassword(state, operation, requested);
        var expected = state.IsProtected && !state.HasOwnerRights && requested == OutputProtection.Unprotected
            && operation is ProtectionOperation.Save or ProtectionOperation.SaveAs or ProtectionOperation.Extract or ProtectionOperation.TextExport or ProtectionOperation.Archive;
        Assert.Equal(expected, canUnlock);
        if (canUnlock)
        {
            Assert.Equal(Blocked, ProtectionPolicy.Decide(state, operation, requested));
            Assert.Equal(AskUnprotected, ProtectionPolicy.Decide(state.WithOwnerRights(), operation, requested));
        }
    }

    // ---------------------------------------------------------------- default, choice, password

    [Fact]
    public void Default_IsProtectedForProtectedSources()
    {
        Assert.Equal(OutputProtection.Protected, ProtectionPolicy.DefaultOutput(new ProtectionState(true, false, true)));
        Assert.Equal(OutputProtection.Protected, ProtectionPolicy.DefaultOutput(new ProtectionState(true, true, true)));
        Assert.Equal(OutputProtection.Unprotected, ProtectionPolicy.DefaultOutput(ProtectionState.None));
    }

    [Theory]
    [InlineData(true, true, ProtectionOperation.Save, false)] // Ctrl+S simply saves protected with the known password
    [InlineData(true, false, ProtectionOperation.Save, true)] // a new password is needed
    [InlineData(false, true, ProtectionOperation.Save, true)] // the restrictions would be lost
    [InlineData(false, false, ProtectionOperation.Save, true)]
    [InlineData(true, true, ProtectionOperation.SaveAs, true)]
    [InlineData(true, true, ProtectionOperation.Extract, true)]
    [InlineData(false, true, ProtectionOperation.Extract, true)]
    [InlineData(true, true, ProtectionOperation.Drag, false)]
    [InlineData(false, true, ProtectionOperation.Drag, false)]
    [InlineData(true, true, ProtectionOperation.TextExport, false)]
    public void OffersChoice_ForProtectedSources(bool owner, bool password, ProtectionOperation operation, bool expected) =>
        Assert.Equal(expected, ProtectionPolicy.OffersChoice(new ProtectionState(true, owner, password), operation));

    [Theory]
    [InlineData(true, true, true, OutputProtection.Protected, false)]
    [InlineData(true, true, false, OutputProtection.Protected, true)]
    [InlineData(true, false, false, OutputProtection.Protected, true)] // rights lost and no password
    [InlineData(true, false, true, OutputProtection.Protected, false)]
    [InlineData(true, true, false, OutputProtection.Unprotected, false)]
    [InlineData(false, true, false, OutputProtection.Protected, true)] // "Mit Passwort schützen"
    [InlineData(false, true, false, OutputProtection.Unprotected, false)]
    public void NeedsNewPassword_OnlyForEncryptedOutputWithoutAKnownPassword(bool isProtected, bool owner, bool password, OutputProtection requested, bool expected)
    {
        var state = new ProtectionState(isProtected, owner, password);
        Assert.Equal(expected, ProtectionPolicy.NeedsNewPassword(state, ProtectionPolicy.Decide(state, ProtectionOperation.SaveAs, requested)));
    }

    [Fact]
    public void BlockedReasons_NameTheWayOut()
    {
        var withoutOwner = new ProtectionState(true, false, true);
        Assert.Contains("Besitzer-Passwort", ProtectionPolicy.BlockedReason(withoutOwner, ProtectionOperation.SaveAs, OutputProtection.Unprotected), StringComparison.Ordinal);
        Assert.Contains("Seiten extrahieren", ProtectionPolicy.BlockedReason(withoutOwner, ProtectionOperation.Drag, OutputProtection.Protected), StringComparison.Ordinal);
        Assert.Contains("Passwort festlegen", ProtectionPolicy.BlockedReason(new ProtectionState(true, true, false), ProtectionOperation.Drag, OutputProtection.Protected), StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- several sources

    [Fact]
    public void Sources_NoneEncrypted_AreNotProtected()
    {
        Assert.Equal(ProtectionState.None, ProtectionState.Of(Array.Empty<SourceProtection>()));
        Assert.Equal(ProtectionState.None, ProtectionState.Of(new[] { MainSource(false, true, false), OtherSource(false, true, false) }));
    }

    [Fact]
    public void Sources_ProtectedMain_ProtectsTheOutputWithItsPassword()
    {
        var state = ProtectionState.Of(new[] { MainSource(true, true, true), OtherSource(false, true, false) });
        Assert.Equal(new ProtectionState(true, true, true), state);
    }

    [Fact]
    public void Sources_ProtectedMainWithoutOwnerRights_KeepsThatForTheWholeDocument()
    {
        var state = ProtectionState.Of(new[] { OtherSource(false, true, false), MainSource(true, false, true) });
        Assert.Equal(new ProtectionState(true, false, true), state);
    }

    [Fact]
    public void Sources_AProtectedOtherSource_ProtectsAnUnprotectedMain_WithoutAKnownPassword()
    {
        // Conservative rule: pages of a protected source make the whole output protected, and only the main source's
        // password is ever reused, so a new one is needed.
        var state = ProtectionState.Of(new[] { MainSource(false, true, false), OtherSource(true, true, true) });
        Assert.Equal(new ProtectionState(true, true, false), state);
        Assert.True(ProtectionPolicy.NeedsNewPassword(state, ProtectionPolicy.Decide(state, ProtectionOperation.Save, OutputProtection.Protected)));
    }

    [Fact]
    public void Sources_OneWithoutOwnerRights_RemovesThemForAll()
    {
        var state = ProtectionState.Of(new[] { MainSource(true, true, true), OtherSource(true, false, true) });
        Assert.False(state.HasOwnerRights);
        Assert.Equal(Blocked, ProtectionPolicy.Decide(state, ProtectionOperation.SaveAs, OutputProtection.Unprotected));
    }

    [Fact]
    public void Sources_EmptyUserPassword_IsProtectedWithoutAKnownPassword()
    {
        var state = ProtectionState.Of(new[] { MainSource(true, false, false) });
        Assert.Equal(new ProtectionState(true, false, false), state);
        Assert.Equal(AskRightsLost, ProtectionPolicy.Decide(state, ProtectionOperation.Save, OutputProtection.Protected));
    }

    [Fact]
    public void WithOwnerRights_ChangesOnlyTheRights() =>
        Assert.Equal(new ProtectionState(true, true, false), new ProtectionState(true, false, false).WithOwnerRights());

    private static SourceProtection MainSource(bool encrypted, bool owner, bool password) => new(true, encrypted, owner, password);

    private static SourceProtection OtherSource(bool encrypted, bool owner, bool password) => new(false, encrypted, owner, password);
}
