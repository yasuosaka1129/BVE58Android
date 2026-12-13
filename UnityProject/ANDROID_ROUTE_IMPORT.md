# Unity Android route ZIP import

The Unity route preview scene now adds `BveAndroidRouteImportController` automatically on Android.

## User flow

1. Tap **ZIPファイルを選択** in the Unity preview screen.
2. Android's system document picker opens.
3. Select a BVE route ZIP file.
4. The native picker copies the selected document into the app cache and returns its local path to Unity.
5. Unity safely extracts the ZIP into `Application.persistentDataPath/BVE/Imported`.
6. Select one of the detected BVE Scenario / Map files from the on-screen list.
7. The selected entry point is passed to `BveMapPreviewBootstrap.LoadRoutePreviewFromPath`.

## Implementation

- `BVEFilePicker.androidlib` contains a small Android Activity that uses `ACTION_OPEN_DOCUMENT`; no broad storage permission is requested.
- The document is copied immediately from its content URI to app-private cache storage, so a persisted URI permission is not needed.
- The route installer preserves package-relative paths and validates archive paths, duplicate entries, symbolic links, and actual extracted byte counts.
- Route entry detection is case-insensitive for the `.txt` extension and recognizes BVE Scenario / Map headers.
- The Unity-side controller presents the available entry points and connects the selected file to the existing route preview bootstrap.
- ZIP extraction runs in a background task; the Unity main thread only receives the completed result and updates the UI.

## Important limitations

- This first version imports ZIP packages. It does not yet import loose folders or 7z/RAR archives.
- The picker and route-selection UI use Unity's immediate-mode GUI as a functional prototype.
- The route preview/parser still supports only a subset of BVE 5.8 commands and vehicle behavior.
- The project has not been compiled in Unity Editor or tested on a physical Android device in this environment. The Android plugin integration therefore still requires a Unity Android build and device verification.
