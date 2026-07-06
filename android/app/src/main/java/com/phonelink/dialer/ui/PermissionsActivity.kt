package com.phonelink.dialer.ui

import android.Manifest
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import android.os.Bundle
import android.widget.Toast
import androidx.activity.result.contract.ActivityResultContracts
import androidx.appcompat.app.AppCompatActivity
import androidx.core.content.ContextCompat
import androidx.lifecycle.lifecycleScope
import com.journeyapps.barcodescanner.ScanContract
import com.journeyapps.barcodescanner.ScanOptions
import com.phonelink.dialer.data.Prefs
import com.phonelink.dialer.databinding.ActivityPermissionsBinding
import com.phonelink.dialer.net.ApiClient
import com.phonelink.dialer.net.ApiException
import com.phonelink.dialer.service.ConnectionService
import com.phonelink.dialer.telephony.DeviceInfo
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.json.JSONObject

/**
 * Explains WHY each permission is needed (the app can place calls and send SMS on
 * behalf of the paired dashboard), requests them, then opens the QR scanner and pairs.
 */
class PermissionsActivity : AppCompatActivity() {

    private lateinit var binding: ActivityPermissionsBinding

    private val permissions = buildList {
        add(Manifest.permission.CAMERA)
        add(Manifest.permission.CALL_PHONE)
        add(Manifest.permission.READ_PHONE_STATE)
        add(Manifest.permission.READ_PHONE_NUMBERS)
        add(Manifest.permission.SEND_SMS)
        add(Manifest.permission.READ_SMS)
        add(Manifest.permission.READ_CALL_LOG)
        add(Manifest.permission.READ_CONTACTS)
        if (Build.VERSION.SDK_INT >= 33) add(Manifest.permission.POST_NOTIFICATIONS)
    }.toTypedArray()

    private val requestPermissions =
        registerForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { results ->
            val cameraGranted = results[Manifest.permission.CAMERA] == true ||
                ContextCompat.checkSelfPermission(this, Manifest.permission.CAMERA) ==
                PackageManager.PERMISSION_GRANTED
            if (!cameraGranted) {
                Toast.makeText(this, "Camera permission is required to scan the QR code.",
                    Toast.LENGTH_LONG).show()
                return@registerForActivityResult
            }
            val denied = results.filterValues { !it }.keys
            if (denied.isNotEmpty()) {
                Toast.makeText(this,
                    "Some permissions were denied — related features will be limited.",
                    Toast.LENGTH_LONG).show()
            }
            launchScanner()
        }

    private val scanLauncher = registerForActivityResult(ScanContract()) { result ->
        val contents = result.contents
        if (contents.isNullOrBlank()) return@registerForActivityResult
        pairWithToken(contents)
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        binding = ActivityPermissionsBinding.inflate(layoutInflater)
        setContentView(binding.root)
        binding.btnContinue.setOnClickListener { requestPermissions.launch(permissions) }
    }

    private fun launchScanner() {
        scanLauncher.launch(ScanOptions().apply {
            setDesiredBarcodeFormats(ScanOptions.QR_CODE)
            setPrompt("Scan the QR code shown on the SyncConnect web dashboard")
            setBeepEnabled(false)
            setOrientationLocked(true)
        })
    }

    private fun pairWithToken(qrContents: String) {
        binding.btnContinue.isEnabled = false
        binding.txtStatus.text = "Pairing…"
        lifecycleScope.launch {
            try {
                val qr = JSONObject(qrContents)
                val serverUrl = qr.getString("serverUrl").trimEnd('/')
                val token = qr.getString("token")

                val response = withContext(Dispatchers.IO) {
                    ApiClient.postAbsolute("$serverUrl/api/pairing/verify-token", JSONObject()
                        .put("token", token)
                        .put("deviceName", DeviceInfo.deviceName())
                        .put("deviceUniqueId", DeviceInfo.uniqueId(this@PermissionsActivity))
                        .put("phoneNumber",
                            DeviceInfo.phoneNumber(this@PermissionsActivity) ?: JSONObject.NULL))
                }

                Prefs.savePairing(
                    this@PermissionsActivity,
                    serverUrl,
                    response.getString("deviceToken"),
                    response.getString("deviceId"),
                    response.getString("accountEmail"),
                    response.getString("accountName"),
                )
                Prefs.logActivity(this@PermissionsActivity, "paired",
                    "Paired with ${response.getString("accountEmail")}")
                ConnectionService.startIfPaired(this@PermissionsActivity)

                startActivity(Intent(this@PermissionsActivity, MainActivity::class.java))
                finish()
            } catch (e: ApiException) {
                binding.txtStatus.text = "Pairing failed: ${e.message}"
                binding.btnContinue.isEnabled = true
            } catch (e: Exception) {
                binding.txtStatus.text =
                    "Pairing failed: ${e.message ?: "invalid QR code"}"
                binding.btnContinue.isEnabled = true
            }
        }
    }
}
