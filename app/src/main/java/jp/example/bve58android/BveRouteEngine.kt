package jp.example.bve58android

import java.io.File
import java.nio.ByteBuffer
import java.nio.charset.Charset
import kotlin.math.max

/**
 * Incremental BVE map interpreter.
 * It parses route events into a neutral model; it does not execute arbitrary scripts or DLLs.
 */
object BveRouteEngine {
    data class RouteEvent(
        val distance: Double,
        val command: String,
        val category: Category,
        val arguments: String,
        val source: String,
        val line: Int
    )

    enum class Category {
        CURVE, GRADIENT, STATION, SIGNAL, SPEED_LIMIT, TRACK, STRUCTURE,
        SOUND, BEACON, SECTION, INCLUDE, OTHER
    }

    data class RouteDocument(
        val title: String,
        val scenarioFile: File,
        val mapFiles: List<File>,
        val events: List<RouteEvent>,
        val diagnostics: List<String>,
        val lengthMeters: Double
    ) {
        fun eventsBetween(fromMeters: Double, toMeters: Double): List<RouteEvent> =
            events.filter { it.distance >= fromMeters && it.distance <= toMeters }
    }

    private val scenarioValue = Regex("""(?im)^\s*(Route|Title)\s*=\s*(.*?)\s*$""")
    private val includeCall = Regex("""(?i)\bInclude\s*\(\s*["']([^"']+)["']\s*\)""")
    private val categoryRules = listOf(
        Category.CURVE to Regex("""(?i)\bCurve\b"""),
        Category.GRADIENT to Regex("""(?i)\bGradient\b"""),
        Category.STATION to Regex("""(?i)\bStation\b"""),
        Category.SIGNAL to Regex("""(?i)\bSignal\b"""),
        Category.SPEED_LIMIT to Regex("""(?i)\bSpeedLimit\b"""),
        Category.STRUCTURE to Regex("""(?i)\bStructure\b"""),
        Category.SOUND to Regex("""(?i)\bSound\b"""),
        Category.BEACON to Regex("""(?i)\bBeacon\b"""),
        Category.SECTION to Regex("""(?i)\bSection\b"""),
        Category.TRACK to Regex("""(?i)\bTrack\b""")
    )

    fun loadScenario(scenario: File): RouteDocument {
        val diagnostics = mutableListOf<String>()
        val scenarioText = runCatching { readText(scenario) }.getOrElse {
            return RouteDocument(scenario.nameWithoutExtension, scenario, emptyList(), emptyList(),
                listOf("シナリオを読み込めません: ${it.message}"), 0.0)
        }
        val fields = scenarioValue.findAll(scenarioText).associate {
            it.groupValues[1].lowercase() to it.groupValues[2].trim().trim('"', '\'')
        }
        val title = fields["title"].orEmpty().ifBlank { scenario.nameWithoutExtension }
        val routeValue = fields["route"].orEmpty()
        if (routeValue.isBlank()) {
            diagnostics += "ScenarioにRoute指定がありません。"
            return RouteDocument(title, scenario, emptyList(), emptyList(), diagnostics, 0.0)
        }

        val root = scenario.parentFile?.canonicalFile ?: scenario.absoluteFile.parentFile
        val routeRefs = routeValue.split('|').map { it.substringBefore('*').trim().trim('"', '\'') }
            .filter { it.isNotBlank() }
        val mapFiles = linkedSetOf<File>()
        val events = mutableListOf<RouteEvent>()
        val visited = mutableSetOf<String>()
        routeRefs.forEach { ref ->
            val map = resolve(root, ref)
            if (map == null || !map.isFile) {
                diagnostics += "Routeファイルが見つかりません: $ref"
            } else {
                parseMap(map, 0.0, visited, mapFiles, events, diagnostics, 0)
            }
        }
        // Kotlin's sortedBy is stable: events at the same distance retain source/include order.
        val sorted = events.sortedBy { it.distance }
        return RouteDocument(title, scenario, mapFiles.toList(), sorted, diagnostics,
            sorted.maxOfOrNull { it.distance } ?: 0.0)
    }

