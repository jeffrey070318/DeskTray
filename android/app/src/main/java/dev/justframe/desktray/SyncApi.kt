package dev.justframe.desktray

import android.content.Context
import org.json.JSONArray
import org.json.JSONObject
import java.io.BufferedReader
import java.io.InputStreamReader
import java.io.OutputStreamWriter
import java.net.HttpURLConnection
import java.net.URL
import java.text.SimpleDateFormat
import java.time.Instant
import java.time.LocalDate
import java.time.temporal.ChronoUnit
import java.util.Date
import java.util.Locale
import java.util.TimeZone

data class TodoRowData(
    val id: String,
    val text: String,
    val done: Boolean,
    val pinned: Boolean,
    val dueDate: String?,
    val createdAt: String,
    val updatedAt: String,
    val deleted: Boolean,
    val badgeText: String?,
    val badgeKind: Int // 0 = normal, 1 = soon, 2 = overdue
)

sealed class WidgetItem {
    data class Section(val title: String) : WidgetItem()
    data class Todo(val data: TodoRowData) : WidgetItem()
}

/* 对接 Cloudflare Worker /api/state 与 /api/todo */
object SyncApi {
    private val isoFormat = SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss.SSS'Z'", Locale.US).apply {
        timeZone = TimeZone.getTimeZone("UTC")
    }
    private val timeOnlyFormat = SimpleDateFormat("HH:mm", Locale.getDefault())

    fun nowIsoUtc(): String = synchronized(isoFormat) { isoFormat.format(Date()) }

    fun fetchAndCacheState(context: Context): Pair<Boolean, String> {
        val token = SyncPrefs.getToken(context)
        if (token.isEmpty()) return Pair(false, "未配置口令")

        val endpoint = "${SyncPrefs.getApiUrl(context)}/api/state"
        var conn: HttpURLConnection? = null
        return try {
            conn = (URL(endpoint).openConnection() as HttpURLConnection).apply {
                requestMethod = "GET"
                connectTimeout = 10000
                readTimeout = 12000
                setRequestProperty("Authorization", "Bearer $token")
            }
            val code = conn.responseCode
            if (code == 401) return Pair(false, "口令无效")
            if (code !in 200..299) return Pair(false, "HTTP $code")

            val body = BufferedReader(InputStreamReader(conn.inputStream, Charsets.UTF_8)).use { it.readText() }
            val json = JSONObject(body)
            val todos = json.optJSONArray("Todos") ?: JSONArray()
            SyncPrefs.saveTodosCache(context, todos.toString(), timeOnlyFormat.format(Date()))
            Pair(true, "已同步")
        } catch (e: Exception) {
            Pair(false, e.message ?: "网络异常")
        } finally {
            conn?.disconnect()
        }
    }

    fun completeTodo(context: Context, todoId: String): Pair<Boolean, String> {
        val raw = SyncPrefs.getCachedTodosJson(context)
        val arr = try {
            JSONArray(raw)
        } catch (_: Exception) {
            return Pair(false, "缓存异常")
        }

        var updatedObj: JSONObject? = null
        for (i in 0 until arr.length()) {
            val obj = arr.optJSONObject(i) ?: continue
            if (obj.optString("Id") == todoId) {
                obj.put("Done", true)
                obj.put("UpdatedAt", nowIsoUtc())
                updatedObj = obj
                break
            }
        }
        if (updatedObj == null) return Pair(false, "未找到待办")

        SyncPrefs.saveTodosCache(context, arr.toString(), timeOnlyFormat.format(Date()))

        val token = SyncPrefs.getToken(context)
        if (token.isEmpty()) return Pair(false, "未配置口令")

        val endpoint = "${SyncPrefs.getApiUrl(context)}/api/todo"
        var conn: HttpURLConnection? = null
        return try {
            conn = (URL(endpoint).openConnection() as HttpURLConnection).apply {
                requestMethod = "POST"
                doOutput = true
                connectTimeout = 10000
                readTimeout = 12000
                setRequestProperty("Authorization", "Bearer $token")
                setRequestProperty("Content-Type", "application/json; charset=utf-8")
            }
            OutputStreamWriter(conn.outputStream, Charsets.UTF_8).use {
                it.write(updatedObj.toString())
            }
            val code = conn.responseCode
            if (code in 200..299) Pair(true, "已完成") else Pair(false, "HTTP $code")
        } catch (e: Exception) {
            Pair(false, e.message ?: "网络异常")
        } finally {
            conn?.disconnect()
        }
    }

    fun buildWidgetItems(context: Context): Pair<List<WidgetItem>, Int> {
        val arr = try {
            JSONArray(SyncPrefs.getCachedTodosJson(context))
        } catch (_: Exception) {
            return Pair(emptyList(), 0)
        }

        val today = LocalDate.now()
        val ddl = mutableListOf<Pair<LocalDate, TodoRowData>>()
        val anytime = mutableListOf<TodoRowData>()

        for (i in 0 until arr.length()) {
            val obj = arr.optJSONObject(i) ?: continue
            if (obj.optBoolean("Deleted", false) || obj.optBoolean("Done", false)) continue

            val id = obj.optString("Id")
            if (id.isEmpty()) continue
            val text = obj.optString("Text")
            val pinned = obj.optBoolean("Pinned", false)
            val createdAt = obj.optString("CreatedAt")
            val updatedAt = obj.optString("UpdatedAt", createdAt)
            val dueStr = if (obj.isNull("DueDate")) null else obj.optString("DueDate").takeIf { it.isNotEmpty() }

            val dueDate = parseLocalDate(dueStr)
            if (dueDate != null) {
                val diff = ChronoUnit.DAYS.between(today, dueDate).toInt()
                val prefix = "${dueDate.monthValue}.${dueDate.dayOfMonth}"
                val (badge, kind) = when {
                    diff > 1 -> "$prefix 剩${diff}天" to 0
                    diff == 1 -> "$prefix 剩1天" to 1
                    diff == 0 -> "$prefix 今天" to 1
                    else -> "$prefix 超期${-diff}天" to 2
                }
                ddl.add(dueDate to TodoRowData(id, text, false, pinned, dueStr, createdAt, updatedAt, false, badge, kind))
            } else {
                anytime.add(TodoRowData(id, text, false, pinned, null, createdAt, updatedAt, false, null, 0))
            }
        }

        ddl.sortWith(compareBy<Pair<LocalDate, TodoRowData>>(
            { if (it.second.pinned) 0 else 1 },
            { it.first },
            { -parseIsoMillis(it.second.createdAt) }
        ))

        anytime.sortWith(compareBy<TodoRowData>(
            { if (it.pinned) 0 else 1 },
            { -parseIsoMillis(it.createdAt) }
        ))

        val items = mutableListOf<WidgetItem>()
        if (ddl.isNotEmpty()) {
            items.add(WidgetItem.Section("DDL · ${ddl.size}"))
            ddl.forEach { items.add(WidgetItem.Todo(it.second)) }
        }
        if (anytime.isNotEmpty()) {
            items.add(WidgetItem.Section("RightNow · ${anytime.size}"))
            anytime.forEach { items.add(WidgetItem.Todo(it)) }
        }
        return Pair(items, ddl.size + anytime.size)
    }

    private fun parseLocalDate(raw: String?): LocalDate? {
        if (raw.isNullOrBlank()) return null
        return try {
            LocalDate.parse(raw)
        } catch (_: Exception) {
            null
        }
    }

    private fun parseIsoMillis(raw: String?): Long {
        if (raw.isNullOrBlank()) return 0L
        return try {
            Instant.parse(raw).toEpochMilli()
        } catch (_: Exception) {
            0L
        }
    }
}
