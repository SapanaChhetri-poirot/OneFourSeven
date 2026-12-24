# One Four Seven

The counter app for a snooker, pool and carom hall. It runs on Android phones and tablets and on Windows PCs, and works without internet.

- [What the app does](docs/FEATURES.md)
- [How it is built](docs/ARCHITECTURE.md)

## First time on a device

1. Open the app and choose a 4-number PIN for **Owner 1**.
2. Enter how many boards you have and the rate per frame for each game.
3. **More → Boards, rates and staff**: add or remove staff and give each person a PIN. Boards and rates can be changed here too.
4. **Stock**: set your items and rates, then tap an item and choose **Count the shelf**.
5. Try it for a day. **More → Clear trial records** then removes the practice bills and stock counts but keeps your boards, items and staff.

The staff names and stock items that come with the app are examples.

**Use one device as the counter.** Each device keeps its own records until internet sync is added.

## Build

Needs the .NET 10 SDK (10.0.1xx) with the `maui-android` and `maui-windows` workloads.

```
dotnet test Tests

cd App
dotnet run -f net10.0-windows10.0.19041.0
dotnet build -c Release -f net10.0-windows10.0.19041.0
dotnet build -c Release -f net10.0-android
```

The Android app is `App/bin/Release/net10.0-android/com.snookerhouse.counter-Signed.apk`. It is signed with this PC's debug key. Make a release key of your own before giving the app to others, and keep it safe: Android only accepts updates signed with the same key.

## Where the data is

| | |
|---|---|
| Windows | `%LOCALAPPDATA%\Snooker House\com.snookerhouse.counter\Data\hall.db` |
| Android | The app's private storage. Uninstalling the app deletes it, so save a backup first. |
