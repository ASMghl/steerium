package com.clandex.steerium

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.graphics.drawable.Icon
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import android.net.wifi.WifiManager
import android.os.Build
import android.os.Handler
import android.os.HandlerThread
import android.os.IBinder
import android.os.Looper
import android.os.PowerManager
import android.os.SystemClock
import android.util.Log
import java.util.Locale
import kotlin.math.sqrt

class SteeringService : Service(), SensorEventListener {

    private var sensorManager: SensorManager? = null
    private var sensorThread: HandlerThread? = null
    private var wakeLock: PowerManager.WakeLock? = null
    private var wifiLock: WifiManager.WifiLock? = null
    private var hub: LinkHub? = null

    /** Reused every sample, so the hot path allocates nothing. */
    private val frameBuf = ByteArray(Frame.SIZE)
    private var rumbler: Rumbler? = null

    private var rateWindowStart = 0L
    private var rateWindowCount = 0

    /**
     * Whether a PC has ever connected during this run.
     *
     * Without it, auto-stop would fire immediately on startup - the client count
     * is legitimately zero for the whole gap between the service starting and the
     * receiver finding it, which is exactly when stopping would be most wrong.
     */
    private var everConnected = false

    private val idleHandler = Handler(Looper.getMainLooper())
    private val idleStop = Runnable {
        // Re-checked here, not just when scheduling: the setting can be switched
        // off during the grace period, and a stop the user has just disabled
        // firing anyway would look like the toggle does nothing.
        if (Settings.autoStopOnDisconnect) {
            Log.i(TAG, "PC gone for $IDLE_STOP_MS ms - stopping")
            stopStreaming()
            stopSelf()
        }
    }

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == ACTION_STOP) {
            stopStreaming()
            stopSelf()
            return START_NOT_STICKY
        }
        startStreaming()
        return START_STICKY
    }

    override fun onDestroy() {
        stopStreaming()
        super.onDestroy()
    }

    private fun startStreaming() {
        if (StreamState.running) return

        createChannel()
        startForegroundCompat()

        val manager = getSystemService(Context.SENSOR_SERVICE) as SensorManager
        val sensor = manager.getDefaultSensor(Sensor.TYPE_GAME_ROTATION_VECTOR)
        if (sensor == null) {
            StreamState.lastError =
                "TYPE_GAME_ROTATION_VECTOR is not available on this device."
            Log.e(TAG, StreamState.lastError!!)
            stopForeground(STOP_FOREGROUND_REMOVE)
            stopSelf()
            return
        }
        sensorManager = manager

        Settings.load(this)
        val rumbler = Rumbler(this).also { this.rumbler = it }

        hub = LinkHub().apply {
            onError = { StreamState.lastError = it }
            onClientCountChanged = { count ->
                StreamState.clients = count
                if (count == 0) {
                    rumbler.stop()

                    // The PC owned this, and its last word is now stale - leaving
                    // it set would strand the CRUISE button lit with nothing on
                    // the other end to ever turn it off.
                    ControlState.cruiseEngaged = false

                    if (everConnected) scheduleIdleStop()
                } else {
                    everConnected = true
                    cancelIdleStop()
                }
            }
            onRumble = { large, small ->
                StreamState.rumble = large
                rumbler.set(large, small)
            }
            onCruiseState = { engaged -> ControlState.cruiseEngaged = engaged }

            // Both listen at once. Whichever one the PC actually reaches wins, so
            // there is no mode to pick wrongly.
            add(LocalServer(LOCAL_SOCKET, this))
            add(TcpServer(PORT, this, allowNetwork = Settings.wifiEnabled))
            start()
        }

        val thread = HandlerThread("sensor-capture").apply { start() }
        sensorThread = thread
        // An explicit microsecond period, not SENSOR_DELAY_GAME (~50 Hz). This is a
        // request, not a guarantee: the driver delivers at most its own maximum
        // rate, so the achieved figure is measured and shown on screen.
        manager.registerListener(this, sensor, TARGET_PERIOD_US, Handler(thread.looper))
        Log.i(TAG, "requested ${TARGET_HZ} Hz (${TARGET_PERIOD_US} us); sensor max is ${sensor.minDelay} us")

        wakeLock = (getSystemService(Context.POWER_SERVICE) as PowerManager)
            .newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "Steerium::stream")
            .apply { acquire(WAKE_LOCK_TIMEOUT_MS) }

        // Without this, the radio drops into power-save between packets the moment
        // the screen would otherwise sleep - which a session under a wake lock is
        // exactly the condition for. Power-save doesn't lose samples, it *coalesces*
        // them: the radio wakes on its own schedule, not the sensor's, so frames
        // queue up and arrive in a burst instead of one at a time. That's what an
        // instantaneous Hz reading swinging between roughly 10 and 100 actually is -
        // not jitter in the sensor or the network, but a full Wi-Fi radio duty cycle
        // showing up as a rate. LOW_LATENCY (API 29+) is Android's mode for exactly
        // this - continuous, latency-sensitive traffic - with HIGH_PERF as the
        // fallback below it. Neither needs a permission beyond WAKE_LOCK, already
        // declared for the lock above.
        val wifiManager = getSystemService(Context.WIFI_SERVICE) as? WifiManager
        val lockMode = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            WifiManager.WIFI_MODE_FULL_LOW_LATENCY
        } else {
            @Suppress("DEPRECATION") WifiManager.WIFI_MODE_FULL_HIGH_PERF
        }
        wifiLock = wifiManager?.createWifiLock(lockMode, "Steerium::stream")?.apply { acquire() }

        StreamState.port = PORT
        StreamState.samplesSent = 0L
        StreamState.sensorHz = 0.0
        StreamState.lastError = null
        StreamState.running = true
        rateWindowStart = 0L
        rateWindowCount = 0

        Log.i(TAG, "streaming started on port $PORT")
    }

    /**
     * Stops streaming a short while after the last PC drops, rather than at once.
     *
     * The delay is what makes this safe: the receiver tears the link down and
     * rebuilds it whenever it reconnects, so the client count legitimately touches
     * zero for a moment during an ordinary blip. Stopping on the instant would
     * turn every reconnect into "the phone switched itself off", which is far more
     * annoying than a few seconds of streaming into nothing.
     */
    private fun scheduleIdleStop() {
        if (!Settings.autoStopOnDisconnect) return
        idleHandler.removeCallbacks(idleStop)
        idleHandler.postDelayed(idleStop, IDLE_STOP_MS)
    }

    private fun cancelIdleStop() = idleHandler.removeCallbacks(idleStop)

    private fun stopStreaming() {
        cancelIdleStop()
        everConnected = false
        ControlState.cruiseEngaged = false

        if (!StreamState.running && hub == null) return

        sensorManager?.unregisterListener(this)
        sensorManager = null

        sensorThread?.quitSafely()
        sensorThread = null

        hub?.stop()
        hub = null

        wakeLock?.let { if (it.isHeld) it.release() }
        wakeLock = null

        wifiLock?.let { if (it.isHeld) it.release() }
        wifiLock = null

        rumbler?.stop()
        rumbler = null
        StreamState.rumble = 0

        ControlState.releaseAll()

        StreamState.running = false
        StreamState.clients = 0
        StreamState.sensorHz = 0.0

        stopForeground(STOP_FOREGROUND_REMOVE)
        Log.i(TAG, "streaming stopped")
    }

    override fun onSensorChanged(event: SensorEvent) {
        val v = event.values
        val x = v[0]
        val y = v[1]
        val z = v[2]
        val w = if (v.size >= 4) {
            v[3]
        } else {
            val t = 1f - (x * x + y * y + z * z)
            if (t > 0f) sqrt(t) else 0f
        }

        val q = StreamState.lastQuaternion
        q[0] = x
        q[1] = y
        q[2] = z
        q[3] = w

        val link = hub ?: return
        val timestampMs = event.timestamp / 1_000_000L

        Frame.encode(
            frameBuf, timestampMs, x, y, z, w,
            ControlState.throttle, ControlState.brake,
            ControlState.buttons, ControlState.recenter,
            ControlState.cruiseToggle, Settings.rangeDegrees
        )

        // The JSON line is only built while some connected PC still needs it,
        // which after the first few frames of a session is none of them. That
        // keeps String.format - by far the most expensive thing that used to
        // happen here - off the hot path entirely.
        val json = if (link.needsJson) legacyLine(timestampMs, x, y, z, w) else null

        link.broadcast(frameBuf, Frame.SIZE, json)

        val n = StreamState.samplesSent + 1
        StreamState.samplesSent = n

        rateWindowCount++
        val now = SystemClock.elapsedRealtime()
        if (rateWindowStart == 0L) {
            rateWindowStart = now
        } else if (now - rateWindowStart >= 1000L) {
            StreamState.sensorHz = rateWindowCount * 1000.0 / (now - rateWindowStart)
            rateWindowStart = now
            rateWindowCount = 0
        }
    }

    override fun onAccuracyChanged(sensor: Sensor?, accuracy: Int) = Unit

    /** The v5 wire format, for a PC app older than this phone app. */
    private fun legacyLine(timestampMs: Long, x: Float, y: Float, z: Float, w: Float): String =
        String.format(
            Locale.US,
            "{\"v\":5,\"t\":%d,\"x\":%.6f,\"y\":%.6f,\"z\":%.6f,\"w\":%.6f," +
                "\"th\":%.3f,\"br\":%.3f,\"btn\":%d,\"rc\":%d,\"rng\":%d,\"cz\":%d}",
            timestampMs, x, y, z, w,
            ControlState.throttle, ControlState.brake,
            ControlState.buttons, ControlState.recenter,
            Settings.rangeDegrees, ControlState.cruiseToggle
        )

    private fun createChannel() {
        val channel = NotificationChannel(
            CHANNEL_ID,
            "Orientation streaming",
            NotificationManager.IMPORTANCE_LOW
        ).apply { setShowBadge(false) }
        (getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager)
            .createNotificationChannel(channel)
    }

    private fun startForegroundCompat() {
        val notification = buildNotification()
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) {
            startForeground(NOTIFICATION_ID, notification, ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE)
        } else {
            startForeground(NOTIFICATION_ID, notification)
        }
    }

    private fun buildNotification(): Notification {
        val open = PendingIntent.getActivity(
            this, 0,
            Intent(this, MainActivity::class.java),
            PendingIntent.FLAG_IMMUTABLE
        )
        val stop = PendingIntent.getService(
            this, 1,
            Intent(this, SteeringService::class.java).setAction(ACTION_STOP),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        )
        val stopAction = Notification.Action.Builder(
            Icon.createWithResource(this, R.drawable.ic_notification),
            getString(R.string.stop),
            stop
        ).build()

        return Notification.Builder(this, CHANNEL_ID)
            .setContentTitle(getString(R.string.app_name))
            .setContentText(getString(R.string.notification_text, PORT))
            .setSmallIcon(R.drawable.ic_notification)
            .setContentIntent(open)
            .addAction(stopAction)
            .setOngoing(true)
            .build()
    }

    companion object {
        const val ACTION_START = "com.clandex.steerium.START"
        const val ACTION_STOP = "com.clandex.steerium.STOP"
        const val PORT = 5005

        /**
         * Abstract-namespace socket name for the USB path. Must match the
         * localabstract: target the PC passes to `adb forward`.
         */
        const val LOCAL_SOCKET = "steerium"


        /** Requested sensor rate. Hardware may cap this lower; the UI shows what we get. */
        const val TARGET_HZ = 240
        const val TARGET_PERIOD_US = 1_000_000 / TARGET_HZ

        private const val CHANNEL_ID = "steerium"
        private const val NOTIFICATION_ID = 1
        private const val TAG = "Steerium"
        private const val WAKE_LOCK_TIMEOUT_MS = 8L * 60L * 60L * 1000L

        /**
         * Grace period after the last PC disconnects before streaming stops.
         * Long enough to ride out a reconnect, short enough that closing the PC
         * app visibly releases the phone rather than leaving it awake.
         */
        private const val IDLE_STOP_MS = 6_000L
    }
}
