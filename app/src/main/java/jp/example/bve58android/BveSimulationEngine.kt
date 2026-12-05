package jp.example.bve58android

import kotlin.math.abs
import kotlin.math.max
import kotlin.math.min

/**
 * Deterministic, frame-rate independent starter simulation core.
 * BVE command coverage is deliberately incremental; unsupported commands remain diagnostics.
 */
class BveSimulationEngine(route: BveRouteEngine.RouteDocument) {
    enum class Aspect { RED, YELLOW, GREEN }
    enum class DoorState { CLOSED, OPENING, OPEN, CLOSING }

    data class Station(val distance: Double, val name: String, val stopPosition: Double = 0.0)
    data class TrackState(
        val distance: Double,
        val x: Double,
        val y: Double,
        val heading: Double,
        val radius: Double,
        val gradePermille: Double,
        val speedLimitKmh: Double,
        val station: Station?
    )
    data class TrainState(
        val distance: Double = 0.0,
        val speedMps: Double = 0.0,
        val acceleration: Double = 0.0,
        val reverser: Int = 1,
        val powerNotch: Int = 0,
        val brakeNotch: Int = 0,
        val doors: DoorState = DoorState.CLOSED,
        val currentStation: String = "",
        val signal: Aspect = Aspect.GREEN,
        val speedLimitKmh: Double = 75.0,
        val targetDistance: Double? = null,
        val elapsedSeconds: Double = 0.0
    )

    private data class Change(
        val distance: Double,
        val command: String,
        val values: List<String>,
        val source: String
    )

    private val changes = route.events.mapNotNull { event ->
        val open = event.arguments.indexOf('(')
        val close = event.arguments.lastIndexOf(')')
        val values = if (open >= 0 && close > open) splitArgs(event.arguments.substring(open + 1, close)) else emptyList()
        Change(event.distance, event.command.lowercase(), values, event.arguments)
    }.sortedBy { it.distance }

    private val stations = mutableListOf<Station>()
    private val sectionMarkers = changes.filter { it.command.startsWith("section") || it.command.startsWith("signal") }
        .map { it.distance }.distinct().sorted()
    private val samples: List<TrackState> = buildTrackSamples(route.lengthMeters)
    private var state = TrainState()
    private var doorTransitionSeconds = 0.0

    val train: TrainState get() = state
    val routeLengthMeters: Double = route.lengthMeters
    val diagnostics: List<String> = route.diagnostics

    fun setPower(notch: Int) {
        state = state.copy(powerNotch = notch.coerceIn(0, 5), brakeNotch = if (notch > 0) 0 else state.brakeNotch)
    }

    fun setBrake(notch: Int) {
        state = state.copy(brakeNotch = notch.coerceIn(0, 8), powerNotch = if (notch > 0) 0 else state.powerNotch)
    }

    fun setReverser(value: Int) {
        if (state.speedMps < 0.05 && state.brakeNotch >= 5) state = state.copy(reverser = value.coerceIn(-1, 1))
    }

    fun openDoors(): Boolean {
        if (state.speedMps > 0.15 || state.brakeNotch < 5) return false
        state = state.copy(doors = DoorState.OPENING)
        doorTransitionSeconds = 0.0
        return true
    }

    fun closeDoors(): Boolean {
        if (state.doors == DoorState.OPEN || state.doors == DoorState.OPENING) {
            state = state.copy(doors = DoorState.CLOSING)
            doorTransitionSeconds = 0.0
            return true
        }
        return false
    }

