package dev.justframe.desktray

import android.content.Context
import android.content.Intent
import android.view.View
import android.widget.RemoteViews
import android.widget.RemoteViewsService
import androidx.core.content.ContextCompat

class TodoWidgetService : RemoteViewsService() {
    override fun onGetViewFactory(intent: Intent): RemoteViewsFactory =
        TodoRemoteViewsFactory(applicationContext)
}

private class TodoRemoteViewsFactory(private val context: Context) :
    RemoteViewsService.RemoteViewsFactory {

    private var items: List<WidgetItem> = emptyList()

    override fun onCreate() {
        items = SyncApi.buildWidgetItems(context).first
    }

    override fun onDataSetChanged() {
        items = SyncApi.buildWidgetItems(context).first
    }

    override fun onDestroy() {
        items = emptyList()
    }

    override fun getCount(): Int = items.size

    override fun getViewAt(position: Int): RemoteViews? {
        if (position !in items.indices) return null
        return when (val entry = items[position]) {
            is WidgetItem.Section -> {
                RemoteViews(context.packageName, R.layout.widget_section_row).apply {
                    setTextViewText(R.id.section_title, entry.title)
                }
            }
            is WidgetItem.Todo -> {
                val todo = entry.data
                RemoteViews(context.packageName, R.layout.widget_todo_row).apply {
                    setTextViewText(R.id.todo_text, todo.text)
                    if (!todo.badgeText.isNullOrEmpty()) {
                        setViewVisibility(R.id.todo_badge, View.VISIBLE)
                        setTextViewText(R.id.todo_badge, todo.badgeText)
                        val (bgRes, colorRes) = when (todo.badgeKind) {
                            1 -> R.drawable.badge_soon_bg to R.color.jf_due_soon
                            2 -> R.drawable.badge_overdue_bg to R.color.jf_due_over
                            else -> R.drawable.badge_normal_bg to R.color.jf_ink_secondary
                        }
                        setInt(R.id.todo_badge, "setBackgroundResource", bgRes)
                        setTextColor(R.id.todo_badge, ContextCompat.getColor(context, colorRes))
                    } else {
                        setViewVisibility(R.id.todo_badge, View.GONE)
                    }

                    val checkFill = Intent().apply {
                        action = JustFrameWidgetProvider.ACTION_TOGGLE_TODO
                        putExtra(JustFrameWidgetProvider.EXTRA_TODO_ID, todo.id)
                    }
                    setOnClickFillInIntent(R.id.todo_check_hit, checkFill)

                    val openFill = Intent().apply {
                        action = JustFrameWidgetProvider.ACTION_OPEN_APP
                    }
                    setOnClickFillInIntent(R.id.todo_text, openFill)
                }
            }
        }
    }

    override fun getLoadingView(): RemoteViews? = null
    override fun getViewTypeCount(): Int = 2
    override fun getItemId(position: Int): Long = position.toLong()
    override fun hasStableIds(): Boolean = false
}
