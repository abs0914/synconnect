# SyncConnect Business Dialer

A business-grade "Phone Link"-style system: a **web dashboard** for making calls and sending SMS, paired via **QR code** to an **Android companion app** that acts as the real phone gateway using the phone's own SIM/carrier network. **No Twilio, no VoIP, no third-party SMS gateways** — the Android phone is the calling and SMS device.

## Repository layout

```
synconnect/
├── server/PhoneLink.Server/     ASP.NET Core backend + SignalR hub + web dashboard
│   ├── Controllers/             REST API (auth, pairing, devices, calls, sms, dashboard)
│   ├── Hubs/DeviceHub.cs        SignalR hub at /hubs/device
│   ├── Models/Entities.cs       Users, Devices, PairingTokens, Call/SmsCommands, logs
│   ├── Data/AppDbContext.cs     EF Core context (SQLite default, PostgreSQL option)
│   ├── Migrations/              EF Core migrations (applied automatically on startup)
│   ├── Services/                JWT issuing, audit logging, offline sweeper
│   └── wwwroot/                 Web dashboard (login, dashboard, pair, phone, SMS, devices, settings)
├── android/                     Native Kotlin companion app (Android Studio project)
│   └── app/src/main/java/com/phonelink/dialer/
│       ├── ui/                  Welcome, Permissions, Connected, Activity screens
│       ├── service/             Foreground SignalR service + boot receiver
│       ├── telephony/           Call intent, SmsManager, call-log/SMS readers
│       ├── net/ApiClient.kt     HTTP client for the backend
│       └── data/Prefs.kt        Encrypted storage for the pairing token
└── docs/                        Setup, deployment, permissions, limitations
```

## Quick start (local development)

**Prerequisites:** .NET 10 SDK, Android Studio (for the phone app), an Android phone with a SIM.

### 1. Run the server + web dashboard

```powershell
cd server/PhoneLink.Server
dotnet run --urls http://0.0.0.0:5210
```

Open `http://localhost:5210` in a browser. The database (SQLite `phonelink.db`) is created automatically via EF Core migrations. Register an account — the **first account becomes Admin**, later accounts are Staff.

> The phone must reach the server over the network. For local testing keep the PC and phone on the same Wi‑Fi and set `PublicBaseUrl` in `appsettings.json` to `http://YOUR_PC_LAN_IP:5210` so the QR code contains a URL the phone can reach (and allow the port through Windows Firewall).

### 2. Build & install the Android app

Open `android/` in Android Studio (it generates the Gradle wrapper on first sync), then run the `app` configuration on your phone. See [docs/android-setup.md](docs/android-setup.md).

### 3. Pair and use

1. Web dashboard → **Pair Device** → **Generate QR Code** (valid 5 minutes, one-time use).
2. Phone app → **Scan QR Code** → grant permissions → scan.
3. Dashboard shows **Phone Paired** and the device goes online.
4. **Phone** page → dial a number → the Android phone places the call through its SIM.
5. **SMS** page → send a message → the phone sends it via SmsManager; delivery status streams back live.

## Documentation

- [docs/setup-guide.md](docs/setup-guide.md) — full local development setup
- [docs/android-setup.md](docs/android-setup.md) — Android build + permission guide
- [docs/deployment.md](docs/deployment.md) — production deployment (HTTPS, PostgreSQL, reverse proxy)
- [docs/android-limitations.md](docs/android-limitations.md) — known Android limitations & workarounds
- [docs/api.md](docs/api.md) — API endpoints and SignalR events
- [server/PhoneLink.Server/.env.sample](server/PhoneLink.Server/.env.sample) — environment variable sample

## Security model

- QR pairing tokens: cryptographically random (256-bit), **one-time use**, **5-minute expiry**, previous unused tokens invalidated on regeneration.
- Two JWT types: `user` (web, 12 h) and `device` (Android, long-lived until unpaired). Policies (`UserOnly` / `DeviceOnly`) keep each token type locked to its own endpoints; a global fallback policy rejects anonymous access to everything not explicitly public.
- Every command is scoped to the authenticated user's own paired devices — users can never command another user's phone.
- Commands, pairing, and failures are written to the `AuditLogs` table (visible in Settings).
- The Android app stores its device token in `EncryptedSharedPreferences` and shows a notification for every command it receives — nothing runs invisibly.
