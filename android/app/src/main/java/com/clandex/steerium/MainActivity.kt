package com.clandex.steerium

import android.Manifest
import android.app.Activity
import android.content.Intent
import android.content.pm.PackageManager
import android.content.res.ColorStateList
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.view.HapticFeedbackConstants
import android.view.View
import android.view.WindowManager
import android.widget.Button
import android.widget.ImageView
import android.widget.RadioGroup
import android.widget.SeekBar
import android.widget.Switch
import android.widget.TextView
import java.net.Inet4Address
import java.net.NetworkInterface

class MainActivity : Activity() {

    private lateinit var statusView: TextView
    private lateinit var detailView: TextView
    private lateinit var toggleButton: Button
    private lateinit var padView: ControlPadView

    private val handler = Handler(Looper.getMainLooper())

    private val refresh = object : Runnable {
        override fun run() {
            render()
            handler.postDelayed(this, 250L)
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)

        // Before setContentView: the deck reads Palette while it inflates, so
        // loading settings afterwards would build it in the wrong theme and only
        // correct itself on the next repaint.
        Settings.load(this)
        LayoutStore.load(this)
        Palette.apply(this)

        setContentView(R.layout.activity_main)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)

        statusView = findViewById(R.id.status)
        detailView = findViewById(R.id.detail)
        toggleButton = findViewById(R.id.toggle)
        padView = findViewById(R.id.pad)

        applyTheme()
        showSplash()
        wireLayoutEditor()