    fun step(deltaSeconds: Double): TrainState {
        val dt = deltaSeconds.coerceIn(0.001, 0.1)
        var s = state
        val track = trackAt(s.distance)
        val curveLimit = if (abs(track.radius) > 1.0) kotlin.math.sqrt(0.65 * abs(track.radius)) * 3.6 else 200.0
        val speedLimit = min(track.speedLimitKmh, curveLimit).coerceAtLeast(5.0)
        val maxSpeed = speedLimit / 3.6
        val mass = 180_000.0
        val notch = s.powerNotch / 5.0
        val brake = s.brakeNotch / 8.0
        val nextStation = stations.firstOrNull { it.distance >= s.distance - 1.0 }
        val stationGap = nextStation?.let { it.distance - s.distance } ?: Double.POSITIVE_INFINITY
        val stoppingDistance = (s.speedMps * s.speedMps) / (2.0 * 0.65)
        var tractionForce = 150_000.0 * notch * (1.0 - min(0.75, s.speedMps / 55.0))
        var serviceBrakeForce = 260_000.0 * brake
        // Automatic approach brake keeps the train from passing a known station marker.
        if (stationGap > 1.5 && stationGap <= stoppingDistance + 1.0) {
            tractionForce = 0.0
            serviceBrakeForce = max(serviceBrakeForce, 115_000.0)
        } else if (stationGap <= 1.5) {
            // Hold the train at the station instead of re-applying traction.
            tractionForce = 0.0
            serviceBrakeForce = max(serviceBrakeForce, 180_000.0)
        }
        val nextLimit = changes.firstOrNull { it.command.contains("speedlimit") && it.distance > s.distance }
        val upcomingLimitKmh = nextLimit?.values?.firstOrNull()?.toDoubleOrNull()
        if (nextLimit != null && upcomingLimitKmh != null && upcomingLimitKmh < speedLimit) {
            val targetMps = upcomingLimitKmh.coerceAtLeast(5.0) / 3.6
            val requiredDistance = ((s.speedMps * s.speedMps - targetMps * targetMps).coerceAtLeast(0.0)) / (2.0 * 0.65)
            if (nextLimit.distance - s.distance <= requiredDistance + 8.0) {
                tractionForce = 0.0
                serviceBrakeForce = max(serviceBrakeForce, 115_000.0)
            }
        }
        // Door interlock: traction is cut and holding brake is applied while doors are not closed.
        if (s.doors != DoorState.CLOSED) {
            tractionForce = 0.0
            serviceBrakeForce = max(serviceBrakeForce, 180_000.0)
        }
        val rollingResistance = 1_800.0 + 85.0 * s.speedMps
        val gradientForce = mass * 9.80665 * (track.gradePermille / 1000.0)
        var force = tractionForce - serviceBrakeForce - rollingResistance - gradientForce
        if (s.speedMps >= maxSpeed && force > 0.0) force = min(force, -mass * 0.35)
        if (s.signal == Aspect.RED && s.speedMps > 0.0) force = min(force, -serviceBrakeForce.coerceAtLeast(180_000.0))
        val acceleration = (force / mass).coerceIn(-1.2, 1.0)
        var speed = max(0.0, s.speedMps + acceleration * dt)
        if (speed > maxSpeed) speed = maxSpeed
        val proposedDistance = min(routeLengthMeters, s.distance + (s.speedMps + speed) * 0.5 * dt)
        var distance = proposedDistance
        var appliedAcceleration = acceleration
        // A station marker is a hard stop target in this starter simulator.
        // Clamp the final integration step so floating-point/frame timing cannot skip it.
        val reachedStation = nextStation?.takeIf {
            stationGap >= -1.0 && (proposedDistance >= it.distance || (stationGap <= 1.5 && speed < 0.5))
        }
        if (reachedStation != null) {
            distance = reachedStation.distance
            speed = 0.0
            appliedAcceleration = 0.0
        }
        var doors = s.doors
        if (doors == DoorState.OPENING || doors == DoorState.CLOSING) {
            doorTransitionSeconds += dt
            if (doorTransitionSeconds >= 2.0) doors = if (doors == DoorState.OPENING) DoorState.OPEN else DoorState.CLOSED
        }
        val signal = signalAt(distance)
        val atStation = nextStation?.takeIf { abs(it.distance - distance) < 5.0 && speed < 0.5 }
        s = s.copy(
            distance = distance,
            speedMps = speed,
            acceleration = appliedAcceleration,
            doors = doors,
            currentStation = atStation?.name ?: s.currentStation.takeIf {
                s.targetDistance != null && distance <= s.targetDistance + 20.0
            }.orEmpty(),
            signal = signal,
            speedLimitKmh = speedLimit,
            targetDistance = nextStation?.distance,
            elapsedSeconds = s.elapsedSeconds + dt
        )
        state = s
        return s
    }