    private fun parseMap(
        file: File,
        offset: Double,
        visited: MutableSet<String>,
        mapFiles: MutableSet<File>,
        events: MutableList<RouteEvent>,
        diagnostics: MutableList<String>,
        depth: Int
    ) {
        if (depth > 64) {
            diagnostics += "Includeの階層が上限を超えました: ${file.name}"
            return
        }
        val canonical = runCatching { file.canonicalFile }.getOrNull() ?: return
        // visited is the active recursion stack, not a global "ever seen" set.
        // The same Map may legitimately be included again at a different offset.
        if (!visited.add(canonical.path)) {
            diagnostics += "Includeの循環参照を検出しました: ${canonical.name}"
            return
        }
        mapFiles += canonical
        try {
            val lines = runCatching { readText(canonical).lines() }.getOrElse {
                diagnostics += "Mapを読み込めません: ${canonical.name}"
                return
            }

            lines.forEachIndexed { index, original ->
                val line = stripComment(original).trim()
                if (line.isBlank() || line.startsWith(";")) return@forEachIndexed
                val comma = findOutsideQuotes(line, ',')
                if (comma < 0) {
                    // BVE map header and legacy standalone directives are ignored here.
                    return@forEachIndexed
                }
                val distanceText = line.substring(0, comma).trim()
                val localDistance = distanceText.toDoubleOrNull()
                if (localDistance == null || !localDistance.isFinite()) {
                    diagnostics += "${canonical.name}:${index + 1} 距離指定を解析できません: $distanceText"
                    return@forEachIndexed
                }
                if (localDistance < 0.0) {
                    diagnostics += "${canonical.name}:${index + 1} 負の距離指定は現在サポートしていません: $distanceText"
                    return@forEachIndexed
                }
                val distance = localDistance + offset
                if (!distance.isFinite()) {
                    diagnostics += "${canonical.name}:${index + 1} 距離計算が範囲外です。"
                    return@forEachIndexed
                }
                val commandText = line.substring(comma + 1).trim()
                splitCommands(commandText).forEach { command ->
                    val include = includeCall.find(command)
                    if (include != null) {
                        val child = resolve(canonical.parentFile, include.groupValues[1])
                        if (child == null || !child.isFile) {
                            diagnostics += "${canonical.name}:${index + 1} Include先が見つかりません: ${include.groupValues[1]}"
                        } else {
                            parseMap(child, distance, visited, mapFiles, events, diagnostics, depth + 1)
                        }
                    } else {
                        val name = command.substringBefore('(').substringBefore('=').trim()
                        if (name.isNotBlank()) {
                            events += RouteEvent(distance, name, classify(name), command, canonical.path, index + 1)
                        }
                    }
                }
            }
        } finally {
            visited.remove(canonical.path)
        }
    }

    private fun classify(command: String): Category =
        categoryRules.firstOrNull { it.second.containsMatchIn(command) }?.first ?: Category.OTHER

    private fun splitCommands(source: String): List<String> {
        val result = mutableListOf<String>()
        var quote: Char? = null
        var depth = 0
        var start = 0
        source.forEachIndexed { i, c ->
            if (quote != null) {
                if (c == quote && (i == 0 || source[i - 1] != '\\')) quote = null
            } else when (c) {
                '"', '\'' -> quote = c
                '(' -> depth++
                ')' -> depth = max(0, depth - 1)
                ';' -> if (depth == 0) {
                    source.substring(start, i).trim().takeIf { it.isNotEmpty() }?.let(result::add)
                    start = i + 1
                }
            }
        }
        source.substring(start).trim().takeIf { it.isNotEmpty() }?.let(result::add)
        return result
    }

    private fun stripComment(source: String): String {
        // Semicolons separate BVE map commands; only strip // comments here.
        var quote: Char? = null
        var i = 0
        while (i < source.length) {
            val c = source[i]
            if (quote != null) {
                if (c == quote && (i == 0 || source[i - 1] != '\\')) quote = null
            } else {
                when (c) {
                    '"', '\'' -> quote = c
                    '/' -> if (i + 1 < source.length && source[i + 1] == '/') {
                        return source.substring(0, i)
                    }
                }
            }
            i++
        }
        return source
    }

    private fun findOutsideQuotes(source: String, target: Char): Int {
        var quote: Char? = null
        source.forEachIndexed { i, c ->
            if (quote != null) {
                if (c == quote && (i == 0 || source[i - 1] != '\\')) quote = null
            } else when (c) {
                '"', '\'' -> quote = c
                target -> return i
            }
        }
        return -1
    }

    private fun resolve(base: File?, relative: String): File? {
        if (base == null || relative.isBlank()) return null
        val normalized = relative.replace('\\', '/')
        if (normalized.startsWith("/") || normalized.split('/').any { it == ".." }) return null
        return runCatching {
            File(base, normalized).canonicalFile.takeIf { it.toPath().startsWith(base.canonicalFile.toPath()) }
        }.getOrNull()
    }

    private fun readText(file: File): String {
        val bytes = file.readBytes()
        if (bytes.size >= 3 && bytes[0] == 0xEF.toByte() &&
            bytes[1] == 0xBB.toByte() && bytes[2] == 0xBF.toByte()) {
            return String(bytes, Charsets.UTF_8).removePrefix("\uFEFF")
        }
        val utf8 = runCatching {
            Charsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(bytes)).toString()
        }.getOrNull()
        return utf8 ?: String(bytes, Charset.forName("MS932"))
    }
}
