package com.krypttechnologies.mirrordeck.tv.core

import java.nio.charset.StandardCharsets
import kotlin.math.abs
import kotlin.math.max

/**
 * Pure ISO/IEC 18004 QR Code encoder (Version 4, ECC Level M, byte mode, 33x33 modules).
 * Supports up to 62 UTF-8 bytes without external dependencies.
 */
object QrCodeGenerator {
    const val MATRIX_SIZE = 33
    const val MAX_UTF8_BYTES = 62

    private const val TOTAL_CODEWORDS = 100
    private const val DATA_CODEWORDS = 64
    private const val BLOCK_COUNT = 2
    private const val BLOCK_DATA_CODEWORDS = 32
    private const val BLOCK_EC_CODEWORDS = 18
    private const val REMAINDER_BITS = 7

    private val gfExp = IntArray(512)
    private val gfLog = IntArray(256)
    private val rsGenerator18: IntArray

    init {
        var x = 1
        for (i in 0 until 255) {
            gfExp[i] = x
            gfLog[x] = i
            x = x shl 1
            if ((x and 0x100) != 0) x = x xor 0x11D
        }
        for (i in 255 until 512) {
            gfExp[i] = gfExp[i - 255]
        }
        rsGenerator18 = buildRsGenerator(BLOCK_EC_CODEWORDS)
    }

    data class QrMatrix(
        val size: Int,
        val modules: BooleanArray
    ) {
        operator fun get(row: Int, col: Int): Boolean {
            require(row in 0 until size && col in 0 until size) {
                "QR coordinate ($row, $col) out of bounds for size $size"
            }
            return modules[row * size + col]
        }

        override fun equals(other: Any?): Boolean {
            if (this === other) return true
            if (other !is QrMatrix) return false
            return size == other.size && modules.contentEquals(other.modules)
        }

        override fun hashCode(): Int = size * 31 + modules.contentHashCode()
    }

    fun encode(text: String): QrMatrix {
        val payload = text.toByteArray(StandardCharsets.UTF_8)
        require(payload.size <= MAX_UTF8_BYTES) {
            "QR payload exceeds $MAX_UTF8_BYTES UTF-8 bytes (${payload.size})."
        }

        val data = buildDataCodewords(payload)
        val allCodewords = interleaveWithEcc(data)

        val baseModules = BooleanArray(MATRIX_SIZE * MATRIX_SIZE)
        val isFunction = BooleanArray(MATRIX_SIZE * MATRIX_SIZE)
        placeFunctionPatterns(baseModules, isFunction)
        placeCodewords(baseModules, isFunction, allCodewords)

        var bestPenalty = Int.MAX_VALUE
        var bestResult: BooleanArray? = null
        for (mask in 0 until 8) {
            val candidate = applyMaskAndFormat(baseModules, isFunction, mask)
            val penalty = computePenalty(candidate)
            if (penalty < bestPenalty) {
                bestPenalty = penalty
                bestResult = candidate
            }
        }
        return QrMatrix(MATRIX_SIZE, bestResult!!)
    }

    fun computeFormatBits(mask: Int): Int {
        // ECC level M = 00 -> 5-bit data = (0 << 3) | (mask & 7)
        val data = mask and 7
        var rem = data shl 10
        for (i in 4 downTo 0) {
            if (((rem ushr (i + 10)) and 1) != 0) {
                rem = rem xor (0x537 shl i)
            }
        }
        return ((data shl 10) or rem) xor 0x5412
    }

    private fun idx(r: Int, c: Int): Int = r * MATRIX_SIZE + c

    private fun buildDataCodewords(payload: ByteArray): ByteArray {
        val bits = ArrayList<Boolean>(DATA_CODEWORDS * 8)
        fun appendBits(value: Int, count: Int) {
            for (i in count - 1 downTo 0) {
                bits.add(((value ushr i) and 1) != 0)
            }
        }

        appendBits(0b0100, 4) // Byte mode indicator
        appendBits(payload.size, 8) // 8-bit char count for Version 1-9 byte mode
        for (b in payload) appendBits(b.toInt() and 0xFF, 8)

        val maxDataBits = DATA_CODEWORDS * 8
        val term = minOf(4, maxDataBits - bits.size)
        appendBits(0, term)
        while (bits.size % 8 != 0) bits.add(false)

        val result = ByteArray(DATA_CODEWORDS)
        val byteCount = bits.size / 8
        for (i in 0 until byteCount) {
            var v = 0
            for (b in 0 until 8) {
                if (bits[i * 8 + b]) v = v or (1 shl (7 - b))
            }
            result[i] = v.toByte()
        }
        for (i in byteCount until DATA_CODEWORDS) {
            result[i] = if ((i - byteCount) % 2 == 0) 0xEC.toByte() else 0x11.toByte()
        }
        return result
    }

