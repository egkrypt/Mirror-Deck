package com.krypttechnologies.mirrordeck.tv.media

import android.app.Activity
import android.view.WindowManager

object KeepAwakeController {
    fun updateWindowFlag(activity: Activity?, hasActiveSession: Boolean, keepAwakeSetting: Boolean) {
        if (activity == null) return
        val shouldKeep = hasActiveSession && keepAwakeSetting
        activity.runOnUiThread {
            if (shouldKeep) {
                activity.window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
            } else {
                activity.window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
            }
        }
    }
}
