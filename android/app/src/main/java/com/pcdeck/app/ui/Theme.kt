package com.pcdeck.app.ui

import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color

object Palette {
    val Bg = Color(0xFF0B0C10)
    val Surface = Color(0xFF15171E)
    val Surface2 = Color(0xFF1F222C)
    val Border = Color(0xFF2A2E3A)
    val Accent = Color(0xFF7C5CFF)
    val Cyan = Color(0xFF22D3EE)
    val Green = Color(0xFF34D399)
    val Orange = Color(0xFFF59E0B)
    val Pink = Color(0xFFF472B6)
    val Red = Color(0xFFF87171)
    val Text = Color(0xFFECEEF4)
    val TextDim = Color(0xFF8B90A0)
}

@Composable
fun DeckTheme(content: @Composable () -> Unit) {
    MaterialTheme(
        colorScheme = darkColorScheme(
            primary = Palette.Accent,
            onPrimary = Color.White,
            secondary = Palette.Cyan,
            background = Palette.Bg,
            surface = Palette.Surface,
            surfaceVariant = Palette.Surface2,
            surfaceContainerHigh = Palette.Surface2,
            onSurface = Palette.Text,
            onSurfaceVariant = Palette.TextDim,
            outline = Palette.Border,
        ),
        content = content,
    )
}
