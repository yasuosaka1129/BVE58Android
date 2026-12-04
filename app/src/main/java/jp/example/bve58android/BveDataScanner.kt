package jp.example.bve58android

import java.io.File

object BveDataScanner {
    fun scan(root: File): String = BvePackageAnalyzer.analyze(root)
}

object BvePackageAnalyzer {
    private val includeRegex = Regex("""(?i)\binclude\s*['"]([^'"]+)['"]""")
    private val assignmentRegex = Regex("""(?im)^\s*([A-Za-z][A-Za-z0-9_]*)\s*=\s*(.*?)\s*$""")
    private val callRegex = Regex("""(?i)([A-Za-z_$#][A-Za-z0-9_$#\[\]'.]*)\s*\.\s*([A-Za-z][A-Za-z0-9_]*)\s*\(""")

    fun analyze(root: File): String {
        val all = root.walkTopDown().filter { it.isFile }.toList()
        val scenarios = all.filter { file ->
            file.extension.equals("txt", true) &&
                runCatching { readText(file).lineSequence().firstOrNull()?.trim()?.startsWith("BveTs Scenario", true) == true }.getOrDefault(false)
        }
        val maps = all.filter { file ->
            file.extension.equals("map", true) ||
                (file.extension.equals("txt", true) && runCatching {
                    readText(file).lineSequence().firstOrNull()?.trim()?.startsWith("BveTs Map", true) == true
                }.getOrDefault(false))
        }
        val dlls = all.filter { it.extension.equals("dll", true) }
        val xModels = all.filter { it.extension.equals("x", true) }
        val textures = all.filter { it.extension.lowercase() in setOf("dds", "png", "jpg", "jpeg") }
        val wavs = all.filter { it.extension.equals("wav", true) }

        val out = mutableListOf<String>()
        out += "BVEデータ予備解析"
        out += "================"
        out += "総ファイル数: ${all.size}"
        out += "シナリオ候補: ${scenarios.size}"
        out += "Mapファイル（.map / BveTs Map形式）: ${maps.size}"
        out += "3Dモデル(.x): ${xModels.size}"
        out += "テクスチャ: ${textures.size}"
        out += "音声(.wav): ${wavs.size}"
        out += "Windows DLL: ${dlls.size}"
        out += ""
        out += "シナリオ:"
        scenarios.sortedBy { it.name }.forEach { scenario ->
            out += ""
            out += "・${scenario.name}"
            out += scenarioSummary(root, scenario)
        }
        out += ""
        out += "互換性上の注意:"
        out += "・Windows DLLプラグインはAndroid上で直接実行できません。機能ごとの代替実装が必要です。"
        out += "・.xモデルとDDSテクスチャはAndroid描画用形式への変換または専用読み込み処理が必要です。"
        out += "・この画面はファイル構成の予備解析です。全命令の実行互換性を保証するものではありません。"
        return out.joinToString("\n")
    }

    private fun scenarioSummary(root: File, scenario: File): List<String> {
        val lines = readText(scenario).lines()
        val values = assignmentRegex.findAll(lines.joinToString("\n"))
            .associate { it.groupValues[1].lowercase() to it.groupValues[2].trim() }
        val routeRefs = splitReferences(values["route"].orEmpty())
        val vehicleRefs = splitReferences(values["vehicle"].orEmpty())
        val out = mutableListOf<String>()
        out += "  Title: ${values["title"] ?: "(未設定)"}"
        out += "  Route参照: ${routeRefs.size}件"
        val visited = linkedSetOf<File>()
        routeRefs.forEach { ref ->
            val file = resolve(scenario.parentFile, ref)
            if (file != null && file.isFile) {
                out += "    - ${ref.replace('\\', '/')}"
                collectIncludes(file, visited, 0)
            } else {
                out += "    - ${ref.replace('\\', '/')} [見つかりません]"
            }
        }
        val mapFiles = visited.filter { it.isFile && it.extension.equals("txt", true) }
            .filter { runCatching { readText(it).lineSequence().firstOrNull()?.trim()?.startsWith("BveTs Map", true) == true }.getOrDefault(false) }
        out += "  Include先ファイル: ${visited.size}件（Map形式 ${mapFiles.size}件）"
        if (mapFiles.isNotEmpty()) {
            val counts = mutableMapOf<String, Int>()
            mapFiles.forEach { map ->
                callRegex.findAll(readText(map)).forEach { m ->
                    val command = "${m.groupValues[1]}.${m.groupValues[2]}"
                    counts[command] = (counts[command] ?: 0) + 1
                }
            }
            val important = counts.filterKeys {
                val key = it.lowercase()
                key.contains("curve.") || key.contains("gradient.") ||
                    key.contains("speedlimit.") || key.contains("station.") ||
                    key.contains("structure.") || key.contains("repeater.") ||
                    key.contains("track.") || key.contains("section.") ||
                    key.contains("beacon.")
            }.toSortedMap()
            out += "  線路・景観命令の検出数:"
            important.entries.sortedByDescending { it.value }.take(12).forEach {
                out += "    ${it.key}: ${it.value}"
            }
        }
        out += "  Vehicle参照: ${vehicleRefs.size}件"
        vehicleRefs.forEach { ref ->
            val file = resolve(scenario.parentFile, ref)
            if (file == null || !file.isFile) {
                out += "    - ${ref.replace('\\', '/')} [見つかりません]"
            } else {
                out += "    - ${ref.replace('\\', '/')}"
                val vehicleLines = readText(file)
                val props = assignmentRegex.findAll(vehicleLines).associate {
                    it.groupValues[1].lowercase() to it.groupValues[2].trim()
                }
                listOf("performancecurve", "parameters", "panel", "sound", "ats32", "ats64").forEach { key ->
                    props[key]?.let { out += "      $key = $it" }
                }
                val dlls = listOf("ats32", "ats64").mapNotNull { props[it] }
                if (dlls.isNotEmpty()) out += "      ※Windowsプラグイン依存。Androidでの代替実装が必要"
            }
        }
        return out
    }

    private fun splitReferences(value: String): List<String> =
        value.split('|').mapNotNull { part ->
            val beforeMultiplier = part.substringBefore('*').trim()
            beforeMultiplier.trim('"', '\'').takeIf { it.isNotBlank() }
        }

    private fun resolve(base: File?, relative: String): File? {
        if (base == null) return null
        val normalized = relative.replace('\\', '/')
        if (normalized.startsWith("/") || normalized.split('/').any { it == ".." }) return null
        return File(base, normalized).canonicalFile
    }

    private fun collectIncludes(file: File, visited: MutableSet<File>, depth: Int) {
        if (depth > 20) return
        val canonical = runCatching { file.canonicalFile }.getOrNull() ?: return
        if (!visited.add(canonical)) return
        val text = runCatching { readText(canonical) }.getOrNull() ?: return
        includeRegex.findAll(text).forEach { match ->
            val child = resolve(canonical.parentFile, match.groupValues[1]) ?: return@forEach
            if (child.isFile) collectIncludes(child, visited, depth + 1)
        }
    }

    private fun readText(file: File): String {
        val bytes = file.readBytes()
        if (bytes.size >= 3 && bytes[0] == 0xEF.toByte() &&
            bytes[1] == 0xBB.toByte() && bytes[2] == 0xBF.toByte()) {
            return bytes.toString(Charsets.UTF_8).removePrefix("\uFEFF")
        }
        val utf8 = runCatching {
            Charsets.UTF_8.newDecoder().decode(java.nio.ByteBuffer.wrap(bytes)).toString()
        }.getOrNull()
        return utf8 ?: String(bytes, charset("Shift_JIS"))
    }
}