    private fun interleaveWithEcc(data: ByteArray): ByteArray {
        val blocks = Array(BLOCK_COUNT) { ByteArray(BLOCK_DATA_CODEWORDS) }
        val eccs = Array(BLOCK_COUNT) { ByteArray(BLOCK_EC_CODEWORDS) }
        for (b in 0 until BLOCK_COUNT) {
            System.arraycopy(data, b * BLOCK_DATA_CODEWORDS, blocks[b], 0, BLOCK_DATA_CODEWORDS)
            eccs[b] = computeReedSolomonEcc(blocks[b])
        }

        val result = ByteArray(TOTAL_CODEWORDS)
        var pos = 0
        for (i in 0 until BLOCK_DATA_CODEWORDS) {
            for (b in 0 until BLOCK_COUNT) {
                result[pos++] = blocks[b][i]
            }
        }
        for (i in 0 until BLOCK_EC_CODEWORDS) {
            for (b in 0 until BLOCK_COUNT) {
                result[pos++] = eccs[b][i]
            }
        }
        return result
    }

    private fun gfMul(a: Int, b: Int): Int =
        if (a == 0 || b == 0) 0 else gfExp[gfLog[a and 0xFF] + gfLog[b and 0xFF]]

    private fun buildRsGenerator(degree: Int): IntArray {
        val g = IntArray(degree)
        g[degree - 1] = 1
        var root = 1
        for (i in 0 until degree) {
            for (j in 0 until degree) {
                g[j] = gfMulStatic(g[j], root)
                if (j + 1 < degree) g[j] = g[j] xor g[j + 1]
            }
            root = ((root shl 1) xor (if ((root and 0x80) != 0) 0x1D else 0)) and 0xFF
        }
        return g
    }

    private fun gfMulStatic(xIn: Int, yIn: Int): Int {
        var x = xIn and 0xFF
        var y = yIn and 0xFF
        var r = 0
        repeat(8) {
            if ((y and 1) != 0) r = r xor x
            val hi = (x and 0x80) != 0
            x = (x shl 1) and 0xFF
            if (hi) x = x xor 0x1D
            y = y ushr 1
        }
        return r
    }

    private fun computeReedSolomonEcc(data: ByteArray): ByteArray {
        val rem = IntArray(BLOCK_EC_CODEWORDS)
        for (raw in data) {
            val factor = (raw.toInt() and 0xFF) xor rem[0]
            System.arraycopy(rem, 1, rem, 0, BLOCK_EC_CODEWORDS - 1)
            rem[BLOCK_EC_CODEWORDS - 1] = 0
            for (j in 0 until BLOCK_EC_CODEWORDS) {
                rem[j] = rem[j] xor gfMul(rsGenerator18[j], factor)
            }
        }
        return ByteArray(BLOCK_EC_CODEWORDS) { rem[it].toByte() }
    }

    private fun placeFunctionPatterns(modules: BooleanArray, isFunction: BooleanArray) {
        fun setFunc(r: Int, c: Int, dark: Boolean) {
            val pos = idx(r, c)
            modules[pos] = dark
            isFunction[pos] = true
        }

        fun drawFinder(top: Int, left: Int) {
            for (dr in -1..7) {
                for (dc in -1..7) {
                    val r = top + dr
                    val c = left + dc
                    if (r !in 0 until MATRIX_SIZE || c !in 0 until MATRIX_SIZE) continue
                    val dist = max(abs(dr - 3), abs(dc - 3))
                    val dark = dist != 2 && dist != 4
                    setFunc(r, c, dark)
                }
            }
        }

        drawFinder(0, 0)
        drawFinder(0, MATRIX_SIZE - 7)
        drawFinder(MATRIX_SIZE - 7, 0)

        // Single alignment pattern for Version 4 at (26, 26)
        for (dr in -2..2) {
            for (dc in -2..2) {
                setFunc(26 + dr, 26 + dc, max(abs(dr), abs(dc)) != 1)
            }
        }

        // Timing strips
        for (i in 8 until MATRIX_SIZE - 8) {
            val dark = i % 2 == 0
            setFunc(6, i, dark)
            setFunc(i, 6, dark)
        }

        // Fixed dark module and reserved format areas
        setFunc(25, 8, true)
        for (i in 0..8) {
            if (i != 6) {
                isFunction[idx(8, i)] = true
                isFunction[idx(i, 8)] = true
            }
        }
        for (i in MATRIX_SIZE - 8 until MATRIX_SIZE) isFunction[idx(8, i)] = true
        for (i in MATRIX_SIZE - 7 until MATRIX_SIZE) isFunction[idx(i, 8)] = true
    }

