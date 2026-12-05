using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using BVE.Unity.Import;
using UnityEngine;

namespace BVE.Unity
{
    /// <summary>
    /// Simple on-screen Android route importer. Opens the system document picker,
    /// installs the selected ZIP and lets the user choose a Scenario or Map entry.
    /// </summary>
    public sealed class BveAndroidRouteImportController : MonoBehaviour
    {
        private const string Cancelled = "CANCELLED";
        private readonly List<string> routeFiles = new List<string>();
        private readonly HashSet<string> scenarioFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private Vector2 routeScroll;
        private string message = "BVE路線ZIPを選択してください。";
        private string installDirectory = String.Empty;
        private bool pickerOpen;
        private bool installing;
        // The importer is shown on first launch, then hidden after a route loads.
        // It can be opened again from the in-game settings screen.
        private bool showImporter = true;
        private Task<BveRoutePackageInstaller.InstallResult> installTask;

        public void ShowImporter()
        {
            if (!installing && !pickerOpen) showImporter = true;
        }

        public void HideImporter()
        {
            showImporter = false;
        }

        public void OpenZipPicker()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (pickerOpen || installing) return;
            try
            {
                pickerOpen = true;
                using (var picker = new AndroidJavaClass("com.bve.filepicker.BveDocumentPicker"))
                    picker.CallStatic("OpenZipPicker", gameObject.name, "OnZipPicked");
            }
            catch (Exception ex)
            {
                pickerOpen = false;
                message = "ファイル選択画面を開けません: " + ex.Message;
                Debug.LogException(ex, this);
            }
#else
            message = "ZIPファイル選択はAndroid実機で利用できます。";
#endif
        }

        private void Update()
        {
            if (installTask == null || !installTask.IsCompleted) return;

            Task<BveRoutePackageInstaller.InstallResult> completed = installTask;
            installTask = null;
            installing = false;
            if (completed.IsFaulted)
            {
                message = "ZIPの展開に失敗しました: " +
                    (completed.Exception == null ? "不明なエラー" : completed.Exception.GetBaseException().Message);
                return;
            }
            if (completed.IsCanceled)
            {
                message = "ZIPの展開がキャンセルされました。";
                return;
            }
            ShowInstallResult(completed.Result);
        }

        // Called from the Android document-picker activity through UnitySendMessage.
        public void OnZipPicked(string result)
        {
            pickerOpen = false;
            if (String.IsNullOrEmpty(result) || result == Cancelled)
            {
                message = "ファイル選択をキャンセルしました。";
                return;
            }
            if (result.StartsWith("ERROR:", StringComparison.Ordinal))
            {
                message = "ファイル取得エラー: " + result.Substring(6);
                return;
            }

            // Do not leave the previous package's candidates selectable while a new ZIP is importing.
            routeFiles.Clear();
            scenarioFiles.Clear();
            installDirectory = String.Empty;
            routeScroll = Vector2.zero;
            installing = true;
            message = "BVEデータを展開しています...";
            string persistentPath = Application.persistentDataPath;
            installTask = Task.Run(() =>
                BveRoutePackageInstaller.InstallZip(result, persistentPath));
        }

        private void ShowInstallResult(BveRoutePackageInstaller.InstallResult installed)
        {
            if (installed == null || !installed.Success)
            {
                message = installed == null ? "読み込み結果を取得できませんでした。" :
                    "読み込みに失敗しました: " +
                    String.Join(" / ", installed.Diagnostics.ToArray());
                return;
            }

            routeFiles.Clear();
            scenarioFiles.Clear();
            // Scenario files are the intended entry point because they can declare
            // both the route Map and the vehicle. Keep direct Map files available as fallback.
            var scenarios = new List<string>();
            var maps = new List<string>();
            for (int i = 0; i < installed.RouteFiles.Count; i++)
            {
                string candidate = installed.RouteFiles[i];
                try
                {
                    using (var reader = new StreamReader(candidate, true))
                    {
                        string header = (reader.ReadLine() ?? String.Empty).TrimStart('\uFEFF').Trim();
                        if (header.StartsWith("BveTs Scenario", StringComparison.OrdinalIgnoreCase))
                        {
                            scenarios.Add(candidate);
                            scenarioFiles.Add(candidate);
                        }
                        else if (header.StartsWith("BveTs Map", StringComparison.OrdinalIgnoreCase))
                            maps.Add(candidate);
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[BVE Import] 候補ファイルを確認できません: " + candidate + " / " + ex.Message, this);
                }
            }
            scenarios.Sort(StringComparer.OrdinalIgnoreCase);
            maps.Sort(StringComparer.OrdinalIgnoreCase);
            routeFiles.AddRange(scenarios);
            routeFiles.AddRange(maps);
            installDirectory = installed.InstallDirectory;
            message = "取り込み完了。読み込む路線を選択してください。";
            Debug.Log("[BVE Import] " + installed.InstallDirectory +
                " / entry=" + installed.EntryPointPath +
                " / candidates=" + routeFiles.Count, this);
        }

        private void OnGUI()
        {
            if (!showImporter) return;

            float width = Mathf.Min(Screen.width - 20f, 520f);
            if (width < 180f) return;
            float left = 10f;
            float top = 10f;
            float buttonHeight = 48f;
            GUI.Box(new Rect(left, top, width, 132f), "BVE 路線データ読み込み");
            GUI.Label(new Rect(left + 10f, top + 25f, width - 20f, 36f), message);
            GUI.enabled = !pickerOpen && !installing;
            if (GUI.Button(new Rect(left + 10f, top + 68f, width - 20f, buttonHeight),
                pickerOpen ? "ファイル選択中..." : "ZIPファイルを選択"))
                OpenZipPicker();
            GUI.enabled = true;

            if (routeFiles.Count == 0) return;
            float listTop = top + 150f;
            float listHeight = Mathf.Min(300f, Screen.height - listTop - 10f);
            if (listHeight < 70f) return;
            GUI.Box(new Rect(left, listTop, width, listHeight), "読み込む路線を選択");
            routeScroll = GUI.BeginScrollView(
                new Rect(left + 6f, listTop + 28f, width - 12f, listHeight - 34f),
                routeScroll,
                new Rect(0f, 0f, width - 36f, routeFiles.Count * 54f));
            for (int i = 0; i < routeFiles.Count; i++)
            {
                string path = routeFiles[i];
                string relativePath = path;
                if (!String.IsNullOrEmpty(installDirectory) && path.StartsWith(installDirectory, StringComparison.OrdinalIgnoreCase))
                    relativePath = path.Substring(installDirectory.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string label = (scenarioFiles.Contains(path) ? "[Scenario] " : "[Map] ") + relativePath;
                if (GUI.Button(new Rect(0f, i * 54f, width - 42f, 48f), label))
                {
                    BveMapPreviewBootstrap bootstrap = FindObjectOfType<BveMapPreviewBootstrap>();
                    if (bootstrap == null)
                    {
                        message = "路線読み込みコンポーネントがシーンにありません。";
                    }
                    else
                    {
                        message = "路線を読み込んでいます: " + label;
                        bool loaded = bootstrap.TryLoadRoutePreviewFromPath(path, installDirectory);
                        message = loaded
                            ? "路線を読み込みました: " + label
                            : "路線を読み込めませんでした。ファイル形式や参照先を確認してください: " + label;
                        if (loaded) showImporter = false;
                    }
                }
            }
            GUI.EndScrollView();
        }
    }
}
