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

class MainActivity : ComponentActivity() {
    private lateinit var status: TextView
    private lateinit var details: TextView
    private lateinit var importer: ContentImporter

    private val openArchive = registerForActivityResult(
        ActivityResultContracts.OpenDocument()
    ) { uri ->
        if (uri == null) return@registerForActivityResult
        status.text = "データを取り込み中..."
        Thread {
            val result = importer.importZip(contentResolver, uri)
            runOnUiThread {
                status.text = result.message
                details.text = result.details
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
            addView(details, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        }
        setContentView(ScrollView(this).apply { addView(content) })
    }
}
