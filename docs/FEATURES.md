# One Four Seven: features

What the app does, screen by screen, and the rules behind it. For how it is built, see [ARCHITECTURE.md](ARCHITECTURE.md).

## Screens

```mermaid
flowchart LR
    Login[Log in with PIN] --> Boards
    Login -->|First time| Setup[Set up your hall] --> Boards
    Login -->|New device| Sync[Sync with another device]
    More --> Sync
    Login --> Bills
    Login --> Customers
    Login --> Stock
    Login --> More
    Boards --> Bill[One bill] --> Pay[Payment]
    Bills --> Bill
    Bill --> Who[Choose customer]
    Customers --> Person[One customer] --> Receive[Receive udharo]
    Stock --> Item[Stock in, count, history, edit]
    More --> Day[Close the day] --> Expense[Add expense]
    More --> Admin[Admins: reports, change log, boards, rates, staff, export, backup]
```

Every screen opened from a tab fills the window and has a **Back** button. The five tabs are along the bottom on Android and along the top on a PC. Boards, bills and reports use more columns on a wider screen.

## First time

A new device opens on a welcome page. The first owner chooses a PIN, then enters the business name, how many snooker, pool and carom boards there are, and the rate per frame for each game. The app makes the boards and names them Snooker 1, Snooker 2 and so on. This screen returns only if every board is removed.

If another device already has your records, tap **Copy from another device** on the welcome page instead.

## A game, from start to payment

```mermaid
flowchart TD
    A[Tap a free board] --> B[Choose how many players]
    B --> C[Bill opens with frame 1, the clock starts]
    C --> D{During the game}
    D -->|Another frame| E[Tap + Frame]
    D -->|They order something| F[Tap the item, stock goes down]
    D -->|They change boards| G[Move to another board]
    D -->|You know the player| H[Add customer]
    E --> D
    F --> D
    G --> D
    H --> D
    D -->|Finished| I[Pay]
    I --> J[Discount, if any]
    J --> K[Choose one or more ways to pay]
    K --> L{Adds up to the total?}
    L -->|No| K
    L -->|Yes| M[Bill closed, board free]
```

## Boards

- Shows every board: free or playing, time played, frames and the amount so far.
- Starting a board counts **frame 1** right away. **+ Frame** on the board adds the next one without opening the bill.
- Started the wrong board? Open it, take the frame off with **−**, then cancel the bill.
- The price is **frames × the board's rate**. The time is only for information, and the number of players never changes the price.
- Rates are the same at every hour and on every day.
- **Counter sale** makes a bill without a board, for someone who only buys a drink.

## Bills and payment

- Finished bills are listed by date, newest first.
- **Today's sales** is at the top of Bills, hidden until someone taps the eye. It then shows the sales, the money collected by each way of paying, and udharo given. It hides again when you leave the screen. Everyone who can log in can use it.
- *Sales* includes udharo given today. *Collected* is the money that came in, including old udharo paid back.
- Frames and items go on the same bill. **−** takes one off, and that is written in the change log.
- Ways to pay: Cash, eSewa, Khalti, Fonepay, Card, Bank and Udharo. Cash is chosen to begin with, and the chosen ones are green. Tapping another switches to it. To mix, lower the amount and then tap another.
- Anyone can give a discount, in rupees. A reason is optional. Every discount is in the change log.
- The app records which method was used. It doesn't connect to eSewa, Khalti or a bank, so check that the money arrived.
- An admin can open a paid bill again, or cancel it, with a reason. Cancelling puts the items back in stock.
- If a rate changes, frames and items already on a bill keep their old rate.

```mermaid
stateDiagram-v2
    direction LR
    [*] --> Open: start
    Open --> Paid: payment adds up
    Open --> Cancelled: cancel
    Paid --> Open: admin opens it again
    Paid --> Cancelled: admin cancels
    Paid --> Final: day closed
    Cancelled --> Final: day closed
    Final --> [*]
```

## Customers and udharo

- The list starts with whoever came most in the last 30 days.
- Someone with 4 or more visits in 30 days is marked **comes often**, so you can offer to make them a regular.
- Each customer has a dummy photo for now. Real photos can come later.
- Only an admin can make someone a regular, and **only regulars can take udharo**.
- A customer's page shows visits, money spent, what they owe and their latest bills. **Receive udharo** records full or part payment.
- A visit is counted when the customer is added to a paid bill. One bill has one customer.

```mermaid
flowchart LR
    A[Customer] -->|4 visits in 30 days| B[Comes often]
    B -->|Admin agrees| C[Regular]
    A -->|Admin agrees| C
    C -->|Pays with udharo| D[Owes money]
    D -->|Receive udharo| C
```

## Stock

- Each item has a selling rate, a buying rate and a "running low" number. Low items are amber.
- **Stock came in** adds quantity and updates the buying rate. If it was paid from the drawer, it is also saved as an expense.
- **Count the shelf** corrects the number to what is really there. The difference is in the change log.
- Every change has a history with the time and the person.
- Selling is never blocked. If the number goes below zero, stock was not entered, so count the shelf.

## Close the day

```mermaid
flowchart TD
    A[Finish all open bills] --> B[Add any expenses]
    B --> C[Enter cash at the start]
    C --> D[Count each way of paying]
    D --> E{All match?}
    E -->|Yes| G[Close]
    E -->|No| F[Write a reason] --> G
    G --> H[Bills become final]
    G --> I[Backup saved on this device]
```

