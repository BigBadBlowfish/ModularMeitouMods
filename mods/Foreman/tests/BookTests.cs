using Foreman;
using Xunit;

public class BookTests
{
    static byte[] Saved(Book book)
    {
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream)) book.Write(w);
        return stream.ToArray();
    }

    static Book Loaded(byte[] bytes)
    {
        var book = new Book();
        book.Read(new MemoryStream(bytes));
        return book;
    }

    [Fact]
    public void An_exception_goes_before_the_role_until_it_is_taken_back()
    {
        var book = new Book();
        var role = book.AddRole("Farmer");
        Book.Set(role.Priorities, "farm", 1);
        Book.Set(role.Priorities, "cook", 2);
        var ruka = book.PersonOf(7);
        book.Give(ruka, role.Id);
        book.SetOwn(ruka, "cook", 0);

        Book.Set(role.Priorities, "farm", 3);
        Book.Set(role.Priorities, "cook", 1);
        Assert.Equal((3, 0), (book.PriorityOf(ruka, "farm"), book.PriorityOf(ruka, "cook")));

        book.SetOwn(ruka, "cook", null);
        Assert.Equal(1, book.PriorityOf(ruka, "cook"));
    }

    [Fact]
    public void Own_priorities_do_without_a_role_but_never_alone_is_nothing()
    {
        var book = new Book();
        var ruka = book.PersonOf(7);
        book.SetOwn(ruka, "farm", 2);
        Assert.True(ruka.WantsManaging);

        book.SetOwn(ruka, "farm", 0);
        Assert.False(ruka.WantsManaging);

        book.Give(ruka, book.AddRole("Guard").Id);
        book.SetOwn(ruka, "turrets", 0);
        book.Give(ruka, 0);
        Assert.False(ruka.WantsManaging);
    }

    [Fact]
    public void Deleting_a_role_frees_its_people()
    {
        var book = new Book();
        var ruka = book.PersonOf(7);
        book.Give(ruka, book.AddRole("Guard").Id);
        book.DeleteRole(ruka.Role);
        Assert.False(ruka.WantsManaging);
        Assert.Equal(2, book.AddRole("Guard").Id);
    }

    [Fact]
    public void Names_are_cut_cleaned_and_kept_apart()
    {
        var book = new Book();
        Assert.Equal("Smith", book.AddRole("  Smith\n").Name);
        Assert.Equal("Smith 2", book.AddRole("smith").Name.Replace("smith", "Smith"));
        Assert.Equal("Smith 3", book.CopyRole(1)!.Name);
        Assert.Equal("Role", book.AddRole("").Name);
        Assert.True(book.AddRole(new string('x', 99)).Name.Length <= Role.NameLength);
        book.Rename(1, " ");
        Assert.Equal("Smith", book.RoleOf(1)!.Name);
    }

    [Theory]
    [InlineData(100, false, true)]
    [InlineData(60, true, true)]
    [InlineData(60, false, false)]
    [InlineData(50, true, true)]
    [InlineData(49, true, false)]
    public void Making_stops_at_the_one_number_and_starts_below_the_other(int stored, bool paused, bool then) => Assert.Equal(then, Limit.Of(50, 100).Pauses(stored, paused));

    [Fact]
    public void A_limit_with_equal_numbers_works_and_a_mixed_up_one_is_put_right()
    {
        Assert.Equal(new Limit(10, 10), Limit.Of(50, 10));
        Assert.True(Limit.Of(10, 10).Pauses(10, false));
        Assert.False(Limit.Of(10, 10).Pauses(9, true));
    }

    [Fact]
    public void Every_base_counts_its_own()
    {
        var book = new Book();
        book.SetLimit(Works.RawIron, Limit.Of(50, 100));
        var stored = new Dictionary<int, int> { [1] = 100, [2] = 60 };
        Assert.True(book.Count([1, 2], (home, _) => stored[home]));
        Assert.Equal([(1, Works.RawIron)], book.Paused);
        Assert.False(book.Count([1, 2], (home, _) => stored[home]));

        book.SetLimit(Works.RawIron, null);
        Assert.True(book.Count([1, 2], (home, _) => stored[home]));
        Assert.Empty(book.Paused);
    }

    [Fact]
    public void The_buttons_reach_round_numbers_both_ways()
    {
        Assert.Equal([5, 10, 50, 60, 200, 250, 1000, 1500, 9999], new[] { 1, 5, 45, 50, 190, 200, 950, 1000, 9999 }.Select(Limit.More));
        Assert.Equal([1, 5, 45, 50, 190, 200, 950, 1000], new[] { 5, 10, 50, 60, 200, 250, 1000, 1500 }.Select(Limit.Less));
    }

    [Fact]
    public void Everything_is_saved_even_works_of_another_version()
    {
        var book = new Book();
        var role = book.AddRole("Farmer");
        role.Priorities["farm"] = 1;
        role.Priorities["sleep"] = 2;
        var ruka = book.PersonOf(7);
        book.Give(ruka, role.Id);
        book.SetOwn(ruka, "cook", 3);
        ruka.Managed = true;
        ruka.InTown = 12.5;
        ruka.Given.Add(new(87, "site"));
        ruka.Aside.Add(new(45, null));
        ruka.Shift.See("stone", false, 3, 1);
        ruka.Shift.See("farm", false, 4, 1);
        book.SetLimit(Works.RawIron, Limit.Of(50, 100));
        book.Count([1], (_, _) => 100);
        book.AddSpot(1, 2, 3);

        byte[] bytes = Saved(book);
        var again = Loaded(bytes);
        Assert.Equal(bytes, Saved(again));
        Assert.Equal(2, again.RoleOf(role.Id)!.Priorities["sleep"]);
        Assert.Equal((new JobKey(87, "site"), new JobKey(45, null)), (again.People[7].Given[0], again.People[7].Aside[0]));
        Assert.Equal(12.5, again.People[7].InTown);
        Assert.Equal(("farm", 4d, 4d), (again.People[7].Shift.Work, again.People[7].Shift.Since, again.People[7].Shift.LeftAt("stone")));
        Assert.Contains((1, Works.RawIron), again.Paused);
        Assert.Equal(new Spot(2, 0, 0, 0), again.AddSpot(0, 0, 0));
    }

    [Fact]
    public void A_save_of_0_1_1_is_read_and_nobody_in_it_works_for_a_town()
    {
        var book = new Book();
        var ruka = book.PersonOf(7);
        book.Give(ruka, book.AddRole("Farmer").Id);
        Assert.Null(Loaded(Saved(book)).People[7].InTown);

        // Version 2 lacks the last eight bytes of a person; four empty lists follow.
        byte[] now = Saved(book), old = [2, .. now[1..^24], .. now[^16..]];
        var again = Loaded(old);
        Assert.False(again.IsLater);
        Assert.Equal((1, null), (again.People[7].Role, again.People[7].InTown));
        Assert.Equal(now, Saved(again));
    }

    [Fact]
    public void A_later_versions_data_is_kept_as_it_was()
    {
        byte[] later = [9, 1, 2, 3];
        var book = Loaded(later);
        Assert.True(book.IsLater);
        Assert.Equal(later, Saved(book));
    }

    [Fact]
    public void A_save_from_before_the_mod_is_empty() => Assert.Empty(Loaded([]).Roles);
}
