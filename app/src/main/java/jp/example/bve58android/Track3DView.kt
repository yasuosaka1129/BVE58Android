package jp.example.bve58android

import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.Path
import android.view.View
import kotlin.math.max
import kotlin.math.min

/** Lightweight perspective 3D track preview rendered without external native libraries. */
class Track3DView(context: Context, private val engine: BveSimulationEngine) : View(context) {
    private val railPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.rgb(75, 78, 82); strokeWidth = 5f; style = Paint.Style.STROKE }
    private val sleeperPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.rgb(92, 65, 42); strokeWidth = 4f }
    private val ballastPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.rgb(105, 108, 103); style = Paint.Style.FILL }
    private val skyPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.rgb(174, 211, 235) }
    private val groundPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.rgb(104, 139, 99) }
    private val horizonPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.rgb(220, 226, 218); strokeWidth = 2f }
    private var trainDistance = 0.0

    fun setTrainDistance(distance: Double) {
        trainDistance = distance
        postInvalidateOnAnimation()
    }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val w = width.toFloat()
        val h = height.toFloat()
        if (w <= 0f || h <= 0f) return
        val horizon = h * 0.34f
        canvas.drawRect(0f, 0f, w, horizon, skyPaint)
        canvas.drawRect(0f, horizon, w, h, groundPaint)
        canvas.drawLine(0f, horizon, w, horizon, horizonPaint)

        val camera = engine.trackAt(trainDistance)
        val focal = w * 0.95
        val cameraHeight = 3.2
        fun project(distance: Double, lateralOffset: Double): Pair<Float, Float>? {
            val p = engine.trackAt(distance)
            val dx = p.x - camera.x
            val dz = distance - trainDistance
            val lateral = dx * kotlin.math.cos(camera.heading) - dz * kotlin.math.sin(camera.heading) + lateralOffset
            val forward = dx * kotlin.math.sin(camera.heading) + dz * kotlin.math.cos(camera.heading)
            val z = forward + 7.0
            if (z <= 0.5) return null
            val px = (w * 0.5 + lateral * focal / z).toFloat()
            val py = (horizon + (cameraHeight + camera.y - p.y) * focal / z).toFloat()
            return px to py
        }

        // Ballast bed, drawn from far to near as a perspective ribbon.
        val bed = Path()
        var started = false
        for (step in 220 downTo 2 step 2) {
            val left = project(trainDistance + step, -1.65) ?: continue
            val right = project(trainDistance + step, 1.65) ?: continue
            if (!started) { bed.moveTo(left.first, left.second); started = true }
            bed.lineTo(right.first, right.second)
        }
        for (step in 2..220 step 2) {
            val left = project(trainDistance + step, -1.65) ?: continue
            bed.lineTo(left.first, left.second)
        }
        if (started) { bed.close(); canvas.drawPath(bed, ballastPaint) }

        // Sleepers and both running rails.
        for (step in 2..220 step 4) {
            val l = project(trainDistance + step, -0.72)
            val r = project(trainDistance + step, 0.72)
            if (l != null && r != null) canvas.drawLine(l.first, l.second, r.first, r.second, sleeperPaint)
        }
        for (side in listOf(-0.533, 0.533)) {
            var previous: Pair<Float, Float>? = null
            for (step in 1..220 step 1) {
                val point = project(trainDistance + step, side) ?: continue
                previous?.let { canvas.drawLine(it.first, it.second, point.first, point.second, railPaint) }
                previous = point
            }
        }

        val markerPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.WHITE; textSize = 18f }
        canvas.drawText("曲線・勾配を反映した前方線路表示", 14f, h - 16f, markerPaint)
    }
}