- What should be there = money received − expenses, for each way of paying. Cash also adds the starting cash.
- Each way of paying is checked separately, so extra eSewa can't hide missing cash.
- Udharo paid back counts as money received that day.
- The last 30 day-close backups are kept on the device.

## More than one device

Every device keeps a full copy of the records and can do everything alone. If the power goes, phones carry on, and the PC catches up when it is back. Nothing syncs by itself.

```mermaid
flowchart TD
    A[Open Sync on both devices] --> B[Tap the other device's name]
    B --> C{Has it joined before?}
    C -->|No| D[Choose which device has the right records]
    D --> E[Compare the 6-number code, owners accept on both]
    E --> F[The other device gets a full copy]
    C -->|Yes| G[Someone logged in there taps Allow]
    G --> H[Both sides are combined]
    F --> I[Connected: changes show on both within seconds]
    H --> I
    I -->|Stop, or the app closes| J[Each works alone until the next Sync]
```

- **Joining** needs an owner logged in on the device that already has records, and the Sync screen open on both. Being on the Wi-Fi isn't enough.
- **Syncing again** needs one tap on Sync and one on Allow, by anyone who is logged in.
- Boards shows who this device is connected to, or when it last synced.
- If the Wi-Fi drops or a phone sleeps, the device that asked keeps trying for a few minutes. After that, tap Sync again.
- If a device isn't in the list, type the address shown at the bottom of its Sync screen.
- Without a router, one phone can turn on its hotspot and the other can join it.
- What was on a device is saved before a sync changes it.

| What happened on two devices | Result |
|---|---|
| Both added frames or items to a bill | Everything is added together |
| Both took payment for a bill | The latest one counts. The other is voided, and you are told. |
| Something was added after the bill was paid | The bill stays paid and shows how much is still unpaid |
| One cancelled a bill and the other took payment | It counts as paid, and you are told |
| Both started the same board | Both bills are kept, and you are told |
| Both changed the same rate, item, customer or person | The newest change is kept |
| One closed the day | Its bills are final. Payments it didn't know about go into the next close. |

- **Close the day on one device**, after syncing. The app reminds you when it isn't connected.
- Bill numbers from an added device have its letter, such as `261224-B001`.
- Clearing trial records affects only that device. It then has to join again.

## Reports (admins)

- Today, 7 days, 30 days or any dates. A day runs from 4 am to 4 am, so a bill paid after midnight counts for the evening before.
- Totals: sales, boards, items, discounts, expenses, profit, frames, bills and udharo.
- The button for the chosen time is green. The sales graph shows hours for one day, days for up to a month, and months for longer. Tap a column to see its amount.
- Charts: sales by weekday, money by method, frames by board, start hours, best sellers and top customers.
- **Profit** = sales − buying cost of the items sold − expenses. Stock purchases aren't taken off again as an expense.
- Sales include udharo that hasn't been paid back yet.
- **Share summary** makes a short message to post, with frames played, the busiest time and the favourite board. It has no money and no customer names.

## Boards, rates and staff (admins)

- Change the rate for every board of a game at once, or for one board.
- Add, rename or remove boards, or give one a nickname such as "The Beast". The nickname shows on the board, bills and reports, next to the real name. A board that is playing can't be removed.
- Add, change or remove staff, make someone an admin, and set PINs. You can't remove yourself, and one admin with a PIN must always stay.
- Removing a board, person or item keeps old bills and reports as they are.

## Who can do what

| | Staff | Admin |
|---|:-:|:-:|
| Start games, add orders, take payment, give discounts | ✓ | ✓ |
| Add customers, receive udharo | ✓ | ✓ |
| Stock in, count the shelf, add expenses, close the day | ✓ | ✓ |
| Cancel an empty bill | ✓ | ✓ |
| Cancel or open again a bill with something on it | | ✓ |
| Make a customer a regular | | ✓ |
| Change items, boards, rates and staff | | ✓ |
| Sync with a device that has joined before | ✓ | ✓ |
| Let a new device join | | ✓ |
| Reports, change log, export, backup, restore | | ✓ |

The app starts with three owners and one staff member. Admins can add, rename or remove people. After 5 wrong PINs, that person must wait 30 seconds.

## Your data

- **Export everything for Excel** makes a zip of 9 CSV files that Excel opens.
- **Save a backup** makes one file with everything in it. Keep a copy on another device. It isn't encrypted, so treat it like the account book.
- **Restore a backup** replaces everything in the app, then asks for a PIN from the backup. Syncing afterwards brings back newer changes from the other devices.
- **Error log** is for the developer and is hidden. Tap the version at the bottom of More 5 times to show it until the app closes. It has technical details, not customers, money or PINs.

## What you decided

| Question | Decision |
|---|---|
| Games | Snooker, pool and carom |
| Price | Per frame, no rounding, same at all hours |
| Players | Counted only, no effect on price |
| Udharo | Regular customers only |
| Discounts | Anyone can give them |
| People | 3 admins and 1–2 staff, can be changed |
| Devices | Phone, tablet and PC, all able to change and pay any bill |
| Sync | Only when someone taps Sync, on the same network, without internet |
| Language | English |
| Name and logo | One Four Seven, a red ball with 147 |

## Not in this version

| Feature | Note |
|---|---|
| Sync over the internet | Only devices on the same network can sync |
| Receipts | Planned for later |
| Import from Excel, PDF reports | Not planned yet |
