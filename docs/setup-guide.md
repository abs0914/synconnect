# Setup Guide — Local Development

## Prerequisites

| Tool | Version | Used for |
|---|---|---|
| .NET SDK | 10.0+ | Backend + web dashboard |
| Android Studio | Koala (2024.1)+ | Companion app |
| Android phone | Android 8.0 (API 26)+ with SIM | Real calls/SMS |

No database server is needed for development — the backend defaults to SQLite.

## 1. Backend + web dashboard

```powershell
cd server/PhoneLink.Server
dotnet run --urls http://0.0.0.0:5210
```

- `--urls http://0.0.0.0:5210` binds all interfaces so the phone can reach the server over LAN.
- On first start EF Core migrations create `phonelink.db` automatically.
- The web dashboard is served from the same origin: `http://localhost:5210`.

### Make the server reachable from the phone

1. Find your PC's LAN IP: `ipconfig` → e.g. `192.168.1.50`.
2. Edit `appsettings.json`:
   ```json
   "PublicBaseUrl": "http://192.168.1.50:5210"
   ```
   The QR code embeds this URL — it is how the phone knows where to connect.
3. Allow the port through Windows Firewall (run as admin):
   ```powershell
   netsh advfirewall firewall add rule name="PhoneLink" dir=in action=allow protocol=TCP localport=5210
   ```
4. Phone and PC must be on the same network (or use a tunnel like `ngrok http 5210` / Tailscale and set `PublicBaseUrl` accordingly).

### Configuration reference (`appsettings.json`)

| Key | Meaning | Default |
|---|---|---|
| `Database:Provider` | `Sqlite` or `Postgres` | `Sqlite` |
| `ConnectionStrings:Sqlite` | SQLite file | `Data Source=phonelink.db` |
| `ConnectionStrings:Postgres` | PostgreSQL connection string | — |
| `Jwt:Key` | HMAC signing key, **32+ chars, required** | dev key in `appsettings.Development.json` |
| `PublicBaseUrl` | URL embedded in pairing QR codes | request host |
| `Cors:AllowedOrigins` | extra origins if the dashboard is hosted separately | none needed |

Every key can also be set as an environment variable (`Jwt__Key`, `Database__Provider`, `ConnectionStrings__Postgres`, …) — see `.env.sample`.

### Switching to PostgreSQL

The shipped migrations were generated for SQLite. For PostgreSQL, regenerate them once:

```powershell
cd server/PhoneLink.Server
Remove-Item -Recurse Migrations
$env:Database__Provider = "Postgres"
$env:ConnectionStrings__Postgres = "Host=localhost;Database=phonelink;Username=phonelink;Password=..."
dotnet dotnet-ef migrations add InitialCreate
dotnet run
```

(The `dotnet-ef` local tool is declared in `dotnet-tools.json`; run `dotnet tool restore` first on a fresh clone.)

## 2. Web dashboard walkthrough

1. `http://localhost:5210` → **Create one** → register (first account = Admin).
2. **Pair Device** → **Generate QR Code**. The code expires in 5 minutes; the page shows a live countdown and flips to "Phone Paired" the moment the phone verifies.
3. **Phone** — keypad dialer, live call status (`received → dialing/started → completed`), recent commands, and the synced call history with Today / 7-days / type filters and search.
4. **SMS** — send form with character/segment counter, Inbox and Sent tabs with search.
5. **Devices** — online state, battery, network, last-seen, set-default and **Unpair**.
6. **Settings** — profile and the security audit log.

## 3. Android app

See [android-setup.md](android-setup.md).

## 4. End-to-end test checklist

- [ ] Register and log in on the web.
- [ ] Generate QR; confirm it expires after 5 minutes if unused.
- [ ] Scan with the phone; dashboard flips to "Phone Paired" in realtime.
- [ ] Sidebar badge turns green; Devices page shows battery/network.
- [ ] Dial a number from the web → phone places the call via its SIM.
- [ ] Call status updates stream to the dialer (received → dialing/started → completed).
- [ ] Send an SMS from the web → phone sends it; status reaches "sent".
- [ ] Send to an invalid number → status "failed" with a carrier reason.
- [ ] Call history and SMS inbox appear on the web after sync (automatic, or "Sync Now" on the phone).
- [ ] Turn off the phone's Wi‑Fi/data → device shows offline within ~2 minutes.
- [ ] Register a second user → confirm they cannot see or command the first user's device.
- [ ] Unpair from the web → phone app returns to the welcome screen.
