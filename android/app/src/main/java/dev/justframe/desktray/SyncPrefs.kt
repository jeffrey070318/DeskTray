package dev.justframe.desktray

import android.content.Context

/* 本地偏好与缓存（保存接口地址、口令、卡片透明度与待办快照） */
object SyncPrefs {
    private const val PREF_NAME = "justframe_prefs"
    private const val KEY_API_URL = "api_url"
    private const val KEY_TOKEN = "token"
    private const val KEY_ALPHA = "widget_alpha"
    private const val KEY_TODOS = "cached_todos_json"
    private const val KEY_LAST_SYNC = "last_sync_text"

    const val DEFAULT_API_URL = "https://api.justframe.dev"
    const val WEB_URL = "https://tray.justframe.dev"
    const val DEFAULT_ALPHA = 78

    private fun prefs(context: Context) =
        context.applicationContext.getSharedPreferences(PREF_NAME, Context.MODE_PRIVATE)

    fun getApiUrl(context: Context): String =
        prefs(context).getString(KEY_API_URL, DEFAULT_API_URL)
            ?.trim()?.trimEnd('/')
            ?.takeIf { it.isNotEmpty() }
            ?: DEFAULT_API_URL

    fun getToken(context: Context): String =
        prefs(context).getString(KEY_TOKEN, "")?.trim().orEmpty()

    fun getWidgetAlpha(context: Context): Int =
        prefs(context).getInt(KEY_ALPHA, DEFAULT_ALPHA).coerceIn(15, 95)

    fun getCachedTodosJson(context: Context): String =
        prefs(context).getString(KEY_TODOS, "[]").orEmpty()

    fun getLastSyncText(context: Context): String =
        prefs(context).getString(KEY_LAST_SYNC, "").orEmpty()

    fun saveSettings(context: Context, apiUrl: String, token: String, alpha: Int) {
        val cleanUrl = apiUrl.trim().trimEnd('/').ifEmpty { DEFAULT_API_URL }
        prefs(context).edit()
            .putString(KEY_API_URL, cleanUrl)
            .putString(KEY_TOKEN, token.trim())
            .putInt(KEY_ALPHA, alpha.coerceIn(15, 95))
            .apply()
    }

    fun saveTodosCache(context: Context, todosJson: String, lastSync: String) {
        prefs(context).edit()
            .putString(KEY_TODOS, todosJson)
            .putString(KEY_LAST_SYNC, lastSync)
            .apply()
    }
}
