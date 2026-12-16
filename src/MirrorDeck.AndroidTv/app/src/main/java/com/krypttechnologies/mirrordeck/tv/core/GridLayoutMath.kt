package com.krypttechnologies.mirrordeck.tv.core

import kotlin.math.ceil
import kotlin.math.max
import kotlin.math.round
import kotlin.math.sqrt

data class TileRect(
    val x: Double,
    val y: Double,
    val width: Double,
    val height: Double,
    val isFocus: Boolean = false
)

object GridLayoutMath {
    fun computeTiles(
        preset: String?,
        count: Int,
        areaX: Double,
        areaY: Double,
        areaWidth: Double,
        areaHeight: Double,
        gap: Double = 8.0
    ): List<TileRect> {
        if (count <= 0 || areaWidth <= 0.0 || areaHeight <= 0.0) return emptyList()
        val safeGap = max(0.0, gap)
        val key = preset?.trim()?.takeIf { it.isNotEmpty() } ?: "auto"

        if (count == 1) {
            return listOf(
                TileRect(
                    x = areaX,
                    y = areaY,
                    width = max(1.0, areaWidth),
                    height = max(1.0, areaHeight),
                    isFocus = key == "focusStrip"
                )
            )
        }
        if (key == "focusStrip") {
            return computeFocusStrip(count, areaX, areaY, areaWidth, areaHeight, safeGap)
        }

        val cols: Int
        val rows: Int
        when (key) {
            "1x2" -> {
                cols = 2
                rows = ceil(count / 2.0).toInt()
            }

            "2x2" -> {
                cols = if (count <= 4) 2 else ceil(sqrt(count.toDouble())).toInt()
                rows = ceil(count / cols.toDouble()).toInt()
            }

            else -> {
                if (count == 2) {
                    cols = 2
                    rows = 1
                } else if (count <= 4) {
                    cols = 2
                    rows = 2
                } else {
                    cols = ceil(sqrt(count.toDouble())).toInt()
                    rows = ceil(count / cols.toDouble()).toInt()
                }
            }
        }

        val usableW = max(cols.toDouble(), areaWidth - safeGap * (cols - 1))
        val usableH = max(rows.toDouble(), areaHeight - safeGap * (rows - 1))
        val cellW = max(1.0, usableW / cols)
        val cellH = max(1.0, usableH / rows)

        return List(count) { i ->
            val r = i / cols
            val c = i % cols
            TileRect(
                x = areaX + c * (cellW + safeGap),
                y = areaY + r * (cellH + safeGap),
                width = cellW,
                height = cellH
            )
        }
    }

    private fun computeFocusStrip(
        count: Int,
        areaX: Double,
        areaY: Double,
        areaWidth: Double,
        areaHeight: Double,
        gap: Double
    ): List<TileRect> {
        val usableW = max(2.0, areaWidth - gap)
        val focusW = max(1.0, round(usableW * 0.68))
        val stripW = max(1.0, usableW - focusW)
        val stripCount = count - 1
        val stripUsableH = max(stripCount.toDouble(), areaHeight - gap * (stripCount - 1))
        val stripH = max(1.0, stripUsableH / stripCount)

        val result = ArrayList<TileRect>(count)
        result.add(TileRect(areaX, areaY, focusW, max(1.0, areaHeight), isFocus = true))
        val stripX = areaX + focusW + gap
        for (i in 0 until stripCount) {
            result.add(TileRect(stripX, areaY + i * (stripH + gap), stripW, stripH, isFocus = false))
        }
        return result
    }
}
