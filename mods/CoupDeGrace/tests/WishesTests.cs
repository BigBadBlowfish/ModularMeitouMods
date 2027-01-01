using CoupDeGrace;
using Xunit;

public class WishesTests
{
    static WishFacts At(float relation) => new() { Relation = relation };

    [Theory]
    [InlineData(50, 0)]
    [InlineData(-10, 0)]
    [InlineData(-50, 0)]
    [InlineData(-75, 0.05)]
    [InlineData(-100, 0.10)]
    public void Rises_from_relation_minus_50_to_minus_100(float relation, double chance) =>
        Assert.Equal(chance, Wishes.Chance(At(relation), EnemiesFinish.Rare), 4);

    [Fact]
    public void The_setting_gives_the_top_chance()
    {
        Assert.Equal(0, Wishes.Chance(At(-100), EnemiesFinish.Off));
        Assert.Equal(0.35, Wishes.Chance(At(-100), EnemiesFinish.Often), 4);
    }

    [Fact]
    public void A_grudge_gives_the_full_chance_whatever_the_relation()
    {
        Assert.Equal(0.10, Wishes.Chance(At(-10) with { Grudge = true }, EnemiesFinish.Rare), 4);
        Assert.Equal(0, Wishes.Chance(At(-10) with { Grudge = true }, EnemiesFinish.Off));
    }

    [Fact]
    public void Those_who_want_the_victim_otherwise_never_do()
    {
        var worst = At(-100) with { Grudge = true };
        Assert.Equal(0, Wishes.Chance(worst with { HasOtherUse = true }, EnemiesFinish.Often));
        Assert.Equal(0, Wishes.Chance(worst with { WouldArrest = true }, EnemiesFinish.Often));
    }

    [Theory]
    [InlineData(-10, false, 0.4, 0.04)]
    [InlineData(-75, false, 0.2, 0.07)]
    [InlineData(-75, false, 0.9, 0.10)]
    [InlineData(-10, true, 0.4, 0.10)]
    [InlineData(-10, false, -0.5, 0)]
    [InlineData(-100, false, -0.25, 0.075)]
    [InlineData(-10, true, -0.25, 0.075)]
    public void What_other_mods_add_counts_like_hatred_up_to_the_setting(float relation, bool grudge, float added, double chance) =>
        Assert.Equal(chance, Wishes.Chance(At(relation) with { Grudge = grudge, Added = added }, EnemiesFinish.Rare), 4);

    [Fact]
    public void Nothing_added_moves_those_who_never_do_or_a_setting_that_is_off()
    {
        Assert.Equal(0, Wishes.Chance(At(-10) with { Added = 1, HasOtherUse = true }, EnemiesFinish.Often));
        Assert.Equal(0, Wishes.Chance(At(-10) with { Added = 1, WouldArrest = true }, EnemiesFinish.Often));
        Assert.Equal(0, Wishes.Chance(At(-10) with { Added = 1 }, EnemiesFinish.Off));
    }

    [Theory]
    [InlineData(CheckDifficulty.Easy, 0.75)]
    [InlineData(CheckDifficulty.Normal, 0.90)]
    [InlineData(CheckDifficulty.Hard, 1.00)]
    public void Easy_makes_enemies_see_less(CheckDifficulty difficulty, double chance) =>
        Assert.Equal(chance, Checks.Notice(DownState.Unconscious, 0, Checks.ForEnemies(difficulty)), 4);
}
