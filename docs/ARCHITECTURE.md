# One Four Seven: architecture

How the app is built and why. For what it does, see [FEATURES.md](FEATURES.md).

## Overview

A .NET MAUI 10 app for Android and Windows with a SQLite database on the device. There is no server. Devices on the same network can sync with each other.

```mermaid
flowchart TB
    subgraph App["App: screens only"]
        Pages[Pages, XAML and code-behind]
        Base[BasePage: refresh, error messages]
        Pages --> Base
        SyncApp[Sync: asks people, keeps connections]
    end
    subgraph Core["Core: all rules, no screens"]
        Hall[Hall]
        Models[Models]
        Hall --> Models
    end
    Tests[Tests] --> Hall
    Base --> Hall
    SyncApp --> Link
    Hall --> DB[(SQLite: hall.db)]
    Hall --> Files[Backup file and CSV zip]
    Link[SyncLink and Nearby] --> Hall
    Link <--> Other[Another device]
```

| Project | Contains | Depends on |
|---|---|---|
| `Core` | Data, money rules, permissions, reports, files | sqlite-net-pcl |
| `App` | Screens, icons, Android and Windows setup | Core, .NET MAUI |
| `Tests` | Tests of the rules | Core, xUnit |

## Rules for the code

1. **Screens never touch the database.** They call `App.Hall`.
2. **Every rule is in `Hall`**, including who may do what. Hiding a button is only a convenience.
3. A broken rule throws `HallException` with a message for the user. `BasePage.Try` shows it.
4. A screen reloads what it shows after each action, so there is no second copy of the data to keep in step.
5. Inner screens are opened with `BasePage.Open`, which hides the tabs and adds the Back bar (`InnerPage` in `App.xaml`).
6. Boards, staff and items are never deleted, only marked inactive, so old bills still make sense.
7. Anything that changes several records runs in one transaction. It all happens or none of it does.

## One action, step by step

```mermaid
sequenceDiagram
    actor Staff
    participant Page as PayPage
    participant Base as BasePage.Try
    participant Hall
    participant DB as SQLite
    Staff->>Page: Done
    Page->>Base: Try
    Base->>Hall: Pay(bill, discount, payments)
    Hall->>DB: begin
    Hall->>Hall: check login, total, udharo rule
    alt a rule is broken
        Hall->>DB: roll back
        Hall-->>Base: HallException
        Base-->>Staff: message
    else fine
        Hall->>DB: save payments, bill and log
        Hall->>DB: commit
        Base->>Page: refresh
        Page-->>Staff: back to Boards
    end
```

## Files

| File | Job |
|---|---|
| `Core/Models.cs` | Tables |
| `Core/Hall.cs` | Opening the database, example data, staff, PINs, setup, boards, change log |
| `Core/Hall.Bills.cs` | Boards screen, bills, frames, orders, payment, cancel, open again |
| `Core/Hall.People.cs` | Customers and udharo |
| `Core/Hall.Stock.cs` | Items and stock |
| `Core/Hall.Day.cs` | Expenses and closing the day |
| `Core/Hall.Reports.cs` | Totals, charts, share text |
| `Core/Hall.Files.cs` | Export, backup, restore, clear |
| `Core/Hall.Sync.cs` | What to send, and joining two devices' records |
| `Core/SyncLink.cs` | The encrypted connection and its messages |
| `Core/Nearby.cs` | Finding devices and taking their calls (UDP and TCP port 14714) |
| `Core/ErrorLog.cs` | The error log file |
| `App/Sync.cs` | Starting, answering, keeping and picking up connections |
| `App/Pages/SyncPage.cs`, `ErrorPage.cs` | The Sync screen and the hidden error log |
| `App/Pages/SetupPage.cs` | First-time setup |
| `App/Pages/FormPage.cs` | One form used for every add and edit |
| `App/Pages/ListPage.cs`, `RowView` | One list and one row design used everywhere |
| `App/Pages/ColumnChart.cs` | The sales graph, drawn without a chart library |
| `App/App.xaml` | Colours and styles |

## Data

```mermaid
erDiagram
    Board |o--o{ Bill : "played on"
    Customer |o--o{ Bill : "comes for"
    Bill ||--o{ BillLine : has
    Bill |o--o{ Payment : "paid by"
    Board |o--o{ BillLine : "frame"
    Item |o--o{ BillLine : "order"
    Item ||--o{ StockMove : "in and out"
    Customer |o--o{ Payment : "udharo"
    DayClose |o--o{ Bill : "makes final"
    DayClose |o--o{ Payment : counts
    DayClose |o--o{ Expense : counts
    DayClose ||--|{ DayCount : "per method"
    Board {
        string Name
        enum Game
        int Rate
    }
    Bill {
        string Number
        int Players
        int Discount
        enum Status
    }
    BillLine {
        string Name
        int Qty
        int Price
        int Cost
    }
    Payment {
        enum Method
        int Amount
        bool Void
    }
    Customer {
        string Name
        string Phone
        bool IsRegular
    }
    Item {
        string Name
        int Price
        int Cost
        int LowAt
    }
    StockMove {
        int Qty
        string Reason
    }
    Expense {
        string Category
        int Amount
    }
    DayCount {
        enum Method
        int Expected
        int Counted
    }
```