    private fun placeCodewords(modules: BooleanArray, isFunction: BooleanArray, allCodewords: ByteArray) {
        val totalBits = allCodewords.size * 8 + REMAINDER_BITS
        var bitIdx = 0
        var dir = -1
        var right = MATRIX_SIZE - 1
        while (right >= 1) {
            if (right == 6) right = 5
            for (step in 0 until MATRIX_SIZE) {
                val r = if (dir < 0) MATRIX_SIZE - 1 - step else step
                for (colOffset in 0 until 2) {
                    val c = right - colOffset
                    val pos = idx(r, c)
                    if (isFunction[pos]) continue
                    var bit = false
                    if (bitIdx < allCodewords.size * 8) {
                        val b = allCodewords[bitIdx ushr 3].toInt() and 0xFF
                        bit = ((b ushr (7 - (bitIdx and 7))) and 1) != 0
                    }
                    modules[pos] = bit
                    bitIdx++
                }
            }
            dir = -dir
            right -= 2
        }
        check(bitIdx == totalBits) {
            "QR bit placement mismatch: placed $bitIdx, expected $totalBits."
        }
    }

    private fun applyMaskAndFormat(baseModules: BooleanArray, isFunction: BooleanArray, mask: Int): BooleanArray {
        val result = BooleanArray(MATRIX_SIZE * MATRIX_SIZE)
        for (r in 0 until MATRIX_SIZE) {
            for (c in 0 until MATRIX_SIZE) {
                val pos = idx(r, c)
                var v = baseModules[pos]
                if (!isFunction[pos] && isMasked(mask, r, c)) {
                    v = !v
                }
                result[pos] = v
            }
        }

        val fmt = computeFormatBits(mask)
        for (i in 0 until 15) {
            val dark = ((fmt ushr i) and 1) != 0
            // Copy 1: top-left
            when {
                i < 6 -> result[idx(i, 8)] = dark
                i < 8 -> result[idx(i + 1, 8)] = dark
                i == 8 -> result[idx(8, 7)] = dark
                else -> result[idx(8, 14 - i)] = dark
            }
            // Copy 2: top-right & bottom-left
            if (i < 8) {
                result[idx(8, MATRIX_SIZE - 1 - i)] = dark
            } else {
                result[idx(MATRIX_SIZE - 15 + i, 8)] = dark
            }
        }
        return result
    }

    private fun isMasked(mask: Int, r: Int, c: Int): Boolean = when (mask) {
        0 -> (r + c) % 2 == 0
        1 -> r % 2 == 0
        2 -> c % 3 == 0
        3 -> (r + c) % 3 == 0
        4 -> ((r / 2) + (c / 3)) % 2 == 0
        5 -> ((r * c) % 2) + ((r * c) % 3) == 0
        6 -> (((r * c) % 2) + ((r * c) % 3)) % 2 == 0
        else -> (((r + c) % 2) + ((r * c) % 3)) % 2 == 0
    }

    private fun computePenalty(m: BooleanArray): Int {
        var penalty = 0
        for (i in 0 until MATRIX_SIZE) {
            var runRow = 1
            var runCol = 1
            for (j in 1 until MATRIX_SIZE) {
                if (m[idx(i, j)] == m[idx(i, j - 1)]) {
                    runRow++
                } else {
                    if (runRow >= 5) penalty += 3 + (runRow - 5)
                    runRow = 1
                }
                if (m[idx(j, i)] == m[idx(j - 1, i)]) {
                    runCol++
                } else {
                    if (runCol >= 5) penalty += 3 + (runCol - 5)
                    runCol = 1
                }
            }
            if (runRow >= 5) penalty += 3 + (runRow - 5)
            if (runCol >= 5) penalty += 3 + (runCol - 5)
        }

        for (r in 0 until MATRIX_SIZE - 1) {
            for (c in 0 until MATRIX_SIZE - 1) {
                val tl = m[idx(r, c)]
                if (tl == m[idx(r, c + 1)] && tl == m[idx(r + 1, c)] && tl == m[idx(r + 1, c + 1)]) {
                    penalty += 3
                }
            }
        }

        var darkCount = 0
        for (b in m) if (b) darkCount++
        val pct = (darkCount * 100) / (MATRIX_SIZE * MATRIX_SIZE)
        val diff = abs(pct - 50) / 5
        penalty += diff * 10
        return penalty
    }
}
