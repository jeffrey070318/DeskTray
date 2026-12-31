package dev.justframe.desktray

import android.app.PendingIntent
import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProvider
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.view.View
import android.widget.RemoteViews
import java.util.concurrent.Executors

/* 桌面液态玻璃待办卡片 Provider */
class JustFrameWidgetProvider : AppWidgetProvider() {

    override fun onUpdate(context: Context, appWidgetManager: AppWidgetManager, appWidgetIds: IntArray) {
        updateWidgets(context, appWidgetManager, appWidgetIds)
        val pending = goAsync()
        executor.execute {
            try {
                SyncApi.fetchAndCacheState(context)
                updateAllWidgets(context)
            } finally {
                pending.finish()
            }
        }
    }

    override fun onReceive(context: Context, intent: Intent) {
        super.onReceive(context, intent)
        when (intent.action) {
            ACTION_REFRESH -> {
                val pending = goAsync()
                executor.execute {
                    try {
                        SyncApi.fetchAndCacheState(context)
                        updateAllWidgets(context)
                    } finally {
                        pending.finish()
                    }
                }
            }
            ACTION_TOGGLE_TODO -> {
                val todoId = intent.getStringExtra(EXTRA_TODO_ID) ?: return
                val pending = goAsync()
                executor.execute {
                    try {
                        SyncApi.completeTodo(context, todoId)
                        updateAllWidgets(context)
                    } finally {
                        pending.finish()
                    }
                }
            }
            ACTION_OPEN_APP -> {
                val open = Intent(context, MainActivity::class.java).apply {
                    flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP
                }
                context.startActivity(open)
            }
        }
    }

    companion object {
        const val ACTION_REFRESH = "dev.justframe.desktray.ACTION_REFRESH"
        const val ACTION_TOGGLE_TODO = "dev.justframe.desktray.ACTION_TOGGLE_TODO"
        const val ACTION_OPEN_APP = "dev.justframe.desktray.ACTION_OPEN_APP"
        const val EXTRA_TODO_ID = "todo_id"

        private val executor = Executors.newSingleThreadExecutor()

        fun updateAllWidgets(context: Context) {
            val mgr = AppWidgetManager.getInstance(context)
            val ids = mgr.getAppWidgetIds(ComponentName(context, JustFrameWidgetProvider::class.java))
            if (ids.isNotEmpty()) {
                updateWidgets(context, mgr, ids)
            }
        }

        fun refreshAsync(context: Context) {
            val appCtx = context.applicationContext
            executor.execute {
                SyncApi.fetchAndCacheState(appCtx)
                updateAllWidgets(appCtx)
            }
        }

        @Suppress("DEPRECATION")
        private fun updateWidgets(context: Context, mgr: AppWidgetManager, ids: IntArray) {
            val (_, openCount) = SyncApi.buildWidgetItems(context)
            val alphaPct = SyncPrefs.getWidgetAlpha(context)
            val alpha255 = ((alphaPct / 100f) * 255f).toInt().coerceIn(30, 245)
            val syncTime = SyncPrefs.getLastSyncText(context)

            val openIntent = Intent(context, MainActivity::class.java).apply {
                flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP
            }
            val openPending = PendingIntent.getActivity(
                context, 1, openIntent, PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
            )

            val refreshIntent = Intent(context, JustFrameWidgetProvider::class.java).apply {
                action = ACTION_REFRESH
            }
            val refreshPending = PendingIntent.getBroadcast(
                context, 2, refreshIntent, PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
            )

            val settingsIntent = Intent(context, SettingsActivity::class.java).apply {
                flags = Intent.FLAG_ACTIVITY_NEW_TASK
            }
            val settingsPending = PendingIntent.getActivity(
                context, 3, settingsIntent, PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
            )

            val templateIntent = Intent(context, JustFrameWidgetProvider::class.java)
            val templatePending = PendingIntent.getBroadcast(
                context, 4, templateIntent, PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_MUTABLE
            )

            for (id in ids) {
                val rv = RemoteViews(context.packageName, R.layout.widget_justframe)
                rv.setInt(R.id.widget_bg, "setImageAlpha", alpha255)
                rv.setTextViewText(R.id.widget_count, openCount.toString())
                rv.setTextViewText(R.id.widget_sync_time, if (syncTime.isNotEmpty()) syncTime else "")
                rv.setViewVisibility(R.id.widget_sync_time, if (syncTime.isNotEmpty()) View.VISIBLE else View.GONE)

                rv.setOnClickPendingIntent(R.id.widget_header_open, openPending)
                rv.setOnClickPendingIntent(R.id.widget_refresh_btn, refreshPending)
                rv.setOnClickPendingIntent(R.id.widget_settings_btn, settingsPending)

                val svcIntent = Intent(context, TodoWidgetService::class.java).apply {
                    putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, id)
                    data = Uri.parse(toUri(Intent.URI_INTENT_SCHEME))
                }
                rv.setRemoteAdapter(R.id.widget_list, svcIntent)
                rv.setEmptyView(R.id.widget_list, R.id.widget_empty)
                rv.setPendingIntentTemplate(R.id.widget_list, templatePending)

                mgr.updateAppWidget(id, rv)
                mgr.notifyAppWidgetViewDataChanged(id, R.id.widget_list)
            }
        }
    }
}
