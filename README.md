# SyncConnect Business Dialer

A business-grade "Phone Link"-style system: a **web dashboard** for making calls and sending SMS, paired via **QR code** to an **Android companion app** that acts as the real phone gateway using the phone's own SIM/carrier network. **No Twilio, no VoIP, no third-party SMS gateways** â€” the Android phone is the calling and SMS device.

## Repository layout

```
synconnect/
â”œâ”€â”€ server/PhoneLink.Server/     ASP.NET Core backend + SignalR hub + web dashboard
â”‚   â”œâ”€â”€ Controllers/             REST API (auth, pairing, devices, calls, sms, dashboard)
â”‚   â”œâ”€â”€ Hubs/DeviceHub.cs        SignalR hub at /hubs/device
â”‚   â”œâ”€â”€ Models/Entities.cs       Users, Devices, PairingTokens, Call/SmsCommands, logs
â”‚   â”œâ”€â”€ Data/AppDbContext.cs     EF Core context (SQLite default, PostgreSQL option)
â”‚   â”œâ”€â”€ Migrations/              EF Core migrations (applied automatically on startup)
â”‚   â”œâ”€â”€ Services/                JWT issuing, audit logging, offline sweeper
â”‚   â””â”€â”€ wwwroot/                 Web dashboard (login, dashboard, pair, phone, SMS, devices, settings)
â”œâ”€â”€ android/                     Native Kotlin companion app (Android Studio project)
â”‚   â””â”€â”€ app/src/main/java/com/phonelink/dialer/
â”‚       â”œâ”€â”€ ui/                  Welcome, Permissions, Connected, Activity screens
â”‚       â”œâ”€â”€ service/             Foreground SignalR service + boot receiver
â”‚       â”œâ”€â”€ telephony/           Call intent, SmsManager, call-log/SMS readers
â”‚       â”œâ”€â”€ net/ApiClient.kt     HTTP client for the backend
â”‚       â””â”€â”€ data/Prefs.kt        Encrypted storage for the pairing token
â””â”€â”€ docs/                        Setup, deployment, permissions, limitations
```

## Quick start (local development)

**Prerequisites:** .NET 10 SDK, Android Studio (for the phone app), an Android phone with a SIM.

### 1. Run the server + web dashboard

```powershell
cd server/PhoneLink.Server
dotnet run --urls http://0.0.0.0:5210
```

Open `http://localhost:5210` in a browser. The database (SQLite `phonelink.db`) is created automatically via EF Core migrations. Register an account â€” the **first account becomes Admin**, later accounts are Staff.

> The phone must reach the server over the network. For local testing keep the PC and phone on the same Wiâ€‘Fi and set `PublicBaseUrl` in `appsettings.json` to `http://YOUR_PC_LAN_IP:5210` so the QR code contains a URL the phone can reach (and allow the port through Windows Firewall).

### 2. Build & install the Android app

Open `android/` in Android Studio (it generates the Gradle wrapper on first sync), then run the `app` configuration on your phone. See [docs/android-setup.md](docs/android-setup.md).

### 3. Pair and use

1. Web dashboard â†’ **Pair Device** â†’ **Generate QR Code** (valid 5 minutes, one-time use).
2. Phone app â†’ **Scan QR Code** â†’ grant permissions â†’ scan.
3. Dashboard shows **Phone Paired** and the device goes online.
4. **Phone** page â†’ dial a number â†’ the Android phone places the call through its SIM.
5. **SMS** page â†’ send a message â†’ the phone sends it via SmsManager; delivery status streams back live.

## Documentation

- [docs/setup-guide.md](docs/setup-guide.md) â€” full local development setup
- [docs/android-setup.md](docs/android-setup.md) â€” Android build + permission guide
- [docs/deployment.md](docs/deployment.md) â€” production deployment (HTTPS, PostgreSQL, reverse proxy)
- [docs/android-limitations.md](docs/android-limitations.md) â€” known Android limitations & workarounds
- [docs/api.md](docs/api.md) â€” API endpoints and SignalR events
- [server/PhoneLink.Server/.env.sample](server/PhoneLink.Server/.env.sample) â€” environment variable sample

## Security model

- QR pairing tokens: cryptographically random (256-bit), **one-time use**, **5-minute expiry**, previous unused tokens invalidated on regeneration.
- Two JWT types: `user` (web, 12 h) and `device` (Android, long-lived until unpaired). Policies (`UserOnly` / `DeviceOnly`) keep each token type locked to its own endpoints; a global fallback policy rejects anonymous access to everything not explicitly public.
- Every command is scoped to the authenticated user's own paired devices â€” users can never command another user's phone.
- Commands, pairing, and failures are written to the `AuditLogs` table (visible in Settings).
- The Android app stores its device token in `EncryptedSharedPreferences` and shows a notification for every command it receives â€” nothing runs invisibly.
