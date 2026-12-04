# BVE 5.8 Android Simulator — prototype 0.2.1

Android Studio project scaffold for importing and pre-analyzing BVE scenario ZIP packages.

## Current status
- Select and import a ZIP using Android Storage Access Framework.
- Scan scenario, route include, vehicle, model, texture, audio and Windows DLL references.
- Try UTF-8 and Shift_JIS text decoding.

## Not implemented yet
- Actual train driving / simulation loop.
- Full BVE 5.8 grammar and execution compatibility.
- DirectX `.x` / DDS rendering, vehicle physics, panel and sound engine.
- Windows ATS/BveEx/DetailManager/MotorMaster DLL execution.

This is an early prototype, not a complete BVE-compatible simulator. APK compilation and physical-device testing have not yet been completed.

## Build
Open this project in Android Studio with JDK 17 and Android SDK Platform 35, or run the **Build Android APK** GitHub Actions workflow. A successful workflow uploads a debug APK artifact.

Do not upload route or vehicle packages to this repository. Keep user-provided content on the device and respect the rights holders' redistribution terms.