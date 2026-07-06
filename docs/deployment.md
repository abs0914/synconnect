# Deployment Guide (Production)

## Checklist

1. **HTTPS is mandatory.** Terminate TLS at a reverse proxy (Caddy/nginx/IIS) or use Kestrel with a certificate. The Android app must talk to `https://` — remove `android:usesCleartextTraffic="true"` from the manifest for release builds.
2. **Set a real JWT key** (never ship the dev key): 64+ random chars via `JWT__KEY`.
3. **Use PostgreSQL** (or keep SQLite for very small single-box installs). Regenerate migrations for Postgres as described in the setup guide.
4. **Set `PublicBaseUrl`** to the public HTTPS URL — it's embedded in pairing QR codes.
5. WebSockets must be allowed end-to-end for SignalR (`/hubs/device`).

## Environment variables

Copy `server/PhoneLink.Server/.env.sample` and set:

```
ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_URLS=http://0.0.0.0:5210        # behind the reverse proxy
JWT__KEY=<64+ char random secret>
DATABASE__PROVIDER=Postgres
CONNECTIONSTRINGS__POSTGRES=Host=db;Database=phonelink;Username=phonelink;Password=<secret>
PUBLICBASEURL=https://phonelink.example.com
```

## Publish

```powershell
cd server/PhoneLink.Server
dotnet publish -c Release -o ./publish
```

Run `./publish/PhoneLink.Server.exe` (Windows service via `sc create` / NSSM) or on Linux behind systemd:

```ini
[Service]
WorkingDirectory=/opt/phonelink
ExecStart=/usr/bin/dotnet /opt/phonelink/PhoneLink.Server.dll
Restart=always
EnvironmentFile=/opt/phonelink/.env
```

## nginx reverse proxy (WebSocket-aware)

```nginx
server {
    listen 443 ssl;
    server_name phonelink.example.com;
    # ssl_certificate ...; ssl_certificate_key ...;

    location / {
        proxy_pass http://127.0.0.1:5210;
        proxy_http_version 1.1;
        proxy_set_header Upgrade $http_upgrade;      # SignalR websockets
        proxy_set_header Connection "upgrade";
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_read_timeout 300s;                     # keep long-lived sockets alive
    }
}
```

## Android release build

1. Remove `usesCleartextTraffic` from the manifest.
2. **Build → Generate Signed App Bundle/APK** with your keystore.
3. Distribute by sideloading, MDM/EMM, or managed Google Play (public Play Store distribution of SMS/call-log apps requires a Play permission-use approval — see [android-limitations.md](android-limitations.md)).

## Database migration script

Migrations apply automatically at startup (`db.Database.Migrate()`). To generate a plain SQL script instead (for DBA-managed environments):

```powershell
dotnet dotnet-ef migrations script -o migrate.sql
```
