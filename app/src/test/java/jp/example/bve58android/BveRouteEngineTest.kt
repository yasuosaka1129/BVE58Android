package jp.example.bve58android

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder

class BveRouteEngineTest {
    @get:Rule
    val temporaryFolder = TemporaryFolder()

    @Test
    fun sameMapCanBeIncludedAtDifferentDistances() {
        val root = temporaryFolder.newFolder("scenario")
        root.resolve("scenario.txt").writeText(
            "BveTs Scenario\nTitle = Include Test\nRoute = main.map\n"
        )
        root.resolve("main.map").writeText(
            "BveTs Map 2.02:UTF-8\n0, Include(\"part.map\")\n100, Include(\"part.map\")\n"
        )
        root.resolve("part.map").writeText(
            "BveTs Map 2.02:UTF-8\n0, Structure.Load(0, \"test.x\")\n"
        )

        val route = BveRouteEngine.loadScenario(root.resolve("scenario.txt"))

        assertEquals(2, route.events.size)
        assertEquals(listOf(0.0, 100.0), route.events.map { it.distance })
        assertEquals(2, route.mapFiles.size)
        assertTrue(route.diagnostics.isEmpty())
    }

    @Test
    fun includeCycleIsReportedInsteadOfRecursingForever() {
        val root = temporaryFolder.newFolder("cycle")
        root.resolve("scenario.txt").writeText(
            "BveTs Scenario\nTitle = Cycle Test\nRoute = main.map\n"
        )
        root.resolve("main.map").writeText(
            "BveTs Map 2.02:UTF-8\n0, Include(\"main.map\")\n"
        )

        val route = BveRouteEngine.loadScenario(root.resolve("scenario.txt"))

        assertTrue(route.diagnostics.any { it.contains("循環参照") })
    }
}
