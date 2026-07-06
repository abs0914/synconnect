package com.phonelink.dialer.telephony

import android.Manifest
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.telephony.PhoneStateListener
import android.telephony.TelephonyManager
import androidx.core.content.ContextCompat

object CallHelper {

    /**
     * Places a call using the phone's SIM.
     * With CALL_PHONE granted -> ACTION_CALL starts the call directly.
     * Otherwise -> ACTION_DIAL opens the native dialer with the number ready.
     * Returns "started" or "dialing" (the status that should be reported).
     */
    fun placeCall(context: Context, phoneNumber: String): String {
        val uri = Uri.parse("tel:" + Uri.encode(phoneNumber))
        val direct = ContextCompat.checkSelfPermission(context, Manifest.permission.CALL_PHONE) ==
            PackageManager.PERMISSION_GRANTED
        val intent = Intent(if (direct) Intent.ACTION_CALL else Intent.ACTION_DIAL, uri)
            .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        context.startActivity(intent)
        return if (direct) "started" else "dialing"
    }

    /**
     * Watches the phone state after a direct call and invokes [onCompleted] once the
     * call ends (OFFHOOK -> IDLE). Requires READ_PHONE_STATE; no-ops without it.
     */
    @Suppress("DEPRECATION")
    fun watchForCallEnd(context: Context, onCompleted: () -> Unit) {
        if (ContextCompat.checkSelfPermission(context, Manifest.permission.READ_PHONE_STATE)
            != PackageManager.PERMISSION_GRANTED
        ) return
        val tm = context.getSystemService(TelephonyManager::class.java) ?: return
        var wentOffhook = false
        val listener = object : PhoneStateListener() {
            override fun onCallStateChanged(state: Int, incomingNumber: String?) {
                when (state) {
                    TelephonyManager.CALL_STATE_OFFHOOK -> wentOffhook = true
                    TelephonyManager.CALL_STATE_IDLE -> if (wentOffhook) {
                        tm.listen(this, PhoneStateListener.LISTEN_NONE)
                        onCompleted()
                    }
                }
            }
        }
        tm.listen(listener, PhoneStateListener.LISTEN_CALL_STATE)
    }
}
