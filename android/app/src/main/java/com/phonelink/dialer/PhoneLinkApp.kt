package com.phonelink.dialer

import android.app.Application
import android.app.NotificationChannel
import android.app.NotificationManager
import com.phonelink.dialer.service.ConnectionService

class PhoneLinkApp : Application() {

    override fun onCreate() {
        super.onCreate()
        val nm = getSystemService(NotificationManager::class.java)
        nm.createNotificationChannel(
            NotificationChannel(
                CHANNEL_SERVICE, "Connection service",
                NotificationManager.IMPORTANCE_LOW
            ).apply { description = "Keeps the phone connected to the SyncConnect dashboard" }
        )
        nm.createNotificationChannel(
            NotificationChannel(
                CHANNEL_COMMANDS, "Commands",
                NotificationManager.IMPORTANCE_DEFAULT
            ).apply { description = "Shown when a call or SMS command is received" }
        )
        // Reconnect automatically if the app process restarts while paired.
        ConnectionService.startIfPaired(this)
    }

    companion object {
        const val CHANNEL_SERVICE = "phonelink_service"
        const val CHANNEL_COMMANDS = "phonelink_commands"
    }
}
