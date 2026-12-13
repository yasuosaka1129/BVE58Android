package com.bve.filepicker;

import android.app.Activity;
import android.content.Intent;
import com.unity3d.player.UnityPlayer;

public final class BveDocumentPicker {
    private BveDocumentPicker() { }

    public static void OpenZipPicker(String gameObjectName, String callbackMethod) {
        Activity activity = UnityPlayer.currentActivity;
        if (activity == null) {
            UnityPlayer.UnitySendMessage(gameObjectName, callbackMethod,
                "ERROR:Androidの画面を取得できません。");
            return;
        }
        Intent intent = new Intent(activity, BveDocumentPickerActivity.class);
        intent.putExtra(BveDocumentPickerActivity.EXTRA_GAME_OBJECT, gameObjectName);
        intent.putExtra(BveDocumentPickerActivity.EXTRA_CALLBACK, callbackMethod);
        activity.startActivity(intent);
    }
}
