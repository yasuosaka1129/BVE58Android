package jp.example.bve58android

import java.io.File
import java.nio.ByteBuffer
import java.nio.charset.Charset

object BveDataScanner {
    fun scan(root: File): String = BvePackageAnalyzer.analyze(root)
}

object BvePackageAnalyzer {
    private val includeRegex = Regex("""(?i)\binclude\s*['"]([^'"]+)['"]""")
    private val assignmentRegex = Regex("""(?im)^\s*([A-Za-z][A-Za-z0-9_]*)\s*=\s*(.*?)\s*$""")
    private val callRegex = Regex("""(?i)([A-Za-z_$#][A-Za-z0-9_$#\[\]'.]*)\s*\.\s*([A-Za-z][A-Za-z0-9_]*)\s*\(""")
    private val textureExtensions = setOf("dds", "png", "jpg", "jpeg", "bmp", "tga")

    fun analyze(root: File): String {
        val all = root.walkTopDown().filter { it.isFile }.toList()
        // この解析中は同じテキストファイルを一度だけデコードする。
        val textCache = HashMap<String, String>()
        fun text(file: File): String = textCache.getOrPut(file.path) { readText(file) }
        fun hasHeader(file: File, header: String): Boolean =
            runCatching { text(file).lineSequence().firstOrNull()?.trim()?.startsWith(header, true) == true }
                .getOrDefault(false)

        val scenarios = all.asSequence()
            .filter { it.extension.equals("txt", true) }
            .filter { hasHeader(it, "BveTs Scenario") }
            .sortedBy { it.name.lowercase() }.toList()
        val maps = all.count { file ->
            file.extension.equals("map", true) ||
                (file.extension.equals("txt", true) && hasHeader(file, "BveTs Map"))
        }
        val dlls = all.count { it.extension.equals("dll", true) }
        val xModels = all.count { it.extension.equals("x", true) }
        val textures = all.count { it.extension.lowercase() in textureExtensions }
        val wavs = all.count { it.extension.equals("wav", true) }

        val out = mutableListOf<String>()
        out += "BVEデータ予備解析"
        out += "================"
        out += "総ファイル数: ${all.size}"
        out += "シナリオ候補: ${scenarios.size}"
        out += "Mapファイル（.map / BveTs Map形式）: ${maps}"
        out += "3Dモデル(.x): ${xModels}"
        out += "テクスチャ: ${textures}"
        out += "音声(.wav): ${wavs}"
        out += "Windows DLL: ${dlls}"
        out += ""
        out += "シナリオ:"
        scenarios.forEach { scenario ->
            out += ""
            out += "・${scenario.name}"
            out += scenarioSummary(scenario, ::text)
        }
        out += ""
        out += "互換性上の注意:"
        out += "・Windows DLLプラグインはAndroid上で直接実行できません。機能ごとの代替実装が必要です。"
        out += "・.xモデルとDDSテクスチャはAndroid描画用形式への変換または専用読み込み処理が必要です。"
        out += "・この画面はファイル構成の予備解析です。全命令の実行互換性を保証するものではありません。"
        return out.joinToString("\n")
    }

    private fun scenarioSummary(scenario: File, text: (File) -> String): List<String> {
        val values = assignmentRegex.findAll(text(scenario))
            .associate { it.groupValues[1].lowercase() to it.groupValues[2].trim() }
        val routeRefs = splitReferences(values["route"].orEmpty())
        val vehicleRefs = splitReferences(values["vehicle"].orEmpty())
        val out = mutableListOf<String>()
        out += "  Title: ${values["title"] ?: "(未設定)"}"
        out += "  Route参照: ${routeRefs.size}件"
        val visited = linkedSetOf<String>()
        routeRefs.forEach { ref ->
            val file = resolve(scenario.parentFile, ref)
            if (file != null && file.isFile) {
                out += "    - ${ref.replace('\\', '/')}"
                collectIncludes(file, visited, text, 0)
            } else {
                out += "    - ${ref.replace('\\', '/')} [見つかりません]"
            }
        }
        val mapFiles = visited.asSequence().map(::File)
            .filter { it.extension.equals("txt", true) }
            .filter { runCatching { text(it).lineSequence().firstOrNull()?.trim()?.startsWith("BveTs Map", true) == true }.getOrDefault(false) }
            .toList()
        out += "  Include先ファイル: ${visited.size}件（Map形式 ${mapFiles.size}件）"
        if (mapFiles.isNotEmpty()) {
            val counts = mutableMapOf<String, Int>()
            mapFiles.forEach { map ->
                callRegex.findAll(text(map)).forEach { match ->
                    val command = "${match.groupValues[1]}.${match.groupValues[2]}"
                    counts[command] = (counts[command] ?: 0) + 1
                }
            }
            val important = counts.filterKeys { key ->
                listOf("curve.", "gradient.", "speedlimit.", "station.", "structure.",
                    "repeater.", "track.", "section.", "beacon.").any { key.lowercase().contains(it) }
            }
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
                val props = assignmentRegex.findAll(text(file))
                    .associate { it.groupValues[1].lowercase() to it.groupValues[2].trim() }
                listOf("performancecurve", "parameters", "panel", "sound", "ats32", "ats64").forEach { key ->
                    props[key]?.let { out += "      $key = $it" }
                }
                if (listOf("ats32", "ats64").any { props[it] != null }) {
                    out += "      ※Windowsプラグイン依存。Androidでの代替実装が必要"
                }
            }
        }
        return out
    }

    private fun splitReferences(value: String): List<String> =
        value.split('|').mapNotNull { part ->
            part.substringBefore('*').trim().trim('"', '\'').takeIf { it.isNotBlank() }
        }

    private fun resolve(base: File?, relative: String): File? {
        if (base == null) return null
        val normalized = relative.replace('\\', '/')
        if (normalized.startsWith("/") || normalized.split('/').any { it == ".." }) return null
        return runCatching { File(base, normalized).canonicalFile }.getOrNull()
    }

    private fun collectIncludes(
        file: File,
        visited: MutableSet<String>,
        text: (File) -> String,
        depth: Int
    ) {
        if (depth > 64) return
        val canonical = runCatching { file.canonicalFile }.getOrNull() ?: return
        if (!visited.add(canonical.path)) return
        val source = runCatching { text(canonical) }.getOrNull() ?: return
        includeRegex.findAll(source).forEach { match ->
            val child = resolve(canonical.parentFile, match.groupValues[1]) ?: return@forEach
            if (child.isFile) collectIncludes(child, visited, text, depth + 1)
        }
    }

    private fun readText(file: File): String {
        val bytes = file.readBytes()
        if (bytes.size >= 3 && bytes[0] == 0xEF.toByte() &&
            bytes[1] == 0xBB.toByte() && bytes[2] == 0xBF.toByte()) {
            return bytes.toString(Charsets.UTF_8).removePrefix("\uFEFF")
        }
        val utf8 = runCatching {
            Charsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(bytes)).toString()
        }.getOrNull()
        return utf8 ?: String(bytes, Charset.forName("MS932"))
    }
}
