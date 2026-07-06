package com.phonelink.dialer.ui

import android.os.Bundle
import android.text.format.DateUtils
import android.widget.ArrayAdapter
import androidx.appcompat.app.AppCompatActivity
import com.phonelink.dialer.data.Prefs
import com.phonelink.dialer.databinding.ActivityLogBinding

/** Recent commands and sync events recorded on the phone. */
class ActivityLogActivity : AppCompatActivity() {

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val binding = ActivityLogBinding.inflate(layoutInflater)
        setContentView(binding.root)

        val log = Prefs.activityLog(this)
        val lines = ArrayList<String>(log.length())
        for (i in 0 until log.length()) {
            val entry = log.getJSONObject(i)
            val ago = DateUtils.getRelativeTimeSpanString(entry.getLong("at"))
            lines.add("[${entry.getString("kind")}] ${entry.getString("detail")}\n$ago")
        }
        if (lines.isEmpty()) lines.add("No activity yet.")
        binding.listActivity.adapter =
            ArrayAdapter(this, android.R.layout.simple_list_item_1, lines)
    }
}