        findViewById<View>(R.id.recentreButton).setOnClickListener {
            ControlState.recenter++
            if (Settings.haptics) it.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY)
        }

        // One control for streaming, not two. The labelled pill says what it does.
        toggleButton.setOnClickListener {
            if (StreamState.running) sendToService(SteeringService.ACTION_STOP) else requestStart()
        }

        wireSettings()
    }

    /**
     * Repaints every piece of chrome the layout XML cannot theme on its own.
     *
     * Called on startup and again whenever the theme setting changes, rather than
     * recreating the activity: a recreate would tear down and rebuild the deck
     * mid-session, and this screen can be live while a game is being driven.
     */
    private fun applyTheme() {
        val d = resources.displayMetrics.density

        window.decorView.setBackgroundColor(Palette.BACKDROP)
        findViewById<View>(R.id.statusBar).background = Theming.statusBar(d)
        findViewById<View>(R.id.readout).background = Theming.panel(d)

        statusView.setTextColor(Palette.TEXT_MUTED)
        detailView.setTextColor(Palette.TEXT_MUTED)
        findViewById<TextView>(R.id.wordmarkText).setTextColor(Palette.TEXT)

        toggleButton.background = Theming.pill(d, Palette.CYAN)
        toggleButton.setTextColor(Palette.CYAN)

        findViewById<View>(R.id.recentreButton).apply {
            background = Theming.circle(d, Palette.RECENTRE)
            if (this is ImageView) imageTintList = ColorStateList.valueOf(Palette.RECENTRE)
        }
        findViewById<View>(R.id.settingsButton).apply {
            background = Theming.circle(d, Palette.NEUTRAL)
            if (this is ImageView) imageTintList = ColorStateList.valueOf(Palette.TEXT_MUTED)
        }
        findViewById<ImageView>(R.id.wordmarkIcon).imageTintList =
            ColorStateList.valueOf(Palette.CYAN)

        findViewById<View>(R.id.settingsPanel)?.background = Theming.panel(d, radiusDp = 16f)
        repaintSettingsText(findViewById(R.id.settingsPanel))

        findViewById<View>(R.id.editBar).background = Theming.statusBar(d)
        findViewById<TextView>(R.id.editHint).setTextColor(Palette.TEXT_MUTED)
        findViewById<Button>(R.id.editReset).apply {
            background = Theming.pill(d, Palette.NEUTRAL)
            setTextColor(Palette.TEXT_MUTED)
        }
        findViewById<Button>(R.id.editDone).apply {
            background = Theming.pill(d, Palette.CYAN)
            setTextColor(Palette.CYAN)
        }
        findViewById<Button>(R.id.editLayoutButton).apply {
            background = Theming.pill(d, Palette.VIOLET)
            setTextColor(Palette.VIOLET)
        }

        findViewById<View>(R.id.splash).setBackgroundColor(Palette.BACKDROP)
        findViewById<ImageView>(R.id.splashIcon).imageTintList =
            ColorStateList.valueOf(Palette.CYAN)
        findViewById<TextView>(R.id.splashTitle).setTextColor(Palette.TEXT)
        findViewById<TextView>(R.id.splashTagline).setTextColor(Palette.TEXT_MUTED)

        padView.refreshTheme()
        render()
    }

    /**
     * The colour each settings view was given in XML, captured before anything
     * repaints it. Keyed by view, so the mapping stays stable however many times
     * the theme is switched - reading the live colour instead would only work the
     * first time and then start mapping from its own output.
     */
    private val originalTextColours = mutableMapOf<TextView, Int>()

    /**
     * Recolours the settings panel's text for the active theme.
     *
     * Walks the tree rather than naming each of the nineteen TextViews, so a row
     * added to the layout later is themed without anyone remembering to come back
     * here. [SettingsText] holds the colour-to-role mapping and is covered by a
     * test that reads the layout file itself.
     */
    private fun repaintSettingsText(root: View?) {
        if (root == null) return

        if (root is TextView) {
            val original = originalTextColours.getOrPut(root) { root.currentTextColor }
            SettingsText.roleFor(original)?.let { root.setTextColor(SettingsText.colourFor(it)) }
        }

        if (root is android.view.ViewGroup) {
            for (i in 0 until root.childCount) repaintSettingsText(root.getChildAt(i))
        }
    }

    /**
     * Layout editing swaps the status row for its own bar and puts the deck into
     * edit mode. Streaming is deliberately left running: seeing the PC still
     * connected while you rearrange is reassuring, and the deck sends nothing
     * while editing anyway.
     */
    private fun wireLayoutEditor() {
        val bar = findViewById<View>(R.id.editBar)
        val statusBar = findViewById<View>(R.id.statusBar)
        val hint = findViewById<TextView>(R.id.editHint)

        fun setEditing(on: Boolean) {
            padView.setEditing(on)
            bar.visibility = if (on) View.VISIBLE else View.GONE
            statusBar.visibility = if (on) View.GONE else View.VISIBLE
            if (on) hint.setText(R.string.edit_hint)
        }

        padView.onSelectionChanged = { id ->
            hint.text = if (id == null) {
                getString(R.string.edit_hint)
            } else {
                getString(R.string.edit_selected, LayoutStore.labels[id] ?: id)
            }
        }

        findViewById<View>(R.id.editLayoutButton).setOnClickListener {
            findViewById<View>(R.id.settingsScrim).visibility = View.GONE
            setEditing(true)
        }

        findViewById<View>(R.id.editDone).setOnClickListener { setEditing(false) }

        findViewById<View>(R.id.editReset).setOnClickListener {
            padView.resetLayout()
            hint.setText(R.string.edit_hint)
        }
    }

    /**
     * Holds the startup screen briefly, then fades it out and takes it out of the
     * hit-testing path entirely - it covers the whole deck, so leaving it around
     * at zero alpha would swallow every touch.
     */
    private fun showSplash() {
        val splash = findViewById<View>(R.id.splash)
        splash.alpha = 1f

        handler.postDelayed({
            splash.animate()
                .alpha(0f)
                .setDuration(320L)
                .withEndAction { splash.visibility = View.GONE }
                .start()
        }, SPLASH_MS)
    }

    /**
     * The panel edits Settings directly, which the sensor thread reads on the next
     * sample, so changes take effect without restarting the stream. The range is
     * sent to the PC in every packet, so the slider retunes the steering live.
     */
    private fun wireSettings() {
        val scrim = findViewById<View>(R.id.settingsScrim)
        val rangeBar = findViewById<SeekBar>(R.id.rangeBar)
        val rangeLabel = findViewById<TextView>(R.id.rangeLabel)
        val hapticsSwitch = findViewById<Switch>(R.id.hapticsSwitch)
        val autoStopSwitch = findViewById<Switch>(R.id.autoStopSwitch)
        val wifiSwitch = findViewById<Switch>(R.id.wifiSwitch)
        val themeGroup = findViewById<RadioGroup>(R.id.themeGroup)

        wifiSwitch.isChecked = Settings.wifiEnabled
        wifiSwitch.setOnCheckedChangeListener { _, on -> Settings.wifiEnabled = on }

        autoStopSwitch.isChecked = Settings.autoStopOnDisconnect
        autoStopSwitch.setOnCheckedChangeListener { _, on -> Settings.autoStopOnDisconnect = on }

        themeGroup.check(
            when (Settings.theme) {
                Settings.THEME_LIGHT -> R.id.themeLight
                Settings.THEME_SYSTEM -> R.id.themeSystem
                else -> R.id.themeDark
            }
        )
        themeGroup.setOnCheckedChangeListener { _, id ->
            Settings.theme = when (id) {
                R.id.themeLight -> Settings.THEME_LIGHT
                R.id.themeSystem -> Settings.THEME_SYSTEM
                else -> Settings.THEME_DARK
            }
            Palette.apply(this)
            applyTheme()
        }

        fun showRange() {
            // Shows both figures because people think in either: the lock-to-lock
            // number a wheel is sold as, and the per-side angle they actually turn.
            rangeLabel.text = getString(
                R.string.range_label, Settings.rangeDegrees, Settings.rangeDegrees / 2
            )
        }

        rangeBar.progress = Settings.rangeDegrees - Settings.RANGE_MIN
        hapticsSwitch.isChecked = Settings.haptics
        showRange()

        rangeBar.setOnSeekBarChangeListener(object : SeekBar.OnSeekBarChangeListener {
            override fun onProgressChanged(bar: SeekBar?, progress: Int, fromUser: Boolean) {
                Settings.rangeDegrees = Settings.RANGE_MIN + progress
                showRange()
            }

            override fun onStartTrackingTouch(bar: SeekBar?) = Unit
            override fun onStopTrackingTouch(bar: SeekBar?) = Unit
        })

        hapticsSwitch.setOnCheckedChangeListener { _, checked -> Settings.haptics = checked }

        findViewById<View>(R.id.settingsButton).setOnClickListener { scrim.visibility = View.VISIBLE }
        findViewById<View>(R.id.settingsClose).setOnClickListener { scrim.visibility = View.GONE }
        scrim.setOnClickListener { scrim.visibility = View.GONE }
    }

    override fun onResume() {
        super.onResume()
        handler.post(refresh)
    }

    override fun onPause() {
        super.onPause()
        handler.removeCallbacks(refresh)
    }

    private fun requestStart() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU &&
            checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED
        ) {
            requestPermissions(arrayOf(Manifest.permission.POST_NOTIFICATIONS), REQUEST_NOTIFICATIONS)
            return
        }
        sendToService(SteeringService.ACTION_START)
    }

    override fun onRequestPermissionsResult(
        requestCode: Int,
        permissions: Array<out String>,
        grantResults: IntArray
    ) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        if (requestCode == REQUEST_NOTIFICATIONS) sendToService(SteeringService.ACTION_START)
    }

    private fun sendToService(action: String) {
        val intent = Intent(this, SteeringService::class.java).setAction(action)
        if (action == SteeringService.ACTION_START) {
            startForegroundService(intent)
        } else {
            startService(intent)
        }
    }

    private fun render() {
        val running = StreamState.running
        statusView.text = getString(if (running) R.string.streaming else R.string.stopped)
        toggleButton.text = getString(if (running) R.string.stop else R.string.start)

        // The LED readout and the power lamp both follow the stream: red when
        // stopped, green while live.
        val lamp = if (running) lampLive else lampStopped
        statusView.setTextColor(lamp)
        statusView.setShadowLayer(if (running) 14f else 0f, 0f, 0f, lamp)

        // Plain language rather than the raw counters this used to print. The old
        // line (port/clients/Hz/quaternion/bitmask) was a bring-up tool from before
        // the link was trustworthy; on a finished app it reads as debug spill, and
        // none of it is actionable while driving. The numbers still exist behind
        // Settings > diagnostics for when something is actually wrong.
        detailView.text = when {
            StreamState.lastError != null -> StreamState.lastError
            !running -> getString(R.string.detail_idle)
            StreamState.clients > 0 -> getString(R.string.detail_connected)
            Settings.wifiEnabled -> getString(R.string.detail_waiting, wifiAddress() ?: "-")
            else -> getString(R.string.detail_waiting_usb)
        }

        padView.invalidate()
    }

    private fun wifiAddress(): String? = try {
        NetworkInterface.getNetworkInterfaces()
            .toList()
            .filter { it.isUp && !it.isLoopback }
            .flatMap { it.inetAddresses.toList() }
            .filterIsInstance<Inet4Address>()
            .firstOrNull { !it.isLoopbackAddress }
            ?.hostAddress
    } catch (e: Exception) {
        null
    }

    private companion object {
        const val REQUEST_NOTIFICATIONS = 1

        /** How long the startup screen stays up before fading. */
        const val SPLASH_MS = 900L

        // The XML text colours and their palette roles live in SettingsText, which
        // is plain Kotlin so a JVM test can check the layout against it.

        // Read at call time rather than held as constants: the palette is swapped
        // by the theme setting, so a captured value would keep the lamp in
        // whichever theme happened to be active when the class was first loaded.
        val lampStopped get() = Palette.TEXT_MUTED
        val lampLive get() = Palette.CYAN
    }
}
