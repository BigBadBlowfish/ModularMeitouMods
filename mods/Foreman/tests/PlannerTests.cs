using Foreman;
using Xunit;

public class PlannerTests
{
    static List<string> Order(Dictionary<string, int> priorities, Shift? shift = null, double now = 0, double hours = 1) =>
        [.. Planner.Order(w => priorities.GetValueOrDefault(w), shift ?? new Shift(), now, hours).Select(w => w.Id)];

    static readonly Dictionary<string, int> StoneAndSmelting = new() { ["stone"] = 2, ["smelt"] = 1 };

    [Fact]
    public void The_lower_number_goes_first_and_no_number_is_left_out() =>
        Assert.Equal(["cook", "stone", "research"], Order(new() { ["research"] = 4, ["stone"] = 2, ["cook"] = 1, ["farm"] = 0 }));

    [Fact]
    public void Rescue_and_wounds_go_before_everything_whatever_their_number() =>
        Assert.Equal(["medic", "rescue", "stone"], Order(new() { ["stone"] = 1, ["rescue"] = 4, ["medic"] = 3 }));

    [Fact]
    public void The_present_work_stays_first_for_its_hour()
    {
        var shift = new Shift();
        shift.See("stone", false, 10, 1);
        Assert.Equal(["stone", "smelt"], Order(StoneAndSmelting, shift, 10.9));

        shift.See("stone", false, 11, 1);
        Assert.Equal(["smelt", "stone"], Order(StoneAndSmelting, shift, 11));
    }

    [Fact]
    public void With_no_hour_the_better_number_calls_at_once()
    {
        var shift = new Shift();
        shift.See("stone", false, 10, 0);
        Assert.Equal(["smelt", "stone"], Order(StoneAndSmelting, shift, 10, 0));
    }

    [Fact]
    public void When_nothing_took_over_the_same_work_has_another_hour()
    {
        var shift = new Shift();
        double end = 10.1 + Shift.TurnHours;
        shift.See("stone", false, 10, 1);
        shift.See("stone", false, end, 1);
        shift.See("stone", false, end + 0.1, 1);
        Assert.Equal(["stone", "smelt"], Order(StoneAndSmelting, shift, end + 0.5));
    }

    [Fact]
    public void A_turn_is_longer_than_the_wait_for_a_better_number()
    {
        Dictionary<string, int> same = new() { ["iron"] = 3, ["stone"] = 3, ["smelt"] = 2 };
        var shift = new Shift();
        shift.See("stone", false, 10, 1);
        shift.See("stone", false, 12, 1);
        Assert.Equal(["smelt", "stone", "iron"], Order(same, shift, 12));

        shift.See("stone", false, 13, 1);
        Assert.Equal(["smelt", "iron", "stone"], Order(same, shift, 13));
    }

    [Fact]
    public void An_urgent_break_or_a_meal_does_not_end_the_hour()
    {
        var shift = new Shift();
        shift.See("stone", false, 10, 1);
        shift.See("medic", true, 10.2, 1);
        shift.See(null, false, 10.4, 1);
        Assert.True(shift.Holds("stone", 10.5, 1));
        Assert.Equal(10, shift.Since);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void The_same_number_takes_turns(double hours)
    {
        Dictionary<string, int> same = new() { ["iron"] = 2, ["stone"] = 2, ["research"] = 2 };
        var shift = new Shift();
        List<string> done = [];
        for (double now = 0; now < 12 * Math.Max(hours, Shift.TurnHours); now += 0.05)
        {
            string first = Order(same, shift, now, hours)[0];
            if (done.Count == 0 || done[^1] != first) done.Add(first);
            shift.See(first, false, now, hours);
        }

        Assert.Equal(["iron", "stone", "research", "iron", "stone", "research"], done.Take(6));
        Assert.InRange(done.Count, 9, 12);
    }

    [Fact]
    public void New_works_of_the_same_number_are_spread_over_the_people()
    {
        Dictionary<string, int> same = new() { ["iron"] = 3, ["stone"] = 3, ["research"] = 3, ["farm"] = 4 };
        var firsts = Enumerable.Range(1, 3).Select(id => Planner.Order(w => same.GetValueOrDefault(w), new Shift(), 0, 1, (ulong)id)).ToList();
        Assert.Equal(["iron", "research", "stone"], firsts.Select(o => o[0].Id).Order());
        Assert.All(firsts, o => Assert.Equal((4, "farm"), (o.Count, o[3].Id)));
    }

    [Fact]
    public void Places_go_where_one_is_then_built_then_near()
    {
        Place[] places = [new("iron", "rock near", 1, true), new("iron", "drill far", 9, false), new("iron", "drill near", 4, false), new("iron", "rock here", 5, true)];
        Assert.Equal(["drill near", "drill far", "rock near", "rock here"], Planner.Choose(places, null).Select(p => p.Site));
        Assert.Equal(["rock here", "drill near", "drill far", "rock near"], Planner.Choose(places, "rock here").Select(p => p.Site));
    }
}
