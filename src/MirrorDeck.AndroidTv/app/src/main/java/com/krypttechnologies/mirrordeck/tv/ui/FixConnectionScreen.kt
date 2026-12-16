package com.krypttechnologies.mirrordeck.tv.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.Text
import com.krypttechnologies.mirrordeck.tv.BuildConfig
import com.krypttechnologies.mirrordeck.tv.NativeBridge
import com.krypttechnologies.mirrordeck.tv.core.AppSettings
import com.krypttechnologies.mirrordeck.tv.core.DiscoveryBackend
import com.krypttechnologies.mirrordeck.tv.diagnostics.AndroidDiagnosticsProbe
import com.krypttechnologies.mirrordeck.tv.diagnostics.DiagnosticCheckItem
import com.krypttechnologies.mirrordeck.tv.diagnostics.DiagnosticSeverity
import com.krypttechnologies.mirrordeck.tv.diagnostics.TvConnectionDiagnostics
import com.krypttechnologies.mirrordeck.tv.network.NetworkMonitor
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun FixConnectionScreen(
    settings: AppSettings,
    networkMonitor: NetworkMonitor,
    tokens: TvThemeTokens,
    onUpdateSettings: (AppSettings) -> Unit
) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val probe = remember(context, networkMonitor) { AndroidDiagnosticsProbe(context, networkMonitor) }
    var items by remember { mutableStateOf<List<DiagnosticCheckItem>>(emptyList()) }
    var redactedPreview by remember { mutableStateOf<String?>(null) }

    fun rerun() {
        scope.launch(Dispatchers.IO) {
            items = TvConnectionDiagnostics.runAllChecks(probe, settings)
        }
    }

    LaunchedEffect(settings.discoveryBackend) {
        items = TvConnectionDiagnostics.runAllChecks(probe, settings)
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState()),
        verticalArrangement = Arrangement.spacedBy(10.dp)
    ) {
        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            TvFocusButton("Re-run Diagnostics", tokens) { rerun() }
            TvFocusButton(
                label = if (settings.discoveryBackend == DiscoveryBackend.AUTO_NSD) "Switch to Built-in mDNS" else "Switch to Auto NSD",
                tokens = tokens
            ) {
                val next = if (settings.discoveryBackend == DiscoveryBackend.AUTO_NSD) {
                    DiscoveryBackend.MDNSD_FALLBACK
                } else {
                    DiscoveryBackend.AUTO_NSD
                }
                onUpdateSettings(settings.copy(discoveryBackend = next))
            }
            TvFocusButton("TV Battery Settings", tokens) {
                runCatching { context.startActivity(TvConnectionDiagnostics.buildBatteryOptimizationIntent(context)) }
            }
            TvFocusButton(if (redactedPreview == null) "Redacted Report" else "Hide Report", tokens) {
                redactedPreview = if (redactedPreview == null) {
                    TvConnectionDiagnostics.buildRedactedReport(items, BuildConfig.VERSION_NAME, NativeBridge.abi())
                } else {
                    null
                }
            }
        }

        redactedPreview?.let { report ->
            TvSectionCard("Redacted Diagnostics Report (No IPs / MACs / ESNs)", tokens) {
                Text(report, color = tokens.textMuted, fontSize = 13.sp)
            }
        }

        items.forEach { item ->
            val (badge, color) = when (item.severity) {
                DiagnosticSeverity.PASS -> "✓ PASS" to tokens.success
                DiagnosticSeverity.WARN -> "⚠ WARN" to tokens.warning
                DiagnosticSeverity.FAIL -> "✕ FAIL" to tokens.danger
            }
            TvSectionCard("$badge · ${item.title}", tokens) {
                Text(item.summary, color = color, fontSize = 14.sp, fontWeight = FontWeight.Medium)
                item.actionHint?.let {
                    Spacer(Modifier.height(4.dp))
                    Text("Tip: $it", color = tokens.textMuted, fontSize = 13.sp)
                }
            }
        }
    }
}