`Staff`, `ChangeLog` and `Setting` stand alone. Records keep the staff member's **name** as text, so history stays the same after someone leaves or is renamed.

- **Money** is whole rupees in an `int`, so nothing is ever rounded.
- **Time** is stored in UTC and shown in local time.
- **Prices are copied** to the bill line, so a new rate never changes an old bill.
- **Totals aren't stored.** Stock is the sum of `StockMove`, udharo is the sum of `Payment`, and a bill total is the sum of its lines. They can't drift apart.
- **Payments are voided, not deleted.** A payment without a bill is udharo being paid back.
- **Lines taken off a bill stay as zero**, so other devices hear about it. The change log keeps a note.

## Closing the day

`DayCloseId` is empty until the day is closed. Closing puts the same id on that day's bills, payments and expenses. A bill with an id can't be opened again or cancelled. "Today" is therefore everything without an id, however late the hall stays open.

## Security

- PINs are stored as salted PBKDF2 hashes (SHA-256, 50,000 rounds). Five wrong tries lock that person for 30 seconds.
- A 4-number PIN keeps staff logins apart. It is **not** strong protection if someone copies the database file.
- The database and backups aren't encrypted. Use the device's own screen lock.
- Sync uses a new P-256 key pair for every connection, HKDF and AES-GCM. The asker sends a fingerprint of its key first, so nobody in between can choose a key that gives the same 6-number code.
- Someone who has the database or a backup file also has the hall's secret id. They would still need a person on the other device to tap Allow.
- Android calls the network permission "internet", but the app only talks to other devices nearby. Android's cloud backup is off for it.
- The network is used only after the Sync screen has been opened or on a device that has synced before.
- Search and all other database queries use parameters. In the CSV files, typed text that looks like a formula is made harmless.

## Kept light

- Two packages: .NET MAUI and SQLite. No MVVM, chart, Excel or PDF library.
- The sales graph is one small drawing class. Other charts are labels and progress bars. Export is CSV in a zip.
- One form page, one list page and one row design cover most screens.

## Tests

`dotnet test Tests` runs the rules on a real, temporary SQLite file with a clock the test controls. It covers payment, udharo, stock, permissions, PINs, closing the day, reports, export, restore and sync. The sync tests use real connections on one computer, and one does 400 random actions on three devices and checks that they end up the same. The screens have no automatic tests.

## Changing the database later

`Version` in `Hall.cs` is stored in the file as `user_version`. SQLite-net adds new columns by itself when the app opens. For any bigger change, raise `Version` and convert old files in `Hall.Open`. Restore only accepts a backup with the same version, so it would need the same step.

## Sync

Two devices talk straight to each other over the local network. Each keeps a full database.

```mermaid
sequenceDiagram
    participant A as Asking device
    participant B as Other device
    A->>B: UDP: who is there?
    B-->>A: name and port
    A->>B: TCP: key fingerprint, then keys both ways
    Note over A,B: Everything after this is encrypted
    A->>B: Hello: version, clock, proof of the hall
    B->>A: Hello
    alt never joined
        Note over A,B: Owners compare a 6-number code
        A->>B: whole database (or the other way round)
    else same hall
        B->>B: Allow?
        A->>B: all records
        B->>A: all records
        Note over A,B: Both run Hall.Merge
    end
    loop until one stops
        A->>B: what changed
        B->>A: what changed
    end
```

**Same hall.** Devices of one hall share a secret id. Each proves it has the id with an HMAC over that connection's keys, and the id itself never travels outside the first encrypted copy.

**Merge** (`Hall.Sync.cs`) gives the same result whichever device goes first:

- Most records: the newest `UpdatedAt` wins. `Save` always moves it forward, so a change made after seeing another one wins even if that device's clock is a little behind.
- Bill lines: each device writes only its own lines, and a bill adds them up. Taking off something another device added makes a line below zero.
- Bills: a closed day wins, then the higher `Round` (raised when a paid bill is opened again or cancelled), then paid, cancelled, open, then the newest.
- Payments: the bill's `PayKey` says which payment counts. The rest are voided.
- It writes only what is different. That stops two connected devices from sending the same change back and forth.

**Staying connected.** Temporary SQLite triggers note which records change. Every second a device sends what changed since the last time. Each message says how many have arrived, so after a lost connection it continues from the last one that did, without a full sync.

**Changing it.** Raise `Hall.SyncVersion` when synced records or messages change. Devices with different numbers refuse to sync and ask for an update.

## Build it yourself

You need the .NET 10 SDK (10.0.1xx) with the `maui-android` and `maui-windows` workloads.

```
dotnet test Tests

cd App
dotnet run -f net10.0-windows10.0.19041.0
dotnet build -c Release -f net10.0-android
```

An APK you build yourself is signed with your own PC's debug key, so it can't update a downloaded one.

## Where the records are

- **Windows:** `%LOCALAPPDATA%\Snooker House\com.snookerhouse.counter\Data\hall.db`. The folder has the app's first name, so updates keep finding older records.
- **Android:** the app's private storage. Uninstalling the app deletes it.
