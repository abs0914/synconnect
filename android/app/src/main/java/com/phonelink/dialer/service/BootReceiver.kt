package com.phonelink.dialer.service

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent

/** Restarts the connection service after a reboot so the phone stays reachable. */
class BootReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        if (intent.action == Intent.ACTION_BOOT_COMPLETED) {
            ConnectionService.startIfPaired(context)
        }
    }
}
