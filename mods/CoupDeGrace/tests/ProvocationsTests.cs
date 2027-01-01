using CoupDeGrace;
using Xunit;

public class ProvocationsTests
{
    static readonly FightEnd TheyStand = new(OnFeet: true, Alive: true), TheyLie = new(OnFeet: false, Alive: true), TheyDied = new(false, false);

    /// <summary>One fight; the row of the line said at its first blow, and whether its end calls for a roll.</summary>
    static (int Row, bool Rolls) Fight(Feud feud, bool ordered, FightEnd end, double hour = 0, ulong down = 7, bool felled = false)
    {
        feud.Ordered = ordered;
        int row = feud.Blow(0);
        if (down != 0) feud.Lost(down);
        feud.Felled |= felled;
        return (row, feud.End(hour, end));
    }

    static Feud AfterLosing(int returns)
    {
        var feud = new Feud();
        for (int i = 0; i <= returns; i++) Fight(feud, ordered: true, TheyStand);
        return feud;
    }

    static Feud AfterBeating(int times)
    {
        var feud = new Feud();
        for (int i = 0; i < times; i++) Fight(feud, ordered: true, TheyLie, down: 0, felled: true);
        return feud;
    }

    [Fact]
    public void The_first_fight_is_no_return()
    {
        var feud = new Feud();
        Assert.Equal((0, false), Fight(feud, ordered: true, TheyStand));
        Assert.Equal(0, feud.Grievances);
    }

    [Fact]
    public void Each_ordered_attack_after_they_won_is_a_return()
    {
        var feud = AfterLosing(0);
        Assert.Equal((1, true), Fight(feud, ordered: true, TheyStand));
        Assert.Equal((2, true), Fight(feud, ordered: true, TheyStand));
        Assert.Equal((3, true), Fight(feud, ordered: true, TheyStand));
        Assert.Equal((4, true), Fight(feud, ordered: true, TheyStand));
        Assert.Equal((4, true), Fight(feud, ordered: true, TheyStand));
        Assert.Equal(5, feud.Grievances);
    }

    [Fact]
    public void Further_blows_and_knockouts_in_one_fight_count_once()
    {
        var feud = AfterLosing(0);
        feud.Ordered = true;
        Assert.Equal(1, feud.Blow(0));
        feud.Lost(7);
        feud.Lost(8);
        Assert.Equal(0, feud.Blow(1));
        Assert.Equal(1, feud.Returns);
        Assert.Equal(7ul, feud.FirstDown);
    }

    [Fact]
    public void Defending_yourself_is_no_return_and_calls_for_no_roll()
    {
        var feud = AfterLosing(2);
        Assert.Equal((0, false), Fight(feud, ordered: false, TheyStand));
        Assert.Equal(2, feud.Grievances);
    }

    [Fact]
    public void A_return_needs_a_new_knockout_after_the_last()
    {
        var feud = AfterLosing(0);
        Assert.Equal((1, false), Fight(feud, ordered: true, TheyStand, down: 0));
        Assert.Equal((0, false), Fight(feud, ordered: true, TheyStand));
        Assert.Equal(1, feud.Grievances);
    }

    [Fact]
    public void Beating_them_weighs_two_and_attacking_them_then_is_no_return()
    {
        var feud = AfterBeating(1);
        Assert.Equal(2, feud.Grievances);
        Assert.Equal((0, true), Fight(feud, ordered: true, TheyStand));
        Assert.Equal(2, feud.Grievances);
        Assert.Equal(4, AfterBeating(2).Grievances);
    }

    [Fact]
    public void They_take_revenge_once_also_unprovoked()
    {
        var feud = AfterBeating(1);
        Assert.Equal((0, true), Fight(feud, ordered: false, TheyStand));
        Assert.Equal(KillLine.Revenge, feud.Line);
        Assert.Equal((0, false), Fight(feud, ordered: false, TheyStand));
    }

    [Fact]
    public void A_beaten_squad_skips_the_mild_lines()
    {
        var feud = AfterBeating(1);
        Fight(feud, ordered: false, TheyStand);
        Assert.Equal((3, true), Fight(feud, ordered: true, TheyStand));
        Assert.Equal((4, true), Fight(feud, ordered: true, TheyStand));
    }

    [Fact]
    public void Only_a_squad_someone_survives_of_and_the_player_felled_one_of_is_beaten()
    {
        var dead = new Feud();
        Fight(dead, ordered: true, TheyDied, down: 0, felled: true);
        Assert.Equal(0, dead.Grievances);
        var others = new Feud();
        Fight(others, ordered: true, TheyLie, down: 0, felled: false);
        Assert.Equal(0, others.Grievances);
        var stands = new Feud();
        Fight(stands, ordered: true, TheyStand, down: 0, felled: true);
        Assert.Equal(0, stands.Grievances);
    }

    [Fact]
    public void While_they_kill_a_new_fight_neither_counts_nor_rolls_again()
    {
        var feud = AfterLosing(2);
        feud.Decide(0, EnemiesFinish.Rare);
        Assert.True(feud.Kills);
        Assert.Equal((0, false), Fight(feud, ordered: true, TheyStand));
        Assert.True(feud.Kills);
        Fight(feud, ordered: true, TheyLie, down: 0, felled: true);
        Assert.False(feud.Kills);
    }

