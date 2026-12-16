package com.krypttechnologies.mirrordeck.tv

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.tv.material3.Button
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.MaterialTheme
import androidx.tv.material3.Surface
import androidx.tv.material3.SurfaceDefaults
import androidx.tv.material3.Text
import androidx.tv.material3.darkColorScheme

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContent {
            MirrorDeckTvScaffoldScreen()
        }
    }
}

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun MirrorDeckTvScaffoldScreen() {
    val tvColors = darkColorScheme(
        primary = Color(0xFF93C5FD),
        onPrimary = Color(0xFF0E1118),
        surface = Color(0xFF151A26),
        onSurface = Color(0xFFF8FAFC),
        background = Color(0xFF0E1118),
        onBackground = Color(0xFFF8FAFC)
    )
    MaterialTheme(colorScheme = tvColors) {
        Box(
            modifier = Modifier
                .fillMaxSize()
                .background(Color(0xFF0E1118))
                .padding(horizontal = 48.dp, vertical = 27.dp),
            contentAlignment = Alignment.CenterStart
        ) {
            Column(
                verticalArrangement = Arrangement.spacedBy(16.dp)
            ) {
                Text(
                    text = "Mirror Deck for Android TV",
                    fontSize = 36.sp,
                    fontWeight = FontWeight.SemiBold,
                    color = Color(0xFFF8FAFC)
                )
                Text(
                    text = "Version ${NativeBridge.version()} · Native ABI: ${NativeBridge.abi()}",
                    fontSize = 18.sp,
                    color = Color(0xFF94A3B8)
                )
                Surface(
                    shape = RoundedCornerShape(12.dp),
                    colors = SurfaceDefaults.colors(containerColor = Color(0xFF151A26))
                ) {
                    Column(
                        modifier = Modifier.padding(24.dp),
                        verticalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        Text(
                            text = "TV-0 Scaffold Ready",
                            fontSize = 20.sp,
                            fontWeight = FontWeight.Medium,
                            color = Color(0xFF93C5FD)
                        )
                        Text(
                            text = "Engine modules (AirPlay 4K60, Android & VR Deck, Windows/PC → TV, Live Multi-Device Grid) are being built across TV-1 → TV-14.",
                            fontSize = 15.sp,
                            color = Color(0xFFCBD5E1)
                        )
                    }
                }
                Spacer(modifier = Modifier.height(8.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    Button(onClick = {}) {
                        Text("Ready")
                    }
                }
            }
        }
    }
}
