package com.phonelink.dialer.data

import android.content.Context
import android.content.SharedPreferences
import androidx.security.crypto.EncryptedSharedPreferences
import androidx.security.crypto.MasterKey
import org.json.JSONArray
import org.json.JSONObject

/** Encrypted storage for pairing state + a small local activity log. */
object Prefs {

    @Volatile private var prefs: SharedPreferences? = null

    private fun get(context: Context): SharedPreferences {
        return prefs ?: synchronized(this) {
            prefs ?: run {
                val masterKey = MasterKey.Builder(context.applicationContext)
                    .setKeyScheme(MasterKey.KeyScheme.AES256_GCM)
                    .build()
                EncryptedSharedPreferences.create(
                    context.applicationContext,
                    "phonelink_secure",
                    masterKey,
                    EncryptedSharedPreferences.PrefKeyEncryptionScheme.AES256_SIV,
                    EncryptedSharedPreferences.PrefValueEncryptionScheme.AES256_GCM
                ).also { prefs = it }
            }
        }
    }

    fun isPaired(c: Context) = deviceToken(c) != null && serverUrl(c) != null

    fun serverUrl(c: Context): String? = get(c).getString("server_url", null)
    fun deviceToken(c: Context): String? = get(c).getString("device_token", null)
    fun deviceId(c: Context): String? = get(c).getString("device_id", null)
    fun accountEmail(c: Context): String? = get(c).getString("account_email", null)
    fun accountName(c: Context): String? = get(c).getString("account_name", null)
    fun lastSyncAt(c: Context): Long = get(c).getLong("last_sync_at", 0L)

    fun savePairing(
        c: Context, serverUrl: String, deviceToken: String,
        deviceId: String, accountEmail: String, accountName: String,
    ) {
        get(c).edit()
            .putString("server_url", serverUrl.trimEnd('/'))
            .putString("device_token", deviceToken)
            .putString("device_id", deviceId)
            .putString("account_email", accountEmail)
            .putString("account_name", accountName)
            .apply()
    }

    fun setLastSync(c: Context, timeMillis: Long) {
        get(c).edit().putLong("last_sync_at", timeMillis).apply()
    }

    fun clearPairing(c: Context) {
        get(c).edit().clear().apply()
    }

    // ---- Local activity log (ring buffer of the last 50 events) ----
    fun logActivity(c: Context, kind: String, detail: String) {
        val arr = JSONArray(get(c).getString("activity_log", "[]"))
        val entry = JSONObject()
            .put("kind", kind)
            .put("detail", detail)
            .put("at", System.currentTimeMillis())
        val out = JSONArray().put(entry)
        for (i in 0 until minOf(arr.length(), 49)) out.put(arr.get(i))
        get(c).edit().putString("activity_log", out.toString()).apply()
    }

    fun activityLog(c: Context): JSONArray = JSONArray(get(c).getString("activity_log", "[]"))
}
