package jp.example.bve58android

import android.content.Intent
import android.graphics.Typeface
import android.graphics.Color
import android.graphics.drawable.GradientDrawable
import android.graphics.BitmapFactory
import android.widget.ImageView
import android.os.Bundle
import android.view.Gravity
import android.view.ViewGroup
import android.widget.Button
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import androidx.activity.ComponentActivity
import androidx.activity.result.contract.ActivityResultContracts
import androidx.core.view.setPadding
import androidx.documentfile.provider.DocumentFile
import java.io.File
import java.nio.charset.Charset

class MainActivity : ComponentActivity() {
    private lateinit var status: TextView
    private lateinit var details: TextView
    private lateinit var scenarioList: LinearLayout
    private lateinit var modeButtons: LinearLayout
    private lateinit var importPanel: LinearLayout
    private var importPanelExpanded = true
    private lateinit var importer: ContentImporter
    private var scenarioRoot: File? = null
    private var displayMode = DisplayMode.FOLDER
    private var thumbnailIndexRoot: String? = null
    private var thumbnailIndex: List<File> = emptyList()

    private enum class DisplayMode { FOLDER, LIST, CARDS }

    private val preferences by lazy { getSharedPreferences("bve_settings", MODE_PRIVATE) }

    private val openArchive = registerForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        if (uri == null) return@registerForActivityResult
        status.text = "ZIPデータを取り込み中..."
        scenarioList.removeAllViews()
        Thread {
            val result = importer.importZip(contentResolver, uri)
            val root = File(filesDir, "BVEData/Scenarios")
            runOnUiThread {
                scenarioRoot = root
                thumbnailIndexRoot = null
                status.text = result.message
                details.text = result.details
                showScenarioChoices(root)
            }
        }.start()
    }

    private val openScenariosFolder = registerForActivityResult(ActivityResultContracts.OpenDocumentTree()) { uri ->
        if (uri == null) return@registerForActivityResult
        try {
            contentResolver.takePersistableUriPermission(uri, Intent.FLAG_GRANT_READ_URI_PERMISSION)
        } catch (_: Exception) { }
        preferences.edit().putString("scenarios_tree_uri", uri.toString()).apply()
        importScenariosFolder(uri)
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        importer = ContentImporter(filesDir)

        val title = TextView(this).apply {
            text = "BVE 5.8 Android Simulator"
            textSize = 25f
            gravity = Gravity.CENTER
            setPadding(16)
        }
        val zipButton = Button(this).apply {
            text = "ZIPから路線・車両データを読み込む"
            setOnClickListener { openArchive.launch(arrayOf("application/zip", "application/octet-stream")) }
        }
        val folderButton = Button(this).apply {
            text = "Scenariosフォルダを選択"
            setOnClickListener { openScenariosFolder.launch(null) }
        }
        val refreshButton = Button(this).apply {
            text = "選択済みScenariosフォルダを再読み込み"
            setOnClickListener {
                val saved = preferences.getString("scenarios_tree_uri", null)
                if (saved == null) {
                    status.text = "先にScenariosフォルダを選択してください。"
                } else {
                    importScenariosFolder(android.net.Uri.parse(saved))
                }
            }
        }
        importPanel = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
        importPanel.addView(folderButton, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        importPanel.addView(refreshButton, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        importPanel.addView(zipButton, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        val importPanelToggle = Button(this).apply {
            text = "▼ データ取り込み・フォルダ設定"
            isAllCaps = false
            setOnClickListener {
                importPanelExpanded = !importPanelExpanded
                importPanel.visibility = if (importPanelExpanded) android.view.View.VISIBLE else android.view.View.GONE
                text = if (importPanelExpanded) "▼ データ取り込み・フォルダ設定" else "▶ データ取り込み・フォルダ設定"
            }
        }
        val modeHeading = TextView(this).apply {
            text = "シナリオの表示方法"
            textSize = 19f
            setPadding(8)
        }
        modeButtons = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
        scenarioList = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
        status = TextView(this).apply {
            text = "ScenariosフォルダまたはZIPファイルを選択してください。"
            textSize = 16f
            setPadding(10)
        }
        details = TextView(this).apply {
            text = "読み込んだシナリオがここに表示されます。"
            textSize = 14f
            setPadding(10)
        }

        val content = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(16)
            addView(title, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
            addView(importPanelToggle, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
            addView(importPanel, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
            addView(status, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
            addView(modeHeading, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
            addView(modeButtons, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
            addView(scenarioList, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
            addView(details, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        }
        setContentView(ScrollView(this).apply { addView(content) })
        updateModeButtons()

        // 以前取り込んだシナリオをアプリ起動時に再表示
        val imported = File(filesDir, "BVEData/Scenarios")
        val zipped = File(filesDir, "content/imported")
        val savedRoot = if (imported.exists() && imported.walkTopDown().any { it.isFile }) imported else zipped
        if (savedRoot.exists()) {
            scenarioRoot = savedRoot
            showScenarioChoices(savedRoot)
        }
    }

    private fun importScenariosFolder(uri: android.net.Uri) {
        status.text = "Scenariosフォルダを読み込み中..."
        scenarioList.removeAllViews()
        Thread {
            try {
                val source = DocumentFile.fromTreeUri(this, uri)
                    ?: throw IllegalStateException("選択したフォルダを開けません。")
                val target = File(filesDir, "BVEData/Scenarios")
                target.deleteRecursively()
                target.mkdirs()
                var copied = 0
                fun copyChildren(parent: DocumentFile, destination: File) {
                    parent.listFiles().forEach { child ->
                        val name = child.name ?: return@forEach
                        val safeName = name.replace("/", "_").replace("\\", "_")
                        val out = File(destination, safeName).canonicalFile
                        if (!out.toPath().startsWith(destination.canonicalFile.toPath())) return@forEach
                        if (child.isDirectory) {
                            out.mkdirs()
                            copyChildren(child, out)
                        } else if (child.isFile) {
                            val input = contentResolver.openInputStream(child.uri) ?: return@forEach
                            input.use { stream -> out.outputStream().buffered().use { stream.copyTo(it) } }
                            copied++
                        }
                    }
                }
                copyChildren(source, target)
                runOnUiThread {
                    scenarioRoot = target
                    thumbnailIndexRoot = null
                    status.text = "Scenariosフォルダ取り込み完了：${copied}ファイル"
                    details.text = "元のフォルダ構成を保ってアプリ内に読み込みました。\n次回からは「再読み込み」で更新できます。"
                    showScenarioChoices(target)
                }
            } catch (e: Exception) {
                runOnUiThread { status.text = "フォルダ読み込み失敗：${e.message ?: "不明なエラー"}" }
            }
        }.start()
    }

    private fun updateModeButtons() {
        modeButtons.removeAllViews()
        listOf(
            DisplayMode.FOLDER to "フォルダ",
            DisplayMode.LIST to "一覧",
            DisplayMode.CARDS to "カード"
        ).forEach { (mode, label) ->
            val button = Button(this).apply {
                text = if (displayMode == mode) "✓ $label" else label
                textSize = 13f
                isAllCaps = false
                setOnClickListener {
                    displayMode = mode
                    updateModeButtons()
                    scenarioRoot?.let { showScenarioChoices(it) }
                }
            }
            modeButtons.addView(button, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        }
    }

    private fun showScenarioChoices(root: File) {
        scenarioList.removeAllViews()
        val scenarios = root.walkTopDown().filter { file ->
            file.isFile && file.extension.equals("txt", true) &&
                runCatching {
                    readBveText(file).lineSequence().firstOrNull()?.trim()
                        ?.startsWith("BveTs Scenario", true) == true
                }.getOrDefault(false)
        }.sortedBy { it.relativeTo(root).invariantSeparatorsPath.lowercase() }.toList()

        if (scenarios.isEmpty()) {
            scenarioList.addView(TextView(this).apply {
                text = "シナリオが見つかりませんでした。フォルダ内にBVEのScenarioファイルがあるか確認してください。"
                setPadding(12)
            })
            return
        }

        val images = getThumbnailIndex(root)

        when (displayMode) {
            DisplayMode.FOLDER -> {
                scenarios.groupBy { it.parentFile?.relativeTo(root)?.invariantSeparatorsPath ?: "" }
                    .toSortedMap().forEach { (folder, files) ->
                        scenarioList.addView(sectionTitle(if (folder.isBlank()) "Scenarios直下" else folder))
                        files.forEach { addScenarioButton(root, it, card = false, images = images) }
                    }
            }
            DisplayMode.LIST -> scenarios.forEach { addScenarioButton(root, it, card = false, images = images) }
            DisplayMode.CARDS -> scenarios.forEach { addScenarioButton(root, it, card = true, images = images) }
        }
        status.text = "${scenarios.size}件のシナリオが見つかりました。表示方法：${when(displayMode) { DisplayMode.FOLDER -> "フォルダ"; DisplayMode.LIST -> "一覧"; DisplayMode.CARDS -> "カード" }}"
    }

    private fun sectionTitle(value: String) = TextView(this).apply {
        text = "📁 $value"
        textSize = 17f
        setTypeface(null, Typeface.BOLD)
        setPadding(12)
    }

    private fun addScenarioButton(root: File, file: File, card: Boolean, images: List<File>) {
        val text = readBveText(file)
        val titleValue = Regex("""(?im)^\s*Title\s*=\s*(.*?)\s*$""")
            .find(text)?.groupValues?.get(1)?.trim().orEmpty().ifBlank { file.nameWithoutExtension }
        val relative = file.relativeTo(root).invariantSeparatorsPath
        val thumbnail = findScenarioThumbnail(root, file, images)
        val row = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(if (card) 12 else 4)
            if (card) background = GradientDrawable().apply {
                setColor(Color.rgb(238, 242, 246))
                cornerRadius = 18f
                setStroke(1, Color.LTGRAY)
            }
        }
        if (thumbnail != null) {
            val image = ImageView(this).apply {
                val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
                BitmapFactory.decodeFile(thumbnail.absolutePath, bounds)
                val sample = maxOf(1, maxOf(bounds.outWidth / 480, bounds.outHeight / 320))
                val bitmap = BitmapFactory.decodeFile(thumbnail.absolutePath, BitmapFactory.Options().apply { inSampleSize = sample })
                setImageBitmap(bitmap)
                scaleType = ImageView.ScaleType.CENTER_CROP
                contentDescription = "シナリオのサムネイル"
            }
            row.addView(image, LinearLayout.LayoutParams(if (card) 150 else 92, if (card) 96 else 62).apply { rightMargin = 12 })
        }
        val button = Button(this).apply {
            this.text = if (card) "${titleValue}\n${file.parentFile?.name ?: "Scenarios"} ・ ${relative}" else "${titleValue}\n${relative}"
            textSize = if (card) 16f else 14f
            isAllCaps = false
            gravity = Gravity.START or Gravity.CENTER_VERTICAL
            setOnClickListener {
                status.text = "選択中：${titleValue} / 路線データ解析中..."
                details.text = "シナリオ：${relative}\n路線データを解析しています..."
                Thread {
                    val route = BveRouteEngine.loadScenario(file)
                    val counts = route.events.groupingBy { it.category }.eachCount()
                    val summary = buildString {
                        appendLine("シナリオ：${relative}")
                        appendLine("サムネイル：${thumbnail?.relativeTo(root)?.invariantSeparatorsPath ?: "見つかりません"}")
                        appendLine()
                        appendLine("【路線エンジン解析結果】")
                        appendLine("タイトル：${route.title}")
                        appendLine("Mapファイル：${route.mapFiles.size}件")
                        appendLine("路線イベント：${route.events.size}件")
                        appendLine("解析上の路線距離：約${"%.1f".format(route.lengthMeters)} m")
                        appendLine()
                        appendLine("【命令分類】")
                        BveRouteEngine.Category.values().forEach { category ->
                            val count = counts[category] ?: 0
                            if (count > 0) appendLine("${category.name}：${count}件")
                        }
                        if (route.diagnostics.isNotEmpty()) {
                            appendLine()
                            appendLine("【確認が必要な項目】")
                            route.diagnostics.take(20).forEach { appendLine("・${it}") }
                        }
                        appendLine()
                        appendLine("※現在は命令の読み取り・分類段階です。線路形状の描画や列車の物理計算はこれから実装します。")
                    }
                    runOnUiThread {
                        status.text = "路線エンジン解析完了：${route.events.size}イベント"
                        details.text = summary
                        scenarioList.findViewWithTag<Button>("launch_sim")?.let { scenarioList.removeView(it) }
                        val launch = Button(this@MainActivity).apply {
                            tag = "launch_sim"
                            this.text = "このシナリオで運転シミュレーションを開始"
                            isAllCaps = false
                            setOnClickListener {
                                startActivity(Intent(this@MainActivity, DrivingActivity::class.java)
                                    .putExtra(DrivingActivity.EXTRA_SCENARIO, file.absolutePath))
                            }
                        }
                        scenarioList.addView(launch, LinearLayout.LayoutParams(
                            ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT))
                    }
                }.start()
            }
        }
        row.addView(button, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        val params = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        params.setMargins(2, if (card) 7 else 2, 2, if (card) 7 else 2)
        scenarioList.addView(row, params)
    }

    private fun getThumbnailIndex(root: File): List<File> {
        val key = root.canonicalPath
        if (thumbnailIndexRoot != key) {
            val extensions = setOf("png", "jpg", "jpeg", "webp", "bmp", "gif")
            thumbnailIndex = root.walkTopDown()
                .filter { it.isFile && it.extension.lowercase() in extensions && it.length() > 0L }
                .toList()
            thumbnailIndexRoot = key
        }
        return thumbnailIndex
    }

    private fun findScenarioThumbnail(root: File, scenario: File, images: List<File>): File? {
        if (images.isEmpty()) return null

        val base = scenario.nameWithoutExtension.lowercase()
        val parentName = scenario.parentFile?.name?.lowercase().orEmpty()
        val tokens = (base + " " + parentName)
            .split(Regex("[^a-z0-9ぁ-んァ-ヶ一-龠]+"))
            .filter { it.length >= 2 }
        val scenarioDir = scenario.parentFile?.relativeTo(root)?.invariantSeparatorsPath.orEmpty()

        fun score(image: File): Int {
            val name = image.nameWithoutExtension.lowercase()
            val path = image.relativeTo(root).invariantSeparatorsPath.lowercase()
            var points = 0
            if (name == base) points += 5000
            if (name.contains(base) || base.contains(name)) points += 1800
            if (listOf("thumbnail", "thumb", "preview", "image", "logo").any { name.contains(it) }) points += 180
            tokens.forEach { token ->
                if (name.contains(token)) points += 300
                if (path.contains(token)) points += 100
            }
            val imageDir = image.parentFile?.relativeTo(root)?.invariantSeparatorsPath.orEmpty()
            if (imageDir == scenarioDir) points += 900
            else if (scenarioDir.startsWith(imageDir) || imageDir.startsWith(scenarioDir)) points += 450
            if (image.length() <= 1024L) points -= 100
            return points
        }

        return images.map { it to score(it) }
            .filter { it.second > 0 }
            .maxByOrNull { it.second }?.first
    }

    private fun readBveText(file: File): String {
        val bytes = file.readBytes()
        if (bytes.size >= 3 && bytes[0] == 0xEF.toByte() && bytes[1] == 0xBB.toByte() && bytes[2] == 0xBF.toByte()) {
            return String(bytes, Charsets.UTF_8).removePrefix("\uFEFF")
        }
        val utf8 = runCatching {
            Charsets.UTF_8.newDecoder().decode(java.nio.ByteBuffer.wrap(bytes)).toString()
        }.getOrNull()
        return utf8 ?: String(bytes, Charset.forName("MS932"))
    }
}
