using Xunit;

namespace CoupDeGrace;

public sealed class ChecksTests
{
    static readonly DownState[] Living = [DownState.Unconscious, DownState.Coma, DownState.Dying, DownState.PlayingDead];

    [Theory]
    [InlineData(DownState.Unconscious, 90, 95, 100)]
    [InlineData(DownState.Coma, 80, 89, 98)]
    [InlineData(DownState.Dying, 65, 80, 95)]
    [InlineData(DownState.PlayingDead, 35, 63, 90)]
    public void NoticeMatchesTheSpecTable(DownState state, int unskilled, int half, int skilled)
    {
        Assert.Equal(unskilled, Percent(state, 0));
        Assert.Equal(half, Percent(state, 50));
        Assert.Equal(skilled, Percent(state, 100));
        Assert.Equal(skilled, Percent(state, 130));
    }

    [Fact]
    public void DifficultyShiftsEveryChanceByFifteenPoints()
    {
        Assert.Equal(50, Percent(DownState.PlayingDead, 0, CheckDifficulty.Easy));
        Assert.Equal(20, Percent(DownState.PlayingDead, 0, CheckDifficulty.Hard));
        Assert.Equal(100, Percent(DownState.Unconscious, 50, CheckDifficulty.Easy));
        Assert.Equal(85, Percent(DownState.Unconscious, 100, CheckDifficulty.Hard));
    }

    [Fact]
    public void SkillAlwaysHelpsAndPlayingDeadIsAlwaysHardest()
    {
        foreach (var state in Living)
        {
            for (int medic = 1; medic <= 100; medic++)
            {
                Assert.True(Checks.Notice(state, medic, CheckDifficulty.Normal) > Checks.Notice(state, medic - 1, CheckDifficulty.Normal));
                Assert.True(Checks.Notice(state, medic, CheckDifficulty.Normal) >= Checks.Notice(DownState.PlayingDead, medic, CheckDifficulty.Normal));
            }
        }
    }

    [Fact]
    public void TheDeadAreAlwaysRecognised()
    {
        Assert.Equal(new Verdict(DownState.Dead, DownState.Dead), Checks.Judge(DownState.Dead, roll: 0.99f, chance: 0, last: null));
    }

    [Fact]
    public void AWrongVerdictIsAlwaysDead()
    {
        foreach (var state in Living)
        {
            Assert.Equal(new Verdict(state, state), Checks.Judge(state, roll: 0.4f, chance: 0.5f, last: null));
            Assert.Equal(new Verdict(DownState.Dead, state), Checks.Judge(state, roll: 0.5f, chance: 0.5f, last: null));
        }
    }

    [Fact]
    public void OnlyABetterChanceOrAnotherStateChangesAVerdict()
    {
        var fooled = Checks.Judge(DownState.PlayingDead, roll: 0.6f, chance: 0.4f, last: null);
        Assert.Equal(fooled, Checks.Judge(DownState.PlayingDead, roll: 0.6f, chance: 0.4f, fooled));
        var seen = Checks.Judge(DownState.PlayingDead, roll: 0.6f, chance: 0.8f, fooled);
        Assert.Equal(DownState.PlayingDead, seen.Shown);
        Assert.Equal(seen, Checks.Judge(DownState.PlayingDead, roll: 0.6f, chance: 0.4f, seen));
        Assert.Equal(DownState.Dead, Checks.Judge(DownState.Dying, roll: 0.9f, chance: 0.8f, seen).Shown);
    }

    [Fact]
    public void AStrikeNeedsACheckOnceForEachState()
    {
        Assert.True(Checks.NeededBeforeStrike(null, DownState.Unconscious));
        Assert.False(Checks.NeededBeforeStrike(new(DownState.Unconscious, DownState.Unconscious), DownState.Unconscious));
        Assert.True(Checks.NeededBeforeStrike(new(DownState.Unconscious, DownState.Unconscious), DownState.Dead));
    }

    [Fact]
    public void TheLinesFollowSexAndErrand()
    {
        Assert.Equal("He's dead.", Checks.Line(DownState.Dead, female: false, cameToStrike: false));
        Assert.Equal("She's already dead...", Checks.Line(DownState.Dead, female: true, cameToStrike: true));
        Assert.Equal("She's unconscious.", Checks.Line(DownState.Unconscious, female: true, cameToStrike: false));
        Assert.Equal("Unknown", Checks.Word(null));
    }

    static int Percent(DownState state, float medic, CheckDifficulty difficulty = CheckDifficulty.Normal) =>
        (int)MathF.Round(Checks.Notice(state, medic, difficulty) * 100, MidpointRounding.AwayFromZero);
}
