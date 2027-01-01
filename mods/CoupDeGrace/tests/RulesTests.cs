using Xunit;

namespace CoupDeGrace;

public sealed class RulesTests
{
    static readonly VictimFacts Enemy = new(DownState.Unconscious, Stance.Enemy);
    static readonly VictimFacts Neutral = new(DownState.Coma, Stance.Neutral);

    [Fact]
    public void DownedEnemiesAndNeutralsCanBeFinished()
    {
        Assert.True(Rules.CanBeFinished(Enemy));
        Assert.True(Rules.CanBeFinished(Neutral));
        Assert.True(Rules.CanBeFinished(Enemy with { State = DownState.PlayingDead }));
        Assert.True(Rules.CanBeFinished(Enemy with { State = DownState.Dying }));
    }

    [Fact]
    public void EveryoneElseCannot()
    {
        Assert.False(Rules.CanBeFinished(default));
        Assert.False(Rules.CanBeFinished(Enemy with { State = DownState.NotDown }));
        Assert.False(Rules.CanBeFinished(Enemy with { Stance = Stance.Own }));
        Assert.False(Rules.CanBeFinished(Enemy with { Stance = Stance.Ally }));
        Assert.False(Rules.CanBeFinished(Enemy with { Carried = true }));
        Assert.False(Rules.CanBeFinished(Neutral with { Held = true }));
    }

    [Fact]
    public void WithoutChecksTheDeadCannotBeFinishedAndNothingIsHidden()
    {
        Assert.False(Rules.CanBeFinished(Enemy with { State = DownState.Dead }));
        Assert.False(Rules.IsHidden(Enemy));
        Assert.False(Rules.CanBeChecked(Enemy));
    }

    [Fact]
    public void TheUnknownGetBothRowsDeadOrAlive()
    {
        foreach (var state in new[] { DownState.Unconscious, DownState.Coma, DownState.Dying, DownState.PlayingDead, DownState.Dead })
        {
            foreach (var victim in new[] { Enemy, Neutral })
            {
                var facts = victim with { State = state, Checking = true };
                Assert.True(Rules.IsHidden(facts));
                Assert.True(Rules.CanBeChecked(facts));
                Assert.True(Rules.CanBeFinished(facts));
                Assert.Equal(victim.Stance == Stance.Neutral, Rules.IsCrime(facts));
            }
        }
    }

    [Fact]
    public void AVerdictOfDeadTakesTheStrikeAway()
    {
        var facts = Enemy with { Checking = true, Verdict = new(DownState.Dead, DownState.Unconscious) };
        Assert.False(Rules.CanBeFinished(facts));
        Assert.True(Rules.CanBeChecked(facts));

        facts = facts with { Verdict = new(DownState.Unconscious, DownState.Unconscious) };
        Assert.True(Rules.CanBeFinished(facts));
        Assert.True(Rules.CanBeFinished(facts with { State = DownState.Dead }));
    }

    [Fact]
    public void OwnAlliesAnimalsAndTheHeldAreShownAsTheyAre()
    {
        var facts = Enemy with { Checking = true };
        Assert.False(Rules.IsHidden(facts with { Stance = Stance.Own }));
        Assert.False(Rules.IsHidden(facts with { Stance = Stance.Ally }));
        Assert.False(Rules.IsHidden(facts with { Animal = true }));
        Assert.False(Rules.IsHidden(facts with { Held = true }));
        Assert.False(Rules.IsHidden(facts with { State = DownState.NotDown }));
        Assert.True(Rules.CanBeFinished(facts with { Animal = true }));
        Assert.False(Rules.CanBeFinished(facts with { Animal = true, State = DownState.Dead }));
        Assert.True(Rules.IsHidden(facts with { Carried = true }));
        Assert.False(Rules.CanBeChecked(facts with { Carried = true }));
    }

    [Fact]
    public void FirstAidShowsOnlyOnceSeenAlive()
    {
        Assert.True(Rules.HidesFirstAid(hidden: true, null));
        Assert.True(Rules.HidesFirstAid(hidden: true, DownState.Dead));
        Assert.False(Rules.HidesFirstAid(hidden: true, DownState.Dying));
        Assert.False(Rules.HidesFirstAid(hidden: false, null));
    }

    [Fact]
    public void OnlyAnAblePersonCanFinish()
    {
        Assert.True(Rules.CanFinish(new AttackerFacts()));
        Assert.False(Rules.CanFinish(new AttackerFacts { Down = true }));
        Assert.False(Rules.CanFinish(new AttackerFacts { Animal = true }));
        Assert.False(Rules.CanFinish(new AttackerFacts { Hindered = true }));
    }

    [Fact]
    public void OnlyALawfulNeutralMakesItACrime()
    {
        Assert.True(Rules.IsCrime(Neutral));
        Assert.False(Rules.IsCrime(Neutral with { Outlaw = true }));
        Assert.False(Rules.IsCrime(Enemy));
    }
}
