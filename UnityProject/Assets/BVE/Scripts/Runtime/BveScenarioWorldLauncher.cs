using System;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// End-to-end result for opening a selected BVE scenario in the Unity world.
/// Success means a route file was read, parsed and its currently supported
/// track geometry was submitted to BveWorldRuntime; it does not imply full
/// BVE compatibility or successful vehicle loading.
/// </summary>
public sealed class BveScenarioWorldLoadResult
{
    public BveScenarioLaunchPlan Plan;
    public BveRouteLoadResult Route;
    public BveVehicleFileDocument Vehicle;
    public BvePanel2ConfigDocument Panel2Config;
    public BveVehicleSoundConfigLoader.Result VehicleSound;
    public BveVehicleParametersDocument VehicleParameters;
    public BveVehicleMotionConfig VehicleMotionConfig;
    public BveVehiclePerformanceLoader.Result VehiclePerformance;
    public BveRouteSafetyEventCatalog RouteSafetyEvents;
    public BveSignalAspectLoadResult SignalAspects;
    public BveSignalPlacementCatalog SignalPlacements;
    public BveBackgroundChangeCatalog BackgroundChanges;
    public BveMapSoundCatalog MapSounds;
    public BveStationListLoadResult StationLists;
    public BveStationPlacementCatalog StationPlacements;
    public List<BveRouteTimetableStop> StationStops =
        new List<BveRouteTimetableStop>();
    public List<BveSignalStructureBinding> SignalStructureBindings =
        new List<BveSignalStructureBinding>();
    public bool WorldRendered;
    public bool VehicleRuntimeStarted;
    public bool VehicleModelLoaded;
    public List<string> Diagnostics = new List<string>();

    public bool Success
    {
        get { return Plan != null && Route != null && Route.Success && WorldRendered; }
    }
}

/// <summary>
/// Connects scenario selection, safe launch-plan resolution, Scenarios-tree
/// route loading and Unity world rendering. The Android document-tree adapter
/// remains responsible for implementing IBveScenarioTree.
/// </summary>
public static class BveScenarioWorldLauncher
{
    public static BveScenarioWorldLoadResult Open(
        BveScenarioInfo scenario,
        int routeIndex,
        int vehicleIndex,
        IBveScenarioTree scenarioTree,
        BveWorldRuntime world)
    {
        return Open(scenario, routeIndex, vehicleIndex, null, scenarioTree, world);
    }

    /// <summary>
    /// Opens a route with an explicitly selected Vehicle.txt from the Scenarios
    /// tree. This supports routes whose Scenario file has no Vehicle entry.
    /// </summary>
    public static BveScenarioWorldLoadResult Open(
        BveScenarioInfo scenario,
        int routeIndex,
        int vehicleIndex,
        string selectedVehiclePath,
        IBveScenarioTree scenarioTree,
        BveWorldRuntime world)
    {
        BveScenarioWorldLoadResult completedResult = null;
        IEnumerator operation = OpenIncrementally(
            scenario, routeIndex, vehicleIndex, selectedVehiclePath,
            scenarioTree, world,
            delegate(string phase, float percent) { },
            delegate(BveScenarioWorldLoadResult value) { completedResult = value; });
        RunSynchronously(operation);
        return completedResult;
    }

    // Unity's coroutine scheduler automatically enters nested IEnumerator
    // values yielded by another coroutine. The synchronous Open overload is
    // also used by validation and non-Unity callers, so it must reproduce that
    // nesting instead of treating the child enumerator as an opaque value.
    private static void RunSynchronously(IEnumerator operation)
    {
        if (operation == null) return;
        var stack = new Stack<IEnumerator>();
        stack.Push(operation);
        while (stack.Count > 0)
        {
            IEnumerator current = stack.Peek();
            if (!current.MoveNext())
            {
                stack.Pop();
                IDisposable disposable = current as IDisposable;
                if (disposable != null) disposable.Dispose();
                continue;
            }

            IEnumerator nested = current.Current as IEnumerator;
            if (nested != null)
            {
                stack.Push(nested);
                continue;
            }

            // A worker task used by the incremental route loader needs an
            // opportunity to run when this synchronous validation path drains
            // the coroutine without a real frame scheduler.
            System.Threading.Thread.Yield();
        }
    }

