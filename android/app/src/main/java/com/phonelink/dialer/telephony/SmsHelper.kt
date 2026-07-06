package com.phonelink.dialer.telephony

import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.telephony.SmsManager
import androidx.core.content.ContextCompat

object SmsHelper {

    /**
     * Sends an SMS through the device SIM using SmsManager, tracking delivery of every part.
     * [onStatus] receives: "sending", then "sent" or "failed" (with an error message).
     */
    fun sendSms(
        context: Context,
        commandId: String,
        recipient: String,
        body: String,
        onStatus: (status: String, error: String?) -> Unit,
    ) {
        val smsManager = context.getSystemService(SmsManager::class.java)
            ?: run { onStatus("failed", "SMS service unavailable"); return }

        val parts = smsManager.divideMessage(body)
        val action = "com.phonelink.dialer.SMS_SENT.$commandId"
        var remaining = parts.size
        var failed = false

        val receiver = object : BroadcastReceiver() {
            override fun onReceive(ctx: Context, intent: Intent) {
                remaining--
                if (resultCode != android.app.Activity.RESULT_OK) failed = true
                if (remaining <= 0) {
                    runCatching { context.unregisterReceiver(this) }
                    if (failed) onStatus("failed", errorText(resultCode))
                    else onStatus("sent", null)
                }
            }
        }
        ContextCompat.registerReceiver(
            context, receiver, IntentFilter(action), ContextCompat.RECEIVER_NOT_EXPORTED
        )

        val sentIntents = ArrayList<PendingIntent>(parts.size)
        parts.forEachIndexed { i, _ ->
            sentIntents.add(
                PendingIntent.getBroadcast(
                    context, (commandId.hashCode() * 31 + i),
                    Intent(action).setPackage(context.packageName),
                    PendingIntent.FLAG_ONE_SHOT or PendingIntent.FLAG_IMMUTABLE
                )
            )
        }

        onStatus("sending", null)
        try {
            smsManager.sendMultipartTextMessage(recipient, null, parts, sentIntents, null)
        } catch (e: Exception) {
            runCatching { context.unregisterReceiver(receiver) }
            onStatus("failed", e.message ?: "Send failed")
        }
    }

    private fun errorText(code: Int): String = when (code) {
        SmsManager.RESULT_ERROR_NO_SERVICE -> "No cellular service"
        SmsManager.RESULT_ERROR_RADIO_OFF -> "Radio is off (airplane mode?)"
        SmsManager.RESULT_ERROR_NULL_PDU -> "Message could not be encoded"
        SmsManager.RESULT_ERROR_LIMIT_EXCEEDED -> "SMS sending limit exceeded"
        else -> "Carrier rejected the message (code $code)"
    }
}
