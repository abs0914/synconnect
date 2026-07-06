package com.phonelink.dialer.telephony

import android.Manifest
import android.content.Context
import android.content.pm.PackageManager
import android.net.Uri
import android.provider.CallLog
import android.provider.ContactsContract
import android.provider.Telephony
import androidx.core.content.ContextCompat
import org.json.JSONArray
import org.json.JSONObject
import java.time.Instant
import java.time.format.DateTimeFormatter

/** Reads call logs and the SMS inbox for syncing to the backend. */
object Readers {

    private fun granted(context: Context, permission: String) =
        ContextCompat.checkSelfPermission(context, permission) == PackageManager.PERMISSION_GRANTED

    private fun iso(millis: Long): String =
        DateTimeFormatter.ISO_INSTANT.format(Instant.ofEpochMilli(millis))

    /** Last [limit] call log entries as the sync-call-logs payload, or null without permission. */
    fun readCallLogs(context: Context, limit: Int = 200): JSONArray? {
        if (!granted(context, Manifest.permission.READ_CALL_LOG)) return null
        val items = JSONArray()
        val projection = arrayOf(
            CallLog.Calls.NUMBER, CallLog.Calls.CACHED_NAME, CallLog.Calls.TYPE,
            CallLog.Calls.DATE, CallLog.Calls.DURATION
        )
        context.contentResolver.query(
            CallLog.Calls.CONTENT_URI, projection, null, null,
            "${CallLog.Calls.DATE} DESC"
        )?.use { c ->
            var count = 0
            while (c.moveToNext() && count < limit) {
                val type = when (c.getInt(2)) {
                    CallLog.Calls.INCOMING_TYPE -> "incoming"
                    CallLog.Calls.OUTGOING_TYPE -> "outgoing"
                    CallLog.Calls.MISSED_TYPE, CallLog.Calls.REJECTED_TYPE -> "missed"
                    else -> continue
                }
                items.put(
                    JSONObject()
                        .put("phoneNumber", c.getString(0) ?: "unknown")
                        .put("contactName", c.getString(1) ?: JSONObject.NULL)
                        .put("callType", type)
                        .put("callDateTime", iso(c.getLong(3)))
                        .put("durationSeconds", c.getInt(4))
                        .put("simUsed", JSONObject.NULL)
                )
                count++
            }
        }
        return items
    }

    /** Last [limit] inbox messages as the sync-sms-inbox payload, or null without permission. */
    fun readSmsInbox(context: Context, limit: Int = 200): JSONArray? {
        if (!granted(context, Manifest.permission.READ_SMS)) return null
        val canReadContacts = granted(context, Manifest.permission.READ_CONTACTS)
        val items = JSONArray()
        val projection = arrayOf(
            Telephony.Sms.ADDRESS, Telephony.Sms.BODY, Telephony.Sms.DATE, Telephony.Sms.READ
        )
        context.contentResolver.query(
            Telephony.Sms.Inbox.CONTENT_URI, projection, null, null,
            "${Telephony.Sms.DATE} DESC"
        )?.use { c ->
            var count = 0
            while (c.moveToNext() && count < limit) {
                val address = c.getString(0) ?: "unknown"
                items.put(
                    JSONObject()
                        .put("phoneNumber", address)
                        .put("contactName",
                            if (canReadContacts) lookupContact(context, address) ?: JSONObject.NULL
                            else JSONObject.NULL)
                        .put("messageBody", c.getString(1) ?: "")
                        .put("direction", "inbound")
                        .put("messageDateTime", iso(c.getLong(2)))
                        .put("isRead", c.getInt(3) == 1)
                )
                count++
            }
        }
        return items
    }

    private fun lookupContact(context: Context, number: String): String? = runCatching {
        val uri = Uri.withAppendedPath(
            ContactsContract.PhoneLookup.CONTENT_FILTER_URI, Uri.encode(number)
        )
        context.contentResolver.query(
            uri, arrayOf(ContactsContract.PhoneLookup.DISPLAY_NAME), null, null, null
        )?.use { if (it.moveToFirst()) it.getString(0) else null }
    }.getOrNull()
}
