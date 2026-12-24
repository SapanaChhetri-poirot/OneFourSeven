using System.IO.Compression;
using SnookerHouse.Core;
using Xunit;

namespace SnookerHouse.Tests;

public sealed class HallTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("hall").FullName;
    readonly Hall hall;
    DateTime now = new DateTime(2026, 12, 23, 18, 0, 0, DateTimeKind.Local).ToUniversalTime();

    public HallTests()
    {
        hall = new Hall(Path.Combine(folder, "hall.db"), () => now);
        LoginAs("Owner 1", "1111");
        hall.SaveStaff(Person("Staff 1"), "4444");
        hall.SetUp("Test Hall", (Game.Snooker, 4, 100), (Game.Pool, 3, 60), (Game.Carom, 1, 40));
    }

    [Fact] public void SetupMakesTheBoardsOnce()
    {
        Assert.Equal((8, "Test Hall", false), (hall.Boards().Count, hall.BusinessName, hall.NeedsSetup));
        Fails("already", () => hall.SetUp("X", (Game.Pool, 1, 60)));
        using var fresh = new Hall(Path.Combine(folder, "new.db"), () => now);
        fresh.Login(fresh.Staff()[0].Id, "1111");
        Assert.True(fresh.NeedsSetup);
        Fails("how many", () => fresh.SetUp("X"));
        Fails("rate", () => fresh.SetUp("X", (Game.Snooker, 2, 100), (Game.Pool, 1, 0)));
        Assert.Empty(fresh.Boards()); // all or nothing
    }

    [Fact] public void GraphKeepsEmptyDaysAndHours()
    {
        hall.Pay(BillWith(1), 0, "", (Method.Cash, 100));
        var day = hall.CurrentDay;
        now = now.AddHours(7); // 1 am, still the same evening
        hall.Pay(BillWith(2), 0, "", (Method.Cash, 200));
        Assert.Equal([100, 0, 0, 0, 0, 0, 0, 200], hall.Report(day, day).Graph.Select(b => b.Value));
        Assert.Equal([0, 0, 0, 0, 0, 0, 300], hall.Report(day.AddDays(-6), day).Graph.Select(b => b.Value));
        Assert.Equal(300, hall.Report(day.AddDays(-60), day).Graph.Sum(b => b.Value));
        Fails("first date", () => hall.Report(day, day.AddDays(-1)));
    }

    [Fact] public void TodayTakingsCountUdharoWhenItIsPaidBack()
    {
        var ram = Customer("Ram", true);
        var id = BillWith(3);
        hall.SetCustomer(id, ram);
        hall.Pay(id, 0, "", (Method.Cash, 100), (Method.Udharo, 200));
        hall.ReceiveUdharo(ram, Method.eSewa, 50);
        var t = hall.TodayTakings();
        Assert.Equal((300, 150, 200), (t.Sales, t.Collected, t.Udharo));
        now = now.AddDays(1);
        Assert.Equal(0, hall.TodayTakings().Sales);
    }

    [Fact] public void NicknameShowsWithTheRealName()
    {
        var b = Board();
        b.Nickname = " The Beast ";
        hall.SaveBoard(b);
        Assert.Equal("The Beast (Snooker 1)", hall.Bill(BillWith(1)).Bill.Place);
        Assert.Equal("Snooker 2", Board("Snooker 2").Title);
    }

    [Fact] public void RateChangesForAWholeGame()
    {
        var id = BillWith(1);
        hall.SetRate(Game.Snooker, 120);
        hall.AddFrame(id);
        Assert.Equal((220, 60), (hall.Bill(id).Total, Board("Pool 1").Rate));
    }

    [Fact] public void RemovingBoardsAndStaff()
    {
        BillWith(1);
        Fails("open bill", () => hall.RemoveBoard(Board().Id));
        hall.RemoveBoard(Board("Pool 1").Id);
        Assert.Equal(7, hall.Boards().Count);
        Fails("yourself", () => hall.RemoveStaff(Person("Owner 1").Id));
        hall.RemoveStaff(Person("Owner 2").Id);
        Assert.DoesNotContain(hall.Staff(), s => s.Name == "Owner 2");
        LoginAs("Staff 1", "4444");
        Fails("admin", () => hall.RemoveBoard(Board("Pool 2").Id));
        Fails("admin", () => hall.RemoveStaff(Person("Owner 3").Id));
    }

    public void Dispose() { hall.Dispose(); Directory.Delete(folder, true); }

    Staff Person(string name) => hall.Staff().First(s => s.Name == name);
    void LoginAs(string name, string pin) => hall.Login(Person(name).Id, pin);
    Board Board(string name = "Snooker 1") => hall.Boards().First(b => b.Name == name);
    ItemRow Coke => hall.Items().First(i => i.Item.Name == "Coke 250ml");
    void Fails(string part, Action act) => Assert.Contains(part, Assert.Throws<HallException>(act).Message);

    string BillWith(int frames, int cokes = 0, string board = "Snooker 1")
    {
        var id = hall.StartBill(Board(board).Id);
        for (var i = 1; i < frames; i++) hall.AddFrame(id); // starting gives the first one
        for (var i = 0; i < cokes; i++) hall.AddItem(id, Coke.Item.Id);
        return id;
    }

    string Customer(string name, bool regular)
    {
        var c = new Customer { Name = name, IsRegular = regular };
        hall.SaveCustomer(c);
        return c.Id;
    }

    [Fact] public void FramesAndItemsAddUp()
    {
        var v = hall.Bill(BillWith(3, 2));
        Assert.Equal((3, 3 * 100 + 2 * 60), (v.Frames, v.Total));
    }

    [Fact] public void OneBoardHasOneOpenBill()
    {
        BillWith(1);
        Fails("already playing", () => hall.StartBill(Board().Id));
    }

    [Fact] public void MovingKeepsOldFramesAtTheirRate()
    {
        var id = BillWith(1);
        hall.MoveBill(id, Board("Pool 1").Id);
        hall.AddFrame(id);
        Assert.Equal(160, hall.Bill(id).Total);
        Assert.Null(hall.Floor().First(t => t.Board?.Name == "Snooker 1").Bill);
    }

    [Fact] public void ChangingARateDoesNotChangeOpenBills()
    {
        var id = BillWith(1);
        var b = Board();
        b.Rate = 150;
        hall.SaveBoard(b);
        hall.AddFrame(id);
        Assert.Equal(250, hall.Bill(id).Total);
    }

    [Fact] public void PaymentsMustMatchTheTotal()
    {
        var id = BillWith(3);
        Fails("Rs 200", () => hall.Pay(id, 0, "", (Method.Cash, 200)));
        hall.Pay(id, 50, "friend", (Method.Cash, 150), (Method.eSewa, 100));
        Assert.Equal((BillStatus.Paid, 250), (hall.Bill(id).Bill.Status, hall.Bill(id).Total));
        Fails("already closed", () => hall.AddFrame(id));
        Fails("already closed", () => hall.Pay(id, 0, "", (Method.Cash, 300)));
    }

    [Fact] public void DiscountHasLimitsButAnyoneCanGiveIt()
    {
        LoginAs("Staff 1", "4444");
        var id = BillWith(1);
        Fails("discount", () => hall.Pay(id, 101, ""));
        hall.Pay(id, 100, "on the house");
        Assert.Contains(hall.Changes(), l => l.By == "Staff 1" && l.What.Contains("discount Rs 100"));
    }

    [Fact] public void UdharoIsOnlyForRegularsAndIsPaidBack()
    {
        var id = BillWith(2);
        Fails("regular", () => hall.Pay(id, 0, "", (Method.Udharo, 200)));
        hall.SetCustomer(id, Customer("New", false));
        Fails("regular", () => hall.Pay(id, 0, "", (Method.Udharo, 200)));
        var ram = Customer("Ram", true);
        hall.SetCustomer(id, ram);
        hall.Pay(id, 0, "", (Method.Cash, 50), (Method.Udharo, 150));
        Assert.Equal(150, hall.CustomerRow(ram).Owes);
        Fails("1 to 150", () => hall.ReceiveUdharo(ram, Method.Cash, 151));
        hall.ReceiveUdharo(ram, Method.Khalti, 100);
        Assert.Equal((50, 200, 1), (hall.CustomerRow(ram).Owes, hall.CustomerRow(ram).Spent, hall.CustomerRow(ram).Visits));
    }

    [Fact] public void OnlyAdminsMakeRegulars()
    {
        LoginAs("Staff 1", "4444");
        Customer("Sita", false);
        Fails("admin", () => Customer("Hari", true));
    }

    [Fact] public void FrequentCustomersAreSpotted()
    {
        var c = Customer("Gita", false);
        for (var i = 0; i < 4; i++)
        {
            var id = BillWith(1);
            hall.SetCustomer(id, c);
            hall.Pay(id, 0, "", (Method.Cash, 100));
            now = now.AddDays(1);
        }
        Assert.True(hall.CustomerRow(c).ComesOften);
        now = now.AddDays(40);
        Assert.False(hall.CustomerRow(c).ComesOften);
        Assert.Equal(4, hall.CustomerRow(c).Visits);
    }

    [Fact] public void StockFollowsBuyingSellingAndCancelling()
    {
        hall.StockIn(Coke.Item.Id, 24, 48, true);
        Assert.Equal((24, 48), (Coke.Stock, Coke.Item.Cost));
        var id = BillWith(1, 3);
        Assert.Equal(21, Coke.Stock);
        hall.ChangeLine(hall.Bill(id).Lines.First(l => l.ItemId != null), -1);
        Assert.Equal(22, Coke.Stock);
        hall.Cancel(id, "mistake");
        Assert.Equal(24, Coke.Stock);
        hall.CountStock(Coke.Item.Id, 20);
        Assert.Equal(20, Coke.Stock);
        Assert.Equal(24 * 48, hall.Today().Methods.First(m => m.Method == Method.Cash).Out);
    }

    [Fact] public void ReopeningRemovesTheOldPayment()
    {
        var id = BillWith(2, 1);
        var stock = Coke.Stock;
        hall.Pay(id, 0, "", (Method.Cash, 260));
        LoginAs("Staff 1", "4444");
        Fails("admin", () => hall.Reopen(id, "x"));
        LoginAs("Owner 1", "1111");
        Fails("reason", () => hall.Reopen(id, " "));
        hall.Reopen(id, "wrong frames");
        Assert.Equal(0, hall.Today().Methods.Sum(m => m.In));
        hall.AddFrame(id);
        hall.Pay(id, 0, "", (Method.Fonepay, 360));
        Assert.Equal((360, stock), (hall.Today().Methods.Sum(m => m.In), Coke.Stock));
    }

    [Fact] public void StaffCanOnlyCancelEmptyBills()
    {
        LoginAs("Staff 1", "4444");
        // Started the wrong board: take the frame off, then cancel.
        var wrong = BillWith(1, 0, "Pool 2");
        hall.ChangeLine(hall.Bill(wrong).Lines[0], -1);
        hall.Cancel(wrong, "");
        var id = BillWith(1);
        Fails("admin", () => hall.Cancel(id, "x"));
    }

    [Fact] public void ClosingTheDayChecksMoneyAndMakesBillsFinal()
    {
        var id = BillWith(3);
        var count = new Dictionary<Method, int> { [Method.Cash] = 1250 };
        Fails("still open", () => hall.CloseDay(1000, count, ""));
        hall.Pay(id, 0, "", (Method.Cash, 300));
        hall.AddExpense("Cleaning", "", Method.Cash, 50);
        Fails("reason", () => hall.CloseDay(1000, new Dictionary<Method, int> { [Method.Cash] = 1200 }, ""));
        hall.CloseDay(1000, count, "");
        Assert.Equal((0, 0), (hall.Today().Bills, hall.Today().Methods.Sum(m => m.In + m.Out)));
        Fails("final", () => hall.Reopen(id, "late"));
        Fails("final", () => hall.Cancel(id, "late"));
    }

    [Fact] public void ReportAddsUpAndLateNightCountsAsTheEveningBefore()
    {
        var day = hall.CurrentDay;
        hall.StockIn(Coke.Item.Id, 10, 45, true);
        now = now.AddHours(8); // 2 am
        var id = BillWith(2, 1);
        hall.Pay(id, 10, "", (Method.Cash, 250));
        hall.AddExpense("Rent", "", Method.Bank, 100);
        var r = hall.Report(day, day);
        Assert.Equal((250, 200, 60, 10, 2), (r.Sales, r.BoardIncome, r.ItemIncome, r.Discounts, r.Frames));
        Assert.Equal((550, 250 - 45 - 100), (r.Expenses, r.Profit));
        Assert.Single(r.Graph);
        Assert.Equal(0, hall.Report(day.AddDays(1), day.AddDays(1)).Bills);
        Assert.DoesNotContain("Rs", hall.ShareText(r, "today"));
    }

    [Fact] public void StaffCannotSeeReportsOrChangePrices()
    {
        LoginAs("Staff 1", "4444");
        Fails("admin", () => hall.Report(hall.CurrentDay, hall.CurrentDay));
        Fails("admin", () => hall.SaveItem(Coke.Item));
        Fails("admin", () => hall.SaveBoard(Board()));
        Fails("admin", () => hall.Export(Path.Combine(folder, "x.zip")));
    }

    [Fact] public void PinsLockAfterFiveWrongTries()
    {
        for (var i = 0; i < 5; i++) Fails("Wrong", () => LoginAs("Staff 1", "0000"));
        Fails("Wait", () => LoginAs("Staff 1", "4444"));
        now = now.AddSeconds(31);
        LoginAs("Staff 1", "4444");
        Assert.Equal("Staff 1", hall.Me!.Name);
        Fails("No PIN", () => LoginAs("Owner 2", "2222"));
    }

    [Fact] public void TheLastAdminStays()
    {
        var me = Person("Owner 1");
        me.IsAdmin = false;
        Fails("At least one admin", () => hall.SaveStaff(me));
        hall.SaveStaff(Person("Owner 2"), "2222");
        hall.SaveStaff(me);
        Assert.False(hall.IsAdmin);
    }

    [Fact] public void BackupCanBeRestoredAndOtherFilesAreRefused()
    {
        hall.Pay(BillWith(1), 0, "", (Method.Cash, 100));
        var file = Path.Combine(folder, "b.db");
        hall.Backup(file);
        hall.ClearRecords();
        Assert.Empty(hall.Bills());
        var bad = Path.Combine(folder, "bad.db");
        File.WriteAllText(bad, "hello, not a database at all");
        Fails("isn't", () => hall.Restore(bad));
        hall.Restore(file);
        Assert.Null(hall.Me);
        Assert.Single(hall.Bills());
    }

    [Fact] public void ExportWritesSafeCsv()
    {
        var id = BillWith(1);
        hall.SetCustomer(id, Customer("=HYPERLINK(\"x\"), Ram", false));
        hall.Pay(id, 0, "", (Method.Cash, 100));
        hall.CloseDay(0, new Dictionary<Method, int> { [Method.Cash] = 100 }, "");
        var file = Path.Combine(folder, "e.zip");
        hall.Export(file);
        using var zip = ZipFile.OpenRead(file);
        Assert.Equal(9, zip.Entries.Count);
        using var r = new StreamReader(zip.GetEntry("Bills.csv")!.Open());
        Assert.Contains("\"'=HYPERLINK(\"\"x\"\"), Ram\"", r.ReadToEnd());
    }
}