    /// <summary>
    /// Opens a scenario in visible stages. Unity-heavy work remains on the
    /// main thread, but yields between major phases so progress can be drawn.
    /// </summary>
    public static IEnumerator OpenIncrementally(
        BveScenarioInfo scenario,
        int routeIndex,
        int vehicleIndex,
        string selectedVehiclePath,
        IBveScenarioTree scenarioTree,
        BveWorldRuntime world,
        Action<string, float> progress,
        Action<BveScenarioWorldLoadResult> completed)
    {
        if (progress == null) progress = delegate { };
        if (completed == null) completed = delegate { };
        var result = new BveScenarioWorldLoadResult();

        if (world == null)
        {
            result.Diagnostics.Add("Unity 3Dワールドが初期化されていません。");
            completed(result);
            yield break;
        }

        BveScenarioLaunchPlanResult planResult =
            BveScenarioLaunchPlanBuilder.Build(scenario, routeIndex, vehicleIndex);
        result.Diagnostics.AddRange(planResult.Diagnostics);
        if (!planResult.Success)
        {
            completed(result);
            yield break;
        }

        result.Plan = planResult.Plan;
        progress("Route・Vehicle参照を確認", 8f);
        yield return null;
        if (!string.IsNullOrWhiteSpace(selectedVehiclePath))
        {
            List<BveVehicleCatalogEntry> availableVehicles =
                BveVehicleCatalog.Scan(scenarioTree, result.Diagnostics);
            string normalizedVehiclePath;
            if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
                selectedVehiclePath, out normalizedVehiclePath) ||
                !BveVehicleCatalog.ContainsPath(availableVehicles, normalizedVehiclePath))
            {
                result.Diagnostics.Add(
                    "選択した Vehicle.txt が Scenarios フォルダー内の有効な車両ファイルではありません。");
                completed(result);
                yield break;
            }
            result.Plan.VehiclePath = normalizedVehiclePath;
            result.Plan.VehicleWeight = 1f;
        }
        progress("Routeファイルを解析", 25f);
        yield return null;
        result.Route = BveRouteLoader.Load(result.Plan, scenarioTree);
        if (result.Route != null && result.Route.Success &&
            result.Route.Document != null)
        {
            BveRouteTimeline safetyTimeline =
                BveRouteTimelineBuilder.Build(result.Route.Document);
            result.RouteSafetyEvents =
                BveRouteSafetyEventParser.Parse(safetyTimeline);
            if (result.RouteSafetyEvents != null)
                result.Diagnostics.AddRange(result.RouteSafetyEvents.Diagnostics);

            result.SignalAspects = BveSignalAspectListLoader.Load(
                result.Route.Document, scenarioTree);
            if (result.SignalAspects != null)
            {
                result.Diagnostics.AddRange(result.SignalAspects.Diagnostics);
                if (result.SignalAspects.AspectCount > 0)
                    result.Diagnostics.Add("信号現示リストを読み込みました。現示数: " +
                        result.SignalAspects.AspectCount);
                result.Diagnostics.AddRange(BveRouteSignalAspectValidator.Validate(
                    result.RouteSafetyEvents, result.SignalAspects));
                result.SignalPlacements =
                    BveSignalPlacementParser.ParseDocument(result.Route.Document);
                result.Diagnostics.AddRange(result.SignalPlacements.Diagnostics);
                result.Diagnostics.AddRange(BveSignalPlacementValidator.Validate(
                    result.SignalPlacements, result.SignalAspects));
            }

            result.BackgroundChanges =
                BveBackgroundChangeParser.ParseDocument(result.Route.Document);
            if (result.BackgroundChanges != null)
                result.Diagnostics.AddRange(result.BackgroundChanges.Diagnostics);

            result.MapSounds = BveMapSoundLoader.Load(
                result.Route.Document, scenarioTree);
            if (result.MapSounds != null)
            {
                result.Diagnostics.AddRange(result.MapSounds.Diagnostics);
                if (result.MapSounds.PlayEvents.Count > 0)
                    result.Diagnostics.Add("マップ音声（車内放送）を読み込みました: " +
                        result.MapSounds.PlayableEventCount + " / " +
                        result.MapSounds.PlayEvents.Count + " 件再生可能");
                if (result.MapSounds.Sound3DPlacements.Count > 0)
                    result.Diagnostics.Add("地上音（Sound3D）を読み込みました: " +
                        result.MapSounds.PlayableSound3DPlacementCount +
                        " / " + result.MapSounds.Sound3DPlacements.Count +
                        " 件再生可能");
            }

            result.StationLists = BveStationListLoader.Load(
                result.Route.Document, scenarioTree);
            if (result.StationLists != null)
            {
                result.Diagnostics.AddRange(result.StationLists.Diagnostics);
                if (result.StationLists.StationCount > 0)
                    result.Diagnostics.Add("停車場リストを読み込みました。駅数: " +
                        result.StationLists.StationCount);
            }
            result.StationPlacements =
                BveStationPlacementParser.ParseDocument(result.Route.Document);
            if (result.StationPlacements != null)
            {
                result.Diagnostics.AddRange(result.StationPlacements.Diagnostics);
                result.Diagnostics.AddRange(BveStationPlacementParser.Validate(
                    result.StationPlacements, result.StationLists));
            }
        }
        if (result.Route == null || !result.Route.Success)
        {
            string error = result.Route == null
                ? "Route ローダーから結果が返されませんでした。"
                : result.Route.Error;
            result.Diagnostics.Add(error);
            if (result.Route != null && result.Route.Document != null)
                result.Diagnostics.AddRange(result.Route.Document.Diagnostics);
            completed(result);
                yield break;
        }

        progress("線路・レールを生成", 45f);
        yield return null;
        yield return world.LoadRouteIncrementally(
            result.Route.Document,
            progress,
            delegate(bool success, List<string> renderDiagnostics)
            {
                result.WorldRendered = success;
                if (renderDiagnostics != null)
                    result.Diagnostics.AddRange(renderDiagnostics);
            });

        if (!result.WorldRendered)
        {
            // Put the failure reason first so the selection screen shows
            // it instead of unrelated route warnings.
            result.Diagnostics.Insert(0,
                "3D線路を生成できないため運転開始できませんでした。" +
                "Routeコマンド数: " +
                (result.Route == null || result.Route.Document == null ||
                    result.Route.Document.Commands == null
                    ? 0 : result.Route.Document.Commands.Count) + " 件。");
            completed(result);
                yield break;
        }

        progress("停車場・停車位置を反映", 57f);
        yield return null;
        if (world.Timetable != null &&
            result.StationPlacements != null &&
            result.StationPlacements.Placements != null &&
            result.StationPlacements.Placements.Count > 0)
        {
            result.StationStops = world.Timetable.MergeStationListStops(
                result.StationLists, result.StationPlacements, result.Diagnostics);
            int scheduledStationCount = 0;
            for (int i = 0; i < result.StationStops.Count; i++)
                if (result.StationStops[i] != null &&
                    result.StationStops[i].HasDepartureTime)
                    scheduledStationCount++;
            if (result.StationStops.Count > 0)
                result.Diagnostics.Add("Station.Put の停止位置を時刻表へ反映しました: " +
                    result.StationStops.Count + " 駅（発車時刻あり " +
                    scheduledStationCount + " 駅）");
            if (scheduledStationCount > 0)
                result.Diagnostics.RemoveAll(delegate(string message)
                {
                    return message != null &&
                        message.Contains("対応形式の DepartureTime(...) がありません");
                });
        }

        progress("Vehicle.txtを読み込み", 60f);
        yield return null;

        // Read the selected Vehicle.txt only after the route has rendered.
        // This resolves declared data files but does not execute ATS plugins.
        if (result.Plan.HasVehicle)
        {
            result.Vehicle = BveVehicleFileLoader.Load(
                scenarioTree, result.Plan.VehiclePath);
            if (result.Vehicle != null)
                result.Diagnostics.AddRange(result.Vehicle.Diagnostics);

            progress("車両性能テーブルを読み込み", 63f);
            yield return null;
            BveVehicleFileReference performanceReference =
                result.Vehicle == null ? null : result.Vehicle.Get("PerformanceCurve");
            if (performanceReference != null && performanceReference.Exists)
            {
                result.VehiclePerformance = BveVehiclePerformanceLoader.Load(
                    scenarioTree, performanceReference.ResolvedPath);
                if (result.VehiclePerformance != null)
                {
                    result.Diagnostics.AddRange(result.VehiclePerformance.Diagnostics);
                    // Plugin performance configuration (RC_*.csv/ini,
                    // FWCHParam.txt) next to the Ats DLL: read the
                    // authored current limits / RequiredNotch /
                    // StepDelay instead of estimating them.
                    string[] atsKeys = { "Ats", "Ats64", "Ats32" };
                    for (int i = 0; i < atsKeys.Length; i++)
                    {
                        BveVehicleFileReference atsReference =
                            result.Vehicle.Get(atsKeys[i]);
                        if (atsReference == null ||
                            string.IsNullOrEmpty(atsReference.OriginalPath))
                            continue;
                        BvePluginPerformanceConfig pluginConfig =
                            BvePluginPerformanceConfigLoader.Load(
                                scenarioTree, result.Plan.VehiclePath,
                                atsReference.OriginalPath);
                        if (pluginConfig != null)
                        {
                            result.VehiclePerformance.PluginConfig =
                                pluginConfig;
                            result.Diagnostics.AddRange(
                                pluginConfig.Diagnostics);
                            break;
                        }
                    }
                }
            }

            progress("車両Parametersを読み込み", 66f);
            yield return null;
            BveVehicleFileReference parametersReference =
                result.Vehicle == null ? null : result.Vehicle.Get("Parameters");
            if (parametersReference != null && parametersReference.Exists)
            {
                result.VehicleParameters = BveVehicleParametersLoader.Load(
                    scenarioTree, parametersReference.ResolvedPath);
                if (result.VehicleParameters != null)
                {
                    result.Diagnostics.AddRange(result.VehicleParameters.Diagnostics);
                    string motionDiagnostic;
                    if (result.VehicleParameters.TryCreateMotionConfig(
                        out result.VehicleMotionConfig, out motionDiagnostic))
                        result.Diagnostics.Add(motionDiagnostic);
                    else if (!string.IsNullOrEmpty(motionDiagnostic))
                        result.Diagnostics.Add(motionDiagnostic);
                }
            }

            progress("運転台パネル設定を読み込み", 69f);
            yield return null;
            BveVehicleFileReference panelReference =
                result.Vehicle == null ? null : result.Vehicle.Get("Panel");
            if (panelReference == null || !panelReference.Exists)
            {
                // Keep an invalid document carrying the reason so the
                // driving HUD can show why it fell back to the basic panel
                // instead of silently displaying the placeholder gauges.
                result.Panel2Config = new BvePanel2ConfigDocument();
                result.Panel2Config.Diagnostics.Add(
                    "Panel2.cfg を読み込めませんでした: " +
                    (result.Vehicle == null
                        ? "Vehicle.txt が読み込めていません。"
                        : panelReference == null
                            ? "Vehicle.txt に Panel の指定がありません。"
                            : panelReference.OriginalPath + " (" +
                              panelReference.Diagnostic + ")"));
                result.Diagnostics.AddRange(result.Panel2Config.Diagnostics);
            }
            if (panelReference != null && panelReference.Exists)
            {
                result.Panel2Config = BvePanel2ConfigLoader.Load(
                    scenarioTree, panelReference.ResolvedPath);
                if (result.Panel2Config != null)
                {
                    result.Diagnostics.AddRange(result.Panel2Config.Diagnostics);
                    result.Diagnostics.AddRange(result.Panel2Config.Warnings);
                    if (result.Panel2Config.IsValid)
                        result.Diagnostics.Add("Panel2.cfg を読み込みました（" +
                            result.Panel2Config.Header + "）。計器要素: " +
                            result.Panel2Config.Elements.Count);
                }
            }

            progress("車両サウンド設定を読み込み", 71f);
            yield return null;
            BveVehicleFileReference soundReference =
                result.Vehicle == null ? null : result.Vehicle.Get("Sound");
            if (soundReference != null && soundReference.Exists)
            {
                result.VehicleSound = BveVehicleSoundConfigLoader.Load(
                    scenarioTree, soundReference.ResolvedPath);
                if (result.VehicleSound != null)
                    result.Diagnostics.AddRange(result.VehicleSound.Diagnostics);
            }
            // Motor noise often lives in the ATS plugin's MParameter.txt
            // rather than Sound.cfg; merge it when Sound.cfg has no [Motor].
            bool hasMotor = false;
            if (result.VehicleSound != null)
                for (int i = 0; i < result.VehicleSound.Entries.Count; i++)
                    if (result.VehicleSound.Entries[i].Exists &&
                        string.Equals(result.VehicleSound.Entries[i].Section,
                            "Motor", System.StringComparison.OrdinalIgnoreCase))
                        hasMotor = true;
            if (result.Vehicle != null &&
                (!hasMotor || result.VehicleSound == null ||
                 result.VehicleSound.MotorNoiseTables == null))
            {
                string[] atsKeys = { "Ats", "Ats64", "Ats32" };
                for (int i = 0; i < atsKeys.Length; i++)
                {
                    BveVehicleFileReference atsReference =
                        result.Vehicle.Get(atsKeys[i]);
                    if (atsReference == null ||
                        string.IsNullOrEmpty(atsReference.ResolvedPath))
                        continue;
                    BveVehicleSoundConfigLoader.Result motor =
                        BveVehicleSoundConfigLoader.LoadMotorMaster(
                            scenarioTree, atsReference.ResolvedPath);
                    if (motor.Entries.Count == 0 &&
                        motor.MotorNoiseTables == null) continue;
                    if (result.VehicleSound == null)
                        result.VehicleSound = motor;
                    else
                    {
                        if (!hasMotor)
                            result.VehicleSound.Entries.AddRange(motor.Entries);
                        result.VehicleSound.Diagnostics.AddRange(motor.Diagnostics);
                        if (result.VehicleSound.MotorNoiseTables == null)
                            result.VehicleSound.MotorNoiseTables =
                                motor.MotorNoiseTables;
                    }
                    result.Diagnostics.AddRange(motor.Diagnostics);
                    break;
                }
            }
        }

        progress("ストラクチャを配置", 72f);
        yield return null;

        // Scenery streams in distance chunks around the train. Only the
        // window around the first station (plus pinned signal/background
        // templates) is imported before driving starts; importing the whole
        // route up front took tens of minutes on large routes.
        if (world.StructureCatalog != null &&
            ((world.StructureCatalog.Declarations != null &&
              world.StructureCatalog.Declarations.Count > 0) ||
             (world.StructureCatalog.StructureLists != null &&
              world.StructureCatalog.StructureLists.Count > 0)))
        {
            var pinnedKeys = new System.Collections.Generic.HashSet<string>(
                System.StringComparer.OrdinalIgnoreCase);
            if (result.BackgroundChanges != null &&
                result.BackgroundChanges.Changes != null)
            {
                for (int i = 0; i < result.BackgroundChanges.Changes.Count; i++)
                {
                    BveBackgroundChange change =
                        result.BackgroundChanges.Changes[i];
                    if (change != null &&
                        !string.IsNullOrWhiteSpace(change.StructureKey))
                        pinnedKeys.Add(change.StructureKey.Trim());
                }
            }
            if (result.SignalAspects != null &&
                result.SignalAspects.Lists != null)
            {
                for (int i = 0; i < result.SignalAspects.Lists.Count; i++)
                {
                    BveSignalAspectListDocument list =
                        result.SignalAspects.Lists[i];
                    if (list == null || list.ByKey == null) continue;
                    foreach (System.Collections.Generic.KeyValuePair<
                        string, BveSignalAspectEntry> pair in list.ByKey)
                    {
                        BveSignalAspectEntry entry = pair.Value;
                        if (entry == null) continue;
                        if (entry.StructureKeys != null)
                            for (int k = 0; k < entry.StructureKeys.Count; k++)
                                if (!string.IsNullOrWhiteSpace(
                                    entry.StructureKeys[k]))
                                    pinnedKeys.Add(
                                        entry.StructureKeys[k].Trim());
                        if (entry.GlareStructureKeys != null)
                            for (int k = 0;
                                k < entry.GlareStructureKeys.Count; k++)
                                if (!string.IsNullOrWhiteSpace(
                                    entry.GlareStructureKeys[k]))
                                    pinnedKeys.Add(
                                        entry.GlareStructureKeys[k].Trim());
                    }
                }
            }

            double initialTrackPosition =
                world.GetInitialTrackPosition(result.StationStops);
            bool structuresLoaded = false;
            yield return world.BeginStructureStreamingIncrementally(
                scenarioTree,
                initialTrackPosition,
                pinnedKeys,
                delegate(int done, int total)
                {
                    if (total <= 0)
                    {
                        progress("Scenarios素材を検索中 (" + done + "件)", 72f);
                        return;
                    }
                    float fraction = (float)done / total;
                    int percent = (int)(fraction * 100f);
                    progress("開始地点周辺のストラクチャ配置中 (" +
                        percent + "%)", 72f + fraction * 8f);
                },
                delegate(bool success, List<string> structureDiagnostics)
                {
                    structuresLoaded = success;
                    if (structureDiagnostics != null)
                        result.Diagnostics.AddRange(structureDiagnostics);
                });
            if (!structuresLoaded)
                result.Diagnostics.Add(
                    "Structure.Load の一部または全部を3D配置できませんでした。路線表示は継続します。");
        }
        else
        {
            result.Diagnostics.Add(
                "この路線には Structure.Load / Structure List の参照がありません。" +
                "BVEの3Dレール・駅・沿線物件のモデル参照を確認できないため、" +
                "代用の線路・建物メッシュは生成していません。");
        }

        progress("背景モデルを切り替え", 80f);
        yield return null;
        if (result.BackgroundChanges != null &&
            result.BackgroundChanges.Changes != null &&
            result.BackgroundChanges.Changes.Count > 0)
        {
            List<string> backgroundDiagnostics;
            bool backgroundsLoaded = world.LoadBackgroundModels(
                result.BackgroundChanges, out backgroundDiagnostics);
            if (backgroundDiagnostics != null)
                result.Diagnostics.AddRange(backgroundDiagnostics);
            if (!backgroundsLoaded)
                result.Diagnostics.Add(
                    "Background.Change の背景モデルを表示できませんでした。路線表示は継続します。");
        }

        progress("信号機を配置", 82f);
        yield return null;

        // Resolve each Signal.Put placement to the named models loaded from
        // Signal.Load / Structure.Load and map its relative section reference
        // to the route's absolute block topology. Live aspects are updated by
        // the vehicle controller while the train moves.
        if (result.SignalPlacements != null)
        {
            var routeSignalTopology = new BveRouteSignalRuntime(
                result.RouteSafetyEvents, result.SignalAspects);
            result.Diagnostics.AddRange(routeSignalTopology.Diagnostics);
            result.SignalStructureBindings = BveSignalStructureResolver.Resolve(
                result.SignalPlacements,
                result.SignalAspects,
                world.StructureModels,
                routeSignalTopology,
                result.Diagnostics);
            if (result.SignalStructureBindings.Count > 0)
            {
                int resolvedSignalCount = 0;
                for (int i = 0; i < result.SignalStructureBindings.Count; i++)
                    if (result.SignalStructureBindings[i] != null &&
                        result.SignalStructureBindings[i].HasRenderableStructure)
                        resolvedSignalCount++;
                result.Diagnostics.Add("信号機の構造物参照を解決しました: " +
                    resolvedSignalCount + " / " +
                    result.SignalStructureBindings.Count);
                List<string> signalRenderDiagnostics;
                bool signalsRendered = world.LoadSignalModels(
                    result.SignalStructureBindings, out signalRenderDiagnostics);
                if (signalRenderDiagnostics != null)
                    result.Diagnostics.AddRange(signalRenderDiagnostics);
                if (signalsRendered)
                    result.Diagnostics.Add("信号機の静的3Dモデルを配置しました。");
            }
        }

        progress("FreeObjを配置", 91f);
        yield return null;

        if (world.FreeObjCatalog != null &&
            world.FreeObjCatalog.Declarations != null &&
            world.FreeObjCatalog.Declarations.Count > 0)
        {
            bool freeObjLoaded = false;
            yield return world.BeginFreeObjStreamingIncrementally(
                scenarioTree,
                delegate(int done, int total)
                {
                    if (total <= 0)
                    {
                        progress("Scenarios素材を検索中 (" + done + "件)", 91f);
                        return;
                    }
                    float fraction = (float)done / total;
                    int percent = (int)(fraction * 100f);
                    progress("開始地点周辺のFreeObj配置中 (" + percent + "%)",
                        91f + fraction * 3f);
                },
                delegate(bool success, List<string> freeObjDiagnostics)
                {
                    freeObjLoaded = success;
                    if (freeObjDiagnostics != null)
                        result.Diagnostics.AddRange(freeObjDiagnostics);
                });
            if (!freeObjLoaded)
                result.Diagnostics.Add(
                    "FreeObj の一部または全部を3D配置できませんでした。路線表示は継続します。");
        }

        progress("運転準備を開始", 95f);
        yield return null;

        progress("運転画面を初期化", 97f);
        yield return null;

        string drivingDiagnostic;
        result.VehicleRuntimeStarted = world.TryStartDriving(
            result, scenarioTree, out drivingDiagnostic);
        if (!result.VehicleRuntimeStarted &&
            !string.IsNullOrEmpty(drivingDiagnostic))
            result.Diagnostics.Add("運転準備: " + drivingDiagnostic);

        progress("運転準備完了", 100f);
        completed(result);
    }
}