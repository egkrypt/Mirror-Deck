package com.krypttechnologies.mirrordeck.tv.updates

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import java.net.HttpURLConnection
import java.net.URL
import java.nio.charset.StandardCharsets

data class SemVer(
    val major: Int,
    val minor: Int,
    val patch: Int,
    val preRelease: List<String> = emptyList()
) : Comparable<SemVer> {

    override fun compareTo(other: SemVer): Int {
        if (major != other.major) return major.compareTo(other.major)
        if (minor != other.minor) return minor.compareTo(other.minor)
        if (patch != other.patch) return patch.compareTo(other.patch)

        if (preRelease.isEmpty() && other.preRelease.isEmpty()) return 0
        if (preRelease.isEmpty()) return 1  // stable > pre-release
        if (other.preRelease.isEmpty()) return -1

        val maxLen = maxOf(preRelease.size, other.preRelease.size)
        for (i in 0 until maxLen) {
            if (i >= preRelease.size) return -1
            if (i >= other.preRelease.size) return 1
            val a = preRelease[i]
            val b = other.preRelease[i]
            val ai = a.toIntOrNull()
            val bi = b.toIntOrNull()
            val cmp = when {
                ai != null && bi != null -> ai.compareTo(bi)
                ai != null -> -1
                bi != null -> 1
                else -> a.compareTo(b)
            }
            if (cmp != 0) return cmp
        }
        return 0
    }

    companion object {
        private val SEMVER_REGEX = Regex("""^v?(\d+)\.(\d+)\.(\d+)(?:-([0-9A-Za-z.-]+))?(?:\+[0-9A-Za-z.-]+)?$""")

        fun parse(raw: String?): SemVer? {
            if (raw.isNullOrBlank()) return null
            val m = SEMVER_REGEX.matchEntire(raw.trim()) ?: return null
            val maj = m.groupValues[1].toIntOrNull() ?: return null
            val min = m.groupValues[2].toIntOrNull() ?: return null
            val pat = m.groupValues[3].toIntOrNull() ?: return null
            val pre = m.groupValues[4].takeIf { it.isNotEmpty() }?.split('.') ?: emptyList()
            return SemVer(maj, min, pat, pre)
        }
    }
}

sealed class UpdateCheckResult {
    data object Disabled : UpdateCheckResult()
    data class UpToDate(val currentVersion: String) : UpdateCheckResult()
    data class UpdateAvailable(
        val tagName: String,
        val htmlUrl: String,
        val apkDownloadUrl: String?,
        val apkSha256: String?
    ) : UpdateCheckResult()
    data class Error(val reason: String) : UpdateCheckResult()
}

@Serializable
private data class GitHubAssetDto(
    val name: String = "",
    @SerialName("browser_download_url") val browserDownloadUrl: String = ""
)

@Serializable
private data class GitHubReleaseDto(
    @SerialName("tag_name") val tagName: String = "",
    @SerialName("html_url") val htmlUrl: String = "",
    val draft: Boolean = false,
    val prerelease: Boolean = false,
    val body: String = "",
    val assets: List<GitHubAssetDto> = emptyList()
)

object GitHubUpdateChecker {
    const val RELEASES_API_URL = "https://api.github.com/repos/egkrypt/Mirror-Deck/releases"
    private val JSON = Json { ignoreUnknownKeys = true }
    private val SHA_REGEX = Regex("""\b([0-9a-fA-F]{64})\b""")

    fun check(
        currentVersion: String,
        optInEnabled: Boolean,
        manualConsentClick: Boolean,
        includePrereleases: Boolean = true,
        httpGet: (String) -> String = ::defaultHttpsGet
    ): UpdateCheckResult {
        if (!optInEnabled && !manualConsentClick) {
            return UpdateCheckResult.Disabled
        }
        val current = SemVer.parse(currentVersion)
            ?: return UpdateCheckResult.Error("Invalid local version: $currentVersion")

        return try {
            val rawJson = httpGet(RELEASES_API_URL)
            val releases = JSON.decodeFromString<List<GitHubReleaseDto>>(rawJson)
            val best = releases
                .asSequence()
                .filter { !it.draft && (includePrereleases || !it.prerelease) }
                .mapNotNull { rel ->
                    val parsed = SemVer.parse(rel.tagName) ?: return@mapNotNull null
                    val apkAsset = rel.assets.firstOrNull {
                        it.name.endsWith(".apk", ignoreCase = true) && it.browserDownloadUrl.startsWith("https://")
                    }
                    if (apkAsset == null) null else parsed to Pair(rel, apkAsset)
                }
                .maxByOrNull { it.first }

            if (best != null && best.first > current) {
                val (rel, apk) = best.second
                val sha = SHA_REGEX.find(rel.body)?.groupValues?.get(1)?.lowercase()
                UpdateCheckResult.UpdateAvailable(
                    tagName = rel.tagName,
                    htmlUrl = rel.htmlUrl,
                    apkDownloadUrl = apk.browserDownloadUrl,
                    apkSha256 = sha
                )
            } else {
                UpdateCheckResult.UpToDate(currentVersion)
            }
        } catch (e: Exception) {
            UpdateCheckResult.Error(e.message ?: "Update check failed.")
        }
    }

    private fun defaultHttpsGet(url: String): String {
        val conn = (URL(url).openConnection() as HttpURLConnection).apply {
            requestMethod = "GET"
            connectTimeout = 8_000
            readTimeout = 8_000
            setRequestProperty("Accept", "application/vnd.github+json")
            setRequestProperty("User-Agent", "MirrorDeck-AndroidTV/${com.krypttechnologies.mirrordeck.tv.BuildConfig.VERSION_NAME}")
        }
        val code = conn.responseCode
        if (code !in 200..299) {
            throw IllegalStateException("GitHub API HTTP $code")
        }
        return conn.inputStream.use { it.readBytes().toString(StandardCharsets.UTF_8) }
    }
}
