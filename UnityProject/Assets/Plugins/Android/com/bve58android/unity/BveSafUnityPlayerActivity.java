package com.bve58android.unity;

import android.content.Intent;
import android.content.ContentResolver;
import android.net.Uri;
import java.io.BufferedInputStream;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;

import com.unity3d.player.UnityPlayerForGameActivity;
import com.unity3d.player.UnityPlayerGameActivity;

/**
 * Custom Unity 6 GameActivity entry point for the Android SAF folder picker.
 * Kept as a Unity Java source plug-in so it compiles in unityLibrary alongside
 * UnityPlayerGameActivity, avoiding a nested Gradle module dependency cycle.
 */
public final class BveSafUnityPlayerActivity extends UnityPlayerGameActivity {
    private static final int REQUEST_SCENARIOS_TREE = 5841;
    private static final String UNITY_GAME_OBJECT = "BVE World Runtime";

    public static boolean openScenariosFolderPicker() {
        final android.app.Activity activity =
                UnityPlayerForGameActivity.currentActivity;
        if (activity == null) return false;

        activity.runOnUiThread(new Runnable() {
            @Override
            public void run() {
                Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT_TREE);
                intent.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION
                        | Intent.FLAG_GRANT_PERSISTABLE_URI_PERMISSION
                        | Intent.FLAG_GRANT_PREFIX_URI_PERMISSION);
                activity.startActivityForResult(intent, REQUEST_SCENARIOS_TREE);
            }
        });
        return true;
    }

    /**
     * Reads a SAF document using buffered Java I/O. Returning one byte[] keeps
     * per-byte stream operations out of the Unity/JNI bridge; the old C# loop
     * crossed JNI once for every byte and became extremely slow on route files.
     */
    public static byte[] readDocumentBytes(String documentUriString)
            throws IOException {
        final android.app.Activity activity =
                UnityPlayerForGameActivity.currentActivity;
        if (activity == null) {
            throw new IOException("Unity の Android Activity が利用できません。");
        }
        if (documentUriString == null || documentUriString.length() == 0) {
            throw new IOException("SAF document URI が空です。");
        }

        Uri documentUri = Uri.parse(documentUriString);
        ContentResolver resolver = activity.getContentResolver();
        try (InputStream input = new BufferedInputStream(
                     resolver.openInputStream(documentUri), 64 * 1024);
             ByteArrayOutputStream output = new ByteArrayOutputStream()) {
            if (input == null) {
                throw new IOException("SAF document を開けません: " + documentUriString);
            }
            byte[] buffer = new byte[64 * 1024];
            int total = 0;
            int count;
            while ((count = input.read(buffer)) != -1) {
                total += count;
                if (total > 536870912) {
                    throw new IOException("SAF document exceeds 512 MB.");
                }
                output.write(buffer, 0, count);
            }
            return output.toByteArray();
        }
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode != REQUEST_SCENARIOS_TREE) return;

        if (resultCode != RESULT_OK || data == null || data.getData() == null) {
            UnityPlayerForGameActivity.UnitySendMessage(
                    UNITY_GAME_OBJECT, "OnSafFolderPickerCancelled", "");
            return;
        }

        Uri treeUri = data.getData();
        int grantedFlags = data.getFlags() & Intent.FLAG_GRANT_READ_URI_PERMISSION;
        try {
            getContentResolver().takePersistableUriPermission(treeUri, grantedFlags);
            UnityPlayerForGameActivity.UnitySendMessage(
                    UNITY_GAME_OBJECT, "OnSafFolderSelected", treeUri.toString());
        } catch (SecurityException exception) {
            UnityPlayerForGameActivity.UnitySendMessage(
                    UNITY_GAME_OBJECT, "OnSafFolderPickerFailed",
                    "フォルダーの読み取り権限を保存できませんでした。もう一度選択してください。");
        }
    }
}
