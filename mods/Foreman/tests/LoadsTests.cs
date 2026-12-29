using Foreman;
using Xunit;

public class LoadsTests
{
    const int Much = int.MaxValue;

    [Theory]
    [InlineData(2, Much, 5)]
    [InlineData(12, Much, 12)]
    [InlineData(10, 6, 6)]
    [InlineData(0, Much, 5)]
    [InlineData(2, 0, 1)]
    public void A_load_is_a_full_pack_but_at_least_five_and_never_more_than_can_lie_ready(int pack, int most, int load) => Assert.Equal(load, Loads.Of(pack, most));

    [Theory]
    [InlineData(0, 1, false)]
    [InlineData(0, 4, false)]
    [InlineData(0, 5, true)]
    [InlineData(2, 3, true)]
    [InlineData(5, 0, true)]
    public void Processing_begins_with_a_load(int own, int free, bool goes) => Assert.Equal(goes, Loads.Goes(false, own, free, 2, 5, 0));

    [Theory]
    [InlineData(0, 3, true)]
    [InlineData(0, 2, true)]
    [InlineData(0, 1, false)]
    [InlineData(1, 0, true)]
    [InlineData(0, 0, false)]
    public void Once_begun_it_goes_on_while_a_full_pack_or_something_in_hand_is_left(int own, int free, bool goes) => Assert.Equal(goes, Loads.Goes(true, own, free, 2, 5, 0));

    [Theory]
    [InlineData(1, 2.9, false)]
    [InlineData(1, 3, true)]
    [InlineData(0, 9, false)]
    public void What_nobody_adds_to_is_processed_however_little(int free, double idle, bool goes) => Assert.Equal(goes, Loads.Goes(false, 0, free, 2, 5, idle));

    [Fact]
    public void One_load_calls_one_person()
    {
        int need = Loads.Need(0, 5);
        Assert.False(Loads.Goes(false, 0, 9 - need, 2, 5, 0));
        Assert.True(Loads.Goes(false, 0, 10 - need, 2, 5, 0));
        Assert.Equal((3, 0), (Loads.Need(2, 5), Loads.Need(7, 5)));
    }

    [Fact]
    public void A_claim_lapses_when_nobody_works_there()
    {
        var load = new Load();
        Assert.False(load.Claims(0));
        load.Begin("processor", 10);
        Assert.True(load.Claims(10.05));
        Assert.False(load.Claims(10.2));
        load.Seen = 11;
        load.Begin("processor", 11);
        Assert.Equal((10, true), (load.Began, load.Claims(11)));
    }

    [Fact]
    public void Loads_are_saved()
    {
        var book = new Book();
        var ruka = book.PersonOf(7);
        ruka.Load.Begin("processor", 10);
        ruka.Load.Needs["stone"] = 3;
        book.Dug[(1, "stone")] = 9;
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true)) book.Write(w);
        stream.Position = 0;
        var back = new Book();
        Assert.True(back.Read(stream));
        Assert.Equal(("processor", 10, 3, 9), (back.PersonOf(7).Load.Site, back.PersonOf(7).Load.Began, back.PersonOf(7).Load.Needs["stone"], back.Dug[(1, "stone")]));
    }

    [Fact]
    public void The_data_of_the_first_version_still_loads()
    {
        // One role, one person at work, one spot, as version 1 wrote them.
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write((byte)1);
            foreach (int n in new[] { 1, 1, 1, 1 }) w.Write(n);
            w.Write("Miner");
            w.Write(1);
            w.Write("stone");
            w.Write(2);
            w.Write(1);
            w.Write(7UL);
            w.Write(1);
            w.Write(0);
            w.Write(true);
            w.Write(0);
            w.Write(0);
            w.Write("stone");
            w.Write(5.0);
            w.Write(false);
            w.Write(0);
            w.Write(0);
            w.Write(0);
            w.Write(1);
            w.Write(1);
            foreach (float n in new[] { 1f, 2f, 3f }) w.Write(n);
        }

        stream.Position = 0;
        var book = new Book();
        Assert.True(book.Read(stream));
        Assert.Equal(("Miner", 2, "stone", ""), (book.Roles[0].Name, book.PriorityOf(book.PersonOf(7), "stone"), book.PersonOf(7).Shift.Work, book.PersonOf(7).Load.Site));
        Assert.Equal((1, 3f), (book.Spots.Count, book.Spots[0].Z));
    }
}
