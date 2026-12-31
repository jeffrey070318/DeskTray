package dev.justframe.desktray

import android.app.Activity
import android.appwidget.AppWidgetManager
import android.content.Intent
import android.os.Bundle
import android.view.View
import android.widget.Button
import android.widget.EditText
import android.widget.SeekBar
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AppCompatActivity
import java.util.concurrent.Executors

/* 小组件与同步配置页 */
class SettingsActivity : AppCompatActivity() {

    private var appWidgetId = AppWidgetManager.INVALID_APPWIDGET_ID
    private val executor = Executors.newSingleThreadExecutor()

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_settings)

        appWidgetId = intent?.extras?.getInt(
            AppWidgetManager.EXTRA_APPWIDGET_ID,
            AppWidgetManager.INVALID_APPWIDGET_ID
        ) ?: AppWidgetManager.INVALID_APPWIDGET_ID

        if (appWidgetId != AppWidgetManager.INVALID_APPWIDGET_ID) {
            setResult(Activity.RESULT_CANCELED)
        }

        val editUrl = findViewById<EditText>(R.id.edit_api_url)
        val editToken = findViewById<EditText>(R.id.edit_token)
        val seekAlpha = findViewById<SeekBar>(R.id.seek_alpha)
        val textAlpha = findViewById<TextView>(R.id.text_alpha_val)
        val textStatus = findViewById<TextView>(R.id.text_status)
        val btnSave = findViewById<Button>(R.id.btn_save)
        val btnOpenApp = findViewById<Button>(R.id.btn_open_app)

        editUrl.setText(SyncPrefs.getApiUrl(this))
        editToken.setText(SyncPrefs.getToken(this))
        val initAlpha = SyncPrefs.getWidgetAlpha(this)
        seekAlpha.progress = (initAlpha - 15).coerceIn(0, 80)
        textAlpha.text = "${initAlpha}%"

        seekAlpha.setOnSeekBarChangeListener(object : SeekBar.OnSeekBarChangeListener {
            override fun onProgressChanged(seekBar: SeekBar?, progress: Int, fromUser: Boolean) {
                textAlpha.text = "${progress + 15}%"
            }

            override fun onStartTrackingTouch(seekBar: SeekBar?) {}
            override fun onStopTrackingTouch(seekBar: SeekBar?) {}
        })

        btnSave.setOnClickListener {
            val url = editUrl.text.toString().trim()
            val token = editToken.text.toString().trim()
            val alpha = seekAlpha.progress + 15
            if (token.isEmpty()) {
                textStatus.text = "请输入 SYNC_TOKEN 访问口令"
                textStatus.visibility = View.VISIBLE
                return@setOnClickListener
            }

            SyncPrefs.saveSettings(this, url, token, alpha)
            textStatus.visibility = View.GONE
            btnSave.isEnabled = false
            btnSave.text = "正在同步..."

            executor.execute {
                val (ok, msg) = SyncApi.fetchAndCacheState(applicationContext)
                JustFrameWidgetProvider.updateAllWidgets(applicationContext)
                runOnUiThread {
                    btnSave.isEnabled = true
                    btnSave.text = "保存并刷新桌面卡片"
                    if (!ok) {
                        textStatus.text = "同步提示: $msg（配置已保存）"
                        textStatus.visibility = View.VISIBLE
                        return@runOnUiThread
                    }
                    Toast.makeText(this, "同步成功，桌面卡片已更新", Toast.LENGTH_SHORT).show()
                    if (appWidgetId != AppWidgetManager.INVALID_APPWIDGET_ID) {
                        val result = Intent().putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, appWidgetId)
                        setResult(Activity.RESULT_OK, result)
                    }
                    finish()
                }
            }
        }

        btnOpenApp.setOnClickListener {
            startActivity(Intent(this, MainActivity::class.java))
            finish()
        }
    }

    override fun onDestroy() {
        super.onDestroy()
        executor.shutdown()
    }
}
