# API Reference

Base URL: your server, e.g. `http://localhost:5210`. All bodies are JSON.
`🔑U` = user JWT (web), `🔑D` = device JWT (Android), `—` = anonymous.

## Auth

| Method | Endpoint | Auth | Body / Notes |
|---|---|---|---|
| POST | `/api/auth/register` | — | `{fullName, email, password}` → `{token, userId, fullName, email, role}`; first account = Admin |
| POST | `/api/auth/login` | — | `{email, password}` → same shape |
| POST | `/api/auth/logout` | 🔑U | audit-logged; client discards token |

## Pairing & devices

| Method | Endpoint | Auth | Notes |
|---|---|---|---|
| POST | `/api/pairing/create-token` | 🔑U | → `{token, expiresAt, qrPngBase64, qrPayload}`; 5-min expiry, one-time, invalidates prior unused tokens |
| POST | `/api/pairing/verify-token` | — | `{token, deviceName, deviceUniqueId, phoneNumber?}` → `{deviceToken, deviceId, accountEmail, accountName}` |
| GET | `/api/devices` | 🔑U | paired devices with online/battery/network/lastSeen |
| POST | `/api/devices/{id}/unpair` | 🔑U | notifies phone via `DeviceUnpaired` |
| POST | `/api/devices/{id}/set-default` | 🔑U | default command target |

## Device (Android → backend)

| Method | Endpoint | Auth | Notes |
|---|---|---|---|
| POST | `/api/device/heartbeat` | 🔑D | `{batteryLevel?, networkType?, phoneNumber?}`; marks online (offline after 2 min silence) |
| POST | `/api/device/update-status` | 🔑D | `{phoneNumber?, deviceName?}` |
| POST | `/api/device/sync-call-logs` | 🔑D | `{items:[{phoneNumber, contactName?, callType, callDateTime, durationSeconds, simUsed?}]}`; deduped |
| POST | `/api/device/sync-sms-inbox` | 🔑D | `{items:[{phoneNumber, contactName?, messageBody, direction, messageDateTime, isRead}]}`; deduped |

## Calls

| Method | Endpoint | Auth | Notes |
|---|---|---|---|
| POST | `/api/calls/create-command` | 🔑U | `{phoneNumber, deviceId?}` → pending command + `CallCommandReceived` to the phone |
| POST | `/api/calls/update-command-status` | 🔑D | `{commandId, status, errorMessage?}`; status ∈ received, dialing, started, completed, failed |
| GET | `/api/calls/history` | 🔑U | filters: `range=today|7days`, `type=incoming|outgoing|missed`, `search`, `page`, `pageSize` |
| GET | `/api/calls/commands` | 🔑U | recent commands with live status |

## SMS

| Method | Endpoint | Auth | Notes |
|---|---|---|---|
| POST | `/api/sms/create-command` | 🔑U | `{recipientNumber, messageBody, deviceId?}` → `SmsCommandReceived` to the phone |
| POST | `/api/sms/update-command-status` | 🔑D | status ∈ queued, sending, sent, failed; "sent" also records the outbound message |
| GET | `/api/sms/inbox` | 🔑U | `search`, `page`, `pageSize` |
| GET | `/api/sms/sent` | 🔑U | same |
| GET | `/api/sms/commands` | 🔑U | recent commands with live status |

## Dashboard

| Method | Endpoint | Auth | Notes |
|---|---|---|---|
| GET | `/api/dashboard/stats` | 🔑U | calls/SMS today, missed calls, last sync, recent activity |
| GET | `/api/dashboard/audit` | 🔑U | paged audit log |

## SignalR — `/hubs/device`

Connect with `?access_token=<JWT>` (user or device token). Web clients join `user-{userId}`, devices join `device-{deviceId}`.

**To the Android device:** `CallCommandReceived {commandId, phoneNumber}` · `SmsCommandReceived {commandId, recipientNumber, messageBody}` · `DeviceUnpaired {deviceId}`

**To web clients:** `DevicePaired` · `DeviceOnline` · `DeviceOffline` · `DeviceStatusUpdated` · `CallStatusUpdated {commandId, phoneNumber, status, errorMessage}` · `SmsStatusUpdated {commandId, recipientNumber, status, errorMessage}` · `InboxSynced {deviceId, added}` · `CallLogsSynced {deviceId, added}`
