package jp.example.bve58android

import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.max
import kotlin.math.min
import kotlin.math.sin

/**
 * Metric track-alignment model used as the geometry layer between BVE map commands
 * and the renderer. Distances are metres, grades are per-mille, cant is metres,
 * and signed radius is metres (positive = right-hand curve).
 *
 * This class deliberately does not guess BVE command semantics. A parser must
 * translate validated map commands into the explicit elements below.
 */
class BveTrackGeometry(
    horizontal: List<HorizontalElement>,
    vertical: List<VerticalElement> = emptyList(),
    cant: List<CantElement> = emptyList(),
    private val integrationStepMeters: Double = 0.25
) {
    data class HorizontalElement(
        val startMeters: Double,
        val endMeters: Double,
        val startRadiusMeters: Double,
        val endRadiusMeters: Double,
        val transitionInMeters: Double = 0.0,
        val transitionOutMeters: Double = 0.0
    )

    data class VerticalElement(
        val startMeters: Double,
        val endMeters: Double,
        val startGradePermille: Double,
        val endGradePermille: Double
    )

    data class CantElement(
        val startMeters: Double,
        val endMeters: Double,
        val startCantMeters: Double,
        val endCantMeters: Double
    )

    data class Sample(
        val distanceMeters: Double,
        val xMeters: Double,
        val yMeters: Double,
        val zMeters: Double,
        val headingRadians: Double,
        val curvaturePerMeter: Double,
        val radiusMeters: Double,
        val gradePermille: Double,
        val cantMeters: Double
    )

    private val horizontalElements = horizontal.sortedBy { it.startMeters }
    private val verticalElements = vertical.sortedBy { it.startMeters }
    private val cantElements = cant.sortedBy { it.startMeters }

    init {
        require(integrationStepMeters.isFinite() && integrationStepMeters in 0.02..2.0) {
            "integrationStepMeters must be between 0.02 and 2.0 metres"
        }
        validateIntervals(horizontalElements.map {
            Triple(it.startMeters, it.endMeters, it.transitionInMeters + it.transitionOutMeters)
        }, "horizontal")
        validateIntervals(verticalElements.map {
            Triple(it.startMeters, it.endMeters, 0.0)
        }, "vertical")
        validateIntervals(cantElements.map {
            Triple(it.startMeters, it.endMeters, 0.0)
        }, "cant")
        horizontalElements.forEach {
            require(it.startRadiusMeters.isFiniteOrInfinite() && it.endRadiusMeters.isFiniteOrInfinite())
            require(it.transitionInMeters >= 0.0 && it.transitionOutMeters >= 0.0)
            require(it.transitionInMeters + it.transitionOutMeters <= it.endMeters - it.startMeters)
        }
        verticalElements.forEach {
            require(it.startGradePermille.isFinite() && it.endGradePermille.isFinite())
        }
        cantElements.forEach {
            require(it.startCantMeters.isFinite() && it.endCantMeters.isFinite())
        }
    }

    /** Returns a world-space sample. Horizontal alignment is integrated from chainage zero. */
    fun sampleAt(distanceMeters: Double): Sample {
        require(distanceMeters.isFinite() && distanceMeters >= 0.0)
        if (distanceMeters == 0.0) return sample(0.0, 0.0, 0.0, 0.0, 0.0)
        var x = 0.0
        var z = 0.0
        var heading = 0.0
        var s = 0.0
        while (s < distanceMeters) {
            val ds = min(integrationStepMeters, distanceMeters - s)
            val k0 = curvatureAt(s + ds * 0.25)
            val k1 = curvatureAt(s + ds * 0.75)
            val km = (k0 + k1) * 0.5
            val midHeading = heading + km * ds * 0.5
            x += sin(midHeading) * ds
            z += cos(midHeading) * ds
            heading += km * ds
            s += ds
        }
        val grade = gradeAt(distanceMeters)
        val y = integrateGrade(distanceMeters)
        return sample(distanceMeters, x, y, z, heading, grade)
    }

    /** Signed curvature profile. Transition curves are linear in curvature (Euler/clothoid). */
    fun curvatureAt(distanceMeters: Double): Double {
        val e = horizontalElements.lastOrNull {
            distanceMeters >= it.startMeters && distanceMeters <= it.endMeters
        } ?: return 0.0
        val length = e.endMeters - e.startMeters
        val entryEnd = e.startMeters + e.transitionInMeters
        val exitStart = e.endMeters - e.transitionOutMeters
        val k0 = curvature(e.startRadiusMeters)
        val k1 = curvature(e.endRadiusMeters)
        return when {
            e.transitionInMeters > 0.0 && distanceMeters < entryEnd ->
                lerp(k0, k1, ((distanceMeters - e.startMeters) / e.transitionInMeters).coerceIn(0.0, 1.0))
            e.transitionOutMeters > 0.0 && distanceMeters > exitStart ->
                lerp(k1, 0.0, ((distanceMeters - exitStart) / e.transitionOutMeters).coerceIn(0.0, 1.0))
            else -> if (length >= 0.0) k1 else 0.0
        }
    }

    fun gradeAt(distanceMeters: Double): Double {
        val active = verticalElements.lastOrNull {
            distanceMeters >= it.startMeters && distanceMeters <= it.endMeters
        }
        if (active == null) {
            return verticalElements.lastOrNull { it.endMeters < distanceMeters }?.endGradePermille ?: 0.0
        }
        val t = ((distanceMeters - active.startMeters) / (active.endMeters - active.startMeters)).coerceIn(0.0, 1.0)
        return lerp(active.startGradePermille, active.endGradePermille, t)
    }

    fun cantAt(distanceMeters: Double): Double {
        val active = cantElements.lastOrNull {
            distanceMeters >= it.startMeters && distanceMeters <= it.endMeters
        }
        if (active == null) {
            return cantElements.lastOrNull { it.endMeters < distanceMeters }?.endCantMeters ?: 0.0
        }
        val t = ((distanceMeters - active.startMeters) / (active.endMeters - active.startMeters)).coerceIn(0.0, 1.0)
        return lerp(active.startCantMeters, active.endCantMeters, t)
    }

    private fun integrateGrade(toMeters: Double): Double {
        if (verticalElements.isEmpty()) return 0.0
        var y = 0.0
        var s = 0.0
        while (s < toMeters) {
            val ds = min(1.0, toMeters - s)
            val g = gradeAt(s + ds * 0.5) / 1000.0
            y += g * ds
            s += ds
        }
        return y
    }

    private fun sample(
        distance: Double,
        x: Double,
        y: Double,
        z: Double,
        heading: Double,
        grade: Double = gradeAt(distance)
    ): Sample {
        val k = curvatureAt(distance)
        val radius = if (abs(k) < 1e-12) Double.POSITIVE_INFINITY else 1.0 / k
        return Sample(distance, x, y, z, heading, k, radius, grade, cantAt(distance))
    }

    private fun validateIntervals(intervals: List<Triple<Double, Double, Double>>, label: String) {
        intervals.forEachIndexed { index, item ->
            require(item.first.isFinite() && item.second.isFinite() && item.first >= 0.0 && item.second > item.first) {
                "Invalid $label element interval"
            }
            if (index > 0) require(item.first >= intervals[index - 1].second) {
                "Overlapping $label elements are not supported"
            }
        }
    }

    private fun curvature(radius: Double): Double =
        if (radius.isInfinite() || abs(radius) < 1e-12) 0.0 else 1.0 / radius

    private fun lerp(a: Double, b: Double, t: Double) = a + (b - a) * t

    private fun Double.isFiniteOrInfinite() = !isNaN()

    companion object {
        /** Build a straight alignment with no cant or grade. */
        fun straight(): BveTrackGeometry = BveTrackGeometry(emptyList())
    }
}
