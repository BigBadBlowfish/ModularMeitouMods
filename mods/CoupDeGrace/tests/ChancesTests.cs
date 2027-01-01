using Xunit;

namespace CoupDeGrace;

public sealed class ChancesTests
{
    [Theory]
    [InlineData(20, 24, 9, 51)]
    [InlineData(50, 61, 34, 75)]
    [InlineData(80, 97, 73, 99)]
    [InlineData(120, 97, 73, 99)]
    public void ResistMatchesTheSpecTable(float toughness, int soon, int late, int playingDead)
    {
        Assert.Equal(soon, Percent(DownState.Unconscious, toughness, 5));
        Assert.Equal(late, Percent(DownState.Unconscious, toughness, 60));
        Assert.Equal(late, Percent(DownState.Unconscious, toughness, 500));
        Assert.Equal(playingDead, Percent(DownState.PlayingDead, toughness, 0));
    }

    [Fact]
    public void ComaAndDyingNeverResist()
    {
        Assert.Equal(0, Chances.Resist(DownState.Coma, 100, 0));
        Assert.Equal(0, Chances.Resist(DownState.Dying, 100, 0));
    }

    [Fact]
    public void PlayingDeadAlwaysResistsBetterAndTimeNeverHelps()
    {
        for (int toughness = 0; toughness <= 100; toughness += 5)
        {
            float last = float.MaxValue;
            for (int seconds = 0; seconds <= 90; seconds += 5)
            {
                float chance = Chances.Resist(DownState.Unconscious, toughness, seconds);
                Assert.InRange(chance, 0, last);
                Assert.True(chance < Chances.Resist(DownState.PlayingDead, toughness, 0));
                last = chance;
            }
        }
    }

    [Fact]
    public void TheFirstStateThatFitsWins()
    {
        Assert.Equal(DownState.Dead, Chances.StateOf(dead: true, down: true, playingDead: false, dying: true, wakesWithTimer: false));
        Assert.Equal(DownState.NotDown, Chances.StateOf(dead: false, down: false, playingDead: false, dying: true, wakesWithTimer: false));
        Assert.Equal(DownState.PlayingDead, Chances.StateOf(dead: false, down: true, playingDead: true, dying: true, wakesWithTimer: true));
        Assert.Equal(DownState.Dying, Chances.StateOf(dead: false, down: true, playingDead: false, dying: true, wakesWithTimer: true));
        Assert.Equal(DownState.Coma, Chances.StateOf(dead: false, down: true, playingDead: false, dying: false, wakesWithTimer: false));
        Assert.Equal(DownState.Unconscious, Chances.StateOf(dead: false, down: true, playingDead: false, dying: false, wakesWithTimer: true));
    }

    static int Percent(DownState state, float toughness, float seconds) =>
        (int)MathF.Round(Chances.Resist(state, toughness, seconds) * 100);
}
