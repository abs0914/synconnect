package com.phonelink.dialer.net

import android.content.Context
import com.phonelink.dialer.data.Prefs
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import org.json.JSONObject
import java.io.IOException
import java.util.concurrent.TimeUnit

class ApiException(message: String, val statusCode: Int = 0, val unpaired: Boolean = false) :
    IOException(message)

/** Thin JSON HTTP client for the PhoneLink backend. All calls are blocking —
 *  invoke from a coroutine on Dispatchers.IO. */
object ApiClient {

    private val json = "application/json; charset=utf-8".toMediaType()
    private val http = OkHttpClient.Builder()
        .connectTimeout(15, TimeUnit.SECONDS)
        .readTimeout(30, TimeUnit.SECONDS)
        .build()

    /** POST to an absolute URL — used during pairing before a server is stored. */
    fun postAbsolute(url: String, body: JSONObject, bearer: String? = null): JSONObject {
        val request = Request.Builder()
            .url(url)
            .post(body.toString().toRequestBody(json))
            .apply { bearer?.let { header("Authorization", "Bearer $it") } }
            .build()
        http.newCall(request).execute().use { res ->
            val text = res.body?.string().orEmpty()
            val obj = runCatching { JSONObject(text) }.getOrElse { JSONObject() }
            if (!res.isSuccessful) {
                throw ApiException(
                    obj.optString("error", "Request failed (${res.code})"),
                    res.code,
                    obj.optBoolean("unpaired", false)
                )
            }
            return obj
        }
    }

    /** POST to the paired server with the stored device token. */
    fun post(context: Context, path: String, body: JSONObject): JSONObject {
        val base = Prefs.serverUrl(context) ?: throw ApiException("Not paired")
        val token = Prefs.deviceToken(context) ?: throw ApiException("Not paired")
        return postAbsolute("$base$path", body, token)
    }
}
