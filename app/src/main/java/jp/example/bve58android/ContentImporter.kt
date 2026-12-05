package jp.example.bve58android

import android.content.ContentResolver
import android.net.Uri
import java.io.File
import java.nio.charset.Charset
import java.util.zip.ZipInputStream

data class ImportResult(val message: String, val details: String)

class ContentImporter(private val appFiles: File) {
    companion object {
        private const val MAX_UNCOMPRESSED_BYTES = 1_500L * 1024L * 1024L
    }

    fun importZip(resolver: ContentResolver, uri: Uri): ImportResult {
        val target = File(appFiles, "BVEData/Scenarios")
        val parent = target.parentFile
            ?: return ImportResult("読み込み失敗", "保存先を作成できません。")
        val staging = File(parent, "Scenarios.importing")
        val backup = File(parent, "Scenarios.backup")
        if (!parent.exists() && !parent.mkdirs()) {
            return ImportResult("読み込み失敗", "保存先フォルダを作成できません。")
        }
        // 前回の入れ替え中にアプリが終了していた場合、退避データを先に復元する。
        if (!target.exists() && backup.exists() && !backup.renameTo(target)) {
            return ImportResult("読み込み失敗", "前回のデータを復元できませんでした。")
        }
        staging.deleteRecursively()
        if (!staging.mkdirs()) {
            return ImportResult("読み込み失敗", "一時保存フォルダを作成できません。")
        }

        var count = 0
        var totalBytes = 0L
        try {
            val input = resolver.openInputStream(uri)
                ?: throw IllegalStateException("ファイルを開けませんでした。")
            // BVEデータのZIPでは日本語ファイル名にWindows系文字コードが使われる場合がある。
            // UTF-8フラグ付きエントリはUTF-8のまま扱われる。
            ZipInputStream(input.buffered(), Charset.forName("MS932")).use { zip ->
                var entry = zip.nextEntry
                while (entry != null) {
                    val normalized = entry.name.replace('\\', '/')
                    val parts = normalized.split('/')
                    if (normalized.startsWith("/") || parts.any { it == ".." } ||
                        Regex("^[A-Za-z]:").containsMatchIn(normalized)) {
                        zip.closeEntry()
                        entry = zip.nextEntry
                        continue
                    }
                    val out = File(staging, normalized).canonicalFile
                    if (!out.toPath().startsWith(staging.canonicalFile.toPath())) {
                        zip.closeEntry()
                        entry = zip.nextEntry
                        continue
                    }
                    if (entry.isDirectory) {
                        out.mkdirs()
                    } else {
                        out.parentFile?.mkdirs()
                        out.outputStream().buffered().use { output ->
                            val buffer = ByteArray(64 * 1024)
                            while (true) {
                                val read = zip.read(buffer)
                                if (read < 0) break
                                totalBytes += read
                                if (totalBytes > MAX_UNCOMPRESSED_BYTES) {
                                    throw IllegalStateException("展開サイズが上限（約1.5GB）を超えました。")
                                }
                                output.write(buffer, 0, read)
                            }
                        }
                        count++
                    }
                    zip.closeEntry()
                    entry = zip.nextEntry
                }
            }
        } catch (e: Exception) {
            staging.deleteRecursively()
            return ImportResult("ZIPの読み込みに失敗しました", e.message ?: "不明なエラー")
        }

        // すべて展開できた場合だけ入れ替える。失敗時は従来データを残す。
        backup.deleteRecursively()
        val hadPreviousImport = target.exists()
        if (hadPreviousImport && !target.renameTo(backup)) {
            staging.deleteRecursively()
            return ImportResult("取り込み失敗", "既存データを一時退避できませんでした。")
        }
        if (!staging.renameTo(target)) {
            if (hadPreviousImport) backup.renameTo(target)
            staging.deleteRecursively()
            return ImportResult("取り込み失敗", "新しいデータを保存先へ反映できませんでした。")
        }
        backup.deleteRecursively()

        return ImportResult(
            "取り込み完了：${count}ファイル（${totalBytes / (1024 * 1024)} MB）",
            BveDataScanner.scan(target)
        )
    }
}
