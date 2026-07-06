package com.phonelink.dialer.ui

import android.content.Intent
import android.os.Bundle
import android.text.format.DateUtils
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import com.phonelink.dialer.data.Prefs
import com.phonelink.dialer.databinding.ActivityMainBinding
import com.phonelink.dialer.service.ConnectionService
import com.phonelink.dialer.telephony.DeviceInfo

/** "Device Connected" screen: paired account, connection status, sync + unpair actions. */
class MainActivity : AppCompatActivity() {

    private lateinit var binding: ActivityMainBinding

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        binding = ActivityMainBinding.inflate(layoutInflater)
        setContentView(binding.root)

        binding.btnSync.setOnClickListener {
            ConnectionService.syncNow(this)
            binding.txtLastSync.text = "Sync requested…"
        }
        binding.btnActivity.setOnClickListener {
            startActivity(Intent(this, ActivityLogActivity::class.java))
        }
        binding.btnUnpair.setOnClickListener { confirmUnpair() }
    }

    override fun onResume() {
        super.onResume()
        if (!Prefs.isPaired(this)) {
            startActivity(Intent(this, WelcomeActivity::class.java))
            finish()
            return
        }
        render()
    }

    private fun render() {
        binding.txtAccount.text = "${Prefs.accountName(this)}\n${Prefs.accountEmail(this)}"
        binding.txtDevice.text = DeviceInfo.deviceName()
        binding.txtServer.text = Prefs.serverUrl(this)
        binding.txtStatus.text = "Paired — background service active"
        val last = Prefs.lastSyncAt(this)
        binding.txtLastSync.text = if (last == 0L) "Not synced yet"
        else "Last sync: " + DateUtils.getRelativeTimeSpanString(last)
    }

    private fun confirmUnpair() {
        AlertDialog.Builder(this)
            .setTitle("Unpair device")
            .setMessage("This phone will stop receiving call and SMS commands from the dashboard.")
            .setPositiveButton("Unpair") { _, _ ->
                ConnectionService.stop(this)
                Prefs.clearPairing(this)
                startActivity(Intent(this, WelcomeActivity::class.java))
                finish()
            }
            .setNegativeButton("Cancel", null)
            .show()
    }
}
