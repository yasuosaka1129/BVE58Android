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

        when (displayMode) {
            DisplayMode.FOLDER -> {
                scenarios.groupBy { it.parentFile?.relativeTo(root)?.invariantSeparatorsPath ?: "" }
                    .toSortedMap().forEach { (folder, files) ->
                        scenarioList.addView(sectionTitle(if (folder.isBlank()) "Scenarios直下" else folder))
                        files.forEach { addScenarioButton(root, it, card = false) }
                    }
            }
            DisplayMode.LIST -> scenarios.forEach { addScenarioButton(root, it, card = false) }
            DisplayMode.CARDS -> scenarios.forEach { addScenarioButton(root, it, card = true) }
        }
        status.text = "${scenarios.size}件のシナリオが見つかりました。表示方法：${when(displayMode) { DisplayMode.FOLDER -> "フォルダ"; DisplayMode.LIST -> "一覧"; DisplayMode.CARDS -> "カード" }}"
    }

    private fun sectionTitle(value: String) = TextView(this).apply {
        text = "📁 $value"
        textSize = 17f
        setTypeface(null, Typeface.BOLD)
        setPadding(12)
    }

    private fun addScenarioButton(root: File, file: File, card: Boolean) {
        val text = readBveText(file)
        val titleValue = Regex("""(?im)^\s*Title\s*=\s*(.*?)\s*$""")
            .find(text)?.groupValues?.get(1)?.trim().orEmpty().ifBlank { file.nameWithoutExtension }
        val relative = file.relativeTo(root).invariantSeparatorsPath
        val thumbnail = findScenarioThumbnail(file, text)
        val row = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(if (card) 12 else 4)
            if (card) {
                background = GradientDrawable().apply {
                    setColor(Color.rgb(238, 242, 246))
                    cornerRadius = 18f
                    setStroke(1, Color.LTGRAY)
                }
            }
        }
        if (thumbnail != null) {
            val image = ImageView(this).apply {
                setImageBitmap(BitmapFactory.decodeFile(thumbnail.absolutePath))
                scaleType = ImageView.ScaleType.CENTER_CROP
                contentDescription = "\${titleValue} のサムネイル"
            }
            row.addView(image, LinearLayout.LayoutParams(if (card) 150 else 92, if (card) 96 else 62).apply { rightMargin = 12 })
        }
        val button = Button(this).apply {
            this.text = if (card) "\${titleValue}\n\${file.parentFile?.name ?: "Scenarios"}  ・  \${relative}" else "\${titleValue}\n\${relative}"
            textSize = if (card) 16f else 14f
            isAllCaps = false
            gravity = Gravity.START or Gravity.CENTER_VERTICAL
            setOnClickListener {
                status.text = "選択中：\${titleValue}"
                details.text = "シナリオ：\${relative}\nサムネイル：\${thumbnail?.name ?: "なし"}\n\n選択しました。現在はシナリオ選択まで実装済みです。列車の運転処理・3D描画は次の開発段階です。"
            }
        }
        row.addView(button, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        val params = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        params.setMargins(2, if (card) 7 else 2, 2, if (card) 7 else 2)
        scenarioList.addView(row, params)
    }

    private fun findScenarioThumbnail(scenario: File, scenarioText: String): File? {
        val imageExtensions = listOf("png", "jpg", "jpeg", "webp", "bmp")
        val declared = Regex("""(?im)^\s*(?:Image|Thumbnail)\s*=\s*["']?([^"'\r\n]+)["']?\s*$""")
            .find(scenarioText)?.groupValues?.get(1)?.trim()
        val candidates = mutableListOf<File>()
        if (!declared.isNullOrBlank()) {
            val normalized = declared.replace('\\', File.separatorChar).replace('/', File.separatorChar)
            candidates += File(scenario.parentFile, normalized)
            candidates += File(scenario.parentFile, normalized.substringAfterLast(File.separatorChar))
        }
        imageExtensions.forEach { ext ->
            candidates += File(scenario.parentFile, "\${scenario.nameWithoutExtension}.\${ext}")
            candidates += File(scenario.parentFile, "thumbnail.\${ext}")
            candidates += File(scenario.parentFile, "preview.\${ext}")
        }
        return candidates.firstOrNull { it.isFile && it.length() > 0L }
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
