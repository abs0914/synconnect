package com.phonelink.dialer.ui

import android.content.Intent
import android.os.Bundle
import androidx.appcompat.app.AppCompatActivity
import com.phonelink.dialer.data.Prefs
import com.phonelink.dialer.databinding.ActivityWelcomeBinding

class WelcomeActivity : AppCompatActivity() {

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        if (Prefs.isPaired(this)) {
            startActivity(Intent(this, MainActivity::class.java))
            finish()
            return
        }
        val binding = ActivityWelcomeBinding.inflate(layoutInflater)
        setContentView(binding.root)
        binding.btnScan.setOnClickListener {
            startActivity(Intent(this, PermissionsActivity::class.java))
        }
    }

    override fun onResume() {
        super.onResume()
        if (Prefs.isPaired(this)) {
            startActivity(Intent(this, MainActivity::class.java))
            finish()
        }
    }
}