    fun trackAt(distance: Double): TrackState {
        if (samples.isEmpty()) return TrackState(distance, 0.0, 0.0, 0.0, 0.0, 0.0, 75.0, null)
        val d = distance.coerceIn(0.0, routeLengthMeters)
        val index = (d / SAMPLE_STEP).toInt().coerceIn(0, samples.lastIndex)
        val a = samples[index]
        val b = samples[min(index + 1, samples.lastIndex)]
        val t = ((d - a.distance) / SAMPLE_STEP).coerceIn(0.0, 1.0)
        return TrackState(
            d, lerp(a.x, b.x, t), lerp(a.y, b.y, t), lerp(a.heading, b.heading, t),
            lerp(a.radius, b.radius, t), a.gradePermille, a.speedLimitKmh, a.station ?: b.station
        )
    }

    /** Track centerline samples in world metres. Positive radius curves to the right. */
    private fun buildTrackSamples(length: Double): List<TrackState> {
        val end = max(100.0, length)
        val result = ArrayList<TrackState>((end / SAMPLE_STEP).toInt() + 2)
        var x = 0.0
        var y = 0.0
        var heading = 0.0
        var radius = 0.0
        var grade = 0.0
        var speedLimit = 75.0
        var station: Station? = null
        var changeIndex = 0
        var d = 0.0
        while (d <= end + SAMPLE_STEP) {
            while (changeIndex < changes.size && changes[changeIndex].distance <= d) {
                val c = changes[changeIndex++]
                val v = c.values
                val n0 = v.getOrNull(0)?.toDoubleOrNull()
                when {
                    c.command.contains("curve.begin") -> radius = n0 ?: radius
                    c.command.contains("curve.begintransition") -> radius = n0 ?: radius
                    c.command.contains("curve.end") -> radius = 0.0
                    c.command.contains("gradient.begin") -> grade = n0 ?: grade
                    c.command.contains("gradient.end") -> grade = 0.0
                    c.command.contains("speedlimit") -> speedLimit = (n0 ?: speedLimit).coerceIn(5.0, 200.0)
                    c.command.contains("station") -> {
                        val name = v.firstOrNull()?.trim('"', '\'').orEmpty().ifBlank { "駅" }
                        station = Station(c.distance, name)
                        stations += station!!
                    }
                }
            }
            val k = if (abs(radius) > 0.01) 1.0 / radius else 0.0
            result += TrackState(d, x, y, heading, radius, grade, speedLimit, station)
            val ds = SAMPLE_STEP
            val midHeading = heading + k * ds * 0.5
            x += kotlin.math.sin(midHeading) * ds
            y += grade / 1000.0 * ds
            heading += k * ds
            d += ds
        }
        return result
    }

    private fun signalAt(distance: Double): Aspect {
        if (sectionMarkers.isEmpty()) return Aspect.GREEN
        val next = sectionMarkers.indexOfFirst { it > distance }
        if (next < 0) return Aspect.GREEN
        val distanceToNext = sectionMarkers[next] - distance
        return when {
            distanceToNext <= 25.0 -> Aspect.RED
            distanceToNext <= 120.0 -> Aspect.YELLOW
            else -> Aspect.GREEN
        }
    }

    private fun splitArgs(source: String): List<String> {
        val result = mutableListOf<String>()
        var quote: Char? = null
        var depth = 0
        var start = 0
        source.forEachIndexed { i, c ->
            when {
                quote != null && c == quote -> quote = null
                quote == null && (c == '"' || c == '\'') -> quote = c
                quote == null && c == '(' -> depth++
                quote == null && c == ')' -> depth--
                quote == null && c == ',' && depth == 0 -> {
                    result += source.substring(start, i).trim()
                    start = i + 1
                }
            }
        }
        result += source.substring(start).trim()
        return result
    }

    private fun lerp(a: Double, b: Double, t: Double) = a + (b - a) * t

    companion object {
        private const val SAMPLE_STEP = 2.0
    }
}
