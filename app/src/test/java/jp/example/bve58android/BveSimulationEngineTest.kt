package jp.example.bve58android

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

class BveSimulationEngineTest {
    @Test
    fun trainStopsAtStationAndDoesNotPassMarker() {
        val scenario = File("test-scenario.txt")
        val stationEvent = BveRouteEngine.RouteEvent(
            distance = 100.0,
            command = "Station",
            category = BveRouteEngine.Category.STATION,
            arguments = "Station('Test Station')",
            source = "test.map",
            line = 1
        )
        val route = BveRouteEngine.RouteDocument(
            title = "Test",
            scenarioFile = scenario,
            mapFiles = emptyList(),
            events = listOf(stationEvent),
            diagnostics = emptyList(),
            lengthMeters = 500.0
        )
        val engine = BveSimulationEngine(route)
        engine.setPower(5)

        repeat(20_000) {
            engine.step(0.1)
            if (engine.train.distance >= 100.0) return@repeat
        }

        assertEquals(100.0, engine.train.distance, 0.0001)
        assertEquals(0.0, engine.train.speedMps, 0.0001)

        repeat(20) { engine.step(0.1) }
        assertEquals(100.0, engine.train.distance, 0.0001)
        assertEquals(0.0, engine.train.speedMps, 0.0001)
    }
}
