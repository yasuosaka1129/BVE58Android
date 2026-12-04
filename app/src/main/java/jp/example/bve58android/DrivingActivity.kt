package jp.example.bve58android

import android.graphics.Color
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.view.Gravity
import android.view.ViewGroup
import android.widget.Button
import android.widget.LinearLayout
import android.widget.TextView
import androidx.activity.ComponentActivity
import java.io.File
import java.util.Locale

class DrivingActivity : ComponentActivity() {
    private lateinit var engine: BveSimulationEngine
    private lateinit var trackView: Track3DView
    private lateinit var instrument: CabInstrumentView
    private lateinit var readout: TextView
    private lateinit var controlReadout: TextView
    private val handler = Handler(Looper.getMainLooper())
    private var lastTickNanos = 0L
    private val tick = object : Runnable {
        override fun run() {
            val now = System.nanoTime()
            val dt = if (lastTickNanos == 0L) 0.05 else ((now - lastTickNanos) / 1_000_000_000.0).coerceIn(0.01, 0.1)
            lastTickNanos = now
            val train = engine.step(dt)
            trackView.setTrainDistance(train.distance)
            instrument.setValues(train.speedMps * 3.6, train.speedLimitKmh)
            readout.text = String.format(
                Locale.JAPAN,
                "速度 %.1f km/h   制限 %.0f km/h   位置 %.0f m\n信号 %s   駅 %s",
                train.speedMps * 3.6, train.speedLimitKmh, train.distance, train.signal.name,
                train.currentStation.ifBlank { "—" }
            )
            controlReadout.text = "力行 ${train.powerNotch} / 5    ブレーキ ${train.brakeNotch} / 8    ドア ${train.doors.name}"
            handler.postDelayed(this, 50L)
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val path = intent.getStringExtra(EXTRA_SCENARIO)
        if (path.isNullOrBlank()) {
            finish()
            return
        }
        val route = BveRouteEngine.loadScenario(File(path))
        engine = BveSimulationEngine(route)

        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(Color.rgb(30, 34, 39))
            setPadding(8, 8, 8, 8)
        }
        trackView = Track3DView(this, engine)
        root.addView(trackView, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1.0f))

        val lower = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
        }
        instrument = CabInstrumentView(this)
        lower.addView(instrument, LinearLayout.LayoutParams(150, 145))
        val controls = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            gravity = Gravity.CENTER_VERTICAL
        }
        readout = TextView(this).apply {
            setTextColor(Color.WHITE)
            textSize = 14f
            setPadding(8, 4, 8, 4)
        }
        controlReadout = TextView(this).apply {
            setTextColor(Color.LTGRAY)
            textSize = 12f
            setPadding(8, 2, 8, 4)
        }
        controls.addView(readout)
        controls.addView(controlReadout)
        val row1 = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
        row1.addView(controlButton("力行 −") { engine.setPower(engine.train.powerNotch - 1) })
        row1.addView(controlButton("力行 ＋") { engine.setPower(engine.train.powerNotch + 1) })
        row1.addView(controlButton("ブレーキ −") { engine.setBrake(engine.train.brakeNotch - 1) })
        row1.addView(controlButton("ブレーキ ＋") { engine.setBrake(engine.train.brakeNotch + 1) })
        val row2 = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
        row2.addView(controlButton("ドア開") { engine.openDoors() })
        row2.addView(controlButton("ドア閉") { engine.closeDoors() })
        row2.addView(controlButton("非常") { engine.setBrake(8) })
        row2.addView(controlButton("戻る") { finish() })
        controls.addView(row1)
        controls.addView(row2)
        lower.addView(controls, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        root.addView(lower, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT))
        setContentView(root)
        title = route.title
    }

    private fun controlButton(label: String, action: () -> Unit) = Button(this).apply {
        text = label
        textSize = 11f
        isAllCaps = false
        setPadding(4, 0, 4, 0)
        setOnClickListener { action() }
    }

    override fun onResume() {
        super.onResume()
        lastTickNanos = 0L
        if (::engine.isInitialized) handler.post(tick)
    }

    override fun onPause() {
        handler.removeCallbacks(tick)
        super.onPause()
    }

    companion object {
        const val EXTRA_SCENARIO = "scenario_path"
    }
}
