package com.phonelink.dialer.service

import android.app.Notification
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.os.IBinder
import android.util.Log
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat
import com.microsoft.signalr.HubConnection
import com.microsoft.signalr.HubConnectionBuilder
import com.microsoft.signalr.HubConnectionState
import com.phonelink.dialer.PhoneLinkApp
import com.phonelink.dialer.R
import com.phonelink.dialer.data.Prefs
import com.phonelink.dialer.net.ApiClient
import com.phonelink.dialer.net.ApiException
import com.phonelink.dialer.telephony.CallHelper
import com.phonelink.dialer.telephony.DeviceInfo
import com.phonelink.dialer.telephony.Readers
import com.phonelink.dialer.telephony.SmsHelper
import com.phonelink.dialer.ui.MainActivity
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.json.JSONObject

/**
 * Foreground service that keeps the SignalR connection to the backend alive,
 * receives call/SMS commands, sends heartbeats, and syncs logs.
 */
class ConnectionService : Service() {

    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private var hub: HubConnection? = null

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (!Prefs.isPaired(this)) { stopSelf(); return START_NOT_STICKY }
        startForeground(NOTIF_ID, buildNotification("Connecting…"))

        if (hub == null) {
            connect()
            scope.launch { heartbeatLoop() }
            scope.launch { periodicSyncLoop() }
        }
        if (intent?.action == ACTION_SYNC_NOW) scope.launch { syncLogs() }
        return START_STICKY
    }

    override fun onDestroy() {
        scope.cancel()
        runCatching { hub?.stop() }
        hub = null
        super.onDestroy()
    }

    // ---------- SignalR ----------
    private fun connect() {
        val base = Prefs.serverUrl(this) ?: return
        val connection = HubConnectionBuilder
            .create("$base/hubs/device")
            .withAccessTokenProvider(io.reactivex.rxjava3.core.Single.defer {
                io.reactivex.rxjava3.core.Single.just(Prefs.deviceToken(this) ?: "")
            })
            .build()

        connection.on("CallCommandReceived", { payload ->
            handleCallCommand(payload.commandId.orEmpty(), payload.phoneNumber.orEmpty())
        }, CallPayload::class.java)

        connection.on("SmsCommandReceived", { payload ->
            handleSmsCommand(
                payload.commandId.orEmpty(),
                payload.recipientNumber.orEmpty(),
                payload.messageBody.orEmpty()
            )
        }, SmsPayload::class.java)

        connection.on("DeviceUnpaired", { _ ->
            Prefs.logActivity(this, "unpaired", "Unpaired from the web dashboard")
            Prefs.clearPairing(this)
            stopSelf()
        }, UnpairPayload::class.java)

        connection.onClosed {
            updateNotification("Reconnecting…")
            scope.launch { reconnectWithBackoff() }
        }

        hub = connection
        scope.launch { reconnectWithBackoff(initial = true) }
    }

    private suspend fun reconnectWithBackoff(initial: Boolean = false) {
        var delaySec = if (initial) 0L else 3L
        while (scope.isActive && Prefs.isPaired(this)) {
            val connection = hub ?: return
            if (connection.connectionState == HubConnectionState.CONNECTED) return
            if (delaySec > 0) delay(delaySec * 1000)
            try {
                withContext(Dispatchers.IO) { connection.start().blockingAwait() }
                updateNotification("Connected to dashboard")
                Prefs.logActivity(this, "connected", "Realtime connection established")
                // Push a heartbeat + fresh logs as soon as we're back online.
                sendHeartbeat()
                syncLogs()
                return
            } catch (e: Exception) {
                Log.w(TAG, "SignalR connect failed: ${e.message}")
                delaySec = (if (delaySec == 0L) 3L else delaySec * 2).coerceAtMost(60L)
            }
        }
    }

    // ---------- Commands ----------
    private fun handleCallCommand(commandId: String, phoneNumber: String) {
        if (commandId.isBlank() || phoneNumber.isBlank()) return
        Prefs.logActivity(this, "call", "Call command received for $phoneNumber")
        notifyCommand("Call command", "Calling $phoneNumber")
        scope.launch {
            reportCallStatus(commandId, "received", null)
            try {
                val status = withContext(Dispatchers.Main) {
                    CallHelper.placeCall(this@ConnectionService, phoneNumber)
                }
                reportCallStatus(commandId, status, null)
                if (status == "started") {
                    withContext(Dispatchers.Main) {
                        CallHelper.watchForCallEnd(this@ConnectionService) {
                            scope.launch {
                                reportCallStatus(commandId, "completed", null)
                                syncLogs() // pick up the new call log entry
                            }
                        }
                    }
                }
            } catch (e: Exception) {
                reportCallStatus(commandId, "failed", e.message ?: "Could not start call")
            }
        }
    }

    private fun handleSmsCommand(commandId: String, recipient: String, body: String) {
        if (commandId.isBlank() || recipient.isBlank()) return
        Prefs.logActivity(this, "sms", "SMS command received for $recipient")
        notifyCommand("SMS command", "Sending SMS to $recipient")
        scope.launch {
            reportSmsStatus(commandId, "queued", null)
            withContext(Dispatchers.Main) {
                SmsHelper.sendSms(this@ConnectionService, commandId, recipient, body) { status, error ->
                    scope.launch { reportSmsStatus(commandId, status, error) }
                }
            }
        }
    }

    private fun reportCallStatus(commandId: String, status: String, error: String?) =
        reportStatus("/api/calls/update-command-status", commandId, status, error)

    private fun reportSmsStatus(commandId: String, status: String, error: String?) =
        reportStatus("/api/sms/update-command-status", commandId, status, error)

    private fun reportStatus(path: String, commandId: String, status: String, error: String?) {
        try {
            ApiClient.post(this, path, JSONObject()
                .put("commandId", commandId)
                .put("status", status)
                .put("errorMessage", error ?: JSONObject.NULL))
        } catch (e: ApiException) {
            if (e.unpaired) onUnpairedByServer()
            Log.w(TAG, "status report failed: ${e.message}")
        } catch (e: Exception) {
            Log.w(TAG, "status report failed: ${e.message}")
        }
    }

    // ---------- Heartbeat ----------
    private suspend fun heartbeatLoop() {
        while (scope.isActive && Prefs.isPaired(this)) {
            sendHeartbeat()
            delay(45_000)
        }
    }

    private fun sendHeartbeat() {
        try {
            ApiClient.post(this, "/api/device/heartbeat", JSONObject()
                .put("batteryLevel", DeviceInfo.batteryLevel(this) ?: JSONObject.NULL)
                .put("networkType", DeviceInfo.networkType(this))
                .put("phoneNumber", DeviceInfo.phoneNumber(this) ?: JSONObject.NULL))
        } catch (e: ApiException) {
            if (e.unpaired) onUnpairedByServer()
        } catch (e: Exception) {
            Log.w(TAG, "heartbeat failed: ${e.message}")
        }
    }

    // ---------- Log sync ----------
    private suspend fun periodicSyncLoop() {
        while (scope.isActive && Prefs.isPaired(this)) {
            syncLogs()
            delay(10 * 60_000)
        }
    }

    @Synchronized
    private fun syncLogs() {
        try {
            Readers.readCallLogs(this)?.let { items ->
                ApiClient.post(this, "/api/device/sync-call-logs",
                    JSONObject().put("items", items))
            }
            Readers.readSmsInbox(this)?.let { items ->
                ApiClient.post(this, "/api/device/sync-sms-inbox",
                    JSONObject().put("items", items))
            }
            Prefs.setLastSync(this, System.currentTimeMillis())
            Prefs.logActivity(this, "sync", "Call logs and SMS inbox synced")
        } catch (e: ApiException) {
            if (e.unpaired) onUnpairedByServer()
            Log.w(TAG, "sync failed: ${e.message}")
        } catch (e: Exception) {
            Log.w(TAG, "sync failed: ${e.message}")
        }
    }

    private fun onUnpairedByServer() {
        Prefs.logActivity(this, "unpaired", "Server reports this device is unpaired")
        Prefs.clearPairing(this)
        stopSelf()
    }

    // ---------- Notifications ----------
    private fun buildNotification(text: String): Notification {
        val open = PendingIntent.getActivity(
            this, 0, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE
        )
        return NotificationCompat.Builder(this, PhoneLinkApp.CHANNEL_SERVICE)
            .setSmallIcon(R.drawable.ic_notification)
            .setContentTitle("SyncConnect Companion")
            .setContentText(text)
            .setContentIntent(open)
            .setOngoing(true)
            .build()
    }

    private fun updateNotification(text: String) {
        runCatching {
            NotificationManagerCompat.from(this).notify(NOTIF_ID, buildNotification(text))
        }
    }

    private fun notifyCommand(title: String, text: String) {
        runCatching {
            val n = NotificationCompat.Builder(this, PhoneLinkApp.CHANNEL_COMMANDS)
                .setSmallIcon(R.drawable.ic_notification)
                .setContentTitle(title)
                .setContentText(text)
                .setAutoCancel(true)
                .build()
            NotificationManagerCompat.from(this).notify(System.currentTimeMillis().toInt(), n)
        }
    }

    // SignalR payloads are deserialized by Gson into these classes.
    class CallPayload { var commandId: String? = null; var phoneNumber: String? = null }
    class SmsPayload { var commandId: String? = null; var recipientNumber: String? = null; var messageBody: String? = null }
    class UnpairPayload { var deviceId: String? = null }

    companion object {
        private const val TAG = "PhoneLinkService"
        private const val NOTIF_ID = 1001
        const val ACTION_SYNC_NOW = "com.phonelink.dialer.SYNC_NOW"

        fun startIfPaired(context: Context) {
            if (Prefs.isPaired(context)) {
                context.startForegroundService(Intent(context, ConnectionService::class.java))
            }
        }

        fun syncNow(context: Context) {
            if (Prefs.isPaired(context)) {
                context.startForegroundService(
                    Intent(context, ConnectionService::class.java).setAction(ACTION_SYNC_NOW)
                )
            }
        }

        fun stop(context: Context) {
            context.stopService(Intent(context, ConnectionService::class.java))
        }
    }
}
