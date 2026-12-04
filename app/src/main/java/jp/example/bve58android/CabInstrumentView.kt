package jp.example.bve58android

import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.RectF
import android.view.View
import kotlin.math.cos
import kotlin.math.min
import kotlin.math.sin

class CabInstrumentView(context: Context) : View(context) {
    private val dial = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.rgb(25, 29, 34); style = Paint.Style.FILL }
    private val ring = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.LTGRAY; style = Paint.Style.STROKE; strokeWidth = 5f }
    private val tick = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.WHITE; strokeWidth = 3f }
    private val needle = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.RED; strokeWidth = 5f; strokeCap = Paint.Cap.ROUND }
    private val text = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.WHITE; textSize = 18f; textAlign = Paint.Align.CENTER }
    private var speedKmh = 0.0
    private var limitKmh = 75.0

    fun setValues(speed: Double, limit: Double) {
        speedKmh = speed.coerceIn(0.0, 160.0)
        limitKmh = limit
        invalidate()
    }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val side = min(width, height).toFloat()
        val radius = side * 0.43f
        val cx = width / 2f
        val cy = height / 2f
        canvas.drawCircle(cx, cy, radius, dial)
        canvas.drawCircle(cx, cy, radius, ring)
        for (i in 0..16) {
            val angle = Math.toRadians(135.0 + i * 270.0 / 16.0)
            val inner = radius * 0.78f
            val outer = radius * 0.91f
            canvas.drawLine(
                cx + cos(angle).toFloat() * inner, cy + sin(angle).toFloat() * inner,
                cx + cos(angle).toFloat() * outer, cy + sin(angle).toFloat() * outer, tick
            )
            if (i % 2 == 0) {
                val label = (i * 10).toString()
                canvas.drawText(label, cx + cos(angle).toFloat() * radius * 0.65f,
                    cy + sin(angle).toFloat() * radius * 0.65f + 6f, text)
            }
        }
        val needleAngle = Math.toRadians(135.0 + speedKmh / 160.0 * 270.0)
        canvas.drawLine(cx, cy, cx + cos(needleAngle).toFloat() * radius * 0.72f,
            cy + sin(needleAngle).toFloat() * radius * 0.72f, needle)
        canvas.drawCircle(cx, cy, 7f, ring)
        canvas.drawText("km/h", cx, cy + radius * 0.48f, text)
    }
}
