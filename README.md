<p align="center">
  <img src="App/Resources/Images/logo.svg" width="120" alt="Red snooker ball with the number 147">
</p>

<h1 align="center">One Four Seven</h1>

<p align="center">A counter app for snooker, pool and carom halls.<br>It runs on Android and Windows, and works without internet.</p>

<p align="center">
  <a href="https://github.com/SapanaChhetri-poirot/OneFourSeven/releases/latest/download/One-Four-Seven.apk"><b>Download for Android</b></a> ·
  <a href="https://github.com/SapanaChhetri-poirot/OneFourSeven/releases/latest/download/One-Four-Seven-Windows.zip"><b>Download for Windows</b></a>
</p>

![Home screen with eight boards, three of them playing](docs/images/boards.png)

One Four Seven replaces the notebook at the counter. It counts frames, adds up drinks and snacks, takes payment, remembers who owes money, and shows how the hall is doing. The name comes from 147, the famous maximum break in snooker.

## What it does

- **Boards:** see which boards are free, how long each game has run and what it costs so far. Give a board a nickname such as "The Beast".
- **Bills:** frames, food and drinks go on one bill. Each board has its own price per frame, and frame 1 is counted when the game starts.
- **Payment:** Cash, eSewa, Khalti, Fonepay, Card, Bank or udharo (credit), or a mix. The app writes down how people paid. It doesn't move money itself.
- **Customers:** spot the people who come often, and keep track of regulars' udharo.
- **Stock:** items count down as they are sold, and low ones stand out.
- **Close the day:** compare the money you counted with what should be there.
- **Reports:** sales graphs, best sellers, busy hours and profit.
- **Staff:** everyone has a PIN. Owners see reports and settings, and important changes are logged.

The full list and the rules are in [docs/FEATURES.md](docs/FEATURES.md).

## Screens

The names and numbers in these pictures are made up. They show the Windows app. A phone has the same screens in one column, with the tabs along the bottom.

| One bill | Payment |
|---|---|
| ![A bill with frames and orders](docs/images/bill.png) | ![Choosing how the customer paid](docs/images/pay.png) |
| **Bills and today's sales** | **Customers** |
| ![Bills by date with today's sales on top](docs/images/bills.png) | ![Customer list with visits and udharo](docs/images/customers.png) |
| **Stock** | **Reports** |
| ![Stock list with one item running low](docs/images/stock.png) | ![Sales graph for 30 days](docs/images/reports.png) |

## Install

You don't need a GitHub account.

### Android 7 or newer

1. Download [One-Four-Seven.apk](https://github.com/SapanaChhetri-poirot/OneFourSeven/releases/latest/download/One-Four-Seven.apk) on the phone or tablet and open it.
2. The app isn't on the Play Store, so Android asks you to allow installs from your browser. Allow it, then tap **Install**.

To update, install the new APK over the old one. Your records stay. **Uninstalling deletes them**, so save a backup first.

### Windows 10 or 11 (64-bit)

1. Download [One-Four-Seven-Windows.zip](https://github.com/SapanaChhetri-poirot/OneFourSeven/releases/latest/download/One-Four-Seven-Windows.zip).
2. Right-click it, choose **Extract All**, and open the new folder.
3. Open **SnookerHouse.exe**. Keep it in the folder with the other files, because it needs them.

The app isn't signed by a known publisher, so Windows may show a blue warning. Choose **More info → Run anyway** if you downloaded it from this page.

## First time

1. Tap **Get started** and choose a 4-number PIN for **Owner 1**.
2. Enter your hall's name, how many boards you have and the price per frame.
3. In **More → Boards, rates and staff**, add your staff and give each person a PIN.
4. In **Stock**, set your items and prices, then tap each item and choose **Count the shelf**.
5. Try it for a day. **More → Clear trial records** then removes the practice bills, payments, customers, expenses and stock counts. Your boards, items and staff stay.

The staff names and stock items that come with the app are examples.

**Use one device as the counter.** Each device keeps its own records, and they don't sync yet.

## Your data

Everything stays on the device. There is no account, no server and no tracking.

| | |
|---|---|
| Windows | `%LOCALAPPDATA%\Snooker House\com.snookerhouse.counter\Data\hall.db` |
| Android | The app's private storage. Uninstalling the app deletes it, so save a backup first. |

The Windows folder has the app's first name, Snooker House. It stays that way so updates keep finding older records.

**More → Save a backup** makes one file with everything in it. It isn't encrypted, so look after it like the account book.

## For developers

Built with .NET MAUI 10 and SQLite. All the business rules are in `Core`, away from the screens, and `Tests` covers them.

| Folder | What's inside |
|---|---|
| `Core` | Data, money rules, permissions and reports |
| `App` | Screens, icons, Android and Windows setup |
| `Tests` | Tests of the rules |
| `docs` | [Features](docs/FEATURES.md) and [architecture](docs/ARCHITECTURE.md), with diagrams |

You need the .NET 10 SDK (10.0.1xx) with the `maui-android` and `maui-windows` workloads.

```
dotnet test Tests

cd App
dotnet run -f net10.0-windows10.0.19041.0
dotnet build -c Release -f net10.0-android
```

### Making a release

Push a version tag. GitHub then runs the tests, builds the APK and the Windows zip, and adds both to the Releases page:

```
git tag v1.3
git push origin v1.3
```

The signing key comes from the repository secrets `KEYSTORE_BASE64` and `KEYSTORE_PASSWORD`. Android only installs an update signed with the same key, so keep a backup of the key file. An APK you build yourself is signed with your own PC's debug key, so it can't update a downloaded one.

## Not there yet

- Sync between devices
- Printed or shared receipts
