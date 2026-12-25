package com.pcdeck.app

import android.app.Application
import android.os.Bundle
import android.view.WindowManager
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.viewModels
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.displayCutout
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.pcdeck.app.net.ConnStatus
import com.pcdeck.app.net.DeckClient
import com.pcdeck.app.ui.ConnectScreen
import com.pcdeck.app.ui.DeckScreen
import com.pcdeck.app.ui.DeckTheme
import com.pcdeck.app.ui.Palette

class DeckViewModel(app: Application) : AndroidViewModel(app) {
    val client = DeckClient(app).also { it.start() }

    override fun onCleared() {
        client.close()
    }
}

class MainActivity : ComponentActivity() {
    private val vm: DeckViewModel by viewModels()

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        WindowCompat.setDecorFitsSystemWindows(window, false)
        hideSystemBars()
        setContent {
            DeckTheme { App(vm.client) }
        }
    }

    override fun onResume() {
        super.onResume()
        vm.client.ensureConnected()
    }

    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (hasFocus) hideSystemBars()
    }

    private fun hideSystemBars() {
        WindowInsetsControllerCompat(window, window.decorView).apply {
            hide(WindowInsetsCompat.Type.systemBars())
            systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
        }
    }
}

@Composable
private fun App(client: DeckClient) {
    val status by client.status.collectAsStateWithLifecycle()
    var everConnected by rememberSaveable { mutableStateOf(false) }
    LaunchedEffect(status) {
        if (status == ConnStatus.Connected) everConnected = true
        if (status == ConnStatus.Discovering || status == ConnStatus.NeedPin) everConnected = false
    }
    val context = LocalContext.current
    LaunchedEffect(Unit) {
        client.toasts.collect { Toast.makeText(context, it, Toast.LENGTH_SHORT).show() }
    }
    Box(
        Modifier
            .fillMaxSize()
            .background(Palette.Bg)
            .windowInsetsPadding(WindowInsets.displayCutout)
    ) {
        if (status == ConnStatus.Connected || (everConnected && status == ConnStatus.Reconnecting)) {
            DeckScreen(client, status)
        } else {
            ConnectScreen(client)
        }
    }
}
