package com.bve58android.unity;

import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;

import com.unity3d.player.UnityPlayer;
import com.unity3d.player.UnityPlayerActivity;

/**
 * Unity launcher activity that returns a persisted, read-only SAF tree URI
 * to the BVE scenario-selection MonoBehaviour.
 */
public final class BveSafUnityPlayerActivity extends UnityPlayerActivity {
    private static final int REQUEST_SCENARIOS_TREE = 5841;
    private static final String UNITY_GAME_OBJECT = "BVE World Runtime";

    public static boolean openScenariosFolderPicker() {
        final android.app.Activity activity = UnityPlayer.currentActivity;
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

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode != REQUEST_SCENARIOS_TREE) return;

        if (resultCode != RESULT_OK || data == null || data.getData() == null) {
            UnityPlayer.UnitySendMessage(
                    UNITY_GAME_OBJECT, "OnSafFolderPickerCancelled", "");
            return;
        }

        Uri treeUri = data.getData();
        int grantedFlags = data.getFlags() & Intent.FLAG_GRANT_READ_URI_PERMISSION;
        try {
            getContentResolver().takePersistableUriPermission(treeUri, grantedFlags);
            UnityPlayer.UnitySendMessage(
                    UNITY_GAME_OBJECT, "OnSafFolderSelected", treeUri.toString());
        } catch (SecurityException exception) {
            UnityPlayer.UnitySendMessage(
                    UNITY_GAME_OBJECT, "OnSafFolderPickerFailed",
                    "フォルダーの読み取り権限を保存できませんでした。もう一度選択してください。");
        }
    }
}
