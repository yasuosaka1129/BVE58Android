package com.bve.filepicker;

import android.app.Activity;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.os.Bundle;
import android.provider.OpenableColumns;
import com.unity3d.player.UnityPlayer;
import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;

public final class BveDocumentPickerActivity extends Activity {
    static final String EXTRA_GAME_OBJECT = "bve_game_object";
    static final String EXTRA_CALLBACK = "bve_callback";
    private static final int REQUEST_OPEN_DOCUMENT = 7314;
    private static final long MAX_COPY_BYTES = 2L * 1024L * 1024L * 1024L;
    private String gameObjectName;
    private String callbackMethod;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        gameObjectName = getIntent().getStringExtra(EXTRA_GAME_OBJECT);
        callbackMethod = getIntent().getStringExtra(EXTRA_CALLBACK);
        Intent picker = new Intent(Intent.ACTION_OPEN_DOCUMENT);
        picker.addCategory(Intent.CATEGORY_OPENABLE);
        picker.setType("*/*");
        picker.putExtra(Intent.EXTRA_MIME_TYPES, new String[] {
            "application/zip", "application/x-zip-compressed", "application/octet-stream"
        });
        picker.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
        try {
            startActivityForResult(picker, REQUEST_OPEN_DOCUMENT);
        } catch (Exception error) {
            finishWith("ERROR:ファイル選択画面を起動できません: " + error.getMessage());
        }
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode != REQUEST_OPEN_DOCUMENT) return;
        if (resultCode != RESULT_OK || data == null || data.getData() == null) {
            finishWith("CANCELLED");
            return;
        }

        Uri uri = data.getData();
        try {
            String displayName = queryDisplayName(uri);
            String safeName = displayName.replaceAll("[^A-Za-z0-9._-]", "_");
            if (!safeName.toLowerCase().endsWith(".zip")) safeName += ".zip";
            File destination = new File(getCacheDir(),
                "bve_import_" + System.nanoTime() + "_" + safeName);
            long copied = 0L;
            try (InputStream input = getContentResolver().openInputStream(uri);
                 FileOutputStream output = new FileOutputStream(destination)) {
                if (input == null) throw new IllegalStateException("ファイルを開けません。");
                byte[] buffer = new byte[81920];
                int count;
                while ((count = input.read(buffer)) != -1) {
                    copied += count;
                    if (copied > MAX_COPY_BYTES)
                        throw new IllegalStateException("ZIPファイルが2GBの上限を超えています。");
                    output.write(buffer, 0, count);
                }
            }
            finishWith(destination.getAbsolutePath());
        } catch (Exception error) {
            finishWith("ERROR:" + error.getMessage());
        }
    }

    private String queryDisplayName(Uri uri) {
        Cursor cursor = null;
        try {
            cursor = getContentResolver().query(uri, null, null, null, null);
            if (cursor != null && cursor.moveToFirst()) {
                int index = cursor.getColumnIndex(OpenableColumns.DISPLAY_NAME);
                if (index >= 0) {
                    String name = cursor.getString(index);
                    if (name != null && name.length() > 0) return name;
                }
            }
        } catch (Exception ignored) {
        } finally {
            if (cursor != null) cursor.close();
        }
        return "route.zip";
    }

    private void finishWith(final String value) {
        if (gameObjectName != null && callbackMethod != null) {
            UnityPlayer.UnitySendMessage(gameObjectName, callbackMethod, value);
        }
        finish();
    }
}