    [Fact]
    public void A_squad_gone_from_the_world_does_not_roll()
    {
        var feud = AfterLosing(1);
        Assert.Equal((2, false), Fight(feud, ordered: true, new(false, false, Present: false)));
        Assert.Equal((3, true), Fight(feud, ordered: true, TheyStand));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 0, 0)]
    [InlineData(2, 0.10, 0.20)]
    [InlineData(3, 0.25, 0.50)]
    [InlineData(4, 0.40, 0.75)]
    [InlineData(5, 0.50, 0.85)]
    [InlineData(6, 0.60, 0.95)]
    [InlineData(7, 0.70, 1)]
    [InlineData(10, 1, 1)]
    [InlineData(50, 1, 1)]
    public void The_chance_by_grievances(int grievances, double rare, double often)
    {
        Assert.Equal(rare, Provocations.Chance(grievances, EnemiesFinish.Rare), 4);
        Assert.Equal(often, Provocations.Chance(grievances, EnemiesFinish.Often), 4);
        Assert.Equal(0, Provocations.Chance(grievances, EnemiesFinish.Off));
        Assert.Equal(0, Provocations.ChanceOfLast(grievances, EnemiesFinish.Off));
    }

    [Theory]
    [InlineData(2, 0, 0)]
    [InlineData(3, 0.12, 0.25)]
    [InlineData(4, 0.20, 0.37)]
    [InlineData(5, 0.25, 0.42)]
    [InlineData(50, 0.50, 0.50)]
    public void The_last_one_alive_is_at_less_risk(int grievances, double rare, double often)
    {
        Assert.Equal(rare, Provocations.ChanceOfLast(grievances, EnemiesFinish.Rare), 4);
        Assert.Equal(often, Provocations.ChanceOfLast(grievances, EnemiesFinish.Often), 4);
    }

    [Theory]
    [InlineData(0.1f, true, true)]
    [InlineData(0.3f, true, false)]
    [InlineData(0.45f, false, false)]
    public void One_roll_decides_for_all_and_for_the_last(float roll, bool kills, bool last)
    {
        var feud = AfterLosing(4);
        feud.Decide(roll, EnemiesFinish.Rare);
        Assert.Equal((kills, last), (feud.Kills, feud.KillsLast));
        Assert.Equal(kills ? KillLine.Warned : KillLine.None, feud.Line);
    }

    [Fact]
    public void Forgets_three_days_after_the_last_fight()
    {
        var feud = new Feud();
        Fight(feud, ordered: true, TheyStand, hour: 10);
        Assert.False(feud.IsOver(82));
        Assert.True(feud.IsOver(82.1));
        Fight(feud, ordered: true, TheyStand, hour: 80);
        Assert.False(feud.IsOver(150));
        feud.Blow(0);
        Assert.False(feud.IsOver(1000));
    }

    [Fact]
    public void A_fight_that_left_nothing_is_not_kept()
    {
        var feud = new Feud();
        Fight(feud, ordered: true, TheyStand, down: 0);
        Assert.True(feud.IsOver(0));
    }

    [Theory]
    [InlineData(1, 0, "Don't test us.")]
    [InlineData(1, 6, "You again? Once wasn't enough?")]
    [InlineData(1, 25, "I remember you. You should have stayed away.")]
    [InlineData(2, 5.9, "You're gonna regret this.")]
    [InlineData(2, 24, "Back for more? Next time we'll end you.")]
    [InlineData(2, 70, "Still not over it? Come at us once more and we'll end you.")]
    [InlineData(3, 0, "We're done playing around.")]
    [InlineData(3, 10, "We warned you.")]
    [InlineData(3, 30, "All this time, and you still want to die.")]
    [InlineData(4, 0, "This time we'll end you.")]
    [InlineData(4, 10, "This time we'll end you.")]
    [InlineData(4, 30, "This time we'll end you.")]
    [InlineData(0, 0, null)]
    public void The_line_by_return_and_time(int row, double hours, string? line) => Assert.Equal(line, Provocations.Warning(row, hours, alone: false));

    [Theory]
    [InlineData(0, false, null)]
    [InlineData(1, false, "Attack us again, and we'll kill you.")]
    [InlineData(1, true, "Attack me again, and I'll kill you.")]
    [InlineData(2, false, "We'll let you live. This time.")]
    [InlineData(9, true, "I'll let you live. This time.")]
    public void The_line_when_they_spare(int grievances, bool alone, string? line) => Assert.Equal(line, Provocations.Mercy(grievances, alone));

    [Fact]
    public void Somebody_alone_speaks_for_themselves()
    {
        for (int row = 1; row <= 4; row++)
            foreach (double hours in new[] { 0.0, 10, 30 })
                Assert.DoesNotMatch(@"\b(us|we|We)\b", Provocations.Warning(row, hours, alone: true) ?? "");
        Assert.Equal("Got you at last. I'm not taking any chances.", Provocations.Verdict(KillLine.Revenge, alone: true, 5));
        Assert.Equal("Victory! Kill them. Let's not take any chances.", Provocations.Verdict(KillLine.Revenge, alone: false, 3));
        Assert.Equal("You were warned.", Provocations.Verdict(KillLine.Warned, alone: true, 0));
    }
}
