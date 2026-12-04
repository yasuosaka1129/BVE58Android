package jp.example.bve58android

import androidx.activity.ComponentActivity
import android.os.Bundle
import android.view.Gravity
import android.view.ViewGroup
import android.widget.Button
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import androidx.activity.result.contract.ActivityResultContracts
import androidx.core.view.setPadding
import java.io.File
import java.nio.charset.Charset

class MainActivity : ComponentActivity() {
    private lateinit var status: TextView
    private lateinit var details: TextView
    private lateinit var scenarioList: LinearLayout
    private lateinit var importer: ContentImporter

    private val openArchive = registerForActivityResult(
        ActivityResultContracts.OpenDocument()
    ) { uri ->
        if (uri == null) return@registerForActivityResult
        status.text = "データを取り込み中..."
        scenarioList.removeAllViews()
        Thread {
            val result = importer.importZip(contentResolver, uri)
            runOnUiThread {
                status.text = result.message
                details.text = result.details
                showScenarioChoices(File(filesDir, "content/imported"))
            }
        }.start()
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        importer = ContentImporter(filesDir)

        val title = TextView(this).apply {
            text = "BVE 5.8 Android Simulator"
            textSize = 24f
            gravity = Gravity.CENTER
            setPadding(16)
        }
        status = TextView(this).apply {
            text = "BVEデータのZIPファイルを読み込んでください。"
            textSize = 16f
            setPadding(12)
        }
        val importButton = Button(this).apply {
            text = "路線・車両データをZIPから読み込む"
            setOnClickListener {
                openArchive.launch(arrayOf("application/zip", "application/octet-stream"))
            }
        }
        val scenarioHeading = TextView(this).apply {
            text = "運転するシナリオを選択"
            textSize = 20f
            setPadding(12)
        }
        scenarioList = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
        }
        details = TextView(this).apply {
            textSize = 14f
            setPadding(12)
            text = "読み込み結果がここに表示されます。"
        }

        val content = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(18)
            addView(title, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
            addView(importButton, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
            addView(status, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
            addView(scenarioHeading, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
            addView(scenarioList, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
            addView(details, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        }
        setContentView(ScrollView(this).apply { addView(content) })
    }

    private fun showScenarioChoices(root: File) {
        scenarioList.removeAllViews()
        val scenarios = root.walkTopDown().filter { file ->
            file.isFile && file.extension.equals("txt", true) &&
                runCatching {
                    readBveText(file).lineSequence().firstOrNull()?.trim()
                        ?.startsWith("BveTs Scenario", true) == true
                }.getOrDefault(false)
        }.sortedBy { it.name }.toList()

        if (scenarios.isEmpty()) {
            scenarioList.addView(TextView(this).apply {
                text = "シナリオが見つかりませんでした。"
                setPadding(12)
            })
            return
        }

        scenarios.forEachIndexed { index, file ->
            val titleValue = runCatching {
                Regex("""(?im)^\\s*Title\\s*=\\s*(.*?)\\s*$""")
                    .find(readBveText(file))?.groupValues?.get(1)?.trim()
            }.getOrNull().orEmpty().ifBlank { file.name }

            scenarioList.addView(Button(this).apply {
                text = "${index + 1}. $titleValue"
                textSize = 16f
                isAllCaps = false
                setOnClickListener {
                    status.text = "選択中：$titleValue"
                    details.text = "シナリオファイル：${file.relativeTo(root).invariantSeparatorsPath}\n\n" +
                        "このシナリオを選択しました。\n現在は選択機能まで実装済みです。列車の運転処理・3D描画は次の開発段階で実装します。"
                }
            })
        }
    }

    private fun readBveText(file: File): String {
        val bytes = file.readBytes()
        val utf8 = runCatching {
            Charsets.UTF_8.newDecoder().decode(java.nio.ByteBuffer.wrap(bytes)).toString()
        }.getOrNull()
        return utf8 ?: String(bytes, Charset.forName("MS932"))
    }
}
