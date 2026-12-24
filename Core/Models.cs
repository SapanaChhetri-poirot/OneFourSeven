using SQLite;

namespace SnookerHouse.Core;

public enum Game { Snooker, Pool, Carom }
public enum BillStatus { Open, Paid, Cancelled }
public enum Method { Cash, eSewa, Khalti, Fonepay, Card, Bank, Udharo }

/// <summary>A rule was broken. The message is shown to the user.</summary>
public class HallException(string message) : Exception(message);

// Unique ids and UpdatedAt let devices sync. See Hall.Sync.cs.
// All times are stored in UTC. All money is whole rupees.
public abstract class Record
{
    [PrimaryKey] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime UpdatedAt { get; set; }
}

public class Board : Record
{
    public string Name { get; set; } = "";
    public string Nickname { get; set; } = ""; // optional, just for fun
    public Game Game { get; set; }
    public int Rate { get; set; } // per frame
    public int Sort { get; set; }
    public bool Active { get; set; } = true;
    [Ignore] public string Title => string.IsNullOrEmpty(Nickname) ? Name : $"{Nickname} ({Name})"; // null on boards made before nicknames
}

public class Bill : Record
{
    [Indexed] public string Number { get; set; } = "";
    public string? BoardId { get; set; } // null = counter sale
    public string Place { get; set; } = ""; // board name when the bill was made
    public int Players { get; set; }
    [Indexed] public string? CustomerId { get; set; }
    public DateTime OpenedAt { get; set; }
    [Indexed] public DateTime? ClosedAt { get; set; }
    public string OpenedBy { get; set; } = "";
    public string ClosedBy { get; set; } = "";
    public int Discount { get; set; }
    public string DiscountReason { get; set; } = "";
    [Indexed] public BillStatus Status { get; set; }
    public string? DayCloseId { get; set; } // set once the day is closed; the bill is then final
    public int Round { get; set; }          // goes up each time a paid bill is opened again or cancelled
    public string? PayKey { get; set; }     // which payment counts, if two devices both took one
}

// Each device keeps its own line for what it added or took off (then below zero). Hall.Bill adds them up.
public class BillLine : Record
{
    public string? DeviceId { get; set; }
    [Indexed] public string BillId { get; set; } = "";
    public string? BoardId { get; set; } // set for frames
    public string? ItemId { get; set; }  // set for things sold
    public string Name { get; set; } = "";
    public int Qty { get; set; }
    public int Price { get; set; }
    public int Cost { get; set; }
    [Ignore] public int Amount => Qty * Price;
    [Ignore] public bool IsFrame => BoardId != null;
}

public class Payment : Record
{
    [Indexed] public string? BillId { get; set; }     // null = udharo paid back
    [Indexed] public string? CustomerId { get; set; } // set for udharo given or paid back
    public Method Method { get; set; }
    public int Amount { get; set; }
    public DateTime At { get; set; }
    public string By { get; set; } = "";
    public bool Void { get; set; }
    public string? PayKey { get; set; }
    [Indexed] public string? DayCloseId { get; set; }
}

public class Customer : Record
{
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Note { get; set; } = "";
    public bool IsRegular { get; set; } // only regulars may take udharo
}

public class Item : Record
{
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public int Price { get; set; }
    public int Cost { get; set; }
    public int LowAt { get; set; }
    public bool Active { get; set; } = true;
}

// Stock is never stored as a number; it is the sum of these moves.
public class StockMove : Record
{
    [Indexed] public string ItemId { get; set; } = "";
    public int Qty { get; set; } // + in, - out
    public string Reason { get; set; } = "";
    public int Cost { get; set; }
    public DateTime At { get; set; }
    public string By { get; set; } = "";
}

public class Expense : Record
{
    public string Category { get; set; } = "";
    public string Note { get; set; } = "";
    public Method Method { get; set; }
    public int Amount { get; set; }
    public DateTime At { get; set; }
    public string By { get; set; } = "";
    [Indexed] public string? DayCloseId { get; set; }
}

public class DayClose : Record
{
    public DateTime At { get; set; }
    public string By { get; set; } = "";
    public int StartCash { get; set; }
    public string Note { get; set; } = "";
}

public class DayCount : Record
{
    [Indexed] public string DayCloseId { get; set; } = "";
    public Method Method { get; set; }
    public int Expected { get; set; }
    public int Counted { get; set; }
}

public class Staff : Record
{
    public string Name { get; set; } = "";
    public bool IsAdmin { get; set; }
    public bool Active { get; set; } = true;
    public string Salt { get; set; } = "";
    public string PinHash { get; set; } = "";
    public int WrongPins { get; set; }
    public DateTime LockedUntil { get; set; }
}

public class ChangeLog : Record
{
    [Indexed] public DateTime At { get; set; }
    public string By { get; set; } = "";
    public string What { get; set; } = "";
}

public class Setting
{
    [PrimaryKey] public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
}
