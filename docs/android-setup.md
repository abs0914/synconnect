# Android Companion App — Build & Permission Guide

## Build

1. Open the `android/` folder in **Android Studio** (Koala or newer).
2. Let Gradle sync (Android Studio generates the Gradle wrapper automatically; alternatively run `gradle wrapper` once if you use the CLI).
3. Connect your phone with USB debugging enabled and press **Run ▶** on the `app` configuration, or build an APK: **Build → Build App Bundle(s)/APK(s) → Build APK(s)** and sideload `app-debug.apk`.

Minimum Android version: 8.0 (API 26). Target: Android 14 (API 34).

## Permissions — what and why

The app never hides what it can do: the permissions screen explains each permission before requesting it, and **every command received shows a notification**.

| Permission | Used for | If denied |
|---|---|---|
| `CAMERA` | Scanning the pairing QR code | Pairing impossible (required) |
| `CALL_PHONE` | Direct calling via `ACTION_CALL` | Falls back to `ACTION_DIAL` (dialer opens with the number ready; user taps call) |
| `READ_PHONE_STATE` | Detecting when a call ends to report "completed" | Call status stops at "started" |
| `READ_PHONE_NUMBERS` | Reporting the SIM's own number to the dashboard | Number shows as "—" |
| `SEND_SMS` | Sending SMS via `SmsManager` | SMS commands fail with an error |
| `READ_SMS` | Syncing the inbox to the dashboard | Inbox sync skipped |
| `READ_CALL_LOG` | Syncing call history | Call history sync skipped |
| `READ_CONTACTS` (optional) | Showing contact names next to numbers | Numbers shown without names |
| `POST_NOTIFICATIONS` (API 33+) | Foreground-service + command notifications | Commands still work; Android hides the notifications |

## Background behavior

- A **foreground service** (`ConnectionService`, type `dataSync`) maintains the SignalR connection, sends a heartbeat every 45 s, and syncs logs every 10 minutes. It shows a persistent low-priority notification, as Android requires.
- The service restarts on boot (`BOOT_COMPLETED`) while paired.
- If the connection drops, it reconnects with exponential backoff (3 s → 60 s) and immediately re-syncs on success.
- **Battery optimization:** on aggressive OEMs (Xiaomi, Huawei, Samsung "sleeping apps"), exclude the app from battery optimization (Settings → Apps → PhoneLink Companion → Battery → Unrestricted) or the OS may kill the service.

## Pairing internals

The QR code contains JSON: `{"v":1,"serverUrl":"http://…","token":"…"}`. The app POSTs the token with its device name (`Build.MANUFACTURER + MODEL`), a stable unique ID (`Settings.Secure.ANDROID_ID`), and the SIM number when available. The backend answers with a long-lived **device JWT** stored in `EncryptedSharedPreferences`; that JWT authenticates every later API call and the SignalR connection. Unpairing (from either side) deletes it.

## Cleartext HTTP (development only)

`AndroidManifest.xml` sets `android:usesCleartextTraffic="true"` so you can test against `http://` on your LAN. **For production, remove that attribute and use HTTPS only.**
