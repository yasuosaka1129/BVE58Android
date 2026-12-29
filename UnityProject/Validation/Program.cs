using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

internal static class Program
{
    private static int Main()
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            TestCommandChainAndArguments();
            TestFreeObjParser();
            TestRouteParseAndTimeline();
            TestBveRouteNumericVariables();
            TestBveRouteStringVariablesAndConcatenation();
            TestScenarioReferenceSafety();
            TestScenarioDefaultVehicleSelection();
            TestScenarioDefaultRouteSelection();
            TestScenarioListModel();
            TestScenarioCatalogScanDiagnostics();
            TestIndependentRailGeometry();
            TestRouteTrackStateInterpreter();
            TestRouteCommandSourceDiagnostics();
            TestBve5NamedTrackAndSemicolonArguments();
            TestSharedTextDecoder();
            TestSharedAssetReferenceResolver();
            TestStructureAssetPathIndexReuse();
            TestDdsTextureHeader();
            TestXUnityTextureLoader();
            TestBveRuntimeMaterialShaderResource();
            TestVertexColorShaderSelection();
            TestAssetFormatRegistry();
            TestTextXModelParser();
            TestBveXUnitySkinning();
            TestBveXAnimationHierarchySampler();
            TestStructureLoadAnimationRuntimeIntegration();
            TestStructureLoadSkinnedModelIntegration();
            TestStructureLoadTgaTextureIntegration();
            TestXModelUnityMeshBuilder();
            TestTrackRibbonMeshBuilder();
        TestTrackSleeperMeshBuilder();
            TestIncrementalTrackMeshChunking();
        TestTrackBallastMeshBuilder();
            TestRouteGroundMeshBuilder();
            TestBveShadowRuntime();
            TestDistanceLodLevels();
            TestBveDayNightLightingRuntime();
            TestBveRouteTimetableParser();
            TestBveStationListParser();
            TestBveStationStopRuntime();
            TestStopPositionBarAndTrackFrameFixes();
            TestBveBackgroundChange();
            TestBveMapSound();
            TestStationListParser();
            TestStationPlacementParser();
            TestWorldRuntimeRoutePipeline();
            TestRouteIncludeExpansion();
            TestRouteIncludeCaseFallbackAndDiagnostics();
            TestScenarioToWorldLaunch();
            TestSceneryStreaming();
            TestScenarioScanSkipsOversizedText();
            TestScenarioSessionWorkflow();
            TestManualVehicleCatalogSelection();
            TestScenarioKeepsUsableWeightedAlternatives();
            TestVehiclePickerModel();
            TestAndroidSafPathValidation();
            TestStructureLoadParser();
            TestIncrementalAssetPathIndex();
            TestStructureListParser();
            TestStructurePlacementParser();
            TestStructurePlacementTransform();
            TestStructurePlacementSceneBuilder();
            TestStructurePlacementFrameHierarchy();
            TestIncrementalStructurePlacementBuilder();
            TestVehicleSoundConfigParser();
            TestVehicleFileParser();
            TestVehicleFileLoader();
            TestVehicleDependencyResolver();
            TestVehicleParametersParser();
            TestAirBrakePressureModel();
            TestAirBrakeConsistPressurePropagation();
            TestAirBrakePerCarDistributorAndReservoirs();
            TestAirBrakePerCarForceAndMassCoupling();
            TestAirBrakeShoeFrictionNumericalStability();
            TestAirBrakePressureWaveLeakAndEmergencyValve();
            TestVehicleControllerPneumaticIntegration();
            TestVehicleConsistLayout();
            TestVehicleModelManifest();
            TestVehicleParametersLoader();
            TestVehiclePerformanceFileParser();
            TestVehiclePerformanceTableParser();
            TestVehicleStepParameterTableParser();
            TestVehicleStepController();
            TestVehiclePerformanceLoader();
            TestNoLoadCurrentAtZeroForce();
        TestVehicleSoundConfigLoader();
            TestVehicleMotionModel();
            TestOpaqueTransparentShaderSplit();
            TestBackgroundMaterialIsolationAndFollow();
            TestPerformanceHeaderCommaVariants();
            TestPerformanceTableUtf16Variants();
            TestPluginOrientedStepMappingSimulation();
            TestRenderDiagnosticsMaterialSummary();
            TestVehicleTrackPose();
            TestVehicleRuntimeController();
            TestAtsRuntime();
            TestRouteSafetyEventParser();
            TestRouteSignalRuntime();
            TestSignalSceneController();
            TestSignalPlacementSceneBuilder();
            TestSignalAspectListParser();
            TestSignalPlacementParser();
            TestScenarioVehicleRuntimeInitialization();
            TestPassengerMotionRuntime();
            TestVehicleControllerPassengerCurveSway();
            TestDrivingInputNotchClamping();
            TestDrivingSwipeDirectionMapping();
            TestCabInstrumentFormatting();
            TestPanel2ConfigParser();
            TestRuntimeUiToolkitThemeFallback();
            TestMotorNoiseTable();
            TestMotorAudioGain();
            TestPutBetweenPlatformMargin();
            TestHankyuIntrusionAndAccelerationFixes();
            TestBrakeCalibrationAndDoors();
            TestAccelLoadingAts28a();
            TestBrakeStagingAndSwipe28b();
            TestPerformanceSource28bRework();
            Console.WriteLine("Unity C# source validation passed.");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }


    private static void TestMotorNoiseTable()
    {
        // Hankyu 7300 MotorMaster tables (abridged): band 1 is the
        // low-speed chopper sound, band 3 takes over near 29 km/h and
        // gear bands live at indices 10-13.
        string volumeText =
            "bvets motor noise table 0.01,,,,,,,,,,,,,,\n" +
            "#,0,1,2,3,4,5,6,7,,,10,11,12,13\n" +
            "0,0.5,0,,0,0,,,,,,0,0,0,0\n" +
            "2,,0.7,,,,,,,,,,,,\n" +
            "4,1,0.9,,,,,,,,,,,,\n" +
            "10,,1,,,,,,,,,,,,\n" +
            "20,,0.5,,0.5,,,,,,,,,,\n" +
            "25,,0.1,,,,,,,,,,,,\n" +
            "29,,,,1,,,,,,,,,,\n" +
            "130,1,,,,0.6,,,,,,,,,0.1\n";
        string frequencyText =
            "bvets motor noise table 0.01,,,,,,,,,,,,,,\n" +
            "#,0,1,2,3,4,5,6,7,,,10,11,12,13\n" +
            "0,1,0,0,0,0,,,,,,0,0,0,0\n" +
            "18,,1,,,,,,,,,,,,\n" +
            "25,,,,1,,,,,,,,,,\n" +
            "73,,,,,1,,,,,,,,,\n";
        BVE.Unity.Import.BveMotorNoiseTable volume =
            BVE.Unity.Import.BveMotorNoiseTable.Parse(volumeText);
        BVE.Unity.Import.BveMotorNoiseTable frequency =
            BVE.Unity.Import.BveMotorNoiseTable.Parse(frequencyText);
        double value;
        Assert(volume.TryEvaluate(1, 0.0, false, out value) &&
            Math.Abs(value) < 1e-9, "motor band1 silent at standstill");
        Assert(volume.TryEvaluate(1, 3.0, false, out value) &&
            Math.Abs(value - 0.8) < 1e-9,
            "motor band1 volume interpolates at low speed");
        Assert(volume.TryEvaluate(1, 10.0, false, out value) &&
            Math.Abs(value - 1.0) < 1e-9, "motor band1 full at 10 km/h");
        Assert(volume.TryEvaluate(3, 20.0, false, out value) &&
            Math.Abs(value - 0.5) < 1e-9, "motor band3 crossfade");
        Assert(volume.TryEvaluate(1, 200.0, false, out value) &&
            Math.Abs(value - 0.1) < 1e-9, "motor volume clamps past table");
        Assert(!volume.TryEvaluate(99, 10.0, false, out value),
            "unknown motor band has no column");
        Assert(frequency.TryEvaluate(1, 9.0, true, out value) &&
            Math.Abs(value - 0.5) < 1e-9,
            "motor band1 pitch is proportional to speed");
        Assert(frequency.TryEvaluate(1, 36.0, true, out value) &&
            Math.Abs(value - 2.0) < 1e-9,
            "motor frequency extrapolates past last breakpoint");
        Assert(frequency.TryEvaluate(0, 50.0, true, out value) &&
            Math.Abs(value - 1.0) < 1e-9,
            "shock band keeps pitch 1");
    }


    private static void TestMotorAudioGain()
    {
        // No makeup gain / notch factor: table volume x MasterVolume
        // x WAV level only. Clip preparation removes DC and applies
        // linear peak-normalizing pre-amplification (compensated on
        // the volume side), without a limiter changing the waveform.
        Assert(Math.Abs(BVE.Unity.Import.BveMotorAudioGain
                .DbToLinear(-15.0) - 0.177827941) < 1e-6 &&
            Math.Abs(BVE.Unity.Import.BveMotorAudioGain
                .DbToLinear(5.5) - 1.883649089) < 1e-6,
            "MasterVolume dB conversion is wrong");
        float[] quiet = new float[4410];
        for (int i = 0; i < quiet.Length; i++)
            quiet[i] = 0.02f + 0.01f *
                (float)Math.Sin(i * 0.3);
        double rmsDb, peakDb;
        double clipGain =
            BVE.Unity.Import.BveMotorAudioGain.PrepareMotorSamples(
                quiet, 1, 44100, out rmsDb, out peakDb);
        double mean = 0.0, preparedPeak = 0.0;
        for (int i = 0; i < quiet.Length; i++)
        {
            mean += quiet[i];
            preparedPeak = Math.Max(preparedPeak,
                Math.Abs(quiet[i]));
        }
        Assert(Math.Abs(mean / quiet.Length) < 0.01,
            "motor clip DC removed");
        // The 0.01-amplitude clip hits the x8 pre-amp cap, so its
        // peak lands near 0.08; no makeup makes up the rest.
        Assert(clipGain > 4.0 && preparedPeak > 0.05 &&
            preparedPeak <= 1.0,
            "quiet motor clip peak-normalized, gain " + clipGain);
        Assert(rmsDb < -30.0 && peakDb < -25.0,
            "original motor levels measured");
        // Loud clip: linear scaling to 0.89 peak, shape preserved.
        float[] loud = new float[4410];
        for (int i = 0; i < loud.Length; i++)
            loud[i] = 2.0f * (float)Math.Sin(i * 0.3);
        double loudGain =
            BVE.Unity.Import.BveMotorAudioGain.PrepareMotorSamples(
                loud, 1, 44100, out rmsDb, out peakDb);
        double loudPeak = 0.0;
        for (int i = 0; i < loud.Length; i++)
            loudPeak = Math.Max(loudPeak, Math.Abs(loud[i]));
        Assert(Math.Abs(loudGain - 0.445) < 0.01 &&
            Math.Abs(loudPeak - 0.89) < 0.02,
            "loud motor clip linearly peak-normalized, gain " +
            loudGain + " peak " + loudPeak);

        BVE.Unity.Import.BveMotorNoiseTable floorTable =
            BVE.Unity.Import.BveMotorNoiseTable.Parse(
                "bvets motor noise table 0.01,,\n#,1,2\n" +
                "5,0,\n10.63,1,0\n20,0,1\n");
        double peakSpeed, peakValue;
        Assert(floorTable.TryGetPeak(1, out peakSpeed,
                out peakValue) &&
            Math.Abs(peakSpeed - 10.63) < 1e-9 &&
            Math.Abs(peakValue - 1.0) < 1e-9,
            "motor band peak speed found");
        Assert(!floorTable.TryGetPeak(99, out peakSpeed,
                out peakValue),
            "unknown motor band has no peak");
    }


    private static void TestPutBetweenPlatformMargin()
    {
        // Hankyu island-platform centre piece (form3cr): the slab spans
        // x=3.2..7.2 m from the first track and carries unreferenced
        // dummy vertices at x=0/1. Between tracks 12.47 m apart it must
        // stay clear of both running tracks and meet the far edge piece
        // (x=9.27..10.97), not stretch across the first track centre.
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 100.0 }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(1, states, 10.0, out geometry),
            "reference rail for PutBetween platform test was rejected");
        var betweenStates = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0, LateralOffset = 12.47 },
            new BveRailState { TrackPosition = 100.0, LateralOffset = 12.47 }
        };
        BveTrackRailGeometry betweenGeometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            2, betweenStates, 10.0, out betweenGeometry),
            "second rail for PutBetween platform test was rejected");

        var source = new BveStructureModelLoadResult { IsValid = true };
        source.Root = new UnityEngine.GameObject("source");
        var template = new UnityEngine.GameObject("template");
        UnityEngine.Mesh mesh = new UnityEngine.Mesh();
        mesh.vertices = new[]
        {
            new UnityEngine.Vector3(3.2f, 1.05f, 0.0f),
            new UnityEngine.Vector3(7.2f, 1.05f, 0.0f),
            new UnityEngine.Vector3(3.2f, 1.05f, 25.1f),
            new UnityEngine.Vector3(7.2f, 1.05f, 25.1f),
            new UnityEngine.Vector3(0.0f, 0.0f, 0.0f),
            new UnityEngine.Vector3(1.0f, 1.0f, 1.0f)
        };
        mesh.subMeshCount = 1;
        mesh.SetTriangles(new[] { 0, 1, 2, 1, 3, 2 }, 0, false);
        template.AddComponent<UnityEngine.MeshFilter>().sharedMesh = mesh;
        template.AddComponent<UnityEngine.MeshRenderer>().sharedMaterials =
            new[] { new UnityEngine.Material(
                UnityEngine.Shader.Find("Standard")) };
        source.Models[3] = new List<UnityEngine.GameObject> { template };

        var placements = new BveStructurePlacementCatalog();
        placements.TrackKeyToRailIndex[""] = 1;
        placements.TrackKeyToRailIndex["2"] = 2;
        placements.Placements.Add(new BveStructurePlacement
        {
            StructureIndex = 3,
            RailIndex = 1,
            IsBetween = true,
            RailKey = "",
            RailKey2 = "2",
            BetweenFlag = 1,
            TrackPosition = 50.0
        });
        BveStructureModelLoadResult placed =
            BveStructurePlacementSceneBuilder.Build(source, placements,
                new List<BveTrackRailGeometry> { geometry, betweenGeometry });
        Assert(placed.Models.ContainsKey(3) && placed.Models[3].Count == 1,
            "PutBetween platform placement was not created");
        UnityEngine.Vector3[] deformed = placed.Models[3][0]
            .GetComponent<UnityEngine.MeshFilter>().sharedMesh.vertices;
        Assert(Math.Abs(deformed[0].x - 3.2f) < 1e-4,
            "PutBetween platform near edge moved into the track: " +
            deformed[0].x);
        Assert(Math.Abs(deformed[1].x - 9.27f) < 1e-4,
            "PutBetween platform far edge did not keep its margin: " +
            deformed[1].x);
    }

    // Regression tests for the 2026-12-27 Hankyu reports: buildings
    // intruding onto the player's track and acceleration anomalies
    // (missing gradient resistance, slow re-application, many-step
    // current-limit miscalibration, dummy performance tables).
    private static void TestHankyuIntrusionAndAccelerationFixes()
    {
        // A curve snapshot at the same distance must not discard a
        // genuine Track[key].Position, and a duplicate Position at the
        // same distance keeps the first value.
        BveRouteDocument positionDocument = BveRouteTextParser.Parse(
            "position-duplicate.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Track['Side'].Position(4, 0)\n" +
            "100; .Curve.Begin(500, 0.08); .Track['Side'].Position(6, 0)\n" +
            "200; .Track['Side'].Position(6, 0); .Track['Side'].Position(9, 0)\n" +
            "300; .Track['Side'].X.Interpolate(7); .Track['Side'].Position(9, 1)\n");
        BveRouteTrackStateResult positionResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(positionDocument));
        List<BveRailState> sideStates = positionResult.RailStates[1];
        BveRailState at100 = null, at200 = null, at300 = null;
        foreach (BveRailState state in sideStates)
        {
            if (Math.Abs(state.TrackPosition - 100.0) < 1e-9) at100 = state;
            if (Math.Abs(state.TrackPosition - 200.0) < 1e-9) at200 = state;
            if (Math.Abs(state.TrackPosition - 300.0) < 1e-9) at300 = state;
        }
        Assert(at100 != null && Math.Abs(at100.LateralOffset - 6.0) < 1e-9,
            "same-distance curve snapshot discarded a genuine Track Position");
        Assert(at200 != null && Math.Abs(at200.LateralOffset - 6.0) < 1e-9,
            "duplicate Track Position did not keep the first value");
        Assert(at300 != null && Math.Abs(at300.LateralOffset - 7.0) < 1e-9 &&
            Math.Abs(at300.VerticalOffset - 1.0) < 1e-9,
            "Position after X.Interpolate did not apply only the unseen axis");

        // Derived named-track geometry follows the player's alignment
        // plus the authored offset instead of integrating independently,
        // and holds the first offset before the first Position.
        var playerStates = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0, CurveRadius = 500.0 },
            new BveRailState { TrackPosition = 1000.0, CurveRadius = 500.0 }
        };
        BveTrackRailGeometry playerGeometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, playerStates, 10.0, 1200.0, out playerGeometry) &&
            Math.Abs(playerGeometry.Samples[
                playerGeometry.Samples.Count - 1].TrackPosition - 1200.0) < 1e-9,
            "player geometry was not extended to the placement distance");
        var namedStates = new List<BveRailState>
        {
            new BveRailState
            {
                TrackPosition = 200.0, LateralOffset = 4.0,
                ExplicitTrackPositionMask = 3
            },
            new BveRailState
            {
                TrackPosition = 1000.0, LateralOffset = 4.0,
                ExplicitTrackPositionMask = 3
            }
        };
        BveTrackRailGeometry derivedGeometry;
        Assert(BveTrackGeometryBuilder.TryBuildDerivedRail(
            1, namedStates, playerGeometry, 10.0, 1200.0,
            out derivedGeometry),
            "derived named-track geometry was rejected");
        foreach (double probe in new[] { 0.0, 500.0, 1000.0 })
        {
            BveRailSample playerSample = null, derivedSample = null;
            foreach (BveRailSample sample in playerGeometry.Samples)
                if (Math.Abs(sample.TrackPosition - probe) < 1e-9)
                    playerSample = sample;
            foreach (BveRailSample sample in derivedGeometry.Samples)
                if (Math.Abs(sample.TrackPosition - probe) < 1e-9)
                    derivedSample = sample;
            Assert(playerSample != null && derivedSample != null,
                "derived geometry probe sample missing at " + probe);
            double dx = derivedSample.Position.X - playerSample.Position.X;
            double dy = derivedSample.Position.Y - playerSample.Position.Y;
            double dz = derivedSample.Position.Z - playerSample.Position.Z;
            double separation = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            Assert(Math.Abs(separation - 4.0) < 0.05,
                "derived named track drifted from its authored offset at " +
                probe + " m: separation " + separation);
        }

        // PutBetween one-sided model with the separation sign reversed:
        // the near-edge margin is preserved toward the second track.
        var straightStates = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 100.0 }
        };
        BveTrackRailGeometry firstGeometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            1, straightStates, 10.0, out firstGeometry),
            "reference rail for PutBetween sign test was rejected");
        var reversedStates = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0, LateralOffset = -12.47 },
            new BveRailState { TrackPosition = 100.0, LateralOffset = -12.47 }
        };
        BveTrackRailGeometry reversedGeometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            2, reversedStates, 10.0, out reversedGeometry),
            "second rail for PutBetween sign test was rejected");
        var betweenSource = new BveStructureModelLoadResult { IsValid = true };
        betweenSource.Root = new UnityEngine.GameObject("between-source");
        var betweenTemplate = new UnityEngine.GameObject("between-template");
        UnityEngine.Mesh betweenMesh = new UnityEngine.Mesh();
        betweenMesh.vertices = new[]
        {
            new UnityEngine.Vector3(3.2f, 1.05f, 0.0f),
            new UnityEngine.Vector3(7.2f, 1.05f, 0.0f),
            new UnityEngine.Vector3(3.2f, 1.05f, 25.1f),
            new UnityEngine.Vector3(7.2f, 1.05f, 25.1f)
        };
        betweenMesh.subMeshCount = 1;
        betweenMesh.SetTriangles(new[] { 0, 1, 2, 1, 3, 2 }, 0, false);
        betweenTemplate.AddComponent<UnityEngine.MeshFilter>().sharedMesh =
            betweenMesh;
        betweenTemplate.AddComponent<UnityEngine.MeshRenderer>().sharedMaterials =
            new[] { new UnityEngine.Material(
                UnityEngine.Shader.Find("Standard")) };
        betweenSource.Models[3] =
            new List<UnityEngine.GameObject> { betweenTemplate };
        var betweenPlacements = new BveStructurePlacementCatalog();
        betweenPlacements.TrackKeyToRailIndex[""] = 1;
        betweenPlacements.TrackKeyToRailIndex["2"] = 2;
        betweenPlacements.Placements.Add(new BveStructurePlacement
        {
            StructureIndex = 3,
            RailIndex = 1,
            IsBetween = true,
            RailKey = "",
            RailKey2 = "2",
            BetweenFlag = 1,
            TrackPosition = 50.0
        });
        BveStructureModelLoadResult betweenPlaced =
            BveStructurePlacementSceneBuilder.Build(betweenSource,
                betweenPlacements,
                new List<BveTrackRailGeometry>
                    { firstGeometry, reversedGeometry });
        UnityEngine.Vector3[] betweenDeformed = betweenPlaced.Models[3][0]
            .GetComponent<UnityEngine.MeshFilter>().sharedMesh.vertices;
        Assert(Math.Abs(betweenDeformed[0].x + 3.2f) < 1e-4 &&
            Math.Abs(betweenDeformed[1].x + 9.27f) < 1e-4,
            "PutBetween sign anomaly collapsed the near edge onto the " +
            "track centre: " + betweenDeformed[0].x + " / " +
            betweenDeformed[1].x);

        // Span chord anchored at the current distance; negative z extends
        // rearward along the chord, span=0 keeps distance-shifted centre.
        var spanPlacement = new BveStructurePlacement
        {
            RailIndex = 1,
            TrackPosition = 50.0,
            HasBveOrientation = true,
            Tilt = 3,
            Span = 25.0,
            Z = -5.0
        };
        BveRouteVector3 spanPosition, spanForward, spanUp;
        string spanDiagnostic;
        Assert(BveStructurePlacementTransform.TryEvaluate(
            firstGeometry, spanPlacement, out spanPosition, out spanForward,
            out spanUp, out spanDiagnostic) &&
            Math.Abs(spanPosition.Z - 45.0) < 1e-6,
            "span+z rearward extension did not offset along the chord: " +
            spanPosition.Z);
        spanPlacement.Span = 0.0;
        spanPlacement.Z = 10.0;
        Assert(BveStructurePlacementTransform.TryEvaluate(
            firstGeometry, spanPlacement, out spanPosition, out spanForward,
            out spanUp, out spanDiagnostic) &&
            Math.Abs(spanPosition.Z - 60.0) < 1e-6,
            "span=0 placement lost its distance-shifted centre: " +
            spanPosition.Z);

        // Open-ended repeater expansion is capped near the last authored
        // placement instead of running to dummy end-marker distances.
        BveRouteDocument openRepeaterRoute = BveRouteTextParser.Parse(
            "open-repeater.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Repeater['Ballast'].Begin0('0', 3, 25, 10, 'Ballast')\n" +
            "1000; .Structure['Station'].Put('0', 0, 0, 0, 0, 0, 0, 3, 25)\n" +
            "100000; .Curve.Begin(0, 0)\n");
        BveStructurePlacementCatalog openRepeaterPlacements =
            BveStructurePlacementParser.ParseDocument(openRepeaterRoute);
        double farthestOpenPlacement = 0.0;
        foreach (BveStructurePlacement placement in
            openRepeaterPlacements.Placements)
            farthestOpenPlacement = Math.Max(farthestOpenPlacement,
                placement.TrackPosition);
        Assert(farthestOpenPlacement <= 1500.0 &&
            farthestOpenPlacement >= 1000.0,
            "open repeater expanded to the dummy end distance: " +
            farthestOpenPlacement);

        // Gradient and curve resistance in the motion model.
        var motionConfig = new BveVehicleMotionConfig
        {
            MassKg = 250000.0,
            TotalCarCount = 8,
            MotorcarCount = 4,
            PowerNotchCount = 5,
            BrakeNotchCount = 8
        };
        var atSixty = new BveVehicleMotionState
        {
            SpeedMps = 60.0 / 3.6,
            TrackDistanceM = 0.0
        };
        string motionDiagnostic;
        BveVehicleMotionState flatNext = null, upNext = null,
            downNext = null, curveNext = null;
        Assert(BveVehicleMotionModel.TryStepWithForces(motionConfig,
            atSixty, 60000.0, 0.0, 1, 1.0, 0.0, 0.0,
            out flatNext, out motionDiagnostic) &&
            BveVehicleMotionModel.TryStepWithForces(motionConfig,
            atSixty, 60000.0, 0.0, 1, 1.0, 0.0303, 0.0,
            out upNext, out motionDiagnostic) &&
            BveVehicleMotionModel.TryStepWithForces(motionConfig,
            atSixty, 60000.0, 0.0, 1, 1.0, -0.0303, 0.0,
            out downNext, out motionDiagnostic) &&
            BveVehicleMotionModel.TryStepWithForces(motionConfig,
            atSixty, 60000.0, 0.0, 1, 1.0, 0.0, 1.0 / 300.0,
            out curveNext, out motionDiagnostic),
            "gradient/curve motion step failed: " + motionDiagnostic);
        double upDifferenceKmh =
            (flatNext.SpeedMps - upNext.SpeedMps) * 3.6;
        double downDifferenceKmh =
            (downNext.SpeedMps - flatNext.SpeedMps) * 3.6;
        Assert(Math.Abs(upDifferenceKmh - 1.07) < 0.02 &&
            Math.Abs(downDifferenceKmh - 1.07) < 0.02,
            "30.3 permille gradient did not change acceleration by " +
            "1.07 km/h/s: up " + upDifferenceKmh + " down " +
            downDifferenceKmh);
        Assert(Math.Abs(flatNext.SpeedMps - curveNext.SpeedMps) < 1e-12,
            "curve resistance acted without an authored factor");
        var curveConfig = new BveVehicleMotionConfig
        {
            MassKg = 250000.0,
            TotalCarCount = 8,
            MotorcarCount = 4,
            PowerNotchCount = 5,
            BrakeNotchCount = 8,
            HasCurveResistanceFactor = true,
            CurveResistanceFactor = 700.0
        };
        BveVehicleMotionState authoredCurveNext;
        Assert(BveVehicleMotionModel.TryStepWithForces(curveConfig,
            atSixty, 60000.0, 0.0, 1, 1.0, 0.0, 1.0 / 300.0,
            out authoredCurveNext, out motionDiagnostic) &&
            flatNext.SpeedMps > authoredCurveNext.SpeedMps,
            "authored curve resistance did not oppose motion");
        // Holding brake wins over a downhill grade at standstill; without
        // a brake the train rolls, and uphill without power it stays.
        var stoppedState = new BveVehicleMotionState();
        BveVehicleMotionState heldNext = null, rollNext = null,
            uphillNext = null;
        Assert(BveVehicleMotionModel.TryStepWithForces(motionConfig,
            stoppedState, 0.0, motionConfig.MassKg * 0.5, 1, 1.0,
            -0.0303, 0.0, out heldNext, out motionDiagnostic) &&
            heldNext.SpeedMps == 0.0,
            "braked train rolled on a downhill grade");
        Assert(BveVehicleMotionModel.TryStepWithForces(motionConfig,
            stoppedState, 0.0, 0.0, 1, 1.0,
            -0.0303, 0.0, out rollNext, out motionDiagnostic) &&
            rollNext.SpeedMps > 0.0,
            "unbraked train did not roll downhill");
        Assert(BveVehicleMotionModel.TryStepWithForces(motionConfig,
            stoppedState, 0.0, 0.0, 1, 1.0,
            0.0303, 0.0, out uphillNext, out motionDiagnostic) &&
            uphillNext.SpeedMps == 0.0,
            "unpowered train moved uphill");

        // Running resistance exists only from authored
        // RunningResistanceFactor coefficients; without them it is
        // exactly zero and the notch-only model applies no force.
        Assert(BveVehicleMotionModel.RunningResistanceN(
                motionConfig, 100.0 / 3.6) == 0.0,
            "running resistance acted without authored coefficients");
        var resistanceConfig = new BveVehicleMotionConfig
        {
            MassKg = 270970.0,
            TotalCarCount = 8,
            MotorcarCount = 4,
            PowerNotchCount = 5,
            BrakeNotchCount = 6,
            RunningResistanceFactors = new[] { 0.86, 40.0, 2950.0 }
        };
        double resistance60 = BveVehicleMotionModel.RunningResistanceN(
            resistanceConfig, 60.0 / 3.6);
        double resistance100 = BveVehicleMotionModel.RunningResistanceN(
            resistanceConfig, 100.0 / 3.6);
        Assert(Math.Abs(resistance60 - 3856.0) < 5.0 &&
            Math.Abs(resistance100 - 4725.0) < 5.0,
            "authored running resistance off: " + resistance60 +
            "/" + resistance100);
        var dummyState = new BveVehicleMotionState();
        for (int i = 0; i < 100; i++)
        {
            BveVehicleMotionState dummyNext;
            Assert(BveVehicleMotionModel.TryStep(resistanceConfig,
                dummyState, 5, 0, 1, 0.1,
                out dummyNext, out motionDiagnostic),
                "notch-only step failed");
            dummyState = dummyNext;
        }
        Assert(dummyState.SpeedMps == 0.0,
            "notch-only model synthesized tractive force");

        // Single-row (no-load current) table is constant at speed.
        BveVehiclePerformanceTable noLoadTable =
            BveVehiclePerformanceTableParser.Parse(
                "Vehicle/noload.csv",
                "BveTs Vehicle Performance Table 2.01:utf-8\n0,320\n");
        double noLoadValue;
        string tableDiagnostic;
        Assert(noLoadTable.TrySample(100.0, 0, out noLoadValue,
                out tableDiagnostic) &&
            Math.Abs(noLoadValue - 320.0) < 1e-9,
            "single-row no-load current table tapered at speed");

        // Current limits are authored only: unauthored (0) means
        // unlimited, never an estimated substitute.
        var manyParameters = new BveVehicleStepParameterTable
        {
            CurveCount = 20
        };
        double[] requiredNotch = new double[20];
        for (int i = 0; i < 20; i++) requiredNotch[i] = i;
        manyParameters.Rows.Add("RequiredNotch_Up",
            new BveVehicleStepParameterRow
            {
                Name = "RequiredNotch_Up", Values = requiredNotch
            });
        Assert(BveVehicleStepController.ResolveCurrentLimitA(
                manyParameters, 0, 0.0) == 0.0,
            "unauthored current limit was estimated");
        double[] authoredLimit = new double[20];
        double[] authoredFull = new double[20];
        for (int i = 0; i < 20; i++)
        {
            authoredLimit[i] = 390.0;
            authoredFull[i] = 470.0;
        }
        manyParameters.Rows.Add("CurrentLimitingValue_Empty",
            new BveVehicleStepParameterRow
            {
                Name = "CurrentLimitingValue_Empty", Values = authoredLimit
            });
        manyParameters.Rows.Add("CurrentLimitingValue_Full",
            new BveVehicleStepParameterRow
            {
                Name = "CurrentLimitingValue_Full", Values = authoredFull
            });
        Assert(Math.Abs(BveVehicleStepController.ResolveCurrentLimitA(
                manyParameters, 0, 0.0) - 390.0) < 1e-9 &&
            Math.Abs(BveVehicleStepController.ResolveCurrentLimitA(
                manyParameters, 0, 1.0) - 470.0) < 1e-9 &&
            Math.Abs(BveVehicleStepController.ResolveCurrentLimitA(
                manyParameters, 0, 0.5) - 430.0) < 1e-9,
            "authored current limit empty/full interpolation wrong");
        Assert(BveVehicleStepController.ResolveInternalNotchCeiling(
                manyParameters, 19) == 19 &&
            BveVehicleStepController.ResolveInternalNotchCeiling(
                manyParameters, 5) == 6,
            "internal notch ceiling semantics wrong");
        var offsetParameters = new BveVehicleStepParameterTable
        {
            CurveCount = 36
        };
        double[] offsetRequired = new double[36];
        for (int i = 0; i < 36; i++)
            offsetRequired[i] = Math.Max(2.0, i - 7.0);
        offsetParameters.Rows.Add("RequiredNotch_Up",
            new BveVehicleStepParameterRow
            {
                Name = "RequiredNotch_Up", Values = offsetRequired
            });
        Assert(BveVehicleStepController.ResolveInternalNotchCeiling(
                offsetParameters, 28) == 35,
            "internal notch ceiling treated the notch as a curve index");

        // Fixed-step accumulator planning.
        double remainder;
        Assert(BveDrivingInputRuntime.PlanSimulationSubsteps(0.1,
                out remainder) == 6 && Math.Abs(remainder) < 1e-9,
            "accumulator did not split 0.1 s into 1/60 s substeps");
        Assert(BveDrivingInputRuntime.PlanSimulationSubsteps(0.5,
                out remainder) == 15 && Math.Abs(remainder) < 1e-9,
            "accumulator did not cap accumulated time");
        Assert(BveDrivingInputRuntime.PlanSimulationSubsteps(0.001,
                out remainder) == 0 && Math.Abs(remainder - 0.001) < 1e-12,
            "accumulator dropped a sub-frame remainder");

        TestReapplyRecovery();
    }

    private static BveVehiclePerformanceLoader.Result
        CreateStepTestPerformance(
            int curveCount,
            Func<int, double> forceForCurve,
            Func<int, double> currentForCurve,
            Func<int, double> requiredNotchForCurve,
            double noLoadCurrent,
            double jerkUp)
    {
        var performance = new BveVehiclePerformanceLoader.Result();
        Func<Func<int, double>, BveVehiclePerformanceTable> makeTable =
            delegate(Func<int, double> valueForCurve)
            {
                var table = new BveVehiclePerformanceTable
                {
                    CurveCount = curveCount
                };
                double[] values = new double[curveCount];
                for (int i = 0; i < curveCount; i++)
                    values[i] = valueForCurve(i);
                table.Rows.Add(new BveVehiclePerformanceRow
                {
                    SpeedKph = 0.0, Values = values
                });
                table.Rows.Add(new BveVehiclePerformanceRow
                {
                    SpeedKph = 120.0, Values = values
                });
                return table;
            };
        performance.Tables.Add("Power.Force", makeTable(forceForCurve));
        performance.Tables.Add("Power.Current", makeTable(currentForCurve));
        performance.Tables.Add("Power.NoLoadCurrent",
            makeTable(delegate(int i) { return noLoadCurrent; }));
        var brakeForce = new BveVehiclePerformanceTable { CurveCount = 2 };
        brakeForce.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 0.0, Values = new[] { 0.0, 60000.0 }
        });
        brakeForce.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 120.0, Values = new[] { 0.0, 60000.0 }
        });
        var brakeCurrent = new BveVehiclePerformanceTable { CurveCount = 2 };
        brakeCurrent.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 0.0, Values = new[] { 0.0, 0.0 }
        });
        brakeCurrent.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 120.0, Values = new[] { 0.0, 0.0 }
        });
        performance.Tables.Add("Brake.Force", brakeForce);
        performance.Tables.Add("Brake.Current", brakeCurrent);

        var parameters = new BveVehicleStepParameterTable
        {
            CurveCount = curveCount
        };
        Action<string, Func<int, double>> addRow =
            delegate(string name, Func<int, double> valueForCurve)
            {
                double[] values = new double[curveCount];
                for (int i = 0; i < curveCount; i++)
                    values[i] = valueForCurve(i);
                parameters.Rows.Add(name, new BveVehicleStepParameterRow
                {
                    Name = name, Values = values
                });
            };
        addRow("RequiredNotch_Up", requiredNotchForCurve);
        addRow("RequiredNotch_Down", delegate(int i) { return -1.0; });
        addRow("StepDelay_Up", delegate(int i) { return 0.01; });
        addRow("StepDelay_Down", delegate(int i) { return 0.01; });
        addRow("JerkRegulation_Up", delegate(int i) { return jerkUp; });
        addRow("JerkRegulation_Down", delegate(int i) { return 1000.0; });
        addRow("ResetTime", delegate(int i) { return 0.5; });
        addRow("CurrentReducingTime", delegate(int i) { return 0.5; });
        addRow("BreakerDelay_On", delegate(int i) { return 0.1; });
        performance.StepParameters.Add("Power.Params", parameters);
        return performance;
    }

    private static double MeasureReapplyRecoverySeconds(
        BveVehiclePerformanceLoader.Result performance,
        string label)
    {
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 20000.0 }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, states, 10.0, out geometry),
            label + " reapply reference rail was rejected");
        var vehicleObject = new UnityEngine.GameObject(label + " Vehicle");
        var controller = new BveVehicleRuntimeController();
        var config = new BveVehicleMotionConfig
        {
            MassKg = 250000.0,
            TotalCarCount = 8,
            MotorcarCount = 4,
            PowerNotchCount = 5,
            BrakeNotchCount = 8
        };
        Assert(controller.Initialize(vehicleObject, geometry, 0.0, config),
            label + " reapply controller initialization failed");
        string diagnostic;
        Assert(controller.ConfigurePerformance(performance, out diagnostic),
            label + " reapply performance rejected: " + diagnostic);
        double dt = 1.0 / 60.0;
        controller.SetController(5, 0, 1);
        for (int i = 0; i < 60 * 180 &&
            controller.MotionState.SpeedMps * 3.6 < 80.0; i++)
            Assert(controller.Step(dt, out diagnostic),
                label + " reapply acceleration step failed: " + diagnostic);
        Assert(controller.MotionState.SpeedMps * 3.6 >= 80.0,
            label + " reapply test never reached 80 km/h");
        double preCoastCurrent = controller.PowerCurrentA;
        int preCoastCurve = controller.PowerStepState.CurveIndex;
        Assert(preCoastCurrent > 0.0,
            label + " reapply test had no power current at 80 km/h");

        controller.SetController(0, 0, 1);
        for (int i = 0; i < 18; i++)
            Assert(controller.Step(dt, out diagnostic),
                label + " coast step failed: " + diagnostic);
        Assert(controller.PowerStepState.CurveIndex == preCoastCurve,
            label + " internal step dropped immediately on notch-off");
        for (int i = 18; i < 180; i++)
            Assert(controller.Step(dt, out diagnostic),
                label + " coast step failed: " + diagnostic);

        controller.SetController(5, 0, 1);
        double elapsed = 0.0;
        for (int i = 0; i < 60 * 15; i++)
        {
            Assert(controller.Step(dt, out diagnostic),
                label + " reapply step failed: " + diagnostic);
            elapsed += dt;
            if (controller.HasPowerCurrent &&
                controller.PowerCurrentA >= 0.9 * preCoastCurrent)
                return elapsed;
        }
        return elapsed;
    }

    private static void TestReapplyRecovery()
    {
        // VVVF-like: one curve per handle notch, slow starting jerk.
        double vvvfRecovery = MeasureReapplyRecoverySeconds(
            CreateStepTestPerformance(
                6,
                delegate(int i) { return i * 12000.0; },
                delegate(int i) { return i * 120.0; },
                delegate(int i) { return i; },
                50.0, 100.0),
            "VVVF");
        // Authored only: ResetTime 0.5 s expired during the 3 s
        // coast, BreakerDelay_On 0.1 s, then Jerk 100 A/s from
        // no-load 50 A to 90% of 600 A takes about 5 s. No 85%
        // boost estimate shortens it.
        Assert(vvvfRecovery > 4.5 && vvvfRecovery < 5.5,
            "VVVF re-application recovery not authored-only: " +
            vvvfRecovery + " s");
        // Many-step without plugin configuration: handle notch
        // compares exactly as authored (curve 5 ceiling).
        double manyStepRecovery = MeasureReapplyRecoverySeconds(
            CreateStepTestPerformance(
                20,
                delegate(int i) { return i * 8000.0; },
                delegate(int i) { return 100.0 + i * 35.0; },
                delegate(int i) { return i; },
                100.0, 1000.0),
            "ManyStep");
        Assert(manyStepRecovery < 1.0,
            "many-step re-application recovery too slow: " +
            manyStepRecovery + " s");
        Console.WriteLine("Reapply recovery: VVVF " +
            vvvfRecovery.ToString("0.00") + " s, many-step " +
            manyStepRecovery.ToString("0.00") + " s");
    }

    private static void TestScenarioListModel()
    {
        var first = new BveScenarioInfo
        {
            Title = "Harbor Line",
            RouteTitle = "Harbor"
        };
        var second = new BveScenarioInfo
        {
            Title = "Mountain Line",
            RouteTitle = "Mountain"
        };
        var model = new BveScenarioListModel();
        model.SetScenarios(new[] { first, second });
        Assert(model.VisibleScenarios.Count == 2 &&
            model.SelectedIndex == 0 && model.SelectedScenario == first,
            "scenario list did not select the first available entry");
        Assert(model.Select(1) && model.SelectedScenario == second,
            "scenario list did not select the requested card");
        model.SetFilter("Mountain");
        Assert(model.VisibleScenarios.Count == 1 &&
            model.SelectedScenario == second,
            "scenario search did not preserve a matching selection");
        Assert(model.IndexOf(second) == 0 && model.IndexOf(first) == -1,
            "visible scenario lookup returned an index from the unfiltered catalog");
        model.SetFilter("no matching route");
        Assert(model.VisibleScenarios.Count == 0 &&
            model.SelectedScenario == null && !model.SelectNext(),
            "scenario search did not handle an empty result set");
        Assert(model.IndexOf(second) == -1,
            "scenario lookup returned an index for a filtered-out item");
        model.SetFilter(string.Empty);
        Assert(model.VisibleScenarios.Count == 2 &&
            model.SelectedScenario == first && model.SelectNext() &&
            model.SelectedScenario == second,
            "scenario list did not restore entries or keyboard-style navigation");
    }

    private static void TestScenarioCatalogScanDiagnostics()
    {
        Assert(BveScenarioParser.IsScenarioHeaderLine("BveTs Scenario 2.00") &&
            BveScenarioParser.IsScenarioHeaderLine("\uFEFF  BveTs Scenario 2.00") &&
            BveScenarioParser.IsScenarioHeaderLine("\u200BBveTs Scenario 2.00"),
            "scenario header detection rejected BOM, zero-width prefix or version text");

        var tree = new InMemoryScenarioTree();
        tree.Add("Routes/route.txt", "BveTs Map 2.02:utf-8\n0; .Curve(0)\n");
        tree.Add("Vehicles/Vehicle.txt", "BveTs Vehicle 2.02:utf-8\n");
        tree.Add("Main.txt",
            "BveTs Scenario\nTitle = Main Test\nRoute = Routes/route.txt\n");
        tree.Add("Nested/ShouldNotAppear.txt",
            "BveTs Scenario\nTitle = Nested Scenario\nRoute = Routes/route.txt\n");
        tree.AddUnreadable("Unreadable.txt");

        var diagnostics = new List<string>();
        List<BveScenarioInfo> scenarios = BveScenarioCatalog.Scan(tree, diagnostics);
        Assert(scenarios.Count == 1 &&
            scenarios[0].Title == "Main Test",
            "unreadable or unrelated text files were incorrectly shown as scenario cards");
        bool foundUnreadableDiagnostic = false;
        for (int i = 0; i < diagnostics.Count; i++)
            if (diagnostics[i].Contains("Unreadable.txt"))
                foundUnreadableDiagnostic = true;
        Assert(foundUnreadableDiagnostic,
            "catalog scan did not report an unreadable text file separately");

        var incrementalResults = new List<BveScenarioInfo>();
        var incrementalDiagnostics = new List<string>();
        bool reportedScenarioPhase = false;
        int yieldedSteps = 0;
        var incrementalScan = BveScenarioCatalog.ScanIncrementally(
            tree, incrementalResults, incrementalDiagnostics,
            (phase, completed, total) =>
            {
                if (phase == "シナリオ情報を確認中" && total > 0)
                    reportedScenarioPhase = true;
            });
        while (incrementalScan.MoveNext())
            yieldedSteps++;
        Assert(incrementalResults.Count == 1 &&
            incrementalResults[0].Title == "Main Test",
            "incremental catalog scan did not find the scenario");
        Assert(reportedScenarioPhase && yieldedSteps >= 4,
            "incremental catalog scan did not yield/report progress per item");

        var selectiveTree = new SelectiveInMemoryScenarioTree();
        selectiveTree.Add("FastStart.txt",
            "BveTs Scenario\nTitle = Fast Start\n" +
            "Route = Data/Route.map\nVehicle = Data/Vehicle/Vehicle.txt\n");
        selectiveTree.Add("Data/Route.map", "BveTs Map 2.02:utf-8\n");
        selectiveTree.Add("Data/Vehicle/Vehicle.txt", "BveTs Vehicle 2.00:utf-8\n");
        selectiveTree.Add("Unrelated/NeverRead.txt",
            "BveTs Scenario\nTitle = Must Not Be Read\n");
        List<BveScenarioInfo> selectiveResults =
            BveScenarioCatalog.Scan(selectiveTree, new List<string>());
        Assert(selectiveResults.Count == 1 &&
            selectiveResults[0].Title == "Fast Start",
            "selective scan did not limit Scenario candidates to root TXT files");
        Assert(selectiveTree.RecursiveEnumerationCount == 0,
            "selective scan fell back to recursive enumeration");
        Assert(selectiveTree.ReadPaths.Count == 1 &&
            selectiveTree.ReadPaths.Contains("FastStart.txt"),
            "selective scan read unrelated nested text files");
        Assert(selectiveTree.ExistenceChecks >= 2,
            "selective scan did not resolve the referenced Route and Vehicle files");
    }

    private static void TestPanel2ConfigParser()
    {
        string config =
            "BveTs Instrument Panel 2.01:utf-8\n" +
            "[This]\nResolution = 1024, 768\nCenter = 512, 384\n" +
            "DaytimeImage = panel.png\nTransparentColor = FF00FF\n" +
            "[Needle]\nSubject = kmph\nLocation = 500, 600\n" +
            "DaytimeImage = speed.png\nOrigin = 12, 48\nRadius = 48\n" +
            "InitialAngle = -120\nLastAngle = 120\nMinimum = 0\nMaximum = 160\n" +
            "NaturalFreq = 4\nDampingRatio = 0.7\nStopPin = true\n" +
            "[PilotLamp]\nSubject = true\nLocation = 20, 30\nDaytimeImage = lamp.png\n" +
            "[DigitalGauge]\nSubject = kmph\nLocation = 500, 600\nRadius = 42\n" +
            "InitialAngle = -120\nLastAngle = 120\nMinimum = 0\nMaximum = 160\n" +
            "Color = 00FF00\nTransparentColor = 112233\nStep = 5\n";
        BvePanel2ConfigDocument parsed = BvePanel2ConfigParser.Parse("Train/panel2.cfg", config);
        Assert(parsed.IsValid, "valid Panel2.cfg was rejected");
        Assert(parsed.Width == 1024 && parsed.Height == 768 &&
            parsed.HasExplicitResolutionHeight &&
            parsed.TransparentColor == "FF00FF",
            "Panel2 two-value compatibility resolution or global transparent color was not parsed");

        BvePanel2ConfigDocument standardResolution = BvePanel2ConfigParser.Parse(
            "Train/panel2.cfg",
            "BveTs Instrument Panel 2.01:utf-8\n[This]\nResolution = 1024\n");
        Assert(standardResolution.IsValid &&
            standardResolution.Width == 1024 &&
            standardResolution.Height == 0 &&
            !standardResolution.HasExplicitResolutionHeight,
            "BVE standard single-value horizontal Panel2 resolution was rejected");

        // Real BVE 5.4-5.6 era vehicles (for example every panel in the
        // Osaka Monorail pack) use the 2.00 header with the same layout.
        // Rejecting it discarded the whole cab panel on device.
        BvePanel2ConfigDocument panel200 = BvePanel2ConfigParser.Parse(
            "Train/Panel/Panel.txt",
            config.Replace("BveTs Instrument Panel 2.01:utf-8",
                "BveTs Instrument Panel 2.00:shift_jis"));
        Assert(panel200.IsValid && panel200.Elements.Count == 3 &&
            panel200.Header == "BveTs Instrument Panel 2.00",
            "Panel2 2.00 header used by real vehicles was rejected: " +
            string.Join(" | ", panel200.Diagnostics.ToArray()));

        BvePanel2ConfigDocument panelVersion10 = BvePanel2ConfigParser.Parse(
            "Train/Panel/Panel.txt",
            config.Replace("BveTs Instrument Panel 2.01:utf-8", "Version 1.0"));
        Assert(panelVersion10.IsValid && panelVersion10.Elements.Count == 3,
            "legacy Version 1.0 panel header was rejected");

        BvePanel2ConfigDocument unknownHeader = BvePanel2ConfigParser.Parse(
            "Train/Panel/Panel.txt",
            config.Replace("BveTs Instrument Panel 2.01:utf-8",
                "BveTs Instrument Panel 9.99:utf-8"));
        Assert(!unknownHeader.IsValid &&
            unknownHeader.Diagnostics.Exists(delegate(string item)
            { return item.Contains("9.99"); }),
            "unknown Panel2 header was accepted or not reported verbatim");

        // Unsupported standard sections (LinearGauge/Timetable) are skipped
        // with a warning instead of discarding the whole panel.
        BvePanel2ConfigDocument unsupportedSection = BvePanel2ConfigParser.Parse(
            "Train/Panel/Panel.txt",
            config + "[LinearGauge]\nSubject = kmph\nLocation = 10, 10\n" +
            "[Timetable]\nLocation = 20, 20\n");
        Assert(unsupportedSection.IsValid &&
            unsupportedSection.Elements.Count == 3 &&
            unsupportedSection.Warnings.Count == 2,
            "unsupported Panel2 section invalidated the whole panel");
        Assert(parsed.Elements.Count == 3, "Panel2 elements were not parsed");
        Assert(parsed.Elements[0].HasOrigin,
            "Panel2 explicitly configured needle Origin was not recorded");
        Assert(parsed.Elements[0].Type == BvePanel2ElementType.Needle &&
            parsed.Elements[0].Subject == "kmph" &&
            parsed.Elements[0].DaytimeImagePath == "Train/speed.png" &&
            Math.Abs(parsed.Elements[0].Maximum - 160.0) < 1e-9 &&
            Math.Abs(parsed.Elements[0].Radius - 48.0) < 1e-9 &&
            parsed.Elements[0].HasNaturalFrequency &&
            parsed.Elements[0].HasDampingRatio &&
            parsed.Elements[0].StopPin,
            "Panel2 speed needle settings were not retained");
        Assert(parsed.Elements[1].Type == BvePanel2ElementType.PilotLamp,
            "Panel2 pilot lamp section was not parsed");
        Assert(parsed.Elements[2].Type == BvePanel2ElementType.DigitalGauge &&
            Math.Abs(parsed.Elements[2].Radius - 42.0) < 1e-9 &&
            parsed.Elements[2].Color == "00FF00" &&
            parsed.Elements[2].TransparentColor == "112233" &&
            Math.Abs(parsed.Elements[2].Step - 5.0) < 1e-9,
            "Panel2 DigitalGauge parameters were not retained");

        BvePanel2ConfigDocument invalid = BvePanel2ConfigParser.Parse(
            "Train/panel2.cfg",
            "BveTs Panel 2.0:utf-8\n[Needle]\nSubject = kmph\n" +
            "DaytimeImage = ../../outside.png\nMaximum = NaN\n");
        Assert(!invalid.IsValid && invalid.Diagnostics.Count > 0,
            "unsafe Panel2 image path or invalid numeric value was accepted");

        BvePanel2ConfigDocument invalidResolution = BvePanel2ConfigParser.Parse(
            "Train/panel2.cfg",
            "BveTs Instrument Panel 2.01:utf-8\n[This]\nResolution = 1024, 0\n");
        Assert(!invalidResolution.IsValid &&
            invalidResolution.Diagnostics.Exists(delegate(string item)
            { return item.IndexOf("Resolution", StringComparison.OrdinalIgnoreCase) >= 0; }),
            "Panel2 compatibility resolution with a zero height was accepted");

        // Real kei-series panels disable unwanted lamps/needles by
        // commenting out DaytimeImage (or every key). That must drop
        // only the element, never the whole panel (43 Hankyu vehicles
        // fell back to the basic display because of this).
        BvePanel2ConfigDocument disabledElements = BvePanel2ConfigParser.Parse(
            "Train/Panel/Panel.txt",
            config +
            "[PilotLamp]\nSubject = ats73\nLocation = 10, 10\n" +
            ";DaytimeImage = lamp.png\n" +
            "[PilotLamp]\n;Subject = am\n;DaytimeImage = lamp.png\n" +
            "[Needle]\nSubject = am\nLocation = 20, 20\n" +
            "Minimum = 1000\nMaximum = 0\n");
        Assert(disabledElements.IsValid &&
            disabledElements.Elements.Count == 3 &&
            disabledElements.Warnings.Count == 3,
            "commented-out Panel2 elements invalidated the whole panel: " +
            string.Join(" | ", disabledElements.Diagnostics.ToArray()));

        string configWithoutNeedleOrigin = config.Replace(
            "Origin = 12, 48\n", string.Empty);
        BvePanel2ConfigDocument defaultOrigin = BvePanel2ConfigParser.Parse(
            "Train/panel2.cfg", configWithoutNeedleOrigin);
        Assert(defaultOrigin.IsValid &&
            defaultOrigin.Elements.Count == 3 &&
            !defaultOrigin.Elements[0].HasOrigin,
            "Panel2 needle without Origin should retain the centered-image default");
    }

    private static void TestCabInstrumentFormatting()
    {
        Assert(BveDrivingInputRuntime.IsPanelSubjectWaitingForRuntime("bc") &&
            BveDrivingInputRuntime.IsPanelSubjectWaitingForRuntime(" BP ") &&
            BveDrivingInputRuntime.IsPanelSubjectWaitingForRuntime("er") &&
            BveDrivingInputRuntime.IsPanelSubjectWaitingForRuntime("mr") &&
            BveDrivingInputRuntime.IsPanelSubjectWaitingForRuntime("sap") &&
            BveDrivingInputRuntime.IsPanelSubjectWaitingForRuntime("csc") &&
            !BveDrivingInputRuntime.IsPanelSubjectWaitingForRuntime("door"),
            "Panel2 pneumatic or constant-speed subjects were not marked as awaiting subsystem telemetry, or the now-supported door subject still was");
        Assert(!BveDrivingInputRuntime.IsPanelSubjectWaitingForRuntime("doorl0") &&
            !BveDrivingInputRuntime.IsPanelSubjectWaitingForRuntime("doorr0") &&
            BveDrivingInputRuntime.IsPanelSubjectWaitingForRuntime("ats0") &&
            BveDrivingInputRuntime.IsPanelSubjectWaitingForRuntime("ats255") &&
            !BveDrivingInputRuntime.IsPanelSubjectWaitingForRuntime("ats256") &&
            !BveDrivingInputRuntime.IsPanelSubjectWaitingForRuntime("unknown"),
            "Panel2 indexed ATS subjects were accepted outside their supported index ranges, or door subjects are still awaiting telemetry");
        UnityEngine.Color[] keyedPixels =
        {
            new UnityEngine.Color(0f, 0f, 1f, 1f),
            new UnityEngine.Color(1f, 0f, 1f, 1f),
            new UnityEngine.Color(0f, 1f, 0f, 0.5f)
        };
        int keyedCount = BveDrivingInputRuntime.ApplyTransparentColorKey(
            keyedPixels, "0000FF");
        Assert(keyedCount == 1 && keyedPixels[0].a == 0f &&
            keyedPixels[1].a == 1f && keyedPixels[2].a == 0.5f,
            "Panel2 transparent color key did not affect only matching RGB pixels");
        Assert(BveDrivingInputRuntime.ApplyTransparentColorKey(
            keyedPixels, "bad") == 0 &&
            BveDrivingInputRuntime.BuildPanelTextureKey("panel.png", "0000FF") !=
            BveDrivingInputRuntime.BuildPanelTextureKey("panel.png", "FF00FF"),
            "Panel2 texture key validation or per-color texture caching failed");
        Assert(BveDrivingInputRuntime.TryGetSignedPanelCurrent(
            true, 420.0, false, 0.0, false, out double tractionCurrent) &&
            tractionCurrent == 420.0,
            "Panel2 ammeter did not select positive traction current");
        Assert(BveDrivingInputRuntime.TryGetSignedPanelCurrent(
            false, 0.0, true, 180.0, false, out double brakingCurrent) &&
            brakingCurrent == -180.0,
            "Panel2 ammeter did not show braking current as negative");
        Assert(BveDrivingInputRuntime.TryGetSignedPanelCurrent(
            true, 0.0, true, 0.0, true, out double coastingCurrent) &&
            coastingCurrent == 0.0 &&
            BveDrivingInputRuntime.TryGetSignedPanelCurrent(
                false, 0.0, true, 50.0, false, out double automaticBrakeCurrent) &&
            automaticBrakeCurrent == -50.0,
            "Panel2 ammeter did not combine active traction/brake current samples");
        Assert(BveDrivingInputRuntime.TryGetSignedPanelCurrent(
            false, 0.0, false, 0.0, true, out double sampledCoastingCurrent) &&
            sampledCoastingCurrent == 0.0 &&
            !BveDrivingInputRuntime.TryGetSignedPanelCurrent(
                false, 0.0, false, 0.0, false, out double unavailableCoastingCurrent) &&
            !BveDrivingInputRuntime.TryGetSignedPanelCurrent(
                true, double.NaN, false, 0.0, true, out double invalidCurrent),
            "Panel2 ammeter did not distinguish measured coasting zero from unavailable or invalid telemetry");
        Assert(BveDrivingInputRuntime.TryGetPanelMotionSubjectValue(
            "kmph", -10.0, out double speedKmph) &&
            Math.Abs(speedKmph - 36.0) < 1e-9 &&
            BveDrivingInputRuntime.TryGetPanelMotionSubjectValue(
                "mph", 10.0, out double speedMph) &&
            Math.Abs(speedMph - 22.369362920544) < 1e-9 &&
            BveDrivingInputRuntime.TryGetPanelMotionSubjectValue(
                "ms", -10.0, out double speedMs) &&
            Math.Abs(speedMs - 10.0) < 1e-9 &&
            BveDrivingInputRuntime.TryGetPanelMotionSubjectValue(
                "acc", 10.0, -1.25, true, out double acceleration) &&
            Math.Abs(acceleration + 1.25) < 1e-9 &&
            !BveDrivingInputRuntime.TryGetPanelMotionSubjectValue(
                "acc", 10.0, 0.0, false, out double unavailableAcceleration) &&
            !BveDrivingInputRuntime.TryGetPanelMotionSubjectValue(
                "bc", 10.0, out double ignoredPressure),
            "Panel2 kmph/mph/ms/acc subject mapping or unavailable/unknown-subject rejection failed");
        Assert(Math.Abs(BveDrivingInputRuntime.MetersPerSecondToMilesPerHour(10.0) -
            22.369362920544) < 1e-9 &&
            BveDrivingInputRuntime.MetersPerSecondToMilesPerHour(-10.0) > 22.36 &&
            BveDrivingInputRuntime.MetersPerSecondToMilesPerHour(double.NaN) == 0.0,
            "Panel2 mph speed conversion did not handle normal, reverse or invalid speed");
        Assert(BveDrivingInputRuntime.TryGetPanelClockSubjectValue(
            "hour", 21.5, out double clockHour) && clockHour == 21.0,
            "Panel2 hour subject did not return the integer hour");
        Assert(BveDrivingInputRuntime.TryGetPanelClockSubjectValue(
            "min", 21.5, out double clockMinute) && clockMinute == 30.0,
            "Panel2 min subject did not return the minute");
        Assert(BveDrivingInputRuntime.TryGetPanelClockSubjectValue(
            "sec", 21.5001, out double clockSecond) && clockSecond == 0.0,
            "Panel2 sec subject did not return the second");
        Assert(!BveDrivingInputRuntime.TryGetPanelClockSubjectValue(
            "ats0", 12.0, out double ignoredClock) &&
            !BveDrivingInputRuntime.TryGetPanelClockSubjectValue(
            "hour", double.NaN, out ignoredClock),
            "unsupported or invalid Panel2 clock subject was accepted");
        Assert(BveDrivingInputRuntime.ExtractPanelSubjectDigit(5.0, 0) == 5.0 &&
            BveDrivingInputRuntime.ExtractPanelSubjectDigit(5.0, 1) == 10.0 &&
            BveDrivingInputRuntime.ExtractPanelSubjectDigit(5.0, 2) == 10.0 &&
            BveDrivingInputRuntime.ExtractPanelSubjectDigit(0.0, 0) == 0.0 &&
            BveDrivingInputRuntime.ExtractPanelSubjectDigit(10.0, 0) == 0.0 &&
            BveDrivingInputRuntime.ExtractPanelSubjectDigit(10.0, 1) == 1.0 &&
            BveDrivingInputRuntime.ExtractPanelSubjectDigit(99.0, 1) == 9.0 &&
            BveDrivingInputRuntime.ExtractPanelSubjectDigit(99.0, 2) == 10.0 &&
            BveDrivingInputRuntime.ExtractPanelSubjectDigit(100.0, 1) == 0.0 &&
            BveDrivingInputRuntime.ExtractPanelSubjectDigit(372.0, 2) == 3.0,
            "Panel2 decimal digit extraction or leading-digit frame 10 failed");
        Assert(Math.Abs(BveDrivingInputRuntime.QuantizeDigitalGaugeValue(17.0, 5.0) - 15.0) < 1e-9 &&
            Math.Abs(BveDrivingInputRuntime.QuantizeDigitalGaugeValue(17.0, -5.0) - 20.0) < 1e-9 &&
            Math.Abs(BveDrivingInputRuntime.QuantizeDigitalGaugeValue(17.0, 0.0) - 17.0) < 1e-9,
            "DigitalGauge positive, negative or smooth step quantization failed");
        Assert(BveDrivingInputRuntime.IsDigitalGaugeArcPixelVisible(
            300.0, 240.0, 120.0, true) &&
            !BveDrivingInputRuntime.IsDigitalGaugeArcPixelVisible(
            180.0, 240.0, 120.0, true),
            "DigitalGauge clockwise arc mask was incorrect");
        Assert(BveDrivingInputRuntime.IsDigitalGaugeArcPixelVisible(
            0.0, 120.0, 240.0, false) &&
            !BveDrivingInputRuntime.IsDigitalGaugeArcPixelVisible(
            180.0, 120.0, 240.0, false),
            "DigitalGauge counter-clockwise arc mask was incorrect");
        double needleAngle = -120.0;
        double needleVelocity = 0.0;
        for (int frame = 0; frame < 120; frame++)
            Assert(BveDrivingInputRuntime.IntegrateDampedNeedle(
                ref needleAngle, ref needleVelocity, 120.0,
                40.0, 0.7, 0.05),
                "underdamped Panel2 needle integration rejected valid input");
        Assert(Math.Abs(needleAngle - 120.0) < 0.01 &&
            Math.Abs(needleVelocity) < 0.1,
            "underdamped Panel2 needle did not converge stably to its target");

        needleAngle = 0.0;
        needleVelocity = 0.0;
        Assert(BveDrivingInputRuntime.IntegrateDampedNeedle(
            ref needleAngle, ref needleVelocity, 30.0,
            8.0, 1.0, 0.05) &&
            needleAngle > 0.0 && needleAngle < 30.0,
            "critically damped Panel2 needle did not advance smoothly");

        needleAngle = 0.0;
        needleVelocity = 0.0;
        for (int frame = 0; frame < 120; frame++)
            Assert(BveDrivingInputRuntime.IntegrateDampedNeedle(
                ref needleAngle, ref needleVelocity, 30.0,
                8.0, 2.0, 0.05),
                "overdamped Panel2 needle integration rejected valid input");
        Assert(Math.Abs(needleAngle - 30.0) < 0.01,
            "overdamped Panel2 needle did not converge to its target");

        Assert(!BveDrivingInputRuntime.IntegrateDampedNeedle(
            ref needleAngle, ref needleVelocity, 0.0,
            0.0, 0.7, 0.05),
            "Panel2 needle integration accepted a zero natural frequency");
        Assert(BveDrivingInputRuntime.MapPanelReverserValue(-1) == 0 &&
            BveDrivingInputRuntime.MapPanelReverserValue(0) == 1 &&
            BveDrivingInputRuntime.MapPanelReverserValue(1) == 2,
            "Panel2 reverser subject did not map backward/neutral/forward to 0/1/2");
        Assert(BveDrivingInputRuntime.TryCalculatePanel2ImageLayout(
            1920f, 1080f, 1600, 900, 1600.0, 800.0, 450.0,
            out float panelScale, out float panelLeft, out float panelTop) &&
            Math.Abs(panelScale - 1.2f) < 1e-6 &&
            Math.Abs(panelLeft) < 1e-6 && Math.Abs(panelTop) < 1e-6,
            "Panel2 image layout did not honor Resolution and Center");
        Assert(BveDrivingInputRuntime.TryCalculatePanel2ImageLayout(
            1280f, 720f, 1600, 900, 1600.0, 0.0, 0.0,
            out panelScale, out panelLeft, out panelTop) &&
            Math.Abs(panelScale - 0.8f) < 1e-6 &&
            Math.Abs(panelLeft - 640f) < 1e-6 &&
            Math.Abs(panelTop - 360f) < 1e-6,
            "Panel2 image origin was not aligned to the configured screen center");
        Assert(!BveDrivingInputRuntime.TryCalculatePanel2ImageLayout(
            0f, 720f, 1600, 900, 1600.0, 800.0, 450.0,
            out panelScale, out panelLeft, out panelTop),
            "Panel2 layout accepted an empty viewport");
        Assert(BveDrivingInputRuntime.TryCalculatePanel2ImageLayout(
            1920f, 1080f, 1600, 1200, 1600.0, 1200.0,
            800.0, 600.0, out panelScale, out panelLeft, out panelTop) &&
            Math.Abs(panelScale - 0.9f) < 1e-6 &&
            Math.Abs(panelLeft - 240f) < 1e-6 &&
            Math.Abs(panelTop) < 1e-6,
            "Panel2 layout ignored the configured Resolution height when fitting the viewport");
        // Default panel layout height-fits the visible rectangle
        // (Left/Right/Top/Bottom): top and bottom edges align with the
        // screen, centred horizontally, black bars on both sides.
        Assert(BveDrivingInputRuntime.TryCalculatePanel2HeightFitLayout(
            1920f, 1080f, 0.0, 0.0, 1600.0, 1200.0, 1f, 0f, 0f,
            out panelScale, out panelLeft, out panelTop,
            out UnityEngine.Rect panelRect) &&
            Math.Abs(panelScale - 0.9f) < 1e-6 &&
            Math.Abs(panelRect.x - 240f) < 1e-4 &&
            Math.Abs(panelRect.y) < 1e-6 &&
            Math.Abs(panelRect.width - 1440f) < 1e-4 &&
            Math.Abs(panelRect.height - 1080f) < 1e-4 &&
            Math.Abs(panelLeft - 240f) < 1e-4 &&
            Math.Abs(panelTop) < 1e-6,
            "Panel2 layout did not fit the screen height exactly");
        // Hankyu 7300 series 7321 on a 2048x921 device: Resolution=1900,
        // visible rectangle (30,30)-(2018,1464) inside a 2048x2048
        // bitmap. Height-fitting the rectangle gives scale 921/1434,
        // a 1277x921 panel centred with ~386px black bars each side.
        // (Fitting the Resolution space instead gave the floating
        // 993px-wide panel ending at y=724 seen on the device.)
        Assert(BveDrivingInputRuntime.TryCalculatePanel2HeightFitLayout(
            2048f, 921f, 30.0, 30.0, 2018.0, 1464.0, 1f, 0f, 0f,
            out panelScale, out panelLeft, out panelTop,
            out panelRect) &&
            Math.Abs(panelScale - 921f / 1434f) < 1e-6 &&
            Math.Abs(panelRect.y) < 1e-4 &&
            Math.Abs(panelRect.height - 921f) < 1e-3 &&
            Math.Abs(panelRect.width - 1276.8f) < 0.5f &&
            Math.Abs(panelRect.x - 385.6f) < 0.5f &&
            Math.Abs(2048f - (panelRect.x + panelRect.width) - 385.6f) < 0.5f &&
            Math.Abs(panelLeft - (panelRect.x - 30f * panelScale)) < 1e-3 &&
            Math.Abs(panelTop - -19.3f) < 0.5f,
            "7321 panel did not height-fit its visible rectangle");
        Assert(BveDrivingInputRuntime.TryCalculatePanel2HeightFitLayout(
            1920f, 1080f, 0.0, 0.0, 1600.0, 1200.0, 0.5f, 10f, -20f,
            out panelScale, out panelLeft, out panelTop,
            out panelRect) &&
            Math.Abs(panelScale - 0.45f) < 1e-6 &&
            Math.Abs(panelRect.x - 610f) < 1e-4 &&
            Math.Abs(panelRect.y - 250f) < 1e-4 &&
            Math.Abs(panelRect.height - 540f) < 1e-4,
            "Panel2 height-fit layout ignored user scale/offset");
        Assert(!BveDrivingInputRuntime.TryCalculatePanel2HeightFitLayout(
            1920f, 1080f, 0.0, 0.0, 1600.0, 1200.0, 0f, 0f, 0f,
            out panelScale, out panelLeft, out panelTop, out panelRect),
            "Height-fit Panel2 layout accepted a zero user scale");
        Assert(!BveDrivingInputRuntime.TryCalculatePanel2HeightFitLayout(
            1920f, 1080f, 100.0, 100.0, 100.0, 1200.0, 1f, 0f, 0f,
            out panelScale, out panelLeft, out panelTop, out panelRect),
            "Height-fit Panel2 layout accepted an empty visible rectangle");
        // Slide zones cover the black bars, with a minimum overlay zone
        // when the panel fills the screen width.
        BveDrivingInputRuntime.CalculateSideControlEdges(
            2048f, true, new UnityEngine.Rect(385.6f, 0f, 1276.8f, 921f),
            205f, 1843f, out float leftEdge, out float rightEdge);
        Assert(Math.Abs(leftEdge - 385.6f) < 0.5f &&
            Math.Abs(rightEdge - 1662.4f) < 0.5f,
            "Slide zones did not cover the black bars");
        BveDrivingInputRuntime.CalculateSideControlEdges(
            2048f, true, new UnityEngine.Rect(0f, 0f, 2048f, 921f),
            205f, 1843f, out leftEdge, out rightEdge);
        Assert(Math.Abs(leftEdge - 2048f * 0.14f) < 0.5f &&
            Math.Abs(rightEdge - 2048f * 0.86f) < 0.5f,
            "Slide zones lost their minimum overlay width");
        BveDrivingInputRuntime.CalculateSideControlEdges(
            2048f, false, new UnityEngine.Rect(), 205f, 1843f,
            out leftEdge, out rightEdge);
        Assert(leftEdge == 205f && rightEdge == 1843f,
            "Slide zones ignored the letterbox fallback");
        // Diagnostic width follows the left black bar, clamped readable.
        Assert(Math.Abs(BveDrivingInputRuntime
                .CalculateDiagnosticWidthPixels(2048f, 385.6f) - 369.6f) < 0.5f &&
            BveDrivingInputRuntime
                .CalculateDiagnosticWidthPixels(2048f, 205f) == 300f &&
            BveDrivingInputRuntime
                .CalculateDiagnosticWidthPixels(2048f, 900f) == 620f,
            "Diagnostic width did not follow the black bar");
        // Wrapped diagnostics keep the material count token intact.
        string wrappedDiagnostic = BveDrivingInputRuntime.WrapDiagnosticText(
            "背景材質: fine-k-tex=kyoto_finebm1.dds queue=1000 方位-56度 " +
            "shader=BVE/VertexColorStandard, mainTextureなし材質 12/345, " +
            "fog=off 環境光0.50", 29f);
        Assert(wrappedDiagnostic.Contains("mainTextureなし材質 12/345"),
            "Wrapped diagnostic split the mainTexture material count");
        foreach (string wrappedLine in wrappedDiagnostic.Split('\n'))
        {
            float weightedWidth = 0f;
            foreach (char c in wrappedLine)
                weightedWidth += c < 0x1100 ? 0.55f : 1f;
            Assert(weightedWidth <= 29.01f,
                "Wrapped diagnostic line exceeded its width: " + wrappedLine);
        }
        // Camera shake: zero strength / standstill is exactly still,
        // moving at full strength stays within a few centimetres.
        BveDrivingInputRuntime.ComputeCameraShake(
            1234.5, 20.0, 0, out UnityEngine.Vector3 shakeOffset,
            out float shakeRoll, out float shakePitch);
        Assert(shakeOffset == UnityEngine.Vector3.zero &&
            shakeRoll == 0f && shakePitch == 0f,
            "Camera shake was not disabled at strength 0");
        BveDrivingInputRuntime.ComputeCameraShake(
            1234.5, 0.0, 100, out shakeOffset, out shakeRoll, out shakePitch);
        Assert(shakeOffset == UnityEngine.Vector3.zero,
            "Camera shake moved while stopped");
        bool shakeMoved = false;
        for (double pos = 0.0; pos < 200.0; pos += 0.7)
        {
            BveDrivingInputRuntime.ComputeCameraShake(
                pos, 25.0, 100, out shakeOffset, out shakeRoll, out shakePitch);
            Assert(Math.Abs(shakeOffset.y) < 0.06f &&
                Math.Abs(shakeOffset.x) < 0.03f &&
                Math.Abs(shakeRoll) < 0.8f,
                "Camera shake exceeded sane bounds at " + pos + " m");
            if (shakeOffset.y != 0f) shakeMoved = true;
        }
        Assert(shakeMoved, "Camera shake never moved at full strength");
        Assert(BveCabDisplaySettingsRuntime.ClampPanelScalePercent(10) == 70 &&
            BveCabDisplaySettingsRuntime.ClampPanelScalePercent(999) == 150 &&
            BveCabDisplaySettingsRuntime.ClampPanelOffsetPercent(-99) == -25 &&
            BveCabDisplaySettingsRuntime.ClampCameraShakePercent(999) == 100 &&
            BveCabDisplaySettingsRuntime.ClampCameraShakePercent(-1) == 0,
            "Cab display settings were not clamped");
        Assert(BveDrivingInputRuntime.FormatInstrumentValue(72f, "km/h", 160f) == "72 / 160 km/h",
            "cab speedometer value formatting failed");
        Assert(BveDrivingInputRuntime.BuildInstrumentBar(80f, 160f) == "[######------]",
            "cab speedometer bar did not reflect half scale");
        Assert(BveDrivingInputRuntime.BuildInstrumentBar(500f, 160f) == "[############]",
            "cab speedometer bar did not clamp to full scale");
        Assert(BveDrivingInputRuntime.BuildInstrumentBar(float.NaN, 160f) == "[------------]",
            "cab instrument did not handle invalid telemetry");
    }

    private static void TestDrivingSwipeDirectionMapping()
    {
        Assert(BveDrivingInputRuntime.IsWideControlLayout(1920f, 1080f) &&
            BveDrivingInputRuntime.IsWideControlLayout(2560f, 1080f) &&
            BveDrivingInputRuntime.IsWideControlLayout(1280f, 720f),
            "16:9 and wider landscape screens must enable side-slide controls");
        Assert(!BveDrivingInputRuntime.IsWideControlLayout(1600f, 1200f) &&
            !BveDrivingInputRuntime.IsWideControlLayout(1920f, 0f),
            "portrait or invalid screen dimensions must not enable side-slide controls");
        Assert(BveDrivingInputRuntime.GetPowerNotchDeltaForSwipe(10f) == -1 &&
            BveDrivingInputRuntime.GetPowerNotchDeltaForSwipe(-10f) == 1 &&
            BveDrivingInputRuntime.GetPowerNotchDeltaForSwipe(0f) == 0,
            "power swipe direction must be reversed: up lowers and down raises");
        Assert(BveDrivingInputRuntime.GetBrakeNotchDeltaForSwipe(10f) == 1 &&
            BveDrivingInputRuntime.GetBrakeNotchDeltaForSwipe(-10f) == -1 &&
            BveDrivingInputRuntime.GetBrakeNotchDeltaForSwipe(0f) == 0,
            "brake swipe direction must increase strength upward and decrease downward");
    }

    private static void TestDrivingInputNotchClamping()
    {
        Assert(BveDrivingInputRuntime.ClampNotchForValidation(-1, 5) == 0,
            "driving control allowed a negative power notch");
        Assert(BveDrivingInputRuntime.ClampNotchForValidation(9, 5) == 5,
            "driving control exceeded the configured notch maximum");
        Assert(BveDrivingInputRuntime.ClampNotchForValidation(3, 5) == 3,
            "driving control changed an in-range notch");
    }

    private static void TestCommandChainAndArguments()
    {
        List<string> segments;
        string diagnostic;
        Assert(BveRouteCommandChainTokenizer.TrySplit(
            ".Rail(0).RailStart()", out segments, out diagnostic),
            "valid command chain was rejected");
        Assert(segments.Count == 2, "command chain was not split into two commands");

        BveRouteCommandArguments parsed = BveRouteCommandTokenizer.Tokenize(
            ".Structure.Load(0, \"a,b\"\"c\")");
        Assert(string.IsNullOrEmpty(parsed.Diagnostic), "quoted argument parse failed");
        Assert(parsed.Values.Count == 2, "quoted comma split an argument");
        Assert(parsed.Values[1] == "a,b\"c", "doubled quote was not decoded");

        parsed = BveRouteCommandTokenizer.Tokenize(".Rail(0)unexpected");
        Assert(!string.IsNullOrEmpty(parsed.Diagnostic), "trailing command text was accepted");
    }

    private static void TestFreeObjParser()
    {
        BveRouteDocument document = BveRouteTextParser.Parse(
            "freeobj.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Structure.FreeObj(2, \"objects/tree.x\")\n" +
            "25; .Rail(1).FreeObj(2).Put(3, 4, 5)\n");
        BveFreeObjCatalog catalog = BveFreeObjParser.ParseDocument(document);
        Assert(catalog.Declarations.Count == 1 &&
            catalog.Declarations[2].ModelPath == "objects/tree.x",
            "FreeObj model declaration was not parsed");
        Assert(catalog.Placements.Count == 1 &&
            catalog.Placements[0].Index == 2 &&
            catalog.Placements[0].RailIndex == 1 &&
            Math.Abs(catalog.Placements[0].TrackPosition - 25.0) < 1e-9 &&
            Math.Abs(catalog.Placements[0].X - 3.0) < 1e-9 &&
            Math.Abs(catalog.Placements[0].Y - 4.0) < 1e-9 &&
            Math.Abs(catalog.Placements[0].Z - 5.0) < 1e-9,
            "FreeObj placement or rail selection was not preserved");

        BveRouteDocument mixedDocument = BveRouteTextParser.Parse(
            "freeobj-structure-mixed.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Structure.FreeObj(2, \"objects/tree.x\")\n" +
            "25; .Rail(1).FreeObj(2).Put(3, 4, 5)\n" +
            "30; .Structure(4)\n" +
            "31; .Put(6, 7, 8)\n" +
            "40; .FreeObj(2).Put(9, 10, 11)\n" +
            "41; .Put(10, 11, 12)\n" +
            "50; .Structure.FreeObj(3, \"objects/other.x\")\n" +
            "51; .Put(12, 13, 14)\n" +
            "60; .Structure(8)\n" +
            "61; .Structure['named'].Put('Right', 1, 2, 3, 10, 20, 30, 3, 25)\n" +
            "62; .Put(15, 16, 17)\n" +
            "70; .FreeObj(2)\n" +
            "71; .Structure['other'].Put('Right', 1, 2, 3, 10, 20, 30, 3, 25)\n" +
            "72; .Put(18, 19, 20)\n");
        BveFreeObjCatalog mixedCatalog =
            BveFreeObjParser.ParseDocument(mixedDocument);
        Assert(mixedCatalog.Declarations.Count == 2 &&
            mixedCatalog.Placements.Count == 3 &&
            mixedCatalog.Placements[0].TrackPosition == 25.0 &&
            mixedCatalog.Placements[1].TrackPosition == 40.0 &&
            mixedCatalog.Placements[2].TrackPosition == 41.0,
            "FreeObj selection leaked across Structure.Put or keyed Structure commands");

        BveStructurePlacementCatalog mixedStructureCatalog =
            BveStructurePlacementParser.ParseDocument(mixedDocument);
        Assert(mixedStructureCatalog.Placements.Count == 3 &&
            mixedStructureCatalog.Placements[0].StructureIndex == 4 &&
            mixedStructureCatalog.Placements[0].TrackPosition == 31.0 &&
            mixedStructureCatalog.Placements[1].StructureKey == "named" &&
            mixedStructureCatalog.Placements[1].TrackPosition == 61.0 &&
            mixedStructureCatalog.Placements[2].StructureKey == "other" &&
            mixedStructureCatalog.Placements[2].TrackPosition == 71.0,
            "legacy Structure selector leaked across FreeObj or keyed Structure placements");

        BveRouteDocument invalid = BveRouteTextParser.Parse(
            "freeobj-invalid.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Structure.FreeObj(-1, \"../escape.x\")\n" +
            "5; .FreeObj(2).Put(0, NaN, 0)\n");
        BveFreeObjCatalog invalidCatalog = BveFreeObjParser.ParseDocument(invalid);
        Assert(invalidCatalog.Declarations.Count == 0 &&
            invalidCatalog.Placements.Count == 0 &&
            invalidCatalog.Diagnostics.Count >= 2,
            "invalid FreeObj index or placement values were accepted");
    }

    private static void TestRouteParseAndTimeline()
    {
        BveRouteDocument document = BveRouteTextParser.Parse(
            "test.map",
            "BveTs Map 2.02:utf-8\n0; .Rail(0).RailStart()\n100; .Rail(1)\n");
        Assert(document.Commands.Count == 3, "route parser lost a command");

        BveRouteTimeline timeline = BveRouteTimelineBuilder.Build(document);
        Assert(timeline.Positions.Count == 2, "timeline did not group track positions");
        Assert(timeline.CommandCount == 3, "timeline command count is incorrect");
        Assert(timeline.Positions[0].Commands[0].CommandName == "Rail",
            "same-position command order changed");

        BveRouteDocument declarationsBeforeDistance = BveRouteTextParser.Parse(
            "hankyu-style.map",
            "BveTs Map 2.02:utf-8\n" +
            "With Structure\n" +
            ".Structure.Load(0, \"objects/platform.csv\")\n" +
            "With Track\n" +
            "0; .Rail(0).Curve(0)\n" +
            "100; .Rail(0).Curve(500)\n");
        Assert(declarationsBeforeDistance.Commands.Count == 7 &&
            declarationsBeforeDistance.Commands[0].TrackPosition == 0.0 &&
            declarationsBeforeDistance.Commands[1].CommandName == "Structure.Load" &&
            declarationsBeforeDistance.Commands[2].CommandName == "With Track" &&
            declarationsBeforeDistance.Diagnostics.Count == 0,
            "valid BVE declarations before the first distance marker were rejected");

        // Legacy With context: a bare .Load under With Structure /
        // With Sound normalises to the BVE5 list-load spelling,
        // while .Rail chains under With Track are left untouched.
        BveRouteDocument withLoad = BveRouteTextParser.Parse(
            "with-load.map",
            "BveTs Map 2.02:utf-8\n" +
            "With Structure; .Load('Structures.csv');\n" +
            "With Sound\n" +
            ".Load('Sounds.csv')\n" +
            "With Track\n" +
            "0; .Rail(0).Curve(500)\n");
        Assert(withLoad.Commands.Exists(delegate(BveRouteCommand c)
            {
                return c.CommandName == "Structure.Load";
            }) &&
            withLoad.Commands.Exists(delegate(BveRouteCommand c)
            {
                return c.CommandName == "Sound.Load";
            }) &&
            withLoad.Commands.Exists(delegate(BveRouteCommand c)
            {
                return c.CommandName == "Rail";
            }) &&
            !withLoad.Commands.Exists(delegate(BveRouteCommand c)
            {
                return c.CommandName == "Load" ||
                    c.CommandName == "Track.Rail";
            }),
            "legacy With .Load was not normalised: " + string.Join(",", withLoad.Commands.ConvertAll(delegate(BveRouteCommand c){return c.CommandName;}).ToArray()));

        BveRouteDocument malformedChain = BveRouteTextParser.Parse(
            "malformed-chain.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Rail(0).Curve(250).Gradient(10\n");
        Assert(malformedChain.Commands.Count == 0 &&
            malformedChain.Diagnostics.Count > 0,
            "malformed chained command partially entered the executable route stream");

        BveRouteDocument malformedQuote = BveRouteTextParser.Parse(
            "malformed-quote.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Rail(0).Track['Broken].Position(1, 0)\n");
        Assert(malformedQuote.Commands.Count == 0 &&
            malformedQuote.Diagnostics.Count > 0,
            "unclosed quote in a chained command was not rejected atomically");

        BveRouteDocument invalidSuffix = BveRouteTextParser.Parse(
            "invalid-suffix.map",
            "BveTs Map 2.02:utf-8\n0; .Rail(0)unexpected\n");
        Assert(invalidSuffix.Commands.Count == 0 &&
            invalidSuffix.Diagnostics.Count > 0,
            "route expression with trailing garbage was kept as executable");

        BveRouteDocument malformedMiddleSegment = BveRouteTextParser.Parse(
            "malformed-middle-segment.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Rail(0)unexpected.Curve(250)\n");
        Assert(malformedMiddleSegment.Commands.Count == 0 &&
            malformedMiddleSegment.Diagnostics.Count > 0,
            "valid commands surrounding a malformed chain segment were partially retained");

        BveRouteDocument invalidSelector = BveRouteTextParser.Parse(
            "invalid-selector.map",
            "BveTs Map 2.02:utf-8\n0; .Track['Left']].Position(1, 0)\n");
        Assert(invalidSelector.Commands.Count == 0 &&
            invalidSelector.Diagnostics.Count > 0,
            "route expression with an unmatched selector bracket was kept");

        List<string> partialSegments;
        string chainDiagnostic;
        bool chainValid = BveRouteCommandChainTokenizer.TrySplit(
            ".Rail(0).Curve(250", out partialSegments, out chainDiagnostic);
        Assert(!chainValid && partialSegments.Count == 0 &&
            !string.IsNullOrEmpty(chainDiagnostic),
            "failed command-chain tokenization exposed a valid-looking prefix");

        List<string> dottedSelectorSegments;
        bool dottedSelectorValid = BveRouteCommandChainTokenizer.TrySplit(
            ".Track['Right.Side'].Position(1, 0).X.Interpolate(2)",
            out dottedSelectorSegments, out chainDiagnostic);
        Assert(dottedSelectorValid && dottedSelectorSegments.Count == 2 &&
            dottedSelectorSegments[0].StartsWith(".Track['Right.Side']",
                StringComparison.Ordinal),
            "period inside a quoted Track selector was treated as a command separator");
    }

    private static void TestRouteIncludeExpansion()
    {
        var tree = new InMemoryScenarioTree();
        tree.Add("Routes/main.map",
            "BveTs Map 2.02:utf-8\n" +
            "include 'parts/objects.map';\n" +
            "300; .Rail(0).Curve(0)\n");
        tree.Add("Routes/parts/objects.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Structure.Load('Structures/list.csv')\n" +
            "100; .Structure['platform'].Put('Right',0,0,0,0,0,0,0,0)\n" +
            "include 'nested/placements.map';\n");
        tree.Add("Routes/parts/nested/placements.map",
            "BveTs Map 2.02:utf-8\n" +
            "200; .Structure['platform'].Put('Right',1,0,0,0,0,0,0,0)\n");

        BveRouteLoadResult loaded = BveRouteLoader.Load(
            new BveScenarioLaunchPlan { RoutePath = "Routes/main.map" }, tree);
        Assert(loaded.Success && loaded.Document.Commands.Count == 5,
            "route loader did not expand a nested include into the command stream: success=" +
            loaded.Success + ", error=" + loaded.Error + ", commands=" +
            (loaded.Document == null || loaded.Document.Commands == null
                ? -1 : loaded.Document.Commands.Count) + ", diagnostics=" +
            (loaded.Document == null ? "no document" :
                string.Join(" | ", loaded.Document.Diagnostics.ToArray())));
        var legacyIncludeTree = new InMemoryScenarioTree();
        legacyIncludeTree.Add("Routes/legacy.map",
            "BveTs Map 2.02:utf-8\n" +
            "Include'parts/objects.map';\n" +
            "300; .Rail(0).Curve(0)\n");
        legacyIncludeTree.Add("Routes/parts/objects.map",
            "BveTs Map 2.02:utf-8\n" +
            "100; .Rail(0).Curve(500)\n");
        BveRouteLoadResult legacyIncludeLoaded = BveRouteLoader.Load(
            new BveScenarioLaunchPlan { RoutePath = "Routes/legacy.map" },
            legacyIncludeTree);
        Assert(legacyIncludeLoaded.Success &&
            legacyIncludeLoaded.Document.Commands.Count == 4 &&
            legacyIncludeLoaded.Document.Commands[0].SourcePath ==
                "Routes/parts/objects.map" &&
            legacyIncludeLoaded.Document.Commands[1].SourcePath ==
                "Routes/parts/objects.map" &&
            legacyIncludeLoaded.Document.Commands[2].SourcePath ==
                "Routes/legacy.map",
            "legacy Include without whitespace was not expanded; commands=" +
                (legacyIncludeLoaded.Document == null ? -1 :
                    legacyIncludeLoaded.Document.Commands.Count) +
                "; first=" + (legacyIncludeLoaded.Document == null ||
                    legacyIncludeLoaded.Document.Commands.Count == 0 ? "<none>" :
                    legacyIncludeLoaded.Document.Commands[0].RawStatement) +
                "; diagnostics=" + (legacyIncludeLoaded.Document == null ? "no document" :
                    string.Join(" | ", legacyIncludeLoaded.Document.Diagnostics.ToArray())));

        Assert(loaded.Document.Commands[0].SourcePath ==
                "Routes/parts/objects.map" &&
            loaded.Document.Commands[1].SourcePath ==
                "Routes/parts/objects.map" &&
            loaded.Document.Commands[2].SourcePath ==
                "Routes/parts/nested/placements.map" &&
            loaded.Document.Commands[3].SourcePath == "Routes/main.map" &&
            loaded.Document.Commands[4].SourcePath == "Routes/main.map",
            "included route commands did not retain their original source paths");
        BveStructureLoadCatalog structures =
            BveStructureLoadParser.ParseDocument(loaded.Document);
        BveStructurePlacementCatalog placements =
            BveStructurePlacementParser.ParseDocument(loaded.Document);
        Assert(structures.StructureLists.Count == 1 &&
            structures.StructureLists[0].ListPath == "Structures/list.csv" &&
            placements.Placements.Count == 2 &&
            placements.Placements[0].StructureKey == "platform" &&
            placements.Placements[1].StructureKey == "platform",
            "Structure.Load or Structure.Put declarations from included maps were lost: lists=" +
            structures.StructureLists.Count + ", placements=" +
            placements.Placements.Count + ", structure diagnostics=" +
            string.Join(" | ", structures.Diagnostics.ToArray()) +
            ", placement diagnostics=" +
            string.Join(" | ", placements.Diagnostics.ToArray()) +
            ", listPath=" + (structures.StructureLists.Count == 0 ? "<none>" :
                structures.StructureLists[0].ListPath) +
            ", keys=" + string.Join(",", placements.Placements.ConvertAll(
                p => p.StructureKey ?? "<null>").ToArray()) +
            ", raw commands=" + string.Join(" || ",
                loaded.Document.Commands.ConvertAll(c => c.RawStatement).ToArray()));
    }


    private static void TestRouteIncludeCaseFallbackAndDiagnostics()
    {
        // Hankyu wrapper pattern measured on device: the wrapper map only
        // includes the real map (with different filename casing) and
        // declares other-train stops. A case-sensitive tree must still
        // expand the include or the route has no geometry and driving
        // cannot start.
        var tree = new CaseSensitiveScenarioTree();
        tree.Add("L53/hankyu_new/202212_Map1130_Param0j.txt",
            "BveTs Map 2.02\n" +
            "Include'202212_Map1130-finej.txt';\n" +
            "14015; Train['1107'].Stop(1.5, 0, 0, 0);\n" +
            "24300; PreTrain.Pass('11:31:30');\n");
        tree.Add("L53/hankyu_new/202212_Map1130-Finej.txt",
            "BveTs Map 2.02\n" +
            "Structure.Load('Structures.csv');\n" +
            "Sound.Load('Sounds.csv');\n" +
            "0; Curve.Begin(0);\n" +
            "100; Structure['platform'].Put('1',0,0,0,0,0,0,0,0);\n");
        BveRouteLoadResult loaded = BveRouteLoader.Load(
            new BveScenarioLaunchPlan
            {
                RoutePath = "L53/hankyu_new/202212_Map1130_Param0j.txt"
            }, tree);
        Assert(loaded.Success && loaded.Document.Commands.Count >= 5,
            "case-differing Include was not expanded on a case-sensitive tree: success=" +
            loaded.Success + ", error=" + loaded.Error + ", commands=" +
            (loaded.Document == null ? -1 : loaded.Document.Commands.Count));
        BveRouteTrackStateResult interpreted =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(loaded.Document));
        Assert(interpreted.RailStates.Count > 0 &&
            interpreted.TrainStopEvents.Count == 1,
            "expanded wrapper route produced no geometry or lost Train.Stop");
        Assert(!interpreted.Diagnostics.Exists(d =>
                d.Contains("Include") || d.Contains("Train['1107']") ||
                d.Contains("PreTrain") || d.Contains("Sound.Load") ||
                d.Contains("Structure['platform']")),
            "non-geometry commands were reported as geometry failures: " +
            string.Join(" | ", interpreted.Diagnostics.ToArray()));

        // A wrapper whose Include target is truly missing must fail with
        // a clear reason instead of starting with an empty route.
        var missingTree = new CaseSensitiveScenarioTree();
        missingTree.Add("Routes/wrapper.map",
            "BveTs Map 2.02\n" +
            "Include'missing-fine.txt';\n" +
            "100; Train['1'].Stop(1, 0, 1, 60);\n");
        BveRouteLoadResult missing = BveRouteLoader.Load(
            new BveScenarioLaunchPlan { RoutePath = "Routes/wrapper.map" },
            missingTree);
        Assert(!missing.Success && missing.Error != null &&
            missing.Error.Contains("Include"),
            "missing wrapper Include did not fail with a clear error: success=" +
            missing.Success + ", error=" + missing.Error);

        // Repeated unsupported commands are reported once per family.
        BveRouteDocument repeated = BveRouteTextParser.Parse(
            "Routes/repeated.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; Curve.Begin(0); Foo.Bar(1);\n" +
            "100; Foo.Bar(2);\n" +
            "200; Foo.Bar(3);\n");
        BveRouteTrackStateResult repeatedResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(repeated));
        int fooWarnings = repeatedResult.Diagnostics.FindAll(
            d => d.Contains("Foo.Bar")).Count;
        Assert(fooWarnings == 1 &&
            repeatedResult.Diagnostics.Exists(d => d.Contains("省略")),
            "repeated unsupported commands were not deduplicated: " +
            string.Join(" | ", repeatedResult.Diagnostics.ToArray()));
    }

    private static void TestBveRouteNumericVariables()
    {
        BveRouteDocument document = BveRouteTextParser.Parse(
            "Routes/variables.map",
            "BveTs Map 2.02:utf-8\n" +
            "$b=62940;\n" +
            "$c=$b+60;\n" +
            "$b; .Curve(0)\n" +
            "$c; .Curve(250)\n");

        Assert(document.Commands.Count == 2 &&
            document.Commands[0].TrackPosition == 62940.0 &&
            document.Commands[1].TrackPosition == 63000.0,
            "numeric BVE variables or arithmetic were not applied to route distance markers");
        Assert(document.Diagnostics.Count == 0,
            "valid numeric BVE variable expressions produced a diagnostic");

        BveRouteDocument invalid = BveRouteTextParser.Parse(
            "Routes/invalid-variables.map",
            "BveTs Map 2.02:utf-8\n" +
            "$bad = 1 / 0;\n" +
            "0; .Curve(0)\n");
        Assert(invalid.Diagnostics.Count == 1 &&
            invalid.Diagnostics[0].Contains("数式を評価できません"),
            "division by zero in a BVE map variable was not reported");

        // Patterns measured in the Osaka Monorail pack: numeric variable
        // names for station distances, expression distance statements,
        // '#' comments, and rand/pow inside command arguments.
        BveRouteDocument realWorld = BveRouteTextParser.Parse(
            "Routes/real-world-variables.map",
            "BveTs Map 2.02:shift_jis\n" +
            "$a=42240; #11:44:00\n" +
            "$15 = 9981;\n" +
            "$Cab16 = 11950;\n" +
            "$15; Station['15'].Put(1,-0.5,0.5);\n" +
            "16765-66; Curve.Begin(120);\n" +
            "$Cab16+7; Curve.End();\n" +
            "15760+rand(150); Train['x'].Enable($a+45+rand(10));\n" +
            "17000; Train['y'].Stop(0,1,0,pow(10,10));\n");
        Assert(realWorld.Commands.Count == 5 &&
            Math.Abs(realWorld.Commands[0].TrackPosition - 9981.0) < 1e-9 &&
            Math.Abs(realWorld.Commands[1].TrackPosition - 16699.0) < 1e-9 &&
            Math.Abs(realWorld.Commands[2].TrackPosition - 11957.0) < 1e-9 &&
            realWorld.Commands[3].TrackPosition >= 15760.0 &&
            realWorld.Commands[3].TrackPosition < 15910.0 &&
            Math.Abs(realWorld.Commands[4].TrackPosition - 17000.0) < 1e-9,
            "numeric variable names or expression distances were not applied: " +
            string.Join(", ", realWorld.Commands.ConvertAll(
                c => c.TrackPosition.ToString()).ToArray()) +
            " diagnostics=" +
            string.Join(" | ", realWorld.Diagnostics.ToArray()));
        double enableArgument;
        Assert(realWorld.Commands[3].Arguments.Count == 1 &&
            double.TryParse(realWorld.Commands[3].Arguments[0],
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out enableArgument) &&
            enableArgument >= 42285.0 && enableArgument < 42295.0,
            "rand() inside a command argument was not evaluated: " +
            (realWorld.Commands[3].Arguments.Count == 0
                ? "<none>" : realWorld.Commands[3].Arguments[0]));
        double stopArgument;
        Assert(realWorld.Commands[4].Arguments.Count == 4 &&
            double.TryParse(realWorld.Commands[4].Arguments[3],
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out stopArgument) &&
            Math.Abs(stopArgument - 10000000000.0) < 1e-3,
            "pow() inside a command argument was not evaluated");
        Assert(realWorld.Diagnostics.Count == 0,
            "'#' comment or real-world variable syntax produced diagnostics: " +
            string.Join(" | ", realWorld.Diagnostics.ToArray()));

        // Wrapper maps define variables for the files they include.
        var sharedTree = new InMemoryScenarioTree();
        sharedTree.Add("Routes/wrapper.map",
            "BveTs Map 2.02:utf-8\n" +
            "$a=42240; #11:44:00\n" +
            "$15=9981;\n" +
            "include'parts/main.map';\n");
        sharedTree.Add("Routes/parts/main.map",
            "BveTs Map 2.02:utf-8\n" +
            "$15; Station['15'].Put(1,-0.5,0.5);\n" +
            "10000; Train['x'].Enable($a+45);\n");
        BveRouteLoadResult sharedLoaded = BveRouteLoader.Load(
            new BveScenarioLaunchPlan { RoutePath = "Routes/wrapper.map" },
            sharedTree);
        Assert(sharedLoaded.Success &&
            sharedLoaded.Document.Commands.Count == 2 &&
            Math.Abs(sharedLoaded.Document.Commands[0].TrackPosition -
                9981.0) < 1e-9 &&
            sharedLoaded.Document.Commands[1].Arguments.Count == 1 &&
            sharedLoaded.Document.Commands[1].Arguments[0] == "42285",
            "wrapper variables were not visible inside included maps: " +
            (sharedLoaded.Document == null ? "<null>" :
                string.Join(" || ", sharedLoaded.Document.Commands.ConvertAll(
                    c => c.TrackPosition + ":" + c.RawStatement).ToArray())));
    }

    private static void TestBveRouteStringVariablesAndConcatenation()
    {
        // Patterns measured in the Hankyu pack: string variables selecting
        // other trains ($namen = 'LED_nakatuTK1'; Train[$namen].Stop(...),
        // 158 assignments / 1046 uses pack-wide) and concatenated selector
        // keys for platform people
        // (Structure['1603peoplel-'+(1+floor(rand(28)))+''].Put(...),
        // 190 occurrences). Both used to be dropped with diagnostics.
        BveRouteDocument document = BveRouteTextParser.Parse(
            "Routes/string-variables.map",
            "BveTs Map 2.02:utf-8\n" +
            "$namen = 'LED_nakatuTK1';\n" +
            "100; Train[$namen].Enable();\n" +
            "200; Train[$namen].Stop(99999, 0, 0, 0);\n" +
            "$namen = 'LED_nakatuTK2';\n" +
            "300; Train[$namen].Stop(0, 1, 0, 99999);\n" +
            "400; Structure['1603peoplel-'+(1+(floor(rand(28))))+'']" +
            ".Put('', 0, 0, 0, 0, 0, 0, 1, 24.99);\n" +
            "500; Structure['plain'].Put('', 0, 0, 0, 0, 0, 0, 1, 24.99);\n");
        Assert(document.Diagnostics.Count == 0,
            "string variable or concatenated key produced diagnostics: " +
            string.Join(" | ", document.Diagnostics.ToArray()));
        Assert(document.Commands.Count == 5 &&
            document.Commands[0].CommandName == "Train['LED_nakatuTK1'].Enable" &&
            document.Commands[1].CommandName == "Train['LED_nakatuTK1'].Stop" &&
            document.Commands[2].CommandName == "Train['LED_nakatuTK2'].Stop",
            "string variable was not expanded into Train selector: " +
            string.Join(" || ", document.Commands.ConvertAll(
                c => c.CommandName).ToArray()));
        string peopleKey = document.Commands[3].CommandName;
        Assert(peopleKey.StartsWith("Structure['1603peoplel-") &&
            peopleKey.EndsWith("'].Put"),
            "concatenated structure key was not folded: " + peopleKey);
        string suffix = peopleKey.Substring(
            "Structure['1603peoplel-".Length,
            peopleKey.Length - "Structure['1603peoplel-".Length -
                "'].Put".Length);
        int peopleIndex;
        Assert(int.TryParse(suffix, out peopleIndex) &&
            peopleIndex >= 1 && peopleIndex <= 28,
            "concatenated structure key suffix is not an integer in range: " +
            peopleKey);
        BveStructurePlacementCatalog placements =
            BveStructurePlacementParser.ParseDocument(document);
        Assert(placements.Placements.Count == 2 &&
            placements.Diagnostics.Count == 0,
            "concatenated-key placement was not placed: " +
            string.Join(" | ", placements.Diagnostics.ToArray()));

        // A '+' inside a quoted literal and an unquoted empty trackKey
        // argument must not be mistaken for concatenation.
        BveRouteDocument untouched = BveRouteTextParser.Parse(
            "Routes/no-concatenation.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; Train['a+b'].Enable();\n" +
            "100; Structure['x'].Put('', 0, 0, 0, 0, 0, 0, 1, 24.99);\n");
        Assert(untouched.Diagnostics.Count == 0 &&
            untouched.Commands.Count == 2 &&
            untouched.Commands[0].CommandName == "Train['a+b'].Enable",
            "quoted '+' or empty argument was altered: " +
            string.Join(" || ", untouched.Commands.ConvertAll(
                c => c.RawStatement).ToArray()));
    }

    private static void TestScenarioReferenceSafety()
    {
        BveScenarioInfo scenario = BveScenarioParser.Parse(
            "scenario.txt",
            "BveTs Scenario\nTitle = Test\nRoute = route.map * invalid\n");
        Assert(scenario.Routes.Count == 0, "invalid weighted reference was retained");

        BveScenarioInfo comments = BveScenarioParser.Parse(
            "comments.txt",
            "BveTs Scenario 2.00\n" +
            "# full-line comment\n" +
            "Title = Weighted scenario # trailing comment\n" +
            "Route = Maps/First.txt * 2 | Maps/Second.txt ; trailing comment\n" +
            "Vehicle = Trains/Vehicle.txt ; trailing comment\n");
        Assert(comments.Title == "Weighted scenario" &&
            comments.Routes.Count == 2 &&
            comments.Routes[0].Path == "Maps/First.txt" &&
            comments.Routes[0].Weight == 2f &&
            comments.Routes[1].Path == "Maps/Second.txt" &&
            comments.Routes[1].Weight == 1f &&
            comments.Vehicles.Count == 1,
            "Scenario # and ; comments were not removed before parsing metadata");

        var references = new List<BveScenarioReference>
        {
            new BveScenarioReference { Path = "route.map", Weight = 1f }
        };
        var available = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "route.map"
        };
        List<BveResolvedReference> resolved = BveScenarioReferenceResolver.Resolve(
            "../outside/scenario.txt", references, available);
        Assert(resolved.Count == 1 && !resolved[0].Exists &&
            !string.IsNullOrEmpty(resolved[0].Diagnostic),
            "invalid scenario path was treated as the Scenarios root");
    }

    private static void TestScenarioDefaultRouteSelection()
    {
        var scenario = new BveScenarioInfo();
        Assert(BveScenarioLaunchPlanBuilder.GetDefaultRouteIndex(scenario) == -1,
            "scenario without Route candidates should not auto-launch");
        scenario.ResolvedRoutes.Add(new BveResolvedReference
        {
            ResolvedPath = "Missing/Route.txt",
            Exists = false,
            Weight = 1f
        });
        scenario.ResolvedRoutes.Add(new BveResolvedReference
        {
            ResolvedPath = "Routes/Main.txt",
            Exists = true,
            Weight = 1f
        });
        Assert(BveScenarioLaunchPlanBuilder.GetDefaultRouteIndex(scenario) == 1,
            "automatic Route selection did not skip a missing first candidate");
        scenario.ResolvedRoutes[1].Weight = float.NaN;
        Assert(BveScenarioLaunchPlanBuilder.GetDefaultRouteIndex(scenario) == -1,
            "automatic Route selection accepted an invalid weight");

        var weightedRoutes = new List<BveResolvedReference>
        {
            new BveResolvedReference { ResolvedPath = "R0", Exists = true, Weight = 40f },
            new BveResolvedReference { ResolvedPath = "R1", Exists = true, Weight = 40f },
            new BveResolvedReference { ResolvedPath = "R2", Exists = true, Weight = 10f },
            new BveResolvedReference { ResolvedPath = "R3", Exists = true, Weight = 6f },
            new BveResolvedReference { ResolvedPath = "R4", Exists = true, Weight = 4f }
        };
        Assert(BveScenarioLaunchPlanBuilder.GetWeightedIndex(weightedRoutes, 0.0) == 0 &&
            BveScenarioLaunchPlanBuilder.GetWeightedIndex(weightedRoutes, 0.799) == 1 &&
            BveScenarioLaunchPlanBuilder.GetWeightedIndex(weightedRoutes, 0.85) == 2 &&
            BveScenarioLaunchPlanBuilder.GetWeightedIndex(weightedRoutes, 0.97) == 4,
            "Route candidates were not selected using their declared BVE weights");
        weightedRoutes[0].Weight = 0f;
        Assert(BveScenarioLaunchPlanBuilder.GetWeightedIndex(weightedRoutes, 0.0) == 1,
            "zero-weight Route candidate was selected");
        weightedRoutes[1].Exists = false;
        Assert(BveScenarioLaunchPlanBuilder.GetWeightedIndex(weightedRoutes, 0.0) == 2,
            "missing Route candidate was not excluded from weighted selection");
        Assert(BveScenarioLaunchPlanBuilder.GetWeightedIndex(weightedRoutes, 1.0) == -1,
            "weighted selection accepted a sample outside [0, 1)");
    }

    private static void TestScenarioDefaultVehicleSelection()
    {
        var scenario = new BveScenarioInfo();
        Assert(BveScenarioLaunchPlanBuilder.GetDefaultVehicleIndex(scenario) == -1,
            "scenario without Vehicle candidates should use route-only launch");

        scenario.ResolvedVehicles.Add(new BveResolvedReference
        {
            ResolvedPath = "Train/Vehicle.txt",
            Exists = true,
            Weight = 1f
        });
        Assert(BveScenarioLaunchPlanBuilder.GetDefaultVehicleIndex(scenario) == 0,
            "valid first Vehicle candidate was not selected");

        scenario.ResolvedVehicles[0].Exists = false;
        Assert(BveScenarioLaunchPlanBuilder.GetDefaultVehicleIndex(scenario) == -1,
            "missing Vehicle candidates should fall back to route-only launch");

        scenario.ResolvedVehicles.Add(new BveResolvedReference
        {
            ResolvedPath = "Train/BackupVehicle.txt",
            Exists = true,
            Weight = 0.5f
        });
        Assert(BveScenarioLaunchPlanBuilder.GetDefaultVehicleIndex(scenario) == 1,
            "automatic Vehicle selection did not skip a missing first candidate");
        scenario.ResolvedVehicles.RemoveAt(1);

        scenario.ResolvedVehicles[0].Exists = true;
        scenario.ResolvedVehicles[0].Weight = float.NaN;
        Assert(BveScenarioLaunchPlanBuilder.GetDefaultVehicleIndex(scenario) == -1,
            "Vehicle candidate with invalid weight should not be auto-selected");

        var weightedVehicles = new BveScenarioInfo();
        weightedVehicles.ResolvedVehicles.Add(new BveResolvedReference
        {
            ResolvedPath = "Train/A.txt", Exists = true, Weight = 3f
        });
        weightedVehicles.ResolvedVehicles.Add(new BveResolvedReference
        {
            ResolvedPath = "Train/B.txt", Exists = true, Weight = 1f
        });
        Assert(BveScenarioLaunchPlanBuilder.GetWeightedRandomVehicleIndex(
            weightedVehicles, new FixedSampleRandom(0.8)) == 1,
            "Vehicle candidate was not selected using its declared weight");
    }

    private static void TestIndependentRailGeometry()
    {
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0, CurveRadius = 0.0, Gradient = 0.1 },
            new BveRailState
            {
                TrackPosition = 20.0,
                LateralOffset = 2.0,
                CurveRadius = 0.0,
                Gradient = 0.1
            }
        };

        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(3, states, 10.0, out geometry),
            "valid rail geometry was rejected");
        Assert(geometry.Samples.Count == 3, "rail sampler returned an incorrect sample count");
        Assert(Math.Abs(geometry.Samples[2].Position.X - 2.0) < 1e-6,
            "lateral offset was not applied to the rail");
        Assert(Math.Abs(geometry.Samples[2].Position.Y - 2.0) < 1e-6,
            "gradient was not integrated into rail elevation");
        Assert(Math.Abs(geometry.Samples[2].Position.Z - 20.0) < 1e-6,
            "straight rail longitudinal distance is incorrect");

        var bankedStates = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0, Cant = 0.10, Gauge = 1.0 },
            new BveRailState { TrackPosition = 10.0, Cant = 0.10, Gauge = 1.0 }
        };
        Assert(BveTrackGeometryBuilder.TryBuildRail(6, bankedStates, 5.0, out geometry),
            "valid banked rail geometry was rejected");
        // Positive cant rolls right: up tilts toward +X and the right
        // side (binormal) drops below horizontal.
        Assert(geometry.Samples[0].Normal.X > 0.0 &&
            geometry.Samples[0].Binormal.Y < 0.0,
            "positive cant did not roll the track frame to the right");
        Assert(Math.Abs(geometry.Samples[0].Normal.Magnitude - 1.0) < 1e-6 &&
            Math.Abs(geometry.Samples[0].Binormal.Magnitude - 1.0) < 1e-6,
            "banked rail frame axes are not normalized");
        Assert(Math.Abs(geometry.Samples[0].Gauge - 1.0) < 1e-9 &&
            Math.Abs(geometry.Samples[2].Gauge - 1.0) < 1e-9,
            "rail gauge was not preserved in sampled geometry");

        var gaugeChangeStates = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0, Gauge = 1.0 },
            new BveRailState { TrackPosition = 10.0, Gauge = 1.5 }
        };
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            8, gaugeChangeStates, 5.0, out geometry) &&
            Math.Abs(geometry.Samples[0].Gauge - 1.0) < 1e-9 &&
            Math.Abs(geometry.Samples[2].Gauge - 1.5) < 1e-9,
            "rail gauge changes were not retained along the route");

        var transitionStates = new List<BveRailState>
        {
            new BveRailState
            {
                TrackPosition = 0.0, CurveRadius = 0.0, Cant = 0.0,
                Gauge = 1.0, CurveTransitionToNext = true
            },
            new BveRailState
            {
                TrackPosition = 20.0, CurveRadius = 200.0, Cant = 0.20,
                Gauge = 1.0
            }
        };
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            7, transitionStates, 5.0, out geometry),
            "valid cant transition geometry was rejected");
        Assert(Math.Abs(geometry.Samples[1].Binormal.Y) > 1e-4 &&
            Math.Abs(geometry.Samples[1].Binormal.Y) <
                Math.Abs(geometry.Samples[4].Binormal.Y),
            "cant transition did not gradually increase the bank angle");
        Assert(Math.Abs(geometry.Samples[4].Binormal.Y +
            Math.Sin(Math.Atan(0.20))) < 1e-5,
            "cant transition did not reach the target cant");

        var curvedStates = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0, CurveRadius = 100.0 },
            new BveRailState { TrackPosition = 10.0, CurveRadius = 100.0 }
        };
        Assert(BveTrackGeometryBuilder.TryBuildRail(4, curvedStates, 5.0, out geometry),
            "valid curved rail geometry was rejected");
        Assert(geometry.Samples[2].Position.X > 0.0,
            "positive curve radius did not curve toward the positive lateral axis");

        // Curve-transition integration must remain accurate even when the
        // caller requests coarse visible samples. Compare its endpoint with a
        // fine-sample reference over the same varying-curvature interval.
        var transitionAccuracyStates = new List<BveRailState>
        {
            new BveRailState
            {
                TrackPosition = 0.0, CurveRadius = 0.0,
                CurveTransitionToNext = true,
                CurveInterpolationFunction = 1
            },
            new BveRailState { TrackPosition = 100.0, CurveRadius = 250.0 }
        };
        BveTrackRailGeometry coarseTransitionGeometry = null;
        BveTrackRailGeometry fineTransitionGeometry = null;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            10, transitionAccuracyStates, 10.0, out coarseTransitionGeometry) &&
            BveTrackGeometryBuilder.TryBuildRail(
                10, transitionAccuracyStates, 0.1, out fineTransitionGeometry),
            "curve transition failed at coarse or fine output sampling");
        BveRouteVector3 coarseTransitionEnd =
            coarseTransitionGeometry.Samples[
                coarseTransitionGeometry.Samples.Count - 1].Position;
        BveRouteVector3 fineTransitionEnd =
            fineTransitionGeometry.Samples[
                fineTransitionGeometry.Samples.Count - 1].Position;
        Assert((coarseTransitionEnd - fineTransitionEnd).Magnitude < 1e-4,
            "curve transition endpoint changed with the requested output sample interval");

        var combinedCurveGradeStates = new List<BveRailState>
        {
            new BveRailState
            {
                TrackPosition = 0.0, CurveRadius = 100.0, Gradient = 0.10,
                Cant = 0.08, Gauge = 1.435
            },
            new BveRailState
            {
                TrackPosition = 20.0, CurveRadius = 100.0, Gradient = 0.10,
                Cant = 0.08, Gauge = 1.435
            }
        };
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            9, combinedCurveGradeStates, 5.0, out geometry),
            "combined horizontal-curve and gradient geometry was rejected");
        BveRailSample combinedSample = geometry.Samples[2];
        Assert(combinedSample.Position.X > 0.0 &&
            combinedSample.Position.Y > 0.0 &&
            combinedSample.Tangent.X > 0.0 &&
            combinedSample.Tangent.Y > 0.0,
            "combined curve and gradient did not affect 3D position and tangent");
        Assert(Math.Abs(combinedSample.Tangent.Magnitude - 1.0) < 1e-6 &&
            Math.Abs(combinedSample.Normal.Magnitude - 1.0) < 1e-6 &&
            Math.Abs(combinedSample.Binormal.Magnitude - 1.0) < 1e-6 &&
            Math.Abs(combinedSample.Tangent.X * combinedSample.Normal.X +
                combinedSample.Tangent.Y * combinedSample.Normal.Y +
                combinedSample.Tangent.Z * combinedSample.Normal.Z) < 1e-6 &&
            Math.Abs(combinedSample.Tangent.X * combinedSample.Binormal.X +
                combinedSample.Tangent.Y * combinedSample.Binormal.Y +
                combinedSample.Tangent.Z * combinedSample.Binormal.Z) < 1e-6,
            "combined curve and gradient produced a non-orthonormal track frame");

        var invalidStates = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 10.0 },
            new BveRailState { TrackPosition = 5.0 }
        };
        Assert(!BveTrackGeometryBuilder.TryBuildRail(5, invalidStates, 1.0, out geometry),
            "out-of-order rail states were accepted");
    }

    private static void TestRouteTrackStateInterpreter()
    {
        BveRouteDocument unsupportedCommandDocument = BveRouteTextParser.Parse(
            "unsupported-route-command.map",
            "BveTs Map 2.02:utf-8\n0; .Background(1)\n");
        BveRouteTrackStateResult unsupportedCommandResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(unsupportedCommandDocument));
        Assert(unsupportedCommandResult.Diagnostics.Count > 0 &&
            unsupportedCommandResult.Diagnostics[0].Contains("Background") &&
            unsupportedCommandResult.Diagnostics[0].Contains("未対応"),
            "unsupported route command was silently ignored by the geometry interpreter");

        string[] malformedNoArgumentCommands =
        {
            ".Curve.End(1)",
            ".Curve.BeginTransition(1)",
            ".Gradient.BeginTransition(1)",
            ".Gradient.End(1)",
            ".Curve.End"
        };
        for (int i = 0; i < malformedNoArgumentCommands.Length; i++)
        {
            BveRouteDocument malformedNoArgumentDocument = BveRouteTextParser.Parse(
                "malformed-no-argument-" + i + ".map",
                "BveTs Map 2.02:utf-8\n0; " +
                    malformedNoArgumentCommands[i] + "\n");
            BveRouteTrackStateResult malformedNoArgumentResult =
                BveRouteTrackStateInterpreter.Interpret(
                    BveRouteTimelineBuilder.Build(malformedNoArgumentDocument));
            Assert(malformedNoArgumentResult.Diagnostics.Count > 0 &&
                malformedNoArgumentResult.Diagnostics[0].Contains("括弧付き") &&
                malformedNoArgumentResult.RailStates.Count == 0,
                "argument-free route command accepted invalid parentheses or arguments: " +
                    malformedNoArgumentCommands[i]);
        }

        BveRouteDocument document = BveRouteTextParser.Parse(
            "multi-rail.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Curve.Gauge(1.067); .Rail(0).Curve(500; 0.10).Gradient(10)\n" +
            "100; .Rail(1).Curve(-250; -0.08).Gradient(-5)\n" +
            "200; .Rail(0).Curve(0; 0)\n");
        BveRouteTimeline timeline = BveRouteTimelineBuilder.Build(document);
        BveRouteTrackStateResult interpreted =
            BveRouteTrackStateInterpreter.Interpret(timeline);

        Assert(interpreted.RailStates.Count == 2,
            "interpreter did not create independent rail state streams");
        Assert(interpreted.RailStates.ContainsKey(0) &&
            interpreted.RailStates.ContainsKey(1),
            "interpreter lost a selected rail");

        List<BveRailState> rail0 = interpreted.RailStates[0];
        List<BveRailState> rail1 = interpreted.RailStates[1];
        Assert(rail0.Count == 2, "rail 0 state transitions are incorrect");
        // Expectation changed 2026-12-29: the player's Curve(0; 0) no
        // longer overwrites rail 1's cant. Another track's cant comes
        // only from its own timeline, so rail 1 keeps its authored
        // -0.08 while still receiving the shared curve radius.
        Assert(rail1.Count == 2 &&
            Math.Abs(rail1[1].TrackPosition - 200.0) < 1e-9 &&
            Math.Abs(rail1[1].CurveRadius) < 1e-9 &&
            Math.Abs(rail1[1].Cant + 0.08) < 1e-9,
            "rail 1 did not receive the player's curve radius or lost its own cant");
        Assert(Math.Abs(rail0[0].CurveRadius - 500.0) < 1e-9,
            "rail 0 curve radius was not interpreted");
        Assert(Math.Abs(rail0[0].Cant - 0.10) < 1e-9 &&
            Math.Abs(rail0[0].Gauge - 1.067) < 1e-9,
            "rail 0 cant or Curve.Gauge value was not interpreted");
        Assert(Math.Abs(rail0[0].Gradient - 0.01) < 1e-9,
            "positive per-mille gradient was not converted to rise/run");
        Assert(Math.Abs(rail1[0].CurveRadius + 250.0) < 1e-9,
            "rail 1 curve radius was not interpreted");
        Assert(Math.Abs(rail1[0].Cant + 0.08) < 1e-9,
            "rail 1 signed cant was not interpreted");
        Assert(Math.Abs(rail1[0].Gradient + 0.005) < 1e-9,
            "negative per-mille gradient was not converted to rise/run");
        Assert(Math.Abs(rail0[1].TrackPosition - 200.0) < 1e-9 &&
            Math.Abs(rail0[1].CurveRadius) < 1e-9 &&
            Math.Abs(rail0[1].Cant) < 1e-9,
            "later state update for rail 0 was not retained");
        Assert(Math.Abs(rail0[1].Gradient - 0.01) < 1e-9,
            "switching to another rail changed rail 0's independent gradient state");

        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(1, rail1, 25.0, out geometry),
            "interpreted rail 1 states could not be passed to the geometry builder");
        Assert(geometry.Samples.Count > 0,
            "geometry builder returned no samples for interpreted rail 1");

        BveRouteDocument transitionDocument = BveRouteTextParser.Parse(
            "cant-transition.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Curve(0; 0); .Curve.BeginTransition()\n" +
            "100; .Curve.Begin(200; 0.20)\n");
        BveRouteTrackStateResult transitionResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(transitionDocument));
        List<BveRailState> transitionRail = transitionResult.RailStates[0];
        Assert(transitionRail.Count == 2 &&
            transitionRail[0].CurveTransitionToNext &&
            Math.Abs(transitionRail[1].Cant - 0.20) < 1e-9,
            "Curve.BeginTransition/Begin did not create a transition interval");
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, transitionRail, 25.0, out geometry) &&
            geometry.Samples[1].Binormal.Y < 0.0 &&
            geometry.Samples[4].Binormal.Y < geometry.Samples[1].Binormal.Y,
            "parsed curve transition did not produce gradually increasing cant");

        // Curve.BeginCircular is the legacy name of Curve.Begin; real
        // routes use it for the circular section between transitions.
        // Dropping it left whole curve sections straight.
        BveRouteDocument circularDocument = BveRouteTextParser.Parse(
            "curve-circular.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Curve.BeginTransition()\n" +
            "100; .Curve.BeginCircular(200; 0.10)\n" +
            "300; .Curve.BeginTransition()\n" +
            "400; .Curve.End()\n");
        BveRouteTrackStateResult circularResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(circularDocument));
        List<BveRailState> circularRail = circularResult.RailStates[0];
        bool circularApplied = false;
        for (int i = 0; i < circularRail.Count; i++)
            if (Math.Abs(circularRail[i].TrackPosition - 100.0) < 1e-9 &&
                Math.Abs(circularRail[i].CurveRadius - 200.0) < 1e-9 &&
                Math.Abs(circularRail[i].Cant - 0.10) < 1e-9)
                circularApplied = true;
        Assert(circularApplied &&
            circularResult.Diagnostics.Count == 0,
            "Curve.BeginCircular was not interpreted as Curve.Begin");

        BveRouteDocument linearFunctionDocument = BveRouteTextParser.Parse(
            "curve-function.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Curve.SetFunction(1); .Curve.BeginTransition()\n" +
            "100; .Curve.Begin(200; 0.20)\n");
        BveRouteTrackStateResult linearFunctionResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(linearFunctionDocument));
        Assert(linearFunctionResult.RailStates.ContainsKey(0) &&
            linearFunctionResult.RailStates[0][0].CurveInterpolationFunction == 1,
            "Curve.SetFunction(1) did not select linear interpolation");

        BveRouteDocument interpolateDocument = BveRouteTextParser.Parse(
            "curve-interpolate.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Curve(0; 0)\n" +
            "100; .Curve.Interpolate(200; 0.20)\n");
        BveRouteTrackStateResult interpolateResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(interpolateDocument));
        List<BveRailState> interpolateRail = interpolateResult.RailStates[0];
        Assert(interpolateRail.Count == 2 &&
            interpolateRail[0].CurveTransitionToNext &&
            Math.Abs(interpolateRail[1].CurveRadius - 200.0) < 1e-9 &&
            Math.Abs(interpolateRail[1].Cant - 0.20) < 1e-9,
            "Curve.Interpolate did not mark the preceding state and retain its target");
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, interpolateRail, 25.0, out geometry) &&
            geometry.Samples[1].Binormal.Y < 0.0 &&
            geometry.Samples[4].Binormal.Y < geometry.Samples[1].Binormal.Y,
            "Curve.Interpolate did not produce gradual cant geometry");

        BveRouteDocument gradientTransitionDocument = BveRouteTextParser.Parse(
            "gradient-transition.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Gradient.BeginTransition()\n" +
            "100; .Gradient.BeginConst(10)\n" +
            "200; .Gradient.BeginTransition()\n" +
            "300; .Gradient.End()\n");
        BveRouteTrackStateResult gradientTransitionResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(gradientTransitionDocument));
        List<BveRailState> gradientRail = gradientTransitionResult.RailStates[0];
        Assert(gradientRail.Count == 4 &&
            gradientRail[0].GradientTransitionToNext &&
            Math.Abs(gradientRail[1].Gradient - 0.01) < 1e-9 &&
            gradientRail[2].GradientTransitionToNext &&
            Math.Abs(gradientRail[3].Gradient) < 1e-9,
            "Gradient.BeginTransition/BeginConst/End did not define vertical curves");
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, gradientRail, 25.0, out geometry) &&
            geometry.Samples[1].Position.Y > 0.0 &&
            geometry.Samples[4].Position.Y > geometry.Samples[1].Position.Y &&
            geometry.Samples[1].Tangent.Y > 0.0 &&
            geometry.Samples[4].Tangent.Y > geometry.Samples[1].Tangent.Y,
            "vertical-curve transition did not update elevation and sampled tangent smoothly");

        BveRouteDocument gradientInterpolateDocument = BveRouteTextParser.Parse(
            "gradient-interpolate.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Gradient.Interpolate(10)\n" +
            "100; .Gradient.Interpolate(-10)\n");
        BveRouteTrackStateResult gradientInterpolateResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(gradientInterpolateDocument));
        List<BveRailState> gradientInterpolateRail =
            gradientInterpolateResult.RailStates[0];
        Assert(gradientInterpolateRail.Count == 2 &&
            gradientInterpolateRail[0].GradientTransitionToNext &&
            Math.Abs(gradientInterpolateRail[1].Gradient + 0.01) < 1e-9,
            "Gradient.Interpolate did not linearly interpolate between target gradients");
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, gradientInterpolateRail, 25.0, out geometry) &&
            geometry.Samples[1].Position.Y > 0.0 &&
            geometry.Samples[2].Position.Y > geometry.Samples[1].Position.Y &&
            Math.Abs(geometry.Samples[4].Position.Y) < 1e-6 &&
            geometry.Samples[1].Tangent.Y > 0.0 &&
            Math.Abs(geometry.Samples[2].Tangent.Y) < 1e-9 &&
            geometry.Samples[3].Tangent.Y < 0.0,
            "Gradient.Interpolate did not produce matching rise-and-fall elevation and tangent");

        BveTrackRailGeometry unevenGradientGeometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, gradientInterpolateRail, 37.0, out unevenGradientGeometry) &&
            unevenGradientGeometry.Samples.Count == 4 &&
            Math.Abs(unevenGradientGeometry.Samples[3].TrackPosition - 100.0) < 1e-9 &&
            unevenGradientGeometry.Samples[1].Position.Y > 0.0 &&
            unevenGradientGeometry.Samples[2].Position.Y > 0.0 &&
            Math.Abs(unevenGradientGeometry.Samples[3].Position.Y) < 1e-6 &&
            unevenGradientGeometry.Samples[1].Tangent.Y > 0.0 &&
            unevenGradientGeometry.Samples[2].Tangent.Y < 0.0,
            "linear vertical curve changed its endpoint or tangent when the sample interval did not divide the transition length");

        BveRouteDocument interpolateHoldDocument = BveRouteTextParser.Parse(
            "curve-interpolate-hold.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Curve(300; 0.12)\n" +
            "100; .Curve.Interpolate()\n");
        BveRouteTrackStateResult interpolateHoldResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(interpolateHoldDocument));
        Assert(interpolateHoldResult.RailStates[0].Count == 2 &&
            interpolateHoldResult.RailStates[0][0].CurveTransitionToNext &&
            Math.Abs(interpolateHoldResult.RailStates[0][1].CurveRadius - 300.0) < 1e-9 &&
            Math.Abs(interpolateHoldResult.RailStates[0][1].Cant - 0.12) < 1e-9,
            "argument-free Curve.Interpolate did not retain the previous curve and cant");

        BveRouteDocument inheritedCurveDocument = BveRouteTextParser.Parse(
            "named-track-inherited-curve.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Track[platform].Position(4; 0)\n" +
            "100; .Curve(500; 0.10)\n" +
            "200; .Curve.End()\n");
        BveRouteTrackStateResult inheritedCurveResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(inheritedCurveDocument));
        int platformRailIndex =
            inheritedCurveResult.TrackKeyToRailIndex["platform"];
        List<BveRailState> platformStates =
            inheritedCurveResult.RailStates[platformRailIndex];
        Assert(platformStates.Count >= 3 &&
            Math.Abs(platformStates[platformStates.Count - 2].TrackPosition - 100.0) < 1e-9 &&
            Math.Abs(platformStates[platformStates.Count - 2].CurveRadius - 500.0) < 1e-9 &&
            // Changed 2026-12-29: player cant is not propagated to a
            // named track; with no Track[platform].Cant command its
            // cant stays at the default 0 (was 0.10 by overwrite).
            Math.Abs(platformStates[platformStates.Count - 2].Cant) < 1e-9 &&
            Math.Abs(platformStates[platformStates.Count - 1].TrackPosition - 200.0) < 1e-9 &&
            Math.Abs(platformStates[platformStates.Count - 1].CurveRadius) < 1e-9,
            "named track did not inherit player curve radius updates (without cant) after its initial Position command");
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            platformRailIndex, platformStates, 25.0, out geometry) &&
            geometry.Samples[4].Position.X > 0.0,
            "named track geometry did not follow the inherited player curve");

        BveRouteDocument relativeVerticalPositionDocument = BveRouteTextParser.Parse(
            "named-track-relative-vertical-position.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Track[viaduct].Position(0; 0; 0; 500)\n" +
            "100; .Track[viaduct].Position(0; 0; 0; 0)\n");
        BveRouteTrackStateResult relativeVerticalPositionResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(relativeVerticalPositionDocument));
        int viaductRailIndex =
            relativeVerticalPositionResult.TrackKeyToRailIndex["viaduct"];
        List<BveRailState> viaductStates =
            relativeVerticalPositionResult.RailStates[viaductRailIndex];
        Assert(relativeVerticalPositionResult.Diagnostics.Count == 0 &&
            BveTrackGeometryBuilder.TryBuildRail(
                viaductRailIndex, viaductStates, 25.0, out geometry) &&
            geometry.Samples.Count == 5 &&
            Math.Abs(geometry.Samples[2].Position.Y) < 1e-6 &&
            Math.Abs(geometry.Samples[4].Position.Y) < 1e-6 &&
            Math.Abs(geometry.Samples[4].Gradient - 0.2) < 1e-9,
            "Track[key].Position RadiusV moved the rail from its Y offset or lost relative pitch");

        BveRouteDocument relativeVerticalInterpolateDocument = BveRouteTextParser.Parse(
            "named-track-relative-vertical-interpolate.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Track[embankment].Y.Interpolate(0; 500)\n" +
            "100; .Track[embankment].Y.Interpolate(0; 0)\n");
        BveRouteTrackStateResult relativeVerticalInterpolateResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(relativeVerticalInterpolateDocument));
        int embankmentRailIndex =
            relativeVerticalInterpolateResult.TrackKeyToRailIndex["embankment"];
        Assert(relativeVerticalInterpolateResult.Diagnostics.Count == 0 &&
            BveTrackGeometryBuilder.TryBuildRail(
                embankmentRailIndex,
                relativeVerticalInterpolateResult.RailStates[embankmentRailIndex],
                25.0, out geometry) &&
            Math.Abs(geometry.Samples[4].Position.Y) < 1e-6 &&
            Math.Abs(geometry.Samples[4].Gradient - 0.2) < 1e-9,
            "Track[key].Y.Interpolate Radius moved the rail from its Y offset or lost relative pitch");

        BveRouteDocument cantCenterAndGaugeDocument = BveRouteTextParser.Parse(
            "cant-center-and-independent-gauge.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Curve.Gauge(1.067); .Curve.SetCenter(2.5); " +
                ".Track[standard].Cant.SetGauge(1.435); " +
                ".Track[standard].Position(4; 0)\n" +
            "100; .Curve.Gauge(1.372); .Curve(600; 0.08)\n");
        BveRouteTrackStateResult cantCenterAndGaugeResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(cantCenterAndGaugeDocument));
        int standardRailIndex =
            cantCenterAndGaugeResult.TrackKeyToRailIndex["standard"];
        List<BveRailState> playerGaugeStates =
            cantCenterAndGaugeResult.RailStates[0];
        List<BveRailState> standardGaugeStates =
            cantCenterAndGaugeResult.RailStates[standardRailIndex];
        Assert(Math.Abs(playerGaugeStates[playerGaugeStates.Count - 1].Gauge -
                1.372) < 1e-9 &&
            Math.Abs(playerGaugeStates[playerGaugeStates.Count - 1].CantCenter -
                2.5) < 1e-9,
            "Curve.Gauge or Curve.SetCenter did not update the player rail");
        Assert(Math.Abs(standardGaugeStates[standardGaugeStates.Count - 1].Gauge -
                1.435) < 1e-9,
            "Curve.Gauge incorrectly overwrote the named rail's independent gauge");

        BveRouteDocument invalidCantCenterDocument = BveRouteTextParser.Parse(
            "invalid-cant-center.map",
            "BveTs Map 2.02:utf-8\n0; .Curve.SetCenter(1; 2)\n");
        BveRouteTrackStateResult invalidCantCenterResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(invalidCantCenterDocument));
        Assert(invalidCantCenterResult.Diagnostics.Count > 0 &&
            invalidCantCenterResult.Diagnostics[0].Contains("Curve.SetCenter"),
            "Curve.SetCenter accepted an invalid argument count");

        BveRouteDocument trainStopDocument = BveRouteTextParser.Parse(
            "train-stop.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Rail(0).Curve(0)\n" +
            "1000; .Train['505'].Stop(,,2.5,100)\n" +
            "1500; .Train['506'].Stop(2.5,,,)\n");
        BveRouteTrackStateResult trainStopResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(trainStopDocument));
        Assert(trainStopResult.TrainStopEvents.Count == 2 &&
            trainStopResult.Diagnostics.Count == 0 &&
            trainStopResult.TrainStopEvents[0].TrainKey == "505" &&
            Math.Abs(trainStopResult.TrainStopEvents[0].TrackPosition - 1000.0) < 1e-9 &&
            Math.Abs(trainStopResult.TrainStopEvents[0].AccelerationKmPerHourPerSecond - 2.5) < 1e-9 &&
            Math.Abs(trainStopResult.TrainStopEvents[0].SpeedKmPerHour - 100.0) < 1e-9 &&
            trainStopResult.TrainStopEvents[1].TrainKey == "506" &&
            Math.Abs(trainStopResult.TrainStopEvents[1].DecelerationKmPerHourPerSecond - 2.5) < 1e-9,
            "Train[key].Stop events were not retained or empty optional arguments were mishandled");

        BveRouteDocument dedicatedCommandsDocument = BveRouteTextParser.Parse(
            "dedicated-route-commands.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Rail(0).Curve(0); .Structure.Load('Structures/List.txt'); " +
                ".Structure(0); .Put(0, 0, 0); " +
                ".Beacon.Put(1, 0, 0); .Section.Begin(0)\n");
        BveRouteTrackStateResult dedicatedCommandsResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(dedicatedCommandsDocument));
        Assert(dedicatedCommandsResult.RailStates.ContainsKey(0) &&
            dedicatedCommandsResult.Diagnostics.Count == 0,
            "commands handled by dedicated structure/safety parsers were incorrectly reported as geometry failures: " +
                string.Join(" | ", dedicatedCommandsResult.Diagnostics.ToArray()) +
                "; parsed=" + string.Join(" || ", dedicatedCommandsDocument.Commands.ConvertAll(
                    x => x.CommandName + "(" + string.Join(",", x.Arguments.ToArray()) + ")").ToArray()));

        BveRouteDocument stillUnsupportedDocument = BveRouteTextParser.Parse(
            "still-unsupported-route-command.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Rail(0).Curve(0); .Background(1)\n");
        BveRouteTrackStateResult stillUnsupportedResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(stillUnsupportedDocument));
        Assert(stillUnsupportedResult.Diagnostics.Count > 0 &&
            stillUnsupportedResult.Diagnostics[0].Contains("Background"),
            "genuinely unsupported route command was hidden by dedicated-parser filtering");
    }


    private static void TestRouteCommandSourceDiagnostics()
    {
        BveRouteDocument included = BveRouteTextParser.Parse(
            "Common/Included.map",
            "BveTs Map 2.02:utf-8\n0; .Rail(-1)\n");
        Assert(included.Commands.Count == 1 &&
            included.Commands[0].SourcePath == "Common/Included.map",
            "parsed route command did not retain its originating map path");

        BveRouteTimeline timeline = BveRouteTimelineBuilder.Build(included);
        BveRouteTrackStateResult interpreted =
            BveRouteTrackStateInterpreter.Interpret(timeline);
        Assert(interpreted.Diagnostics.Count > 0 &&
            interpreted.Diagnostics[0].Contains("Common/Included.map") &&
            interpreted.Diagnostics[0].Contains("行 2"),
            "route diagnostic did not include the originating map path and line");
    }

    private static void TestBve5NamedTrackAndSemicolonArguments()
    {
        BveRouteDocument document = BveRouteTextParser.Parse(
            "bve5-named-track.map",
            "BveTs Map 2.02:UTF-8\n" +
            "0; .Legacy.Curve(500; 0.1); .Gradient.Begin(10); " +
            ".Track['Right'].Position(3.5, 0.2, 0, 0)\n" +
            "100; .Track['Right'].X.Interpolate(4.0, 0)\n");

        Assert(document.Commands.Count == 4,
            "semicolon inside BVE command arguments split a statement");
        Assert(document.Commands[0].Arguments.Count == 2 &&
            document.Commands[0].Arguments[0] == "500" &&
            document.Commands[0].Arguments[1] == "0.1",
            "Legacy.Curve semicolon arguments were not preserved");

        BveRouteTrackStateResult interpreted =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(document));
        Assert(interpreted.RailStates.ContainsKey(0) &&
            interpreted.RailStates.ContainsKey(1),
            "named BVE track was not assigned an independent rail");
        List<BveRailState> named = interpreted.RailStates[1];
        Assert(named.Count == 2,
            "named track position updates were not recorded");
        Assert(Math.Abs(named[0].LateralOffset - 3.5) < 1e-9 &&
            Math.Abs(named[0].VerticalOffset - 0.2) < 1e-9,
            "Track[key].Position X/Y values were not applied");
        Assert(Math.Abs(named[1].LateralOffset - 4.0) < 1e-9,
            "Track[key].X.Interpolate did not update lateral position");
        Assert(Math.Abs(named[0].CurveRadius - 500.0) < 1e-9 &&
            Math.Abs(named[0].Gradient - 0.01) < 1e-9,
            "named track did not inherit player-rail curve and gradient");

        BveRouteDocument malformedNamedTrack = BveRouteTextParser.Parse(
            "malformed-named-track.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Track[].Position(1, 0)\n");
        BveRouteTrackStateResult malformedNamedTrackResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(malformedNamedTrack));
        Assert(malformedNamedTrackResult.Diagnostics.Count > 0 &&
            malformedNamedTrackResult.Diagnostics[0].Contains("Track[key]"),
            "empty Track[key] selector was silently ignored without a diagnostic");

        BveRouteDocument malformedNamedTrackSeparator = BveRouteTextParser.Parse(
            "malformed-named-track-separator.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Track['Right']Position(1, 0)\n");
        BveRouteTrackStateResult malformedNamedTrackSeparatorResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(malformedNamedTrackSeparator));
        Assert(malformedNamedTrackSeparatorResult.Diagnostics.Count > 0 &&
            malformedNamedTrackSeparatorResult.Diagnostics[0].Contains("Track[key]"),
            "Track[key] selector without a command separator was silently ignored");

        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(1, named, 10.0, out geometry),
            "named track state could not produce renderable geometry");

        BveRouteDocument namedTrackInterpolationDocument = BveRouteTextParser.Parse(
            "named-track-position-interpolation.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Track['Platform'].SetFunction(1); .Track['Platform'].Position(5, 2)\n" +
            "100; .Track['Platform'].X.Interpolate(7)\n" +
            "200; .Track['Platform'].X.Interpolate()\n" +
            "300; .Track['Platform'].Y.Interpolate(9)\n" +
            "400; .Track['Platform'].Y.Interpolate()\n");
        BveRouteTrackStateResult namedTrackInterpolationResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(namedTrackInterpolationDocument));
        List<BveRailState> interpolatedNamedTrack =
            namedTrackInterpolationResult.RailStates[1];
        Assert(interpolatedNamedTrack.Count == 5 &&
            Math.Abs(interpolatedNamedTrack[2].LateralOffset - 7.0) < 1e-9 &&
            Math.Abs(interpolatedNamedTrack[2].VerticalOffset - 2.0) < 1e-9 &&
            Math.Abs(interpolatedNamedTrack[4].LateralOffset - 7.0) < 1e-9 &&
            Math.Abs(interpolatedNamedTrack[4].VerticalOffset - 9.0) < 1e-9,
            "omitted X/Y.Interpolate coordinates did not retain their previous values");
        Assert(interpolatedNamedTrack[0].TrackPositionTransitionToNext &&
            interpolatedNamedTrack[0].TrackPositionInterpolationFunction == 1,
            "Track[key].SetFunction(1) did not select linear named-track interpolation");
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            1, interpolatedNamedTrack, 25.0, out geometry) &&
            Math.Abs(geometry.Samples[2].Position.X - 6.0) < 1e-6 &&
            Math.Abs(geometry.Samples[2].Position.Y - 2.0) < 1e-6,
            "named-track X/Y coordinates were not linearly interpolated between Track commands");

        BveRouteDocument relativeHorizontalRadiusDocument = BveRouteTextParser.Parse(
            "named-track-relative-horizontal-radius.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Curve.Begin(500); .Track['Right'].Position(3, 0, 500, 750)\n" +
            "100; .Track['Right'].Position(3, 0, 0, 0)\n");
        BveRouteTrackStateResult relativeHorizontalRadiusResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(relativeHorizontalRadiusDocument));
        List<BveRailState> relativeHorizontalRadiusStates =
            relativeHorizontalRadiusResult.RailStates[1];
        Assert(relativeHorizontalRadiusResult.Diagnostics.Count == 0,
            "Track[key].Position RadiusV was still reported as unsupported");
        Assert(relativeHorizontalRadiusStates.Count == 2 &&
            Math.Abs(relativeHorizontalRadiusStates[0].RelativeHorizontalRadius - 500.0) < 1e-9 &&
            Math.Abs(relativeHorizontalRadiusStates[0].RelativeVerticalRadius - 750.0) < 1e-9,
            "Track[key].Position did not retain RadiusH and RadiusV independently");
        double expectedRelativeHeading = Math.Sin(10.0 / 250.0);
        double expectedRelativeGrade = 10.0 / 750.0;
        double expectedRelativeTangentX = expectedRelativeHeading /
            Math.Sqrt(1.0 + expectedRelativeGrade * expectedRelativeGrade);
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            1, relativeHorizontalRadiusStates, 10.0, out geometry) &&
            Math.Abs(geometry.Samples[1].Tangent.X -
                expectedRelativeTangentX) < 1e-6 &&
            Math.Abs(geometry.Samples[1].Tangent.Y -
                expectedRelativeGrade /
                    Math.Sqrt(1.0 + expectedRelativeGrade * expectedRelativeGrade)) < 1e-6,
            "relative RadiusH/RadiusV were not combined into the other-rail tangent");

        BveRouteDocument relativeHorizontalXInterpolateDocument = BveRouteTextParser.Parse(
            "named-track-relative-horizontal-x-interpolate.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Curve.Begin(500); .Track['XOnly'].X.Interpolate(3, 500)\n" +
            "100; .Track['XOnly'].X.Interpolate(3, 0)\n");
        List<BveRailState> relativeHorizontalXInterpolateStates =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(relativeHorizontalXInterpolateDocument)).RailStates[1];
        Assert(relativeHorizontalXInterpolateStates.Count == 2 &&
            Math.Abs(relativeHorizontalXInterpolateStates[0].RelativeHorizontalRadius - 500.0) < 1e-9 &&
            BveTrackGeometryBuilder.TryBuildRail(
                1, relativeHorizontalXInterpolateStates, 10.0, out geometry) &&
            Math.Abs(geometry.Samples[1].Tangent.X -
                Math.Sin(10.0 / 250.0)) < 1e-6,
            "Track[key].X.Interpolate radius did not contribute relative horizontal curvature");

        BveRouteDocument signedRelativeHorizontalRadiusDocument = BveRouteTextParser.Parse(
            "named-track-signed-relative-horizontal-radius.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Track['Negative'].Position(0, 0, -500, 0)\n" +
            "10; .Track['Negative'].Position(0, 0, 0, 0)\n" +
            "20; .Track['Negative'].Position(0, 0, 0, 0)\n");
        List<BveRailState> signedRelativeHorizontalRadiusStates =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(signedRelativeHorizontalRadiusDocument)).RailStates[1];
        Assert(signedRelativeHorizontalRadiusStates.Count == 3 &&
            BveTrackGeometryBuilder.TryBuildRail(
                1, signedRelativeHorizontalRadiusStates, 10.0, out geometry) &&
            geometry.Samples.Count == 3 &&
            geometry.Samples[1].Tangent.X < 0.0 &&
            Math.Abs(geometry.Samples[2].Tangent.X -
                geometry.Samples[1].Tangent.X) < 1e-9,
            "negative relative RadiusH sign or zero-radius reset was not preserved");

        // RadiusH/RadiusV rotate the other rail's frame only; its position
        // is the interpolated X/Y offset from the player rail. Integrating
        // the relative curvature into the centreline as well double-counts
        // the divergence (Hankyu 1130: Exp/LOC would drift hundreds to
        // thousands of metres from their specified X by the route end).
        BveRouteDocument relativeRadiusPositionDocument = BveRouteTextParser.Parse(
            "named-track-relative-radius-position.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Track['Right'].Position(3.8, 2, 200, 750)\n" +
            "25; .Track['Right'].Position(3.8, 2, 0, 0)\n" +
            "10025; .Track['Right'].Position(3.8, 2, 0, 0)\n");
        List<BveRailState> relativeRadiusPositionStates =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(relativeRadiusPositionDocument)).RailStates[1];
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            1, relativeRadiusPositionStates, 25.0, out geometry) &&
            Math.Abs(geometry.Samples[geometry.Samples.Count - 1].Position.X - 3.8) < 1e-6 &&
            Math.Abs(geometry.Samples[geometry.Samples.Count - 1].Position.Y - 2.0) < 1e-6 &&
            Math.Abs(geometry.Samples[geometry.Samples.Count - 1].Position.Z - 10025.0) < 1e-6,
            "relative RadiusH/RadiusV moved the other rail away from its X/Y offset");
        Assert(Math.Abs(geometry.Samples[geometry.Samples.Count - 1].Tangent.X -
                Math.Sin(25.0 / 200.0) /
                    Math.Sqrt(1.0 + (25.0 / 750.0) * (25.0 / 750.0))) < 1e-6,
            "relative RadiusH no longer rotates the other rail frame");

        // Same check on a curved player rail: the other rail stays at its
        // X offset from the player centreline while RadiusH is active.
        BveRouteDocument relativeRadiusCurveDocument = BveRouteTextParser.Parse(
            "named-track-relative-radius-curve.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Curve.Begin(600); .Track['Right'].Position(3.8, 0, 200, 0)\n" +
            "25; .Track['Right'].Position(3.8, 0, 0, 0)\n" +
            "1000; .Curve.Begin(600); .Track['Right'].Position(3.8, 0, 0, 0)\n");
        BveRouteTrackStateResult relativeRadiusCurveResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(relativeRadiusCurveDocument));
        BveTrackRailGeometry playerGeometry = null;
        BveTrackRailGeometry otherGeometry = null;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
                0, relativeRadiusCurveResult.RailStates[0], 25.0,
                out playerGeometry) &&
            BveTrackGeometryBuilder.TryBuildRail(
                1, relativeRadiusCurveResult.RailStates[1], 25.0,
                out otherGeometry) &&
            playerGeometry.Samples.Count == otherGeometry.Samples.Count,
            "relative-radius curve fixture did not build both rails");
        double maxOffsetError = 0.0;
        for (int i = 0; i < playerGeometry.Samples.Count; i++)
        {
            BveRouteVector3 delta = otherGeometry.Samples[i].Position -
                playerGeometry.Samples[i].Position;
            maxOffsetError = Math.Max(maxOffsetError,
                Math.Abs(delta.Magnitude - 3.8));
        }
        Assert(maxOffsetError < 1e-6,
            "other rail did not stay at its X offset on a curved player rail");

        BveRouteDocument relativeVerticalYInterpolateDocument = BveRouteTextParser.Parse(
            "named-track-relative-vertical-y-interpolate.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Track['VerticalOnly'].Y.Interpolate(2, 750)\n" +
            "100; .Track['VerticalOnly'].Y.Interpolate(2, 0)\n");
        BveRouteTrackStateResult relativeVerticalYInterpolateResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(relativeVerticalYInterpolateDocument));
        List<BveRailState> relativeVerticalYInterpolateStates =
            relativeVerticalYInterpolateResult.RailStates[1];
        Assert(relativeVerticalYInterpolateStates.Count == 2 &&
            Math.Abs(relativeVerticalYInterpolateStates[0].RelativeVerticalRadius - 750.0) < 1e-9 &&
            Math.Abs(relativeVerticalYInterpolateStates[0].RelativeHorizontalRadius) < 1e-9,
            "Track[key].Y.Interpolate radius was not stored as relative vertical radius");
        Assert(relativeVerticalYInterpolateResult.Diagnostics.Count == 0,
            "Track[key].Y.Interpolate relative vertical radius was still reported as unsupported");
        BveRouteDocument tinyRelativeVerticalYInterpolateDocument = BveRouteTextParser.Parse(
            "named-track-tiny-relative-vertical-y-interpolate.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Track['TinyVertical'].Y.Interpolate(0, 0.0000000001)\n");
        BveRouteTrackStateResult tinyRelativeVerticalYInterpolateResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(tinyRelativeVerticalYInterpolateDocument));
        Assert(tinyRelativeVerticalYInterpolateResult.Diagnostics.Count == 0,
            "small nonzero Track[key].Y.Interpolate Radius was incorrectly rejected");

        BveRouteDocument duplicateNamedTrackPositionDocument = BveRouteTextParser.Parse(
            "duplicate-named-track-position.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Track['Right'].Position(3, 0); .Track['Right'].Position(8, 0)\n");
        BveRouteTrackStateResult duplicateNamedTrackPositionResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(duplicateNamedTrackPositionDocument));
        Assert(duplicateNamedTrackPositionResult.RailStates[1].Count == 1 &&
            Math.Abs(duplicateNamedTrackPositionResult.RailStates[1][0].LateralOffset - 3.0) < 1e-9 &&
            duplicateNamedTrackPositionResult.Diagnostics.Count > 0,
            "multiple named-track positions at one distance did not retain the first coordinate");

        BveRouteDocument positionDefaultsDocument = BveRouteTextParser.Parse(
            "named-track-position-defaults.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Track['Platform'].Position(6, 4)\n" +
            "100; .Track['Platform'].Position()\n");
        List<BveRailState> positionDefaults =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(positionDefaultsDocument)).RailStates[1];
        Assert(positionDefaults.Count == 2 &&
            Math.Abs(positionDefaults[1].LateralOffset) < 1e-9 &&
            Math.Abs(positionDefaults[1].VerticalOffset) < 1e-9,
            "Track[key].Position() did not reset omitted X/Y arguments to zero");

        BveRouteDocument invalidNamedTrackCantDocument = BveRouteTextParser.Parse(
            "invalid-named-track-cant.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Track['Outer'].Cant.SetFunction(2); .Track['Outer'].Cant.Begin()\n");
        BveRouteTrackStateResult invalidNamedTrackCantResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(invalidNamedTrackCantDocument));
        Assert(invalidNamedTrackCantResult.Diagnostics.Count >= 2,
            "invalid Cant.SetFunction or argument-less Cant.Begin was accepted");

        BveRouteDocument namedTrackCantDocument = BveRouteTextParser.Parse(
            "named-track-cant.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Track['Outer'].Position(2, 0); .Track['Outer'].Cant.SetGauge(1.067); " +
            ".Track['Outer'].Cant.SetCenter(1); .Track['Outer'].Cant.SetFunction(1); " +
            ".Track['Outer'].Cant.BeginTransition()\n" +
            "100; .Track['Outer'].Cant.Begin(0.10)\n" +
            "200; .Track['Outer'].Cant.End()\n");
        BveRouteTrackStateResult namedTrackCantResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(namedTrackCantDocument));
        List<BveRailState> namedTrackCantStates = namedTrackCantResult.RailStates[1];
        Assert(namedTrackCantStates.Count == 3 &&
            Math.Abs(namedTrackCantStates[0].Gauge - 1.067) < 1e-9 &&
            Math.Abs(namedTrackCantStates[0].CantCenter - 1.0) < 1e-9 &&
            namedTrackCantStates[0].CantInterpolationFunction == 1 &&
            namedTrackCantStates[0].CantTransitionToNext &&
            Math.Abs(namedTrackCantStates[1].Cant - 0.10) < 1e-9 &&
            namedTrackCantStates[1].CantTransitionToNext &&
            Math.Abs(namedTrackCantStates[2].Cant) < 1e-9,
            "named-track cant gauge, center, begin transition or end was not interpreted");
        double expectedLinearCantBank = Math.Sin(Math.Atan(0.05 / 1.067));
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            1, namedTrackCantStates, 25.0, out geometry) &&
            Math.Abs(geometry.Samples[2].Binormal.Y + expectedLinearCantBank) < 1e-6 &&
            Math.Abs(geometry.Samples[2].Position.Y + expectedLinearCantBank) < 1e-6,
            "named-track linear cant transition or rotation-center offset was not reflected in geometry");

        BveRouteDocument namedTrackCantInterpolateDocument = BveRouteTextParser.Parse(
            "named-track-cant-interpolate.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Track['Outer'].Cant.Interpolate(0.02)\n" +
            "100; .Track['Outer'].Cant.Interpolate(0.06)\n" +
            "200; .Track['Outer'].Cant.Interpolate()\n");
        List<BveRailState> namedTrackCantInterpolateStates =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(namedTrackCantInterpolateDocument)).RailStates[1];
        Assert(namedTrackCantInterpolateStates.Count == 3 &&
            Math.Abs(namedTrackCantInterpolateStates[2].Cant - 0.06) < 1e-9 &&
            Math.Abs(namedTrackCantInterpolateStates[2].LastCantInterpolationValue - 0.06) < 1e-9,
            "Cant.Interpolate() did not reuse the previous interpolation target");

        Assert(namedTrackCantInterpolateStates[0].CantInterpolationFunction == 0,
            "named-track cant interpolation did not default to the half-sine function");
        // Changed 2026-12-29: function 0 is the half-sine
        // (1-cos(pi*p))/2, which is 0.5 at the midpoint. The old
        // expectation used sin(pi*p/2) (a quarter sine, 0.707 at the
        // midpoint), which skewed every transition toward its start.
        double halfSineCantAtMidpoint = 0.02 + (0.06 - 0.02) * 0.5;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            1, namedTrackCantInterpolateStates, 25.0, out geometry) &&
            Math.Abs(geometry.Samples[2].Binormal.Y +
                Math.Sin(Math.Atan(halfSineCantAtMidpoint / 1.435))) < 1e-6,
            "default half-sine named-track cant interpolation did not produce the expected midpoint bank");

        BveRouteDocument independentNamedTrackCantDocument = BveRouteTextParser.Parse(
            "independent-named-track-cant.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Curve.Gauge(1.067); .Curve.Begin(500, 0.08); " +
            ".Track['Outer'].Position(2, 0)\n");
        BveRouteTrackStateResult independentNamedTrackCantResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(independentNamedTrackCantDocument));
        BveRailState independentNamedTrackState =
            independentNamedTrackCantResult.RailStates[1][0];
        Assert(Math.Abs(independentNamedTrackState.CurveRadius - 500.0) < 1e-9 &&
            Math.Abs(independentNamedTrackState.Cant) < 1e-9 &&
            Math.Abs(independentNamedTrackState.Gauge - 1.435) < 1e-9,
            "new named tracks did not inherit player alignment while retaining their own default cant and gauge");

        BveRouteDocument delayedNamedTrackDocument = BveRouteTextParser.Parse(
            "delayed-named-track.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Curve.BeginTransition(); .Gradient.BeginTransition()\n" +
            "100; .Curve.Begin(500, 0.08); .Gradient.Begin(10)\n" +
            "200; .Track['Delayed'].Position(5, 0)\n");
        List<BveRailState> delayedNamedTrackStates =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(delayedNamedTrackDocument)).RailStates[1];
        Assert(delayedNamedTrackStates.Count == 3 &&
            Math.Abs(delayedNamedTrackStates[0].TrackPosition) < 1e-9 &&
            delayedNamedTrackStates[0].CurveTransitionToNext &&
            delayedNamedTrackStates[0].GradientTransitionToNext &&
            Math.Abs(delayedNamedTrackStates[1].TrackPosition - 100.0) < 1e-9 &&
            Math.Abs(delayedNamedTrackStates[1].CurveRadius - 500.0) < 1e-9 &&
            Math.Abs(delayedNamedTrackStates[1].Gradient - 0.01) < 1e-9 &&
            Math.Abs(delayedNamedTrackStates[2].TrackPosition - 200.0) < 1e-9 &&
            Math.Abs(delayedNamedTrackStates[0].LateralOffset - 5.0) < 1e-9 &&
            Math.Abs(delayedNamedTrackStates[1].LateralOffset - 5.0) < 1e-9,
            "a named track first referenced after route start did not hold its first Position value constant before that point");
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            1, delayedNamedTrackStates, 25.0, out geometry) &&
            geometry.Samples.Count > 5,
            "delayed named track did not produce geometry from the route origin");

        BveRouteDocument mixedRailAndNamedTrackDocument = BveRouteTextParser.Parse(
            "mixed-rail-and-named-track.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Rail(1)\n" +
            "50; .Track['Side'].Position(4, 0)\n");
        BveRouteTrackStateResult mixedRailAndNamedTrackResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(mixedRailAndNamedTrackDocument));
        Assert(mixedRailAndNamedTrackResult.RailStates.ContainsKey(1) &&
            mixedRailAndNamedTrackResult.RailStates.ContainsKey(2) &&
            Math.Abs(mixedRailAndNamedTrackResult.RailStates[1][0].LateralOffset) < 1e-9 &&
            Math.Abs(mixedRailAndNamedTrackResult.RailStates[2][1].LateralOffset - 4.0) < 1e-9,
            "named Track[key] index collided with explicit Rail(1) state");

    }

    private static void TestSharedTextDecoder()
    {
        byte[] utf8 = System.Text.Encoding.UTF8.GetBytes(
            "BveTs Map 2.02:utf-8\n0; .Rail(0)\n");
        BveRouteDocument route = BveRouteTextParser.ParseBytes("utf8.map", utf8);
        Assert(route.Commands.Count == 1,
            "shared UTF-8 route decoding did not preserve the route command");

        // UTF-16 BOMs must be detected before attempting to read the ASCII
        // route header, otherwise embedded NUL bytes hide the BveTs Map line.
        string utf16RouteText =
            "BveTs Map 2.02:utf-8\n0; .Rail(0)\n";
        byte[] utf16Body = System.Text.Encoding.Unicode.GetBytes(utf16RouteText);
        byte[] utf16Bytes = new byte[utf16Body.Length + 2];
        utf16Bytes[0] = 0xFF;
        utf16Bytes[1] = 0xFE;
        Array.Copy(utf16Body, 0, utf16Bytes, 2, utf16Body.Length);
        BveRouteDocument utf16Route =
            BveRouteTextParser.ParseBytes("utf16.map", utf16Bytes);
        Assert(utf16Route.Commands.Count == 1 &&
            utf16Route.Header.StartsWith("BveTs Map", StringComparison.Ordinal),
            "UTF-16LE BOM route header was not recognized");

        byte[] utf16BeBody = System.Text.Encoding.BigEndianUnicode.GetBytes(
            utf16RouteText);
        byte[] utf16BeBytes = new byte[utf16BeBody.Length + 2];
        utf16BeBytes[0] = 0xFE;
        utf16BeBytes[1] = 0xFF;
        Array.Copy(utf16BeBody, 0, utf16BeBytes, 2, utf16BeBody.Length);
        BveRouteDocument utf16BeRoute =
            BveRouteTextParser.ParseBytes("utf16be.map", utf16BeBytes);
        Assert(utf16BeRoute.Commands.Count == 1,
            "UTF-16BE BOM route header was not recognized");

        byte[] utf16NoBom = System.Text.Encoding.Unicode.GetBytes(utf16RouteText);
        Assert(BveTextEncodingDecoder.IsLikelyUtf16(utf16NoBom),
            "BOM-less UTF-16 route data was not detected");
        BveRouteDocument utf16NoBomRoute =
            BveRouteTextParser.ParseBytes("utf16-no-bom.map", utf16NoBom);
        Assert(utf16NoBomRoute.Commands.Count == 1 &&
            utf16NoBomRoute.Header.StartsWith("BveTs Map", StringComparison.Ordinal),
            "BOM-less UTF-16 route header was not recognized");

        BveRouteDocument malformedUtf16Route = BveRouteTextParser.ParseBytes(
            "malformed-utf16.map", new byte[] { 0xFF, 0xFE, 0x42, 0x00, 0x76 });
        Assert(malformedUtf16Route.Commands.Count == 0 &&
            malformedUtf16Route.Diagnostics.Count > 0,
            "malformed UTF-16 route data was not returned as a diagnostic");

        byte[] scenarioBytes = System.Text.Encoding.UTF8.GetBytes(
            "BveTs Scenario\nTitle = Decoder Test\nRoute = route.map\n");
        string scenarioText = BveTextEncodingDecoder.Decode(scenarioBytes, "UTF-8");
        BveScenarioInfo scenario = BveScenarioParser.Parse("scenario.txt", scenarioText);
        Assert(scenario.Title == "Decoder Test" && scenario.Routes.Count == 1,
            "shared UTF-8 scenario decoding failed");

        string bomText = BveTextEncodingDecoder.DecodeAuto(
            new byte[] { 0xEF, 0xBB, 0xBF, 0x41, 0x42, 0x43 },
            "windows-31j");
        Assert(bomText == "ABC",
            "UTF-8 BOM was not removed during automatic asset decoding");

        // The Japanese filename is encoded as Windows-31J (CP932): 駅 = 89 77.
        byte[] legacyAssetText = new byte[] {
            0x54, 0x65, 0x78, 0x74, 0x75, 0x72, 0x65, 0x46, 0x69, 0x6C,
            0x65, 0x6E, 0x61, 0x6D, 0x65, 0x20, 0x7B, 0x20, 0x22,
            0x89, 0x77, 0x2E, 0x70, 0x6E, 0x67, 0x22, 0x3B, 0x20, 0x7D
        };
        string legacyDecoded = BveTextEncodingDecoder.DecodeAuto(
            legacyAssetText, "windows-31j");
        Assert(legacyDecoded.Contains("駅.png"),
            "legacy Windows-31J model texture filename was not decoded");

        bool rejectedUnknownEncoding = false;
        try
        {
            BveTextEncodingDecoder.Decode(utf8, "not-a-real-encoding");
        }
        catch (NotSupportedException)
        {
            rejectedUnknownEncoding = true;
        }
        Assert(rejectedUnknownEncoding,
            "unknown text encoding was not reported as unsupported");
    }


    private static void TestSharedAssetReferenceResolver()
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Nagoya_Common/Structures/Platform.x",
            "LocalRoute/Structures/Platform.x",
            "LocalRoute/Map/Signal.x"
        };

        BveAssetReferenceResult common = BveAssetReferenceResolver.Resolve(
            "LocalRoute/Map/main.map",
            "Nagoya_Common/Structures/Platform.x",
            paths);
        Assert(common.Exists &&
            common.ResolvedPath == "Nagoya_Common/Structures/Platform.x",
            "root-level Nagoya_Common shared asset was not resolved");
        Assert(common.FormatInfo != null &&
            common.FormatInfo.Kind == BveAssetKind.Model &&
            common.FormatInfo.SupportLevel == BveAssetSupportLevel.RuntimePartial,
            "resolved Nagoya_Common model did not expose its current support level");

        BveAssetReferenceResult local = BveAssetReferenceResolver.Resolve(
            "LocalRoute/main.map",
            "Structures/Platform.x",
            paths);
        Assert(local.Exists &&
            local.ResolvedPath == "LocalRoute/Structures/Platform.x",
            "map-relative asset was not preferred over root fallback");

        BveAssetReferenceResult unsafeReference = BveAssetReferenceResolver.Resolve(
            "LocalRoute/main.map",
            "../../outside/secret.x",
            paths);
        Assert(!unsafeReference.Exists &&
            !string.IsNullOrEmpty(unsafeReference.Diagnostic),
            "asset reference escaping the Scenarios tree was accepted");
    }


    private static void TestStructureAssetPathIndexReuse()
    {
        var tree = new SelectiveInMemoryScenarioTree();
        tree.Add("Objects/tree.x", "xof 0303txt 0032");
        tree.Add("Objects/tree.png", "texture");
        var diagnostics = new List<string>();
        HashSet<string> paths =
            BveStructureModelLoader.BuildAssetPathIndex(tree, diagnostics);
        Assert(tree.RecursiveEnumerationCount == 1 &&
            paths.Contains("Objects/tree.x") &&
            paths.Contains("Objects/tree.png") &&
            paths.Comparer.Equals(StringComparer.OrdinalIgnoreCase) &&
            diagnostics.Count == 0,
            "Scenarios asset index did not normalize paths with case-insensitive lookup");

        BveAssetReferenceResult caseVariant = BveAssetReferenceResolver.Resolve(
            "Objects/main.map", "TREE.X", paths);
        Assert(caseVariant != null && caseVariant.Exists &&
            string.Equals(caseVariant.ResolvedPath, "Objects/tree.x",
                StringComparison.OrdinalIgnoreCase),
            "shared asset index did not resolve a case-insensitive model reference");

        var emptyCatalog = new BveStructureLoadCatalog();
        BveStructureModelLoadResult loaded =
            BveStructureModelLoader.Load(emptyCatalog, tree, paths);
        Assert(tree.RecursiveEnumerationCount == 1,
            "Structure model loading re-enumerated the Scenarios tree despite a shared path index");
        Assert(loaded != null && !loaded.IsValid,
            "empty Structure catalog unexpectedly produced loaded models");

        tree.Add("Objects/list.txt",
            "BveTs Structure List 2.00:utf-8\nplatform,missing-platform.x\n");
        paths.Add("Objects/list.txt");
        var listCatalog = new BveStructureLoadCatalog();
        listCatalog.StructureLists.Add(new BveStructureListReference
        {
            ListPath = "list.txt",
            SourcePath = "Objects/main.map",
            LineNumber = 1
        });
        BveStructureModelLoadResult firstListLoad =
            BveStructureModelLoader.Load(listCatalog, tree, paths);
        BveStructureModelLoadResult secondListLoad =
            BveStructureModelLoader.Load(listCatalog, tree, paths);
        Assert(!firstListLoad.IsValid && !secondListLoad.IsValid &&
            listCatalog.Declarations.Count == 0 &&
            listCatalog.KeyToIndex.Count == 0 &&
            listCatalog.StructureLists.Count == 1,
            "Structure List loading mutated the source catalog or changed repeated-load state");

        // Selective Android SAF lookup must resolve a Structure List and its
        // declared .x model without enumerating unrelated Scenarios files.
        var lazyTree = new SelectiveInMemoryScenarioTree();
        lazyTree.Add("Objects/main.map", "map");
        lazyTree.Add("Objects/list.txt",
            "BveTs Structure List 2.00:utf-8\nplatform,tree.x\n");
        lazyTree.Add("Objects/tree.x",
            "xof 0303txt 0032\n" +
            "Mesh Tree { 3; 0;0;0;, 1;0;0;, 0;1;0;; 1; 3; 0,1,2;; }");
        var lazyCatalog = new BveStructureLoadCatalog();
        lazyCatalog.StructureLists.Add(new BveStructureListReference
        {
            ListPath = "list.txt",
            SourcePath = "Objects/main.map",
            LineNumber = 1
        });
        BveStructureModelLoadResult lazyStructureLoad =
            BveStructureModelLoader.Load(lazyCatalog, lazyTree, null);
        Assert(lazyStructureLoad != null && lazyStructureLoad.IsValid &&
            lazyStructureLoad.Models.Count > 0 &&
            lazyTree.RecursiveEnumerationCount == 0 &&
            lazyTree.ExistenceChecks >= 2,
            "selective Structure List/model import did not use lazy path lookup: " +
            string.Join(" | ", lazyStructureLoad == null
                ? new string[0] : lazyStructureLoad.Diagnostics.ToArray()));
        if (lazyStructureLoad != null && lazyStructureLoad.Root != null)
            UnityEngine.Object.Destroy(lazyStructureLoad.Root);
        if (lazyStructureLoad != null)
            BveStructureModelLoader.DestroyOwnedResources(lazyStructureLoad);

        // Regression (2026-12-22 real device): the incremental importer used
        // by scenery streaming must also work on a selective SAF tree. It
        // passed its empty lazy path set to the inner synchronous Load,
        // which then treated it as a complete index and failed to resolve
        // every model, leaving templates/placements at zero on device.
        BveStructureModelLoadResult lazyIncrementalLoad = null;
        System.Collections.IEnumerator lazyIncrementalRoutine =
            BveStructureModelLoader.LoadIncrementally(
                lazyCatalog, lazyTree, null,
                delegate { },
                delegate(BveStructureModelLoadResult value)
                {
                    lazyIncrementalLoad = value;
                });
        while (lazyIncrementalRoutine.MoveNext()) { }
        Assert(lazyIncrementalLoad != null && lazyIncrementalLoad.IsValid &&
            lazyIncrementalLoad.Models.Count > 0 &&
            lazyTree.RecursiveEnumerationCount == 0,
            "selective incremental Structure import produced no models: " +
            string.Join(" | ", lazyIncrementalLoad == null
                ? new string[0]
                : lazyIncrementalLoad.Diagnostics.ToArray()));
        if (lazyIncrementalLoad != null && lazyIncrementalLoad.Root != null)
            UnityEngine.Object.Destroy(lazyIncrementalLoad.Root);
        if (lazyIncrementalLoad != null)
            BveStructureModelLoader.DestroyOwnedResources(lazyIncrementalLoad);

        var lazyReferenceTree = new SelectiveInMemoryScenarioTree();
        lazyReferenceTree.Add("LocalRoute/Structures/Platform.x", "local");
        lazyReferenceTree.Add("Shared/Signal.x", "shared");
        BveAssetReferenceResult lazyLocal = BveAssetReferenceResolver.Resolve(
            "LocalRoute/Map/main.map", "../Structures/Platform.x",
            lazyReferenceTree);
        BveAssetReferenceResult lazyRoot = BveAssetReferenceResolver.Resolve(
            "LocalRoute/Map/main.map", "Shared/Signal.x",
            lazyReferenceTree);
        Assert(lazyLocal.Exists &&
            lazyLocal.ResolvedPath == "LocalRoute/Structures/Platform.x" &&
            lazyRoot.Exists && lazyRoot.ResolvedPath == "Shared/Signal.x" &&
            lazyReferenceTree.RecursiveEnumerationCount == 0 &&
            lazyReferenceTree.ExistenceChecks >= 3,
            "lazy Scenarios resolver did not preserve map-relative-first/root-fallback behaviour");
        BveAssetReferenceResult lazyEscape = BveAssetReferenceResolver.Resolve(
            "LocalRoute/Map/main.map", "../../../outside/model.x",
            lazyReferenceTree);
        Assert(!lazyEscape.Exists && lazyReferenceTree.RecursiveEnumerationCount == 0,
            "lazy Scenarios resolver accepted a reference escaping the selected tree");
    }

    private static void TestDdsTextureHeader()
    {
        byte[] dds = new byte[128 + 87392];
        dds[0] = (byte)'D';
        dds[1] = (byte)'D';
        dds[2] = (byte)'S';
        dds[3] = (byte)' ';
        SetUInt32(dds, 4, 124);
        SetUInt32(dds, 12, 256);
        SetUInt32(dds, 16, 512);
        SetUInt32(dds, 28, 9);
        SetUInt32(dds, 76, 32);
        SetUInt32(dds, 80, 4);
        dds[84] = (byte)'D';
        dds[85] = (byte)'X';
        dds[86] = (byte)'T';
        dds[87] = (byte)'1';

        BveDdsTextureInfo info;
        Assert(BveDdsTextureHeader.TryRead(dds, out info),
            "valid DXT1 DDS header was rejected");
        Assert(info.Width == 512 && info.Height == 256 &&
            info.MipMapCount == 9 && info.FourCc == "DXT1",
            "DDS header metadata was read incorrectly");
        Assert(info.DataOffset == 128 && info.CompressedDataSize == 87392,
            "DDS compressed payload offset or complete mipmap size was reported incorrectly");

        byte[] truncated = new byte[dds.Length - 1];
        Array.Copy(dds, truncated, truncated.Length);
        Assert(!BveDdsTextureHeader.TryRead(truncated, out info) &&
            !string.IsNullOrEmpty(info.Diagnostic),
            "DDS with a truncated mipmap payload was accepted");

        byte[] oversized = (byte[])dds.Clone();
        SetUInt32(oversized, 16, 20000);
        Assert(!BveDdsTextureHeader.TryRead(oversized, out info) &&
            !string.IsNullOrEmpty(info.Diagnostic),
            "DDS dimensions above the safety limit were accepted");

        byte[] excessiveMipmaps = (byte[])dds.Clone();
        SetUInt32(excessiveMipmaps, 28, 12);
        Assert(!BveDdsTextureHeader.TryRead(excessiveMipmaps, out info) &&
            !string.IsNullOrEmpty(info.Diagnostic),
            "DDS mipmap count beyond the maximum chain was accepted");

        dds[0] = (byte)'X';
        Assert(!BveDdsTextureHeader.TryRead(dds, out info) &&
            !string.IsNullOrEmpty(info.Diagnostic),
            "invalid DDS magic was accepted without a diagnostic");
    }

    private static void SetUInt32(byte[] bytes, int offset, uint value)
    {
        bytes[offset] = (byte)(value & 0xff);
        bytes[offset + 1] = (byte)((value >> 8) & 0xff);
        bytes[offset + 2] = (byte)((value >> 16) & 0xff);
        bytes[offset + 3] = (byte)((value >> 24) & 0xff);
    }


    private static byte[] CreateDdsFixture(string fourCc)
    {
        int blockBytes = fourCc == "DXT1" ? 8 : 16;
        byte[] bytes = new byte[128 + blockBytes];
        bytes[0] = (byte)'D';
        bytes[1] = (byte)'D';
        bytes[2] = (byte)'S';
        bytes[3] = (byte)' ';
        SetUInt32(bytes, 4, 124);
        SetUInt32(bytes, 12, 4);
        SetUInt32(bytes, 16, 4);
        SetUInt32(bytes, 76, 32);
        SetUInt32(bytes, 80, 4);
        for (int i = 0; i < 4; i++)
            bytes[84 + i] = (byte)fourCc[i];
        if (fourCc == "DXT3")
        {
            for (int i = 128; i < 136; i++) bytes[i] = 0xff;
        }
        else if (fourCc == "DXT5")
        {
            bytes[128] = 255;
            bytes[129] = 0;
        }
        int colorOffset = fourCc == "DXT1" ? 128 : 136;
        bytes[colorOffset] = 0x00;
        bytes[colorOffset + 1] = 0xf8;
        bytes[colorOffset + 2] = 0xe0;
        bytes[colorOffset + 3] = 0x07;
        return bytes;
    }

    // 2x2 uncompressed 32-bit ARGB DDS with two padding bytes per row.
    // Top row: opaque red, half-transparent green.
    // Bottom row: opaque blue, opaque white.
    private static byte[] CreateUncompressedDdsFixture(byte alphaScale)
    {
        int pitch = 2 * 4 + 2;
        byte[] bytes = new byte[128 + pitch * 2];
        bytes[0] = (byte)'D';
        bytes[1] = (byte)'D';
        bytes[2] = (byte)'S';
        bytes[3] = (byte)' ';
        SetUInt32(bytes, 4, 124);
        SetUInt32(bytes, 8, 0x100f); // CAPS|HEIGHT|WIDTH|PITCH|PIXELFORMAT
        SetUInt32(bytes, 12, 2); // Height
        SetUInt32(bytes, 16, 2); // Width
        SetUInt32(bytes, 20, (uint)pitch);
        SetUInt32(bytes, 28, 1); // MipMapCount
        SetUInt32(bytes, 76, 32);
        SetUInt32(bytes, 80, 0x41); // DDPF_RGB | DDPF_ALPHAPIXELS
        SetUInt32(bytes, 88, 32); // RGBBitCount
        SetUInt32(bytes, 92, 0x00ff0000); // Red mask
        SetUInt32(bytes, 96, 0x0000ff00); // Green mask
        SetUInt32(bytes, 100, 0x000000ff); // Blue mask
        SetUInt32(bytes, 104, 0xff000000); // Alpha mask
        uint[] pixels =
        {
            0xffff0000, ((uint)(128 * alphaScale) << 24) | 0x0000ff00,
            0xff0000ff, 0xffffffff
        };
        if (alphaScale == 0)
        {
            pixels[0] &= 0x00ffffff;
            pixels[2] &= 0x00ffffff;
            pixels[3] &= 0x00ffffff;
        }
        for (int y = 0; y < 2; y++)
            for (int x = 0; x < 2; x++)
                SetUInt32(bytes, 128 + y * pitch + x * 4, pixels[y * 2 + x]);
        return bytes;
    }

    private static byte[] CreatePngHeaderFixture(byte colourType, bool includeTransparencyChunk)
    {
        byte[] bytes = new byte[includeTransparencyChunk ? 46 : 33];
        byte[] signature = { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a };
        Buffer.BlockCopy(signature, 0, bytes, 0, signature.Length);
        bytes[11] = 13; // IHDR data length
        bytes[12] = (byte)'I';
        bytes[13] = (byte)'H';
        bytes[14] = (byte)'D';
        bytes[15] = (byte)'R';
        bytes[19] = 1; // Width = 1
        bytes[23] = 1; // Height = 1
        bytes[24] = 8; // Bit depth
        bytes[25] = colourType;
        if (includeTransparencyChunk)
        {
            bytes[36] = 1; // tRNS data length
            bytes[37] = (byte)'t';
            bytes[38] = (byte)'R';
            bytes[39] = (byte)'N';
            bytes[40] = (byte)'S';
            bytes[41] = 0;
        }
        return bytes;
    }

    private static void TestXUnityTextureLoader()
    {
        UnityEngine.Texture2D texture;
        UnityEngine.Color[] decodedPixels;
        bool hasTransparency;
        string diagnostic;
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/platform.PNG", new byte[] { 1, 2, 3 },
            out texture, out hasTransparency, out diagnostic),
            "PNG texture was not accepted by the texture loader");
        Assert(texture != null &&
            texture.wrapMode == UnityEngine.TextureWrapMode.Repeat &&
            texture.filterMode == UnityEngine.FilterMode.Trilinear &&
            texture.mipChain && texture.mipmapsGenerated,
            "loaded texture did not receive trilinear mipmapped sampling settings");

        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/platform.jpeg", new byte[] { 4, 5, 6 },
            out texture, out diagnostic),
            "JPEG texture was not accepted by the texture loader");

        // Regression (2026-12-22 real device): decoded RGBA must be
        // uploaded per mip level. LoadRawTextureData on a mip-chained
        // texture requires every mip level's bytes, so base-level-only
        // data threw on device and all DDS/BMP/TGA scenery rendered as
        // white silhouettes while PNG panel art worked.
        byte[] mipTgaPixels = new byte[4 * 4 * 3];
        for (int i = 0; i < 16; i++)
        {
            mipTgaPixels[i * 3] = 0;       // B
            mipTgaPixels[i * 3 + 1] = 128; // G
            mipTgaPixels[i * 3 + 2] = 255; // R
        }
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/mipmapped.tga",
            CreateTgaFixture(2, 4, 4, 24, 0, mipTgaPixels),
            out texture, out hasTransparency, out diagnostic) &&
            texture != null && texture.mipChain && texture.mipmapsGenerated,
            "mipmapped decoded texture failed to load: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels.Length == 16 &&
            decodedPixels[0].r > 0.99f &&
            Math.Abs(decodedPixels[0].g - 128f / 255f) < 0.01f,
            "mipmapped decoded texture pixels were lost");

        byte[] tgaRawPixels = new byte[]
        {
            0, 0, 255,   // bottom-left red (BGR)
            0, 255, 0    // bottom-right green
        };
        byte[] rleTga = CreateTgaFixture(
            10, 2, 1, 24, 0, new byte[] { 1, 0, 0, 255, 0, 255, 0 });
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/platform.TGA", rleTga,
            out texture, out hasTransparency, out diagnostic),
            "24-bit RLE TGA texture failed to decode: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(texture.width == 2 && texture.height == 1 &&
            decodedPixels.Length == 2 &&
            decodedPixels[0].r > 0.99f && decodedPixels[0].g < 0.01f &&
            decodedPixels[1].g > 0.99f && decodedPixels[1].r < 0.01f &&
            !hasTransparency && texture.mipmapsGenerated,
            "RLE TGA BGR pixels, dimensions or opaque metadata were decoded incorrectly");

        byte[] repeatedRleTga = CreateTgaFixture(
            10, 2, 1, 24, 0, new byte[] { 0x81, 0, 0, 255 });
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/repeated-rle.tga", repeatedRleTga,
            out texture, out hasTransparency, out diagnostic),
            "TGA RLE repeat packet failed to decode: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels.Length == 2 &&
            decodedPixels[0].r > 0.99f && decodedPixels[1].r > 0.99f &&
            decodedPixels[0].g < 0.01f && decodedPixels[1].g < 0.01f,
            "TGA RLE repeat packet did not replicate its source pixel");

        byte[] colourMappedTga = CreateTgaFixture(
            1, 1, 1, 8, 0, new byte[] { 0 });
        colourMappedTga[1] = 1;
        Assert(!BveXUnityTextureLoader.TryLoad(
            "Textures/colormap.tga", colourMappedTga,
            out texture, out hasTransparency, out diagnostic) &&
            texture == null && diagnostic.Contains("カラーマップ"),
            "unsupported colour-mapped TGA was not rejected with a clear diagnostic");

        byte[] alphaTga = CreateTgaFixture(
            2, 1, 1, 32, 8, new byte[] { 0, 0, 255, 128 });
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/alpha.tga", alphaTga,
            out texture, out hasTransparency, out diagnostic) &&
            hasTransparency,
            "32-bit TGA alpha channel was not detected: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels.Length == 1 &&
            decodedPixels[0].r > 0.99f &&
            Math.Abs(decodedPixels[0].a - 128f / 255f) < 0.01f,
            "32-bit TGA RGBA pixel was not decoded correctly");

        byte[] alpha16Tga = CreateTgaFixture(
            2, 2, 1, 16, 1,
            new byte[]
            {
                0x00, 0xfc, // opaque red: 5-5-5 + set alpha bit
                0x1f, 0x00  // transparent blue: alpha bit clear
            });
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/alpha-16bit.tga", alpha16Tga,
            out texture, out hasTransparency, out diagnostic) &&
            hasTransparency,
            "16-bit TGA 1-bit alpha channel was not detected: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels.Length == 2 &&
            decodedPixels[0].r > 0.99f && decodedPixels[0].g < 0.01f &&
            decodedPixels[0].a > 0.99f &&
            decodedPixels[1].b > 0.99f && decodedPixels[1].r < 0.01f &&
            decodedPixels[1].a < 0.01f,
            "16-bit TGA 5-5-5-1 channels were not decoded correctly");

        byte[] reserved16Tga = CreateTgaFixture(
            2, 1, 1, 16, 0, new byte[] { 0x00, 0x7c });
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/reserved-16bit.tga", reserved16Tga,
            out texture, out hasTransparency, out diagnostic) &&
            !hasTransparency && texture.GetPixels()[0].a > 0.99f,
            "16-bit TGA reserved high bit was incorrectly treated as alpha");

        byte[] reservedAlphaTga = CreateTgaFixture(
            2, 1, 1, 32, 0, new byte[] { 255, 0, 0, 0 });
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/reserved-alpha.tga", reservedAlphaTga,
            out texture, out hasTransparency, out diagnostic) &&
            !hasTransparency && texture.GetPixels()[0].a > 0.99f,
            "32-bit TGA reserved attribute byte was incorrectly treated as alpha");

        byte[] topRightTga = CreateTgaFixture(
            2, 2, 2, 24, 0x30,
            new byte[]
            {
                255, 255, 255,  // top-right white
                255, 0, 0,      // top-left blue
                0, 255, 0,      // bottom-right green
                0, 0, 255       // bottom-left red
            });
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/origin.tga", topRightTga,
            out texture, out hasTransparency, out diagnostic),
            "top/right-origin TGA texture failed to decode: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels.Length == 4 &&
            decodedPixels[0].r > 0.99f && decodedPixels[0].b < 0.01f &&
            decodedPixels[1].g > 0.99f && decodedPixels[1].r < 0.01f &&
            decodedPixels[2].b > 0.99f && decodedPixels[2].r < 0.01f &&
            decodedPixels[3].r > 0.99f && decodedPixels[3].g > 0.99f &&
            decodedPixels[3].b > 0.99f,
            "TGA top/right origin flags were not normalized to Unity's bottom-left pixel layout");

        byte[] grayscaleTga = CreateTgaFixture(
            3, 1, 1, 8, 0, new byte[] { 128 });
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/gray.tga", grayscaleTga,
            out texture, out hasTransparency, out diagnostic) &&
            !hasTransparency,
            "8-bit grayscale TGA texture failed to decode: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(Math.Abs(decodedPixels[0].r - 128f / 255f) < 0.01f &&
            Math.Abs(decodedPixels[0].g - 128f / 255f) < 0.01f &&
            Math.Abs(decodedPixels[0].b - 128f / 255f) < 0.01f,
            "grayscale TGA values were not expanded into RGB channels");

        byte[] truncatedRleTga = CreateTgaFixture(
            10, 2, 1, 24, 0, new byte[] { 0x01, 0, 0, 255 });
        Assert(!BveXUnityTextureLoader.TryLoad(
            "Textures/truncated.tga", truncatedRleTga,
            out texture, out hasTransparency, out diagnostic) &&
            texture == null && !string.IsNullOrEmpty(diagnostic),
            "truncated TGA RLE data was accepted");

        byte[] alphaPng = CreatePngHeaderFixture(6, false);
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/rgba.png", alphaPng,
            out texture, out hasTransparency, out diagnostic) && hasTransparency,
            "PNG RGBA alpha channel was not detected");
        byte[] indexedTransparentPng = CreatePngHeaderFixture(3, true);
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/indexed-trns.png", indexedTransparentPng,
            out texture, out hasTransparency, out diagnostic) && hasTransparency,
            "PNG indexed-colour tRNS transparency was not detected");
        byte[] opaquePng = CreatePngHeaderFixture(2, false);
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/rgb.png", opaquePng,
            out texture, out hasTransparency, out diagnostic) && !hasTransparency,
            "opaque RGB PNG was incorrectly marked as transparent");

        byte[] bmpFixture = CreateBmpFixture();
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/platform.bmp", bmpFixture, out texture, out diagnostic),
            "24-bit BMP texture failed to decode: " + diagnostic);
        Assert(texture != null && texture.width == 2 && texture.height == 1,
            "BMP texture dimensions were not preserved");
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels.Length == 2 &&
            decodedPixels[0].r > 0.99f && decodedPixels[0].g < 0.01f &&
            decodedPixels[1].g > 0.99f && decodedPixels[1].r < 0.01f,
            "BMP BGR pixels or row orientation were decoded incorrectly");

        byte[] indexed8Bmp = CreateBmp8IndexedFixture(false);
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/indexed8.bmp", indexed8Bmp,
            out texture, out hasTransparency, out diagnostic) &&
            !hasTransparency,
            "8-bit indexed BMP failed to decode: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels.Length == 2 &&
            decodedPixels[0].r > 0.99f && decodedPixels[0].g < 0.01f &&
            decodedPixels[1].g > 0.99f && decodedPixels[1].r < 0.01f &&
            decodedPixels[0].a > 0.99f && decodedPixels[1].a > 0.99f,
            "8-bit indexed BMP palette colors, top-down rows, or reserved alpha were decoded incorrectly");

        byte[] invalidIndexed8Bmp = CreateBmp8IndexedFixture(true);
        Assert(!BveXUnityTextureLoader.TryLoad(
            "Textures/invalid-indexed8.bmp", invalidIndexed8Bmp,
            out texture, out hasTransparency, out diagnostic) &&
            texture == null && !string.IsNullOrEmpty(diagnostic),
            "8-bit indexed BMP with an out-of-range palette index was accepted");

        byte[] indexed1Bmp = CreateBmp1IndexedFixture();
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/indexed1.bmp", indexed1Bmp,
            out texture, out hasTransparency, out diagnostic) &&
            !hasTransparency,
            "1-bit indexed BMP failed to decode: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels.Length == 5 &&
            decodedPixels[0].r > 0.99f && decodedPixels[0].g < 0.01f &&
            decodedPixels[1].g > 0.99f && decodedPixels[1].r < 0.01f &&
            decodedPixels[2].r > 0.99f && decodedPixels[2].g < 0.01f &&
            decodedPixels[3].g > 0.99f && decodedPixels[3].r < 0.01f &&
            decodedPixels[4].g > 0.99f && decodedPixels[4].r < 0.01f,
            "1-bit BMP MSB-first palette indices or padded row stride were decoded incorrectly");

        byte[] indexed4Bmp = CreateBmp4IndexedFixture();
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/indexed4.bmp", indexed4Bmp,
            out texture, out hasTransparency, out diagnostic) &&
            !hasTransparency,
            "4-bit indexed BMP failed to decode: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels.Length == 3 &&
            decodedPixels[0].r > 0.99f && decodedPixels[0].g < 0.01f &&
            decodedPixels[1].g > 0.99f && decodedPixels[1].r < 0.01f &&
            decodedPixels[2].b > 0.99f && decodedPixels[2].r < 0.01f,
            "4-bit BMP high/low palette nibbles or odd-width row padding were decoded incorrectly");

        byte[] rle8Bmp = CreateBmp8RleFixture(false);
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/indexed8-rle.bmp", rle8Bmp,
            out texture, out hasTransparency, out diagnostic) &&
            !hasTransparency,
            "8-bit RLE-compressed BMP failed to decode: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels.Length == 8 &&
            decodedPixels[0].r > 0.99f && decodedPixels[1].r > 0.99f &&
            decodedPixels[2].g > 0.99f && decodedPixels[3].g > 0.99f &&
            decodedPixels[4].g > 0.99f && decodedPixels[5].r > 0.99f &&
            decodedPixels[6].g > 0.99f && decodedPixels[7].r > 0.99f,
            "BMP RLE8 encoded runs, absolute runs, or bottom-up row order were decoded incorrectly");

        byte[] truncatedRle8Bmp = CreateBmp8RleFixture(true);
        Assert(!BveXUnityTextureLoader.TryLoad(
            "Textures/truncated-rle8.bmp", truncatedRle8Bmp,
            out texture, out hasTransparency, out diagnostic) &&
            texture == null && !string.IsNullOrEmpty(diagnostic),
            "BMP RLE8 data without an end-of-bitmap marker was accepted");

        byte[] boundedRle8Bmp = CreateBmp8RleFixture(false);
        SetUInt32(boundedRle8Bmp, 34, (uint)(boundedRle8Bmp.Length - 62 - 2));
        Assert(!BveXUnityTextureLoader.TryLoad(
            "Textures/bounded-rle8.bmp", boundedRle8Bmp,
            out texture, out hasTransparency, out diagnostic) &&
            texture == null && !string.IsNullOrEmpty(diagnostic),
            "BMP RLE8 decoder read an end marker beyond biSizeImage");

        byte[] rle4Bmp = CreateBmp4RleFixture(false);
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/indexed4-rle.bmp", rle4Bmp,
            out texture, out hasTransparency, out diagnostic) &&
            !hasTransparency,
            "4-bit RLE-compressed BMP failed to decode: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels.Length == 8 &&
            decodedPixels[0].r > 0.99f && decodedPixels[1].g > 0.99f &&
            decodedPixels[2].r > 0.99f && decodedPixels[3].g > 0.99f &&
            decodedPixels[4].g > 0.99f && decodedPixels[5].r > 0.99f &&
            decodedPixels[6].g > 0.99f && decodedPixels[7].r > 0.99f,
            "BMP RLE4 alternating runs, absolute mode, or bottom-up rows were decoded incorrectly");

        byte[] truncatedRle4Bmp = CreateBmp4RleFixture(true);
        Assert(!BveXUnityTextureLoader.TryLoad(
            "Textures/truncated-rle4.bmp", truncatedRle4Bmp,
            out texture, out hasTransparency, out diagnostic) &&
            texture == null && !string.IsNullOrEmpty(diagnostic),
            "BMP RLE4 data without an end-of-bitmap marker was accepted");

        byte[] boundedRle4Bmp = CreateBmp4RleFixture(false);
        SetUInt32(boundedRle4Bmp, 34, (uint)(boundedRle4Bmp.Length - 62 - 2));
        Assert(!BveXUnityTextureLoader.TryLoad(
            "Textures/bounded-rle4.bmp", boundedRle4Bmp,
            out texture, out hasTransparency, out diagnostic) &&
            texture == null && !string.IsNullOrEmpty(diagnostic),
            "BMP RLE4 decoder read an end marker beyond biSizeImage");


        byte[] rgb555Bmp = CreateBmp16Rgb555Fixture();
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/rgb555.bmp", rgb555Bmp,
            out texture, out hasTransparency, out diagnostic) &&
            !hasTransparency,
            "16-bit BI_RGB RGB555 BMP failed to decode: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels.Length == 1 &&
            decodedPixels[0].r > 0.99f &&
            decodedPixels[0].g > 0.99f &&
            decodedPixels[0].b < 0.01f &&
            decodedPixels[0].a > 0.99f,
            "16-bit RGB555 channels or reserved high bit were decoded incorrectly");

        // V3 headers may embed an alpha mask, while the legacy 40-byte
        // BITMAPINFOHEADER form carries the four masks after the DIB header.
        byte[] embeddedAlphaBmp = CreateBmpAlphaBitfieldsFixture(true, 128);
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/embedded-alpha.bmp", embeddedAlphaBmp,
            out texture, out hasTransparency, out diagnostic) &&
            hasTransparency,
            "32-bit BMP with embedded alpha bitfield was not detected: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels.Length == 1 &&
            decodedPixels[0].g > 0.99f &&
            Math.Abs(decodedPixels[0].a - 128f / 255f) < 0.01f,
            "32-bit BMP embedded RGBA masks were not decoded correctly");

        byte[] externalAlphaBmp = CreateBmpAlphaBitfieldsFixture(false, 255);
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/external-alpha.bmp", externalAlphaBmp,
            out texture, out hasTransparency, out diagnostic) &&
            !hasTransparency,
            "opaque 32-bit BMP BI_ALPHABITFIELDS was incorrectly marked transparent: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels.Length == 1 &&
            decodedPixels[0].g > 0.99f && decodedPixels[0].a > 0.99f,
            "32-bit BMP external RGBA masks were not decoded correctly");

        byte[] invalid16BitMasks = CreateBmp16BitfieldFixture(true);
        Assert(!BveXUnityTextureLoader.TryLoad(
            "Textures/invalid-16bit-mask.bmp", invalid16BitMasks,
            out texture, out hasTransparency, out diagnostic) &&
            texture == null && !string.IsNullOrEmpty(diagnostic),
            "16-bit BMP mask extending beyond the packed pixel width was accepted");

        byte[] truncatedAlphaMasks = CreateBmpAlphaBitfieldsFixture(false, 128);
        Array.Resize(ref truncatedAlphaMasks, 69);
        Assert(!BveXUnityTextureLoader.TryLoad(
            "Textures/truncated-alpha-masks.bmp", truncatedAlphaMasks,
            out texture, out hasTransparency, out diagnostic) &&
            texture == null && !string.IsNullOrEmpty(diagnostic),
            "truncated external BMP alpha mask was accepted");

        string[] supportedDdsFormats = { "DXT1", "DXT3", "DXT5" };
        for (int i = 0; i < supportedDdsFormats.Length; i++)
        {
            byte[] dds = CreateDdsFixture(supportedDdsFormats[i]);
            Assert(BveXUnityTextureLoader.TryLoad(
                "Textures/texture-" + supportedDdsFormats[i] + ".dds",
                dds, out texture, out diagnostic),
                supportedDdsFormats[i] + " DDS texture failed to decode: " + diagnostic);
            Assert(texture != null && texture.width == 4 && texture.height == 4 &&
                texture.wrapMode == UnityEngine.TextureWrapMode.Repeat &&
                texture.filterMode == UnityEngine.FilterMode.Trilinear &&
                texture.mipChain && texture.mipmapsGenerated,
                supportedDdsFormats[i] + " DDS texture did not generate trilinear mipmaps");
            decodedPixels = texture.GetPixels();
            Assert(decodedPixels.Length == 16 &&
                decodedPixels[0].r > 0.99f &&
                decodedPixels[0].g < 0.01f &&
                decodedPixels[0].b < 0.01f &&
                decodedPixels[0].a > 0.99f,
                supportedDdsFormats[i] + " DDS block color or alpha was decoded incorrectly");
        }

        // Orientation: DDS rows are stored top-first. A DXT1 block whose
        // top half is red (index 0) and bottom half green (index 1) must
        // decode to Unity bottom-first pixels with green at index 0 and
        // red in the top row; left/right halves must not mirror either.
        byte[] dxtOrientation = CreateDdsFixture("DXT1");
        dxtOrientation[132] = 0x00; // file row 0 (top): all red
        dxtOrientation[133] = 0x00; // file row 1: all red
        dxtOrientation[134] = 0x55; // file row 2: all green
        dxtOrientation[135] = 0x55; // file row 3 (bottom): all green
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/orientation.dds", dxtOrientation,
            out texture, out diagnostic),
            "DXT1 orientation fixture failed: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels[0].g > 0.99f && decodedPixels[0].r < 0.01f &&
            decodedPixels[12].r > 0.99f && decodedPixels[12].g < 0.01f,
            "DXT1 rows were not flipped from top-first storage to Unity bottom-first");
        byte[] dxtMirror = CreateDdsFixture("DXT1");
        for (int i = 132; i < 136; i++) dxtMirror[i] = 0x50; // left red, right green
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/mirror.dds", dxtMirror,
            out texture, out diagnostic),
            "DXT1 mirror fixture failed: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels[0].r > 0.99f && decodedPixels[3].g > 0.99f &&
            decodedPixels[12].r > 0.99f && decodedPixels[15].g > 0.99f,
            "DXT1 columns were mirrored during decode");

        // DXT1 uses its transparent fourth color when color0 <= color1.
        byte[] transparentDxt1 = CreateDdsFixture("DXT1");
        transparentDxt1[128] = 0xe0;
        transparentDxt1[129] = 0x07;
        transparentDxt1[130] = 0x00;
        transparentDxt1[131] = 0xf8;
        for (int i = 132; i < 136; i++) transparentDxt1[i] = 0xff;
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/transparent-dxt1.dds", transparentDxt1,
            out texture, out hasTransparency, out diagnostic),
            "transparent DXT1 fixture failed: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels[12].a < 0.001f && hasTransparency,
            "DXT1 transparent palette entry or texture alpha metadata was not preserved");

        // DXT3 stores two explicit 4-bit alpha values per byte.
        byte[] explicitAlphaDxt3 = CreateDdsFixture("DXT3");
        explicitAlphaDxt3[128] = 0x80;
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/explicit-alpha-dxt3.dds", explicitAlphaDxt3,
            out texture, out hasTransparency, out diagnostic),
            "DXT3 alpha fixture failed: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels[12].a < 0.001f && hasTransparency &&
            Math.Abs(decodedPixels[13].a - (8f * 17f / 255f)) < 0.001f,
            "DXT3 explicit alpha nibbles or transparency metadata were decoded incorrectly");

        // DXT5 index 2 selects the interpolated 6-step alpha value.
        byte[] interpolatedAlphaDxt5 = CreateDdsFixture("DXT5");
        interpolatedAlphaDxt5[130] = 0x02;
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/interpolated-alpha-dxt5.dds", interpolatedAlphaDxt5,
            out texture, out hasTransparency, out diagnostic),
            "DXT5 alpha fixture failed: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(hasTransparency &&
            Math.Abs(decodedPixels[12].a - (218f / 255f)) < 0.001f,
            "DXT5 interpolated alpha value or transparency metadata was decoded incorrectly");

        // When alpha0 <= alpha1, DXT5's final two entries are 0 and 255.
        byte[] dxt5SixAlpha = CreateDdsFixture("DXT5");
        dxt5SixAlpha[128] = 0;
        dxt5SixAlpha[129] = 255;
        dxt5SixAlpha[130] = 6;
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/six-alpha-dxt5.dds", dxt5SixAlpha,
            out texture, out diagnostic), "DXT5 six-alpha fixture failed: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(decodedPixels[12].a < 0.001f,
            "DXT5 six-alpha mode's index 6 was not decoded as transparent");

        // BVE packs ship PNG/JPEG data under ".dds" names (244 files in
        // the Hankyu pack); the signature, not the extension, decides.
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/station-sign.dds", CreatePngHeaderFixture(6, false),
            out texture, out hasTransparency, out diagnostic) &&
            hasTransparency,
            "PNG data stored under a .dds name was not loaded by signature: " +
            diagnostic);
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/photo.dds",
            new byte[] { 0xff, 0xd8, 0xff, 0xe0, 0, 16 },
            out texture, out hasTransparency, out diagnostic) &&
            !hasTransparency,
            "JPEG data stored under a .dds name was not loaded by signature: " +
            diagnostic);
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/legacy.png", CreateDdsFixture("DXT1"),
            out texture, out diagnostic) &&
            texture != null && texture.width == 4 && texture.height == 4,
            "DDS data stored under a .png name was not loaded by signature: " +
            diagnostic);

        // Uncompressed 32-bit ARGB DDS from older texture tools.
        byte[] uncompressedDds = CreateUncompressedDdsFixture(1);
        BveDdsTextureInfo uncompressedInfo;
        Assert(BveDdsTextureHeader.TryRead(uncompressedDds,
                out uncompressedInfo) &&
            uncompressedInfo.IsUncompressedRgb &&
            uncompressedInfo.RgbBitCount == 32 &&
            uncompressedInfo.Pitch == 10 &&
            uncompressedInfo.AlphaMask == 0xff000000,
            "uncompressed RGB DDS header metadata was read incorrectly");
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/fence.dds", uncompressedDds,
            out texture, out hasTransparency, out diagnostic) &&
            hasTransparency,
            "uncompressed ARGB DDS failed to decode: " + diagnostic);
        decodedPixels = texture.GetPixels();
        Assert(texture.width == 2 && texture.height == 2 &&
            decodedPixels.Length == 4 &&
            decodedPixels[0].b > 0.99f && decodedPixels[0].a > 0.99f &&
            decodedPixels[1].r > 0.99f && decodedPixels[1].g > 0.99f &&
            decodedPixels[2].r > 0.99f && decodedPixels[2].g < 0.01f &&
            decodedPixels[3].g > 0.99f &&
            Math.Abs(decodedPixels[3].a - 128f / 255f) < 0.01f,
            "uncompressed DDS masks, row pitch or top-down flip were decoded incorrectly");

        // A declared alpha channel left entirely at zero is a reserved
        // byte, not a fully transparent surface.
        Assert(BveXUnityTextureLoader.TryLoad(
            "Textures/reserved-alpha.dds", CreateUncompressedDdsFixture(0),
            out texture, out hasTransparency, out diagnostic) &&
            !hasTransparency && texture.GetPixels()[0].a > 0.99f,
            "all-zero uncompressed DDS alpha was treated as transparency: " +
            diagnostic);

        byte[] truncatedUncompressed = CreateUncompressedDdsFixture(1);
        Array.Resize(ref truncatedUncompressed,
            truncatedUncompressed.Length - 1);
        Assert(!BveXUnityTextureLoader.TryLoad(
            "Textures/truncated-rgb.dds", truncatedUncompressed,
            out texture, out hasTransparency, out diagnostic) &&
            texture == null && !string.IsNullOrEmpty(diagnostic),
            "truncated uncompressed DDS was accepted");

        Assert(BveXUnityTextureLoader.MayContainTransparency("Textures/alpha.png") &&
            BveXUnityTextureLoader.MayContainTransparency("Textures/legacy.dds") &&
            BveXUnityTextureLoader.MayContainTransparency("Textures/alpha.tga") &&
            !BveXUnityTextureLoader.MayContainTransparency("Textures/photo.jpg") &&
            !BveXUnityTextureLoader.MayContainTransparency("Textures/opaque.bmp"),
            "path-only texture alpha hint did not avoid classifying ordinary BMP files as transparent");

        // A BMP is transparent only when its bitfield header actually declares
        // a valid alpha channel. The extension by itself must not enable blending.
        byte[] alphaMaskedBmp = new byte[70];
        alphaMaskedBmp[0] = (byte)'B';
        alphaMaskedBmp[1] = (byte)'M';
        alphaMaskedBmp[10] = 70; // Pixel data follows the 56-byte DIB header.
        alphaMaskedBmp[14] = 56; // BITMAPV3INFOHEADER.
        alphaMaskedBmp[18] = 1;  // Width.
        alphaMaskedBmp[22] = 1;  // Height.
        alphaMaskedBmp[26] = 1;  // Planes.
        alphaMaskedBmp[28] = 32; // 32-bit pixels.
        alphaMaskedBmp[30] = 3;  // BI_BITFIELDS.
        // Embedded RGBA masks at file offsets 54, 58, 62 and 66.
        alphaMaskedBmp[56] = 0xff; // Red: 0x00ff0000.
        alphaMaskedBmp[59] = 0xff; // Green: 0x0000ff00.
        alphaMaskedBmp[62] = 0xff; // Blue: 0x000000ff.
        alphaMaskedBmp[69] = 0xff; // Alpha: 0xff000000.
        byte[] opaqueBitfieldBmp = (byte[])alphaMaskedBmp.Clone();
        Array.Clear(opaqueBitfieldBmp, 66, 4);
        Assert(BveXUnityTextureLoader.MayContainTransparency(
                "Textures/alpha-mask.bmp", alphaMaskedBmp) &&
            !BveXUnityTextureLoader.MayContainTransparency(
                "Textures/no-alpha-mask.bmp", opaqueBitfieldBmp),
            "BMP alpha fallback did not inspect the explicit bitfield alpha mask");

        Assert(!BveXUnityTextureLoader.TryLoad(
            "Textures/platform.dds", new byte[] { 1, 2, 3 },
            out texture, out diagnostic) &&
            texture == null && !string.IsNullOrEmpty(diagnostic),
            "invalid DDS texture was silently accepted");

        Assert(!BveXUnityTextureLoader.TryLoad(
            "Textures/empty.png", new byte[0],
            out texture, out diagnostic) &&
            texture == null && !string.IsNullOrEmpty(diagnostic),
            "empty image data was silently accepted");
    }

    private static void TestVertexColorShaderSelection()
    {
        UnityEngine.Rendering.RenderPipelineAsset previous =
            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        try
        {
            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline = null;
            string diagnostic;
            UnityEngine.Shader shader =
                BveRuntimeMaterialUtility.FindCompatibleShader(out diagnostic);
            Assert(shader != null && shader.name == "BVE/VertexColorStandard",
                "Built-in renderer did not prefer the vertex-colour-aware scenery shader");

            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline =
                new UnityEngine.Rendering.RenderPipelineAsset();
            shader = BveRuntimeMaterialUtility.FindCompatibleShader(out diagnostic);
            Assert(shader != null &&
                shader.name == "Universal Render Pipeline/Lit",
                "SRP renderer did not retain its URP-compatible shader selection");
        }
        finally
        {
            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline = previous;
        }
    }

    private static void TestAssetFormatRegistry()
    {
        BveAssetFormatInfo info;
        Assert(BveAssetFormatRegistry.TryGet(
            "Nagoya_Common/Structures/Platform.X", out info),
            "uppercase .X model extension was not recognized");
        Assert(info.Kind == BveAssetKind.Model &&
            info.SupportLevel == BveAssetSupportLevel.RuntimePartial &&
            info.Limitation.Contains("MSZIP") &&
            info.Limitation.Contains("AnimationSet") &&
            info.Limitation.Contains("AnimTicksPerSecond") &&
            info.Limitation.Contains("SkinWeights") &&
            info.Limitation.Contains("SkinnedMeshRenderer") &&
            info.Limitation.Contains("4影響") &&
            info.Limitation.Contains("CompressedAnimationSet"),
            "text .x partial runtime support or limitations were not reported accurately");

        Assert(BveAssetFormatRegistry.TryGet("Textures/Platform.TGA", out info) &&
            info.Kind == BveAssetKind.Texture &&
            info.SupportLevel == BveAssetSupportLevel.RuntimePartial &&
            info.Limitation.Contains("RLE"),
            "TGA texture runtime support was not reported accurately");

        Assert(BveAssetFormatRegistry.TryGet("Textures/Platform.DDS", out info),
            "DDS texture extension was not recognized");
        Assert(info.Kind == BveAssetKind.Texture &&
            info.SupportLevel == BveAssetSupportLevel.RuntimePartial &&
            info.Limitation.Contains("DXT1/DXT3/DXT5") &&
            info.Limitation.Contains("下位ミップ"),
            "DDS partial runtime support or limitations are incorrect");

        Assert(BveAssetFormatRegistry.TryGet("Sounds/Horn.WAV", out info),
            "WAV audio extension was not recognized");
        Assert(info.Kind == BveAssetKind.Audio &&
            info.SupportLevel == BveAssetSupportLevel.RuntimePartial,
            "audio partial runtime support was not reported");

        Assert(BveAssetFormatRegistry.TryGet("route.map", out info) &&
            info.Kind == BveAssetKind.RouteData,
            "route data extension was not recognized");

        info = BveAssetFormatRegistry.GetOrUnknown("unknown.custom");
        Assert(info.Kind == BveAssetKind.Unknown &&
            info.SupportLevel == BveAssetSupportLevel.Unsupported,
            "unknown extension was not reported as unsupported");

        List<BveAssetFormatInfo> classified =
            BveAssetFormatRegistry.ClassifyPaths(new[]
            {
                "a.x", "b.dds", "c.wav", "d.unknown"
            });
        Assert(classified.Count == 4 &&
            classified[0].Kind == BveAssetKind.Model &&
            classified[3].Kind == BveAssetKind.Unknown,
            "asset path batch classification lost entries or order");
    }


    private static void TestTextXModelParser()
    {
        string fixture =
            "xof 0303txt 0032\n" +
            "Mesh Platform {\n" +
            "4; 0;0;0;, 1;0;0;, 1;1;0;, 0;1;0;;\n" +
            "1; 4; 0,1,2,3;;\n" +
            " MeshNormals { 4; 0;0;1;, 0;0;1;, 0;0;1;, 0;0;1;; " +
            "1; 4; 0,1,2,3;; }\n" +
            " MeshTextureCoords { 4; 0;0;, 1;0;, 1;1;, 0;1;; }\n" +
            " MeshMaterialList { 1; 1; 0;; " +
            "Material PlatformMat { 1;1;1;1;; 16; 0;0;0;; 0;0;0;; " +
            "TextureFilename { \"platform.dds\"; } } }\n" +
            "}\n";

        BveXModel model = BveXModelParser.Parse(fixture);
        Assert(model.IsValid && model.Meshes.Count == 1,
            "valid text .x mesh fixture was rejected");
        BveXMesh mesh = model.Meshes[0];
        Assert(mesh.Name == "Platform" && mesh.Vertices.Count == 4,
            "mesh name or vertex data was not parsed");
        Assert(mesh.Faces.Count == 1 && mesh.Triangles.Count == 2,
            "quad face was not triangulated into two triangles");
        Assert(mesh.Normals.Count == 4 && mesh.FaceNormals.Count == 1,
            "mesh normals were not parsed");
        Assert(mesh.TextureCoordinates.Count == 4 &&
            Math.Abs(mesh.TextureCoordinates[2].U - 1f) < 1e-6,
            "mesh texture coordinates were not parsed");
        Assert(mesh.Materials.Count == 1 &&
            mesh.Materials[0].TextureFilename == "platform.dds" &&
            mesh.FaceMaterialIndices[0] == 0,
            "material or texture filename was not parsed");

        string hashCommentFixture =
            "xof 0302txt 0032\n" +
            "# exporter comment before geometry\n" +
            "Mesh HashComment { 3; 0;0;0;, 1;0;0;, 0;1;0;; 1; 3; 0,1,2;; }";
        BveXModel hashCommentModel = BveXModelParser.Parse(hashCommentFixture);
        Assert(hashCommentModel.IsValid &&
            hashCommentModel.Meshes[0].Name == "HashComment",
            "DirectX hash-prefixed text comments were not skipped");

        string alternateTextureNameFixture =
            "xof 0303txt 0032\n" +
            "Mesh AlternateTextureName { 3; 0;0;0;, 1;0;0;, 0;1;0;; " +
            "1; 3; 0,1,2;; MeshMaterialList { 1; 1; 0;; " +
            "Material { 1;1;1;1;; 8; 0;0;0;; 0;0;0;; " +
            "TextureFileName { \"alternate.png\"; } } } }";
        BveXModel alternateTextureNameModel =
            BveXModelParser.Parse(alternateTextureNameFixture);
        Assert(alternateTextureNameModel.IsValid &&
            alternateTextureNameModel.Meshes[0].Materials[0].TextureFilename ==
                "alternate.png",
            "alternate TextureFileName spelling was not parsed");

        string sharedMaterialFixture =
            "xof 0303txt 0032\n" +
            "Material SharedRed { 1;0;0;1;; 8; 0;0;0;; 0;0;0;; " +
            "TextureFilename { \"shared-red.png\"; } } " +
            "Frame SharedMaterials { " +
            "Material SharedBlue { 0;0;1;1;; 12; 0;0;0;; 0;0;0;; " +
            "TextureFilename { \"shared-blue.dds\"; } } " +
            "Mesh SharedMaterialMeshA { " +
            "3; 0;0;0;, 1;0;0;, 0;1;0;; 1; 3; 0,1,2;; " +
            "MeshMaterialList { 2; 1; 0;; { SharedRed } { SharedBlue } } } " +
            "Mesh SharedMaterialMeshB { " +
            "3; 0;0;1;, 1;0;1;, 0;1;1;; 1; 3; 0,1,2;; " +
            "MeshMaterialList { 1; 1; 0;; { SharedRed } } } }";
        BveXModel sharedMaterialModel =
            BveXModelParser.Parse(sharedMaterialFixture);
        Assert(sharedMaterialModel.IsValid &&
            sharedMaterialModel.Meshes.Count == 2 &&
            sharedMaterialModel.Meshes[0].Materials.Count == 2 &&
            sharedMaterialModel.Meshes[0].Materials[0].Name == "SharedRed" &&
            sharedMaterialModel.Meshes[0].Materials[0].TextureFilename == "shared-red.png" &&
            Math.Abs(sharedMaterialModel.Meshes[0].Materials[0].Red - 1f) < 1e-6 &&
            sharedMaterialModel.Meshes[0].Materials[1].Name == "SharedBlue" &&
            sharedMaterialModel.Meshes[0].Materials[1].TextureFilename == "shared-blue.dds" &&
            sharedMaterialModel.Meshes[1].Materials.Count == 1 &&
            sharedMaterialModel.Meshes[1].Materials[0].TextureFilename == "shared-red.png" &&
            !object.ReferenceEquals(
                sharedMaterialModel.Meshes[0].Materials[0],
                sharedMaterialModel.Meshes[1].Materials[0]),
            "named DirectX Material declarations were not resolved and cloned into MeshMaterialList entries");
        BveXUnityMeshResult sharedMaterialMesh =
            BveXUnityMeshBuilder.Build(sharedMaterialModel.Meshes[0], "Shared Material Mesh");
        Assert(sharedMaterialMesh.IsValid &&
            sharedMaterialMesh.Mesh.subMeshCount == 2 &&
            sharedMaterialMesh.Mesh.SubmeshTriangles[0].Count == 3 &&
            sharedMaterialMesh.Mesh.SubmeshTriangles[1].Count == 0,
            "shared Material references did not preserve source face-to-material submesh mapping");

        // Nested DirectX Frames must compose their local matrices into mesh
        // coordinates. The parent translates X by 10m and the child translates
        // Z by 5m, so the mesh must no longer be collapsed at the model origin.
        string framedFixture =
            "xof 0303txt 0032\n" +
            "Frame Parent { " +
            "FrameTransformMatrix { 1;0;0;0; 0;1;0;0; 0;0;1;0; 10;0;0;1;; } " +
            "Frame Child { " +
            "FrameTransformMatrix { 1;0;0;0; 0;1;0;0; 0;0;1;0; 0;0;5;1;; } " +
            "Mesh FramedTriangle { 3; 0;0;0;, 1;0;0;, 0;1;0;; " +
            "1; 3; 0,1,2;; " +
            "MeshNormals { 3; 0;0;1;, 0;0;1;, 0;0;1;; " +
            "1; 3; 0,1,2;; } } } }";
        BveXModel framedModel = BveXModelParser.Parse(framedFixture);
        Assert(framedModel.IsValid && framedModel.Meshes.Count == 1 &&
            Math.Abs(framedModel.Meshes[0].Vertices[0].X - 10f) < 1e-6 &&
            Math.Abs(framedModel.Meshes[0].Vertices[0].Z - 5f) < 1e-6 &&
            Math.Abs(framedModel.Meshes[0].Vertices[1].X - 11f) < 1e-6 &&
            Math.Abs(framedModel.Meshes[0].Vertices[2].Y - 1f) < 1e-6,
            "nested DirectX FrameTransformMatrix values were not composed for mesh vertices: " +
            string.Join(" | ", framedModel.Diagnostics.ToArray()));

        string rotatedParentFixture =
            "xof 0303txt 0032\n" +
            "Frame RotatedParent { " +
            "FrameTransformMatrix { 0;0;-1;0; 0;1;0;0; 1;0;0;0; 0;0;0;1;; } " +
            "Frame TranslatedChild { " +
            "FrameTransformMatrix { 1;0;0;0; 0;1;0;0; 0;0;1;0; 0;0;5;1;; } " +
            "Mesh RotatedChildMesh { 3; 0;0;0;, 1;0;0;, 0;1;0;; " +
            "1; 3; 0,1,2;; } } }";
        BveXModel rotatedParentModel = BveXModelParser.Parse(rotatedParentFixture);
        Assert(rotatedParentModel.IsValid &&
            Math.Abs(rotatedParentModel.Meshes[0].Vertices[0].X - 5f) < 1e-6 &&
            Math.Abs(rotatedParentModel.Meshes[0].Vertices[0].Z) < 1e-6 &&
            Math.Abs(rotatedParentModel.Meshes[0].Vertices[1].X - 5f) < 1e-6 &&
            Math.Abs(rotatedParentModel.Meshes[0].Vertices[1].Z + 1f) < 1e-6 &&
            rotatedParentModel.Frames.Count == 2 &&
            rotatedParentModel.Frames[0].Name == "RotatedParent" &&
            rotatedParentModel.Frames[1].Name == "TranslatedChild" &&
            rotatedParentModel.Frames[1].ParentName == "RotatedParent" &&
            rotatedParentModel.Meshes[0].FramePath ==
                "RotatedParent/TranslatedChild" &&
            Math.Abs(rotatedParentModel.Frames[1].WorldTransform[12] - 5f) < 1e-6,
            "nested Frame transforms were not retained as a named hierarchy alongside transformed vertices");

        // Non-uniform scale must transform normals by the inverse transpose,
        // not by the point transform, or lit surfaces become visibly skewed.
        string scaledFrameFixture =
            "xof 0303txt 0032\n" +
            "Frame Scaled { " +
            "FrameTransformMatrix { 2;0;0;0; 0;3;0;0; 0;0;4;0; 0;0;0;1;; } " +
            "Mesh ScaledTriangle { 3; 1;0;0;, 0;1;0;, 0;0;1;; " +
            "1; 3; 0,1,2;; " +
            "MeshNormals { 3; 1;1;0;, 1;1;0;, 1;1;0;; " +
            "1; 3; 0,1,2;; } } }";
        BveXModel scaledFrameModel = BveXModelParser.Parse(scaledFrameFixture);
        Assert(scaledFrameModel.IsValid &&
            Math.Abs(scaledFrameModel.Meshes[0].Vertices[0].X - 2f) < 1e-6 &&
            Math.Abs(scaledFrameModel.Meshes[0].Normals[0].X -
                (1.5 / Math.Sqrt(3.25))) < 1e-5 &&
            Math.Abs(scaledFrameModel.Meshes[0].Normals[0].Y -
                (1.0 / Math.Sqrt(3.25))) < 1e-5,
            "non-uniform FrameTransformMatrix did not apply inverse-transpose normal transformation");

        string mirroredFrameFixture =
            "xof 0303txt 0032\n" +
            "Frame Mirrored { " +
            "FrameTransformMatrix { -1;0;0;0; 0;1;0;0; 0;0;1;0; 0;0;0;1;; } " +
            "Mesh MirroredTriangle { 3; 0;0;0;, 1;0;0;, 0;1;0;; " +
            "1; 3; 0,1,2;; " +
            "MeshNormals { 3; 0;0;1;, 0;0;1;, 0;0;1;; " +
            "1; 3; 0,1,2;; } } }";
        BveXModel mirroredFrameModel = BveXModelParser.Parse(mirroredFrameFixture);
        Assert(mirroredFrameModel.IsValid &&
            mirroredFrameModel.Meshes[0].Faces[0][0] == 0 &&
            mirroredFrameModel.Meshes[0].Faces[0][1] == 2 &&
            mirroredFrameModel.Meshes[0].Faces[0][2] == 1 &&
            mirroredFrameModel.Meshes[0].FaceNormals[0][1] == 2 &&
            mirroredFrameModel.Meshes[0].FaceNormals[0][2] == 1 &&
            mirroredFrameModel.Meshes[0].Triangles.Count == 1 &&
            mirroredFrameModel.Meshes[0].Triangles[0][1] == 2 &&
            mirroredFrameModel.Meshes[0].Triangles[0][2] == 1,
            "negative determinant FrameTransformMatrix did not reverse mesh and normal winding");

        string animationFixture =
            "xof 0303txt 0032\n" +
            "Frame RootBone { FrameTransformMatrix { " +
            "1;0;0;0; 0;1;0;0; 0;0;1;0; 0;0;0;1;; } " +
            "Mesh Dummy { 3; 0;0;0;, 1;0;0;, 0;1;0;; 1; 3; 0,1,2;; } } " +
            "AnimationSet Walk { Animation { { RootBone } " +
            "AnimationKey { 0; 2; " +
            "0; 4; 1,0,0,0;; 10; 4; 0.7071068,0,0.7071068,0;;; } } }";
        BveXModel animationModel = BveXModelParser.Parse(animationFixture);
        Assert(animationModel.IsValid && animationModel.Frames.Count == 1 &&
            animationModel.AnimationSets.Count == 1 &&
            animationModel.AnimationSets[0].Name == "Walk" &&
            animationModel.AnimationSets[0].Tracks.Count == 1 &&
            animationModel.AnimationSets[0].Tracks[0].FrameName == "RootBone" &&
            animationModel.AnimationSets[0].Tracks[0].BoundFramePath == "RootBone" &&
            animationModel.AnimationSets[0].Tracks[0].KeyType == 0 &&
            animationModel.AnimationSets[0].Tracks[0].Keys.Count == 2 &&
            animationModel.AnimationSets[0].Tracks[0].Keys[1].Time == 10 &&
            Math.Abs(animationModel.AnimationSets[0].Tracks[0].Keys[1].Values[0] -
                0.7071068f) < 1e-6,
            "DirectX AnimationSet frame binding or quaternion keys were not retained");

        // An explicit hierarchical reference disambiguates repeated local
        // Frame names in nested DirectX models.
        string hierarchicalAnimationFixture =
            "xof 0303txt 0032\n" +
            "Frame Parent { Frame Child { " +
            "Mesh Triangle { 3; 0;0;0;, 1;0;0;, 0;1;0;; 1; 3; 0,1,2;; } } } " +
            "AnimationSet Nested { Animation { { Parent/Child } " +
            "AnimationKey { 2; 1; 0; 3; 1,2,3;;; } } }";
        BveXModel hierarchicalAnimationModel =
            BveXModelParser.Parse(hierarchicalAnimationFixture);
        string hierarchicalFrameSummary = string.Empty;
        for (int frameIndex = 0;
            frameIndex < hierarchicalAnimationModel.Frames.Count; frameIndex++)
        {
            BveXFrame frame = hierarchicalAnimationModel.Frames[frameIndex];
            if (frameIndex > 0) hierarchicalFrameSummary += ", ";
            hierarchicalFrameSummary += (frame.ParentName ?? string.Empty) +
                "/" + (frame.Name ?? string.Empty);
        }
        Assert(hierarchicalAnimationModel.IsValid &&
            hierarchicalAnimationModel.Frames.Count == 2 &&
            hierarchicalAnimationModel.AnimationSets.Count == 1 &&
            hierarchicalAnimationModel.AnimationSets[0].Tracks[0].BoundFramePath ==
                "Parent/Child",
            "explicit hierarchical Animation Frame path was not resolved: " +
            string.Join(" | ", hierarchicalAnimationModel.Diagnostics.ToArray()) +
            " ; frameCount=" + hierarchicalAnimationModel.Frames.Count +
            " ; frames=[" + hierarchicalFrameSummary + "]" +
            " ; track=" + (hierarchicalAnimationModel.AnimationSets.Count > 0 &&
                hierarchicalAnimationModel.AnimationSets[0].Tracks.Count > 0
                ? hierarchicalAnimationModel.AnimationSets[0].Tracks[0].FrameName +
                    " => " + hierarchicalAnimationModel.AnimationSets[0].Tracks[0].BoundFramePath
                : "<missing>"));

        List<BveXAnimationFramePose> sampledPoses;
        string poseDiagnostic;
        Assert(BveXAnimationPoseSampler.TrySample(animationModel.AnimationSets[0], 5.0,
            out sampledPoses, out poseDiagnostic) && sampledPoses.Count == 1 &&
            sampledPoses[0].FramePath == "RootBone" &&
            sampledPoses[0].Rotation != null && sampledPoses[0].Scale == null &&
            sampledPoses[0].Matrix == null,
            "DirectX AnimationSet did not evaluate to one bound Frame pose: " + poseDiagnostic);

        var combinedAnimation = new BveXAnimationSet { Name = "Combined" };
        combinedAnimation.Tracks.Add(animationModel.AnimationSets[0].Tracks[0]);
        combinedAnimation.Tracks.Add(new BveXAnimationTrack
        {
            FrameName = "RootBone", BoundFramePath = "RootBone", KeyType = 2,
            Keys = new List<BveXAnimationKey>
            {
                new BveXAnimationKey { Time = 0, Values = new[] { 0f, 1f, 2f } }
            }
        });
        Assert(BveXAnimationPoseSampler.TrySample(combinedAnimation, 0.0,
            out sampledPoses, out poseDiagnostic) && sampledPoses.Count == 1 &&
            sampledPoses[0].Rotation != null && sampledPoses[0].Position != null,
            "DirectX animation channels for the same Frame were not grouped");

        float[] directXPoseMatrix;
        float[] unityPoseMatrix;
        var transformPose = new BveXAnimationFramePose
        {
            FramePath = "RootBone",
            Rotation = new[] { 0f, 0f, 0.70710678f, 0.70710678f },
            Scale = new[] { 2f, 3f, 4f },
            Position = new[] { 4f, 5f, 6f }
        };
        Assert(BveXAnimationTransformBuilder.TryBuildDirectXMatrix(
            transformPose, out directXPoseMatrix) &&
            Math.Abs(directXPoseMatrix[0]) < 1e-5 &&
            Math.Abs(directXPoseMatrix[1] - 2f) < 1e-5 &&
            Math.Abs(directXPoseMatrix[4] + 3f) < 1e-5 &&
            Math.Abs(directXPoseMatrix[5]) < 1e-5 &&
            directXPoseMatrix[12] == 4f &&
            directXPoseMatrix[13] == 5f &&
            directXPoseMatrix[14] == 6f,
            "DirectX row-vector S*R*T matrix composition was incorrect");
        Assert(BveXAnimationTransformBuilder.TryConvertToUnityMatrix(
            directXPoseMatrix, out unityPoseMatrix) &&
            Math.Abs(unityPoseMatrix[1] + 3f) < 1e-5 &&
            Math.Abs(unityPoseMatrix[4] - 2f) < 1e-5 &&
            unityPoseMatrix[3] == 4f &&
            unityPoseMatrix[7] == 5f &&
            unityPoseMatrix[11] == 6f,
            "DirectX animation matrix was not transposed for Unity column-vector convention");
        transformPose.Rotation = new[] { 0f, 0f, 0f, 0f };
        Assert(!BveXAnimationTransformBuilder.TryBuildDirectXMatrix(
            transformPose, out directXPoseMatrix) && directXPoseMatrix == null,
            "zero-length quaternion was accepted by animation transform builder");

        combinedAnimation.Tracks.Add(new BveXAnimationTrack
        {
            FrameName = "RootBone", BoundFramePath = "RootBone", KeyType = 2,
            Keys = new List<BveXAnimationKey>
            {
                new BveXAnimationKey { Time = 0, Values = new[] { 5f, 5f, 5f } }
            }
        });
        Assert(!BveXAnimationPoseSampler.TrySample(combinedAnimation, 0.0,
            out sampledPoses, out poseDiagnostic) && sampledPoses.Count == 0 &&
            !string.IsNullOrEmpty(poseDiagnostic),
            "duplicate DirectX animation channels were not rejected atomically");

        float[] sampledRotation;
        Assert(BveXAnimationSampler.TrySample(animationModel.AnimationSets[0].Tracks[0], 5.0, out sampledRotation) &&
            Math.Abs(sampledRotation[0] - 0.9238795f) < 1e-5 &&
            Math.Abs(sampledRotation[2] - 0.3826834f) < 1e-5,
            "DirectX quaternion animation was not shortest-path slerped");
        float[] sampledRotationEnd;
        Assert(BveXAnimationSampler.TrySample(animationModel.AnimationSets[0].Tracks[0], 100.0, out sampledRotationEnd) &&
            Math.Abs(sampledRotationEnd[2] - 0.7071068f) < 1e-6,
            "DirectX animation sampling did not clamp after the last key");

        var scaleTrack = new BveXAnimationTrack
        {
            KeyType = 1,
            Keys = new List<BveXAnimationKey>
            {
                new BveXAnimationKey { Time = 0, Values = new[] { 1f, 1f, 1f } },
                new BveXAnimationKey { Time = 20, Values = new[] { 3f, 5f, 7f } }
            }
        };
        float[] sampledScale;
        Assert(BveXAnimationSampler.TrySample(scaleTrack, 10.0, out sampledScale) &&
            sampledScale[0] == 2f && sampledScale[1] == 3f && sampledScale[2] == 4f,
            "DirectX scale animation was not linearly interpolated");

        var invalidRotationTrack = new BveXAnimationTrack
        {
            KeyType = 0,
            Keys = new List<BveXAnimationKey>
            { new BveXAnimationKey { Time = 0, Values = new[] { 0f, 0f, 0f, 0f } } }
        };
        float[] invalidSample;
        Assert(!BveXAnimationSampler.TrySample(invalidRotationTrack, 0.0, out invalidSample) && invalidSample == null,
            "zero-length DirectX quaternion was accepted");

        string malformedFrameFixture =
            "xof 0303txt 0032\nFrame Broken { " +
            "FrameTransformMatrix { 1;0;0;0; 0;1;0;0; 0;0;1;0; 0;0;0;; } " +
            "Mesh Triangle { 3; 0;0;0;, 1;0;0;, 0;1;0;; 1; 3; 0,1,2;; } }";
        BveXModel malformedFrameModel = BveXModelParser.Parse(malformedFrameFixture);
        Assert(!malformedFrameModel.IsValid &&
            malformedFrameModel.Diagnostics.Exists(x =>
                x.Contains("16個")),
            "malformed FrameTransformMatrix was silently accepted");

        var modelAssets = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Scenery/Models/platform.x",
            "Scenery/Models/platform.dds"
        };
        BveXModelImportResult imported = BveXModelImporter.ImportText(
            "Scenery/Models/platform.x", fixture, modelAssets);
        Assert(imported.IsValid && imported.Textures.Count == 1 &&
            imported.Textures[0].Resolution.Exists &&
            imported.Textures[0].Resolution.ResolvedPath ==
                "Scenery/Models/platform.dds",
            "model material texture reference was not resolved relative to the model");

        string badIndex =
            "xof 0303txt 0032\nMesh Bad { 3; 0;0;0;, 1;0;0;, 0;1;0;; " +
            "1; 3; 0,1,9;; }";
        model = BveXModelParser.Parse(badIndex);
        Assert(!model.IsValid && model.Diagnostics.Count > 0,
            "out-of-range mesh vertex index was accepted");

        model = BveXModelParser.Parse("xof 0303bin 0032");
        Assert(!model.IsValid && model.Diagnostics.Count > 0,
            "binary .x header string was accepted as text input");

        BveXModel binary32 = BveXModelParser.Parse(CreateBinaryXFixture(false));
        Assert(binary32.IsValid && binary32.Meshes.Count == 1 &&
            binary32.Meshes[0].Vertices.Count == 3 &&
            binary32.Meshes[0].Triangles.Count == 1 &&
            Math.Abs(binary32.Meshes[0].Vertices[1].X - 1f) < 1e-6,
            "uncompressed 32-bit binary .x mesh was not imported");

        BveXModel binaryShiftJisName = BveXModelParser.Parse(
            CreateBinaryXFixture(false, "Mesh_日本", Encoding.GetEncoding(932)));
        Assert(binaryShiftJisName.IsValid &&
            binaryShiftJisName.Meshes.Count == 1 &&
            binaryShiftJisName.Meshes[0].Name == "Mesh_日本",
            "legacy Windows-31J name in binary .x was not decoded");

        BveXModel binary64 = BveXModelParser.Parse(CreateBinaryXFixture(true));
        Assert(binary64.IsValid && binary64.Meshes.Count == 1 &&
            Math.Abs(binary64.Meshes[0].Vertices[2].Y - 1.0f) < 1e-6,
            "uncompressed 64-bit binary .x mesh was not imported");

        byte[] compressedBinary = CreateMsZipXFixture(
            CreateBinaryXFixture(false), 32768);
        BveXModel bzipModel = BveXModelParser.Parse(compressedBinary);
        Assert(bzipModel.IsValid && bzipModel.Meshes.Count == 1 &&
            bzipModel.Meshes[0].Vertices.Count == 3 &&
            Math.Abs(bzipModel.Meshes[0].Vertices[1].X - 1f) < 1e-6,
            "MSZIP-compressed binary bzip .x was not imported");

        string compressedTextSource =
            "xof 0303txt 0032\n" + new string(' ', 40000) +
            "Mesh CompressedText { 3; 0;0;0;, 1;0;0;, 0;1;0;; " +
            "1; 3; 0,1,2;; }";
        BveXModel tzipModel = BveXModelParser.Parse(
            CreateMsZipXFixture(Encoding.ASCII.GetBytes(compressedTextSource), 32768));
        Assert(tzipModel.IsValid && tzipModel.Meshes.Count == 1 &&
            tzipModel.Meshes[0].Name == "CompressedText",
            "multi-block MSZIP-compressed text tzip .x was not imported");

        BveXModel dictionaryModel = BveXModelParser.Parse(
            CreateMsZipDictionaryFixture());
        Assert(dictionaryModel.IsValid && dictionaryModel.Meshes.Count == 1 &&
            dictionaryModel.Meshes[0].Name == "CompressedDictionary",
            "MSZIP block did not resolve DEFLATE references into the previous 32 KiB dictionary");

        byte[] badMsZipSignature = (byte[])compressedBinary.Clone();
        badMsZipSignature[24] = 0;
        BveXModel badMsZipModel = BveXModelParser.Parse(badMsZipSignature);
        Assert(!badMsZipModel.IsValid && badMsZipModel.Diagnostics.Exists(
            d => d.Contains("CKシグネチャ")),
            "invalid MSZIP block signature was accepted");

        byte[] wrongMsZipSize = (byte[])compressedBinary.Clone();
        wrongMsZipSize[16] = (byte)(wrongMsZipSize[16] + 1);
        BveXModel wrongMsZipModel = BveXModelParser.Parse(wrongMsZipSize);
        Assert(!wrongMsZipModel.IsValid &&
            wrongMsZipModel.Diagnostics.Count > 0,
            "MSZIP declared output size mismatch was accepted");

        var binaryScenarioTree = new InMemoryScenarioTree();
        binaryScenarioTree.AddBytes(
            "Scenery/BinaryPlatform.x", CreateBinaryXFixture(false));
        var binaryStructureCatalog = new BveStructureLoadCatalog();
        binaryStructureCatalog.Declarations[12] = new BveStructureLoadDeclaration
        {
            Index = 12,
            ModelPath = "BinaryPlatform.x",
            SourcePath = "Scenery/route.map"
        };
        BveStructureModelLoadResult binaryStructure =
            BveStructureModelLoader.Load(binaryStructureCatalog, binaryScenarioTree);
        Assert(binaryStructure.IsValid && binaryStructure.Models.ContainsKey(12) &&
            binaryStructure.Models[12].Count == 1 &&
            binaryStructure.Models[12][0].GetComponent<UnityEngine.MeshFilter>() != null,
            "Structure.Load did not create a Unity object from binary .x bytes");
        if (binaryStructure.Root != null)
            UnityEngine.Object.Destroy(binaryStructure.Root);
        BveStructureModelLoader.DestroyOwnedResources(binaryStructure);

        var incrementalTree = new InMemoryScenarioTree();
        incrementalTree.Add(
            "Scenery/list.txt",
            "BveTs Structure List 2.00:utf-8\nplatform,BinaryPlatform.x\n");
        incrementalTree.AddBytes(
            "Scenery/BinaryPlatform.x", CreateBinaryXFixture(false));
        var incrementalCatalog = new BveStructureLoadCatalog();
        incrementalCatalog.StructureLists.Add(new BveStructureListReference
        {
            ListPath = "list.txt",
            SourcePath = "Scenery/route.map",
            LineNumber = 1
        });
        BveStructureModelLoadResult incrementalStructure = null;
        int incrementalProgress = 0;
        int incrementalTotal = 0;
        System.Collections.IEnumerator incrementalRoutine =
            BveStructureModelLoader.LoadIncrementally(
                incrementalCatalog, incrementalTree, null,
                delegate(int done, int total)
                {
                    incrementalProgress = done;
                    incrementalTotal = total;
                },
                delegate(BveStructureModelLoadResult value)
                {
                    incrementalStructure = value;
                });
        int incrementalYields = 0;
        while (incrementalRoutine.MoveNext())
            incrementalYields++;
        Assert(incrementalStructure != null && incrementalStructure.IsValid &&
            incrementalStructure.Models.ContainsKey(0) &&
            incrementalStructure.Models[0].Count == 1 &&
            incrementalYields == 2 &&
            incrementalProgress == 1000 && incrementalTotal == 1000,
            "incremental Structure List import failed: valid=" +
            (incrementalStructure != null && incrementalStructure.IsValid) +
            ", models=" + (incrementalStructure == null ? -1 : incrementalStructure.Models.Count) +
            ", yields=" + incrementalYields + ", progress=" +
            incrementalProgress + "/" + incrementalTotal + ", diagnostics=" +
            (incrementalStructure == null ? "no result" :
                string.Join(" | ", incrementalStructure.Diagnostics.ToArray())));
        if (incrementalStructure.Root != null)
            UnityEngine.Object.Destroy(incrementalStructure.Root);
        BveStructureModelLoader.DestroyOwnedResources(incrementalStructure);

        var incrementalFreeObjCatalog = new BveFreeObjCatalog();
        incrementalFreeObjCatalog.Declarations[3] = new BveFreeObjDeclaration
        {
            Index = 3,
            ModelPath = "BinaryPlatform.x",
            SourcePath = "Scenery/route.map"
        };
        BveStructureModelLoadResult incrementalFreeObj = null;
        System.Collections.IEnumerator incrementalFreeObjRoutine =
            BveStructureModelLoader.LoadIncrementally(
                incrementalFreeObjCatalog, incrementalTree, null,
                delegate { },
                delegate(BveStructureModelLoadResult value)
                {
                    incrementalFreeObj = value;
                });
        int incrementalFreeObjYields = 0;
        while (incrementalFreeObjRoutine.MoveNext())
            incrementalFreeObjYields++;
        Assert(incrementalFreeObj != null && incrementalFreeObj.IsValid &&
            incrementalFreeObj.Models.ContainsKey(3) &&
            incrementalFreeObjYields == 2,
            "incremental FreeObj import did not yield once per model");
        if (incrementalFreeObj.Root != null)
            UnityEngine.Object.Destroy(incrementalFreeObj.Root);
        BveStructureModelLoader.DestroyOwnedResources(incrementalFreeObj);

        // A padded but valid large text .x file crosses the incremental
        // worker-parse threshold. Give the worker time between coroutine
        // advances, then verify the parsed cache still reaches Unity import.
        int secondMeshStart = fixture.IndexOf("Mesh Platform {",
            StringComparison.Ordinal);
        string secondMesh = fixture.Substring(secondMeshStart)
            .Replace("Mesh Platform {", "Mesh PlatformSecondary {");
        var largeModelTree = new InMemoryScenarioTree();
        largeModelTree.Add(
            "Scenery/LargePlatform.x", fixture + secondMesh +
            "//" + new string('x', 300000));
        var largeModelCatalog = new BveStructureLoadCatalog();
        largeModelCatalog.Declarations[31] = new BveStructureLoadDeclaration
        {
            Index = 31,
            ModelPath = "LargePlatform.x",
            SourcePath = "Scenery/route.map"
        };
        BveStructureModelLoadResult largeModelResult = null;
        System.Collections.IEnumerator largeModelRoutine =
            BveStructureModelLoader.LoadIncrementally(
                largeModelCatalog, largeModelTree, null,
                delegate { },
                delegate(BveStructureModelLoadResult value)
                {
                    largeModelResult = value;
                });
        int largeModelYields = 0;
        while (largeModelRoutine.MoveNext())
        {
            largeModelYields++;
            System.Threading.Thread.Sleep(1);
        }
        Assert(largeModelResult != null && largeModelResult.IsValid &&
            largeModelResult.Models.ContainsKey(31) &&
            largeModelResult.Models[31].Count == 2 && largeModelYields >= 3,
            "large incremental .x model was not imported: valid=" +
            (largeModelResult != null && largeModelResult.IsValid) +
            ", yields=" + largeModelYields + ", diagnostics=" +
            (largeModelResult == null ? "no result" :
                string.Join(" | ", largeModelResult.Diagnostics.ToArray())));
        if (largeModelResult != null && largeModelResult.Root != null)
            UnityEngine.Object.Destroy(largeModelResult.Root);
        BveStructureModelLoader.DestroyOwnedResources(largeModelResult);

        // A single oversized Mesh is split into bounded face-corner chunks,
        // so even one large source Mesh does not require one huge Unity build.
        const int repeatedFaceCount = 11000;
        var singleMeshText = new StringBuilder();
        singleMeshText.Append("xof 0303txt 0032\n");
        singleMeshText.Append("Mesh RepeatedTriangles { 3; 0;0;0;, 1;0;0;, 0;1;0;; ");
        singleMeshText.Append(repeatedFaceCount).Append("; ");
        for (int faceIndex = 0; faceIndex < repeatedFaceCount; faceIndex++)
            singleMeshText.Append("3; 0,1,2;; ");
        singleMeshText.Append(
            "MeshVertexColors { 3; " +
            "0; 1;0;0;1;; 1; 0;1;0;1;; 2; 0;0;1;0.5;; } ");
        singleMeshText.Append("}\n//").Append(new string('x', 300000));
        var chunkedModelTree = new InMemoryScenarioTree();
        chunkedModelTree.Add("Scenery/ChunkedMesh.x", singleMeshText.ToString());
        var chunkedModelCatalog = new BveStructureLoadCatalog();
        chunkedModelCatalog.Declarations[32] = new BveStructureLoadDeclaration
        {
            Index = 32,
            ModelPath = "ChunkedMesh.x",
            SourcePath = "Scenery/route.map"
        };
        BveStructureModelLoadResult chunkedModelResult = null;
        System.Collections.IEnumerator chunkedModelRoutine =
            BveStructureModelLoader.LoadIncrementally(
                chunkedModelCatalog, chunkedModelTree, null,
                delegate { },
                delegate(BveStructureModelLoadResult value)
                {
                    chunkedModelResult = value;
                });
        int chunkedModelYields = 0;
        while (chunkedModelRoutine.MoveNext())
        {
            chunkedModelYields++;
            System.Threading.Thread.Sleep(1);
        }
        Assert(chunkedModelResult != null && chunkedModelResult.IsValid &&
            chunkedModelResult.Models.ContainsKey(32) &&
            chunkedModelResult.Models[32].Count == 3 && chunkedModelYields >= 4,
            "oversized single Mesh was not split into bounded imports: valid=" +
            (chunkedModelResult != null && chunkedModelResult.IsValid) +
            ", objects=" + (chunkedModelResult == null ||
                !chunkedModelResult.Models.ContainsKey(32) ? -1 :
                chunkedModelResult.Models[32].Count) +
            ", yields=" + chunkedModelYields + ", diagnostics=" +
            (chunkedModelResult == null ? "no result" :
                string.Join(" | ", chunkedModelResult.Diagnostics.ToArray())));

        bool chunkVertexColorsPreserved = chunkedModelResult != null &&
            chunkedModelResult.Models.ContainsKey(32) &&
            chunkedModelResult.Models[32].Count == 3;
        if (chunkVertexColorsPreserved)
        {
            for (int chunkIndex = 0;
                chunkIndex < chunkedModelResult.Models[32].Count;
                chunkIndex++)
            {
                UnityEngine.MeshFilter chunkFilter =
                    chunkedModelResult.Models[32][chunkIndex]
                        .GetComponent<UnityEngine.MeshFilter>();
                UnityEngine.Mesh chunkMesh = chunkFilter == null
                    ? null : chunkFilter.sharedMesh;
                chunkVertexColorsPreserved = chunkMesh != null &&
                    chunkMesh.Colors != null && chunkMesh.Colors.Count >= 3 &&
                    chunkMesh.Colors[0].r > 0.99f &&
                    chunkMesh.Colors[0].g < 0.01f &&
                    chunkMesh.Colors[1].g > 0.99f &&
                    chunkMesh.Colors[1].r < 0.01f &&
                    chunkMesh.Colors[2].b > 0.99f &&
                    chunkMesh.Colors[2].r < 0.01f &&
                    Math.Abs(chunkMesh.Colors[2].a - 0.5f) < 1e-6;
                UnityEngine.MeshRenderer chunkRenderer =
                    chunkedModelResult.Models[32][chunkIndex]
                        .GetComponent<UnityEngine.MeshRenderer>();
                chunkVertexColorsPreserved = chunkVertexColorsPreserved &&
                    chunkRenderer != null &&
                    chunkRenderer.sharedMaterials != null &&
                    chunkRenderer.sharedMaterials.Length == 1 &&
                    chunkRenderer.sharedMaterials[0].renderQueue == 3000;
                if (!chunkVertexColorsPreserved) break;
            }
        }
        Assert(chunkVertexColorsPreserved,
            "vertex RGBA colors were lost while splitting the oversized .x mesh");

        if (chunkedModelResult != null && chunkedModelResult.Root != null)
            UnityEngine.Object.Destroy(chunkedModelResult.Root);
        BveStructureModelLoader.DestroyOwnedResources(chunkedModelResult);

        // Texture decoding/upload is frame-batched. This fixture deliberately
        // uses an RGBA PNG so the test verifies that alpha metadata survives
        // preload and is applied when the later mesh/material chunk is built.
        var texturedTree = new InMemoryScenarioTree();
        string texturedFixture = fixture.Replace("platform.dds", "platform.png");
        texturedTree.AddBytes(
            "Scenery/TexturedPlatform.x", Encoding.UTF8.GetBytes(texturedFixture));
        texturedTree.AddBytes(
            "Scenery/platform.png", CreatePngHeaderFixture(6, false));
        var texturedCatalog = new BveStructureLoadCatalog();
        texturedCatalog.Declarations[42] = new BveStructureLoadDeclaration
        {
            Index = 42,
            ModelPath = "TexturedPlatform.x",
            SourcePath = "Scenery/route.map"
        };
        BveStructureModelLoadResult texturedResult = null;
        System.Collections.IEnumerator texturedRoutine =
            BveStructureModelLoader.LoadIncrementally(
                texturedCatalog, texturedTree, null,
                delegate { },
                delegate(BveStructureModelLoadResult value)
                {
                    texturedResult = value;
                });
        int texturedYields = 0;
        while (texturedRoutine.MoveNext())
        {
            texturedYields++;
            System.Threading.Thread.Sleep(1);
        }
        Assert(texturedResult != null && texturedResult.IsValid &&
            texturedResult.Models.ContainsKey(42) &&
            texturedResult.Models[42].Count == 1 &&
            texturedResult.Textures.Count == 1 && texturedYields >= 3,
            "incremental texture loading did not yield before mesh creation: valid=" +
            (texturedResult != null && texturedResult.IsValid) +
            ", textures=" + (texturedResult == null ? -1 : texturedResult.Textures.Count) +
            ", yields=" + texturedYields + ", diagnostics=" +
            (texturedResult == null ? "no result" :
                string.Join(" | ", texturedResult.Diagnostics.ToArray())));

        UnityEngine.MeshRenderer texturedRenderer = texturedResult != null &&
            texturedResult.Models.ContainsKey(42) &&
            texturedResult.Models[42].Count > 0
                ? texturedResult.Models[42][0].GetComponent<UnityEngine.MeshRenderer>()
                : null;
        Assert(texturedRenderer != null &&
            texturedRenderer.sharedMaterials != null &&
            texturedRenderer.sharedMaterials.Length == 1 &&
            texturedRenderer.sharedMaterials[0].renderQueue == 3000 &&
            texturedRenderer.sharedMaterials[0].IsKeywordEnabled("_ALPHABLEND_ON"),
            "incremental .x import did not preserve decoded PNG alpha in the created material");

        if (texturedResult != null && texturedResult.Root != null)
            UnityEngine.Object.Destroy(texturedResult.Root);
        BveStructureModelLoader.DestroyOwnedResources(texturedResult);

        byte[] truncatedBinary = CreateBinaryXFixture(false);
        Array.Resize(ref truncatedBinary, truncatedBinary.Length - 3);
        BveXModel truncated = BveXModelParser.Parse(truncatedBinary);
        Assert(!truncated.IsValid && truncated.Diagnostics.Count > 0,
            "truncated binary .x data was silently accepted");

        model = BveXModelParser.Parse(
            "xof 0303txt 0032\n" +
            "Mesh SkinnedPart { 3; 0;0;0;, 1;0;0;, 0;1;0;; " +
            "1; 3; 0,1,2;; " +
            "XSkinMeshHeader { 2; 3; 1; } " +
            "SkinWeights { \"RootBone\"; 2; 0,2; 0.75,1.0; " +
            "1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1;; } }");
        Assert(model.IsValid && model.Meshes[0].SkinWeights.Count == 1 &&
            model.Meshes[0].SkinWeights[0].BoneName == "RootBone" &&
            model.Meshes[0].SkinWeights[0].VertexIndices.Count == 2 &&
            model.Meshes[0].SkinWeights[0].VertexIndices[1] == 2 &&
            model.Meshes[0].HasSkinMeshHeader &&
            model.Meshes[0].SkinMaxVertexWeights == 2 &&
            model.Meshes[0].SkinMaxFaceWeights == 3 &&
            model.Meshes[0].SkinBoneCount == 1 &&
            Math.Abs(model.Meshes[0].SkinWeights[0].Weights[0] - 0.75f) < 1e-6f,
            "SkinWeights bone name, vertex indices, weights or offset matrix were not retained");

        BveXModel excessiveFaceWeights = BveXModelParser.Parse(
            "xof 0303txt 0032\n" +
            "Mesh FaceWeightLimit { 3; 0;0;0;, 1;0;0;, 0;1;0;; " +
            "1; 3; 0,1,2;; " +
            "XSkinMeshHeader { 1; 1; 1; } " +
            "SkinWeights { \"RootBone\"; 2; 0,2; 0.5,0.5; " +
            "1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1;; } }");
        Assert(!excessiveFaceWeights.IsValid &&
            excessiveFaceWeights.Diagnostics.Exists(delegate(string item)
            {
                return item.Contains("XSkinMeshHeader") &&
                    item.Contains("面");
            }),
            "Mesh accepted more per-face bone influences than XSkinMeshHeader allows");

        model = BveXModelParser.Parse(
            "xof 0303txt 0032\n// no mesh follows\n");
        Assert(!model.IsValid, "empty text .x document was accepted");
    }


    private static void TestBveXUnitySkinning()
    {
        string fixture =
            "xof 0303txt 0032\n" +
            "AnimTicksPerSecond { 60; } " +
            "Frame RootBone { " +
            "FrameTransformMatrix { " +
            "1;0;0;0; 0;1;0;0; 0;0;1;0; 5;0;0;1;; } " +
            "Frame MeshFrame { " +
            "FrameTransformMatrix { " +
            "1;0;0;0; 0;1;0;0; 0;0;1;0; 2;0;0;1;; } " +
            "Mesh SkinnedPart { 3; 0;0;0;, 1;0;0;, 0;1;0;; " +
            "1; 3; 0,1,2;; " +
            "XSkinMeshHeader { 2; 3; 2; } " +
            "SkinWeights { \"RootBone\"; 2; 0,2; 0.25,1.0; " +
            "1,0,0,0, 0,1,0,0, 0,0,1,0, 2,0,0,1;; } " +
            "SkinWeights { \"SecondBone\"; 1; 0; 0.75; " +
            "1,0,0,0, 0,1,0,0, 0,0,1,0, -3,0,0,1;; } } } } " +
            "Frame SecondBone { " +
            "FrameTransformMatrix { " +
            "1;0;0;0; 0;1;0;0; 0;0;1;0; 10;0;0;1;; } } " +
            "AnimationSet MoveBone { Animation { { RootBone } " +
            "AnimationKey { 2; 2; 0; 3; 5,0,0;; 60; 3; 6,0,0;;; } } }";

        BveXModel model = BveXModelParser.Parse(fixture);
        Assert(model.IsValid && model.Frames.Count == 3 &&
            model.Meshes.Count == 1 &&
            model.Meshes[0].SkinWeights.Count == 2,
            "two-bone .x skinning fixture did not parse: " +
            string.Join(" | ", model.Diagnostics.ToArray()));

        BveXUnityModelResult created = BveXUnityModelFactory.Create(
            model, "Skinning Validation");
        Assert(created.IsValid && created.GameObject != null &&
            created.SkinnedRenderers.Count == 1 &&
            created.BoneTransforms.Count == model.Frames.Count,
            "model factory did not create a separate bind-pose skeleton and SkinnedMeshRenderer: " +
            string.Join(" | ", created.Diagnostics.ToArray()));

        UnityEngine.SkinnedMeshRenderer renderer = created.SkinnedRenderers[0];
        Assert(renderer.sharedMesh != null &&
            renderer.sharedMesh.boneWeights.Length == 3 &&
            renderer.sharedMesh.bindposes.Length == 3 &&
            renderer.bones.Length == 3 &&
            renderer.rootBone == created.GameObject.transform,
            "SkinnedMeshRenderer did not receive expanded weights, bind poses or the model root");

        UnityEngine.BoneWeight mixed = renderer.sharedMesh.boneWeights[0];
        Assert(mixed.boneIndex0 == 1 && mixed.boneIndex1 == 2 &&
            Math.Abs(mixed.weight0 - 0.25f) < 1e-5f &&
            Math.Abs(mixed.weight1 - 0.75f) < 1e-5f,
            "four-influence Unity weights did not preserve and normalize the two source bones");
        UnityEngine.BoneWeight unweighted = renderer.sharedMesh.boneWeights[1];
        Assert(unweighted.boneIndex0 == 0 &&
            Math.Abs(unweighted.weight0 - 1f) < 1e-5f,
            "a source vertex without SkinWeights did not remain rigid in model space");
        UnityEngine.BoneWeight rootOnly = renderer.sharedMesh.boneWeights[2];
        Assert(rootOnly.boneIndex0 == 1 &&
            Math.Abs(rootOnly.weight0 - 1f) < 1e-5f,
            "single-bone influence was not retained after face-vertex expansion");

        // The source mesh has been baked to x=7. Its SkinWeights offsets
        // convert that model-space vertex to each bone's bind-local space.
        Assert(Math.Abs(renderer.sharedMesh.bindposes[1].m03 + 5f) < 1e-5f &&
            Math.Abs(renderer.sharedMesh.bindposes[2].m03 + 10f) < 1e-5f,
            "DirectX SkinWeights offset matrices were not converted into model-root bind poses");

        UnityEngine.Transform rootBone;
        Assert(created.BoneTransforms.TryGetValue("RootBone", out rootBone) &&
            Math.Abs(rootBone.localPosition.x - 5f) < 1e-5f,
            "separate bone hierarchy did not retain the source Frame bind translation");

        var animationRuntime = created.GameObject.AddComponent<BveXAnimationRuntime>();
        string diagnostic;
        Assert(animationRuntime.Initialize(
            model, created.FrameTransforms, created.BoneTransforms,
            out diagnostic),
            "animation runtime did not bind the separate skinned skeleton: " + diagnostic);
        Assert(animationRuntime.Evaluate(0, 30.0, out diagnostic) &&
            Math.Abs(rootBone.localPosition.x - 5.5f) < 1e-4f,
            "AnimationKey did not update the skinned bone using its absolute local Frame transform: " +
            diagnostic);
        Assert(animationRuntime.Evaluate(0, 0.0, out diagnostic) &&
            Math.Abs(rootBone.localPosition.x - 5f) < 1e-4f,
            "skinned bone could not return to its original bind pose: " + diagnostic);

        // Placed .x models need independent visual Frame and bind-pose skeleton
        // references. The clone must preserve the current pose without sharing
        // live Transforms with the hidden source template.
        Assert(animationRuntime.Evaluate(0, 30.0, out diagnostic),
            "source skinned animation could not reach its intermediate pose: " + diagnostic);
        UnityEngine.GameObject animationClone =
            UnityEngine.Object.Instantiate(created.GameObject);
        BveXAnimationRuntime cloneAnimation =
            animationClone.GetComponent<BveXAnimationRuntime>();
        if (cloneAnimation == null)
            cloneAnimation = animationClone.AddComponent<BveXAnimationRuntime>();
        Assert(cloneAnimation.RebindFromClone(
            animationRuntime, animationClone, out diagnostic),
            "cloned .x AnimationSet could not rebind to its own Frame/bone hierarchy: " +
            diagnostic);
        UnityEngine.Transform cloneRootBone, cloneVisualFrame;
        Assert(cloneAnimation.TryGetBoneTransform("RootBone", out cloneRootBone) &&
            cloneAnimation.TryGetFrameTransform("RootBone", out cloneVisualFrame) &&
            !object.ReferenceEquals(cloneRootBone, rootBone) &&
            !object.ReferenceEquals(
                cloneVisualFrame, created.FrameTransforms["RootBone"]),
            "cloned animation did not expose independent visual and bone transforms");
        Assert(Math.Abs(cloneRootBone.localPosition.x - 5.5f) < 1e-4f,
            "cloned skinned animation did not preserve the source's current pose");
        Assert(animationRuntime.Evaluate(0, 0.0, out diagnostic) &&
            Math.Abs(rootBone.localPosition.x - 5f) < 1e-4f &&
            Math.Abs(cloneRootBone.localPosition.x - 5.5f) < 1e-4f,
            "source animation updates leaked into the placed clone's separate bone hierarchy");
        Assert(cloneAnimation.Evaluate(0, 0.0, out diagnostic) &&
            Math.Abs(cloneRootBone.localPosition.x - 5f) < 1e-4f &&
            Math.Abs(rootBone.localPosition.x - 5f) < 1e-4f,
            "cloned AnimationSet did not evaluate independently after rebinding");
        UnityEngine.Object.Destroy(animationClone);

        string missingBoneDiagnostic;
        UnityEngine.BoneWeight[] invalidWeights;
        UnityEngine.Transform[] invalidBones;
        UnityEngine.Matrix4x4[] invalidBindPoses;
        var incompleteBindings = new Dictionary<string, UnityEngine.Transform>(
            created.BoneTransforms);
        incompleteBindings.Remove("SecondBone");
        Assert(!BveXUnitySkinningBuilder.TryBuild(
            model, model.Meshes[0], incompleteBindings,
            created.GameObject.transform, out invalidWeights,
            out invalidBones, out invalidBindPoses,
            out missingBoneDiagnostic) &&
            invalidWeights == null && invalidBones == null &&
            invalidBindPoses == null &&
            missingBoneDiagnostic.IndexOf("SecondBone",
                StringComparison.OrdinalIgnoreCase) >= 0,
            "skinning builder accepted a missing bone or returned partial arrays");

        UnityEngine.Object.Destroy(created.GameObject);
        BveVehicleConsistModelFactory.DestroyResources(
            created.Meshes, created.Materials);
    }

    private static void TestBveXAnimationHierarchySampler()
    {
        float[] bindMatrix;
        Assert(BveXAnimationTransformBuilder.TryBuildDirectXMatrix(
            new BveXAnimationFramePose
            {
                Scale = new[] { 2f, 3f, 4f },
                Rotation = new[] { 0f, 0f, 0.70710677f, 0.70710677f },
                Position = new[] { 2f, 3f, 4f }
            }, out bindMatrix),
            "bind transform for partial-channel test could not be built");
        float[] mergedMatrix;
        Assert(BveXAnimationTransformBuilder.TryBuildDirectXMatrix(
            new BveXAnimationFramePose { Position = new[] { 5f, 0f, 0f } },
            bindMatrix, out mergedMatrix),
            "partial animation channels could not be merged with bind pose");
        Assert(Math.Abs(mergedMatrix[1] - 2f) < 1e-4f &&
            Math.Abs(mergedMatrix[4] + 3f) < 1e-4f &&
            Math.Abs(mergedMatrix[12] - 5f) < 1e-4f,
            "partial position animation did not preserve bind rotation and scale");

        string fixture =
            "xof 0303txt 0032\n" +
            "AnimTicksPerSecond { 60; } " +
            "Frame Parent { " +
            "FrameTransformMatrix { " +
            "1;0;0;0; 0;1;0;0; 0;0;1;0; 10;0;0;1;; } " +
            "Frame Child { " +
            "FrameTransformMatrix { " +
            "2;0;0;0; 0;3;0;0; 0;0;4;0; 2;0;0;1;; } " +
            "Mesh Triangle { 3; 0;0;0;, 1;0;0;, 0;1;0;; " +
            "1; 3; 0,1,2;; } } } " +
            "AnimationSet ShiftChild { " +
            "Animation { { Parent } " +
            "AnimationKey { 0; 1; 0; 4; 0,0,0.70710677,0.70710677;;; } } " +
            "Animation { { Parent } " +
            "AnimationKey { 2; 1; 0; 3; 12,0,0;;; } } " +
            "Animation { { Parent/Child } " +
            "AnimationKey { 2; 2; 0; 3; 5,0,0;; 60; 3; 7,0,0;;; } } }";
        BveXModel model = BveXModelParser.Parse(fixture);
        Assert(model.IsValid && model.Frames.Count == 2 &&
            model.AnimationSets.Count == 1 &&
            model.AnimationTicksPerSecond == 60,
            "bind-aware hierarchy fixture or AnimTicksPerSecond did not parse: " +
            string.Join(" | ", model.Diagnostics.ToArray()));

        List<BveXAnimationFrameTransform> transforms;
        string diagnostic;
        Assert(BveXAnimationHierarchySampler.TrySample(
            model, model.AnimationSets[0], 0.0,
            out transforms, out diagnostic),
            "hierarchical animation sampling failed: " + diagnostic);
        Assert(transforms.Count == 2 &&
            transforms[0].FramePath == "Parent" &&
            transforms[1].FramePath == "Parent/Child",
            "hierarchical animation sampler changed parent-before-child order");
        Assert(Math.Abs(transforms[0].WorldTransform[12] - 12f) < 1e-5f &&
            Math.Abs(transforms[0].WorldTransform[1] - 1f) < 1e-4f &&
            Math.Abs(transforms[0].WorldTransform[4] + 1f) < 1e-4f,
            "animated parent rotation/translation was not evaluated");
        Assert(Math.Abs(transforms[0].LocalDeltaTransform[1] - 1f) < 1e-4f,
            "parent delta did not retain the animated rotation");
        Assert(Math.Abs(transforms[1].LocalTransform[12] - 5f) < 1e-5f &&
            Math.Abs(transforms[1].WorldTransform[12] - 12f) < 1e-5f &&
            Math.Abs(transforms[1].WorldTransform[13] - 5f) < 1e-5f &&
            Math.Abs(transforms[1].WorldDeltaTransform[12] - 12f) < 1e-4f &&
            Math.Abs(transforms[1].WorldDeltaTransform[13] + 7f) < 1e-4f &&
            Math.Abs(transforms[1].LocalDeltaTransform[12] - 3f) < 1e-4f &&
            Math.Abs(transforms[1].LocalDeltaTransform[13]) < 1e-4f &&
            Math.Abs(transforms[1].LocalDeltaTransform[1]) < 1e-4f,
            "parent-rotated child delta was not composed in DirectX row-vector order");
        Assert(Math.Abs(transforms[1].LocalTransform[0] - 2f) < 1e-5f &&
            Math.Abs(transforms[1].LocalTransform[5] - 3f) < 1e-5f &&
            Math.Abs(transforms[1].LocalTransform[10] - 4f) < 1e-5f,
            "partial position animation did not preserve bind-pose scale");

        var frameBindings = new Dictionary<string, UnityEngine.Transform>(
            StringComparer.OrdinalIgnoreCase)
        {
            { "Parent", new UnityEngine.Transform() },
            { "Parent/Child", new UnityEngine.Transform() }
        };
        var animationRuntime = new BveXAnimationRuntime();
        Assert(animationRuntime.Initialize(
            model, frameBindings, out diagnostic),
            "Unity animation runtime initialization failed: " + diagnostic);
        Assert(animationRuntime.Evaluate(0, 0.0, out diagnostic),
            "Unity animation runtime evaluation failed: " + diagnostic);
        Assert(Math.Abs(frameBindings["Parent"].localPosition.x - 12f) < 1e-4f &&
            Math.Abs(frameBindings["Parent"].localPosition.y + 10f) < 1e-4f,
            "Unity runtime did not apply the parent bind-relative transform");
        Assert(Math.Abs(frameBindings["Parent"].localRotation.z - 0.70710677f) < 1e-4f &&
            Math.Abs(frameBindings["Parent"].localRotation.w - 0.70710677f) < 1e-4f,
            "Unity runtime did not apply the parent animation quaternion");
        Assert(Math.Abs(frameBindings["Parent/Child"].localPosition.x - 3f) < 1e-4f &&
            Math.Abs(frameBindings["Parent/Child"].localPosition.y) < 1e-4f &&
            Math.Abs(frameBindings["Parent/Child"].localScale.x - 1f) < 1e-4f,
            "Unity runtime did not apply child-local animation delta");

        int durationTicks;
        Assert(animationRuntime.TryGetDurationTicks(0, out durationTicks) &&
            durationTicks == 60,
            "Unity runtime returned an incorrect AnimationSet duration");
        Assert(animationRuntime.Play(0, false, out diagnostic),
            "Unity runtime could not start tick-rate driven playback: " + diagnostic);
        Assert(animationRuntime.IsPlaying,
            "Unity runtime did not enter the playing state");
        Assert(animationRuntime.Advance(0.5, out diagnostic),
            "Unity runtime could not advance its source tick clock: " + diagnostic);
        Assert(Math.Abs(frameBindings["Parent/Child"].localPosition.x - 4f) < 1e-4f,
            "Unity runtime did not interpolate child animation at 30 source ticks");
        Assert(animationRuntime.Advance(0.5, out diagnostic) &&
            !animationRuntime.IsPlaying &&
            Math.Abs(frameBindings["Parent/Child"].localPosition.x - 5f) < 1e-4f,
            "non-looping animation did not stop at the final key");
    }

    private static void TestStructureLoadAnimationRuntimeIntegration()
    {
        var tree = new InMemoryScenarioTree();
        tree.Add("Scenery/route.map", "BveTs Map 2.02:utf-8\n");
        tree.Add("Scenery/Animated.x",
            "xof 0303txt 0032\n" +
            "AnimTicksPerSecond { 60; } " +
            "Frame Root { Frame Child { " +
            "Mesh AnimatedMesh { 3; 0;0;0;, 1;0;0;, 0;1;0;; " +
            "1; 3; 0,1,2;; } } } " +
            "AnimationSet Move { Animation { { Root/Child } " +
            "AnimationKey { 2; 2; 0; 3; 1,0,0;; 60; 3; 3,0,0;;; } } }");

        var catalog = new BveStructureLoadCatalog();
        catalog.Declarations[7] = new BveStructureLoadDeclaration
        {
            Index = 7,
            ModelPath = "Animated.x",
            SourcePath = "Scenery/route.map"
        };
        catalog.Declarations[8] = new BveStructureLoadDeclaration
        {
            Index = 8,
            ModelPath = "Animated.x",
            SourcePath = "Scenery/route.map"
        };

        BveStructureModelLoadResult loaded =
            BveStructureModelLoader.Load(catalog, tree);
        Assert(loaded != null && loaded.IsValid &&
            loaded.Models.ContainsKey(7) && loaded.Models.ContainsKey(8) &&
            loaded.Models[7].Count == 1 && loaded.Models[8].Count == 1,
            "Structure.Load did not import both animated model declarations: " +
            string.Join(" | ", loaded == null
                ? new string[0] : loaded.Diagnostics.ToArray()));

        UnityEngine.GameObject firstRoot = loaded.Models[7][0];
        UnityEngine.GameObject secondRoot = loaded.Models[8][0];
        Assert(!object.ReferenceEquals(firstRoot, secondRoot),
            "animated Structure IDs incorrectly shared one mutable Unity model root");
        BveXAnimationRuntime firstRuntime =
            firstRoot.GetComponent<BveXAnimationRuntime>();
        BveXAnimationRuntime secondRuntime =
            secondRoot.GetComponent<BveXAnimationRuntime>();
        Assert(firstRuntime != null && secondRuntime != null &&
            firstRuntime.IsInitialized && secondRuntime.IsInitialized,
            "Structure.Load did not initialize independent .x animation runtimes");

        string diagnostic;
        Assert(firstRuntime.Evaluate(0, 30.0, out diagnostic),
            "Structure.Load animation runtime could not evaluate its midpoint: " + diagnostic);
        UnityEngine.Transform sourceAnimatedFrame = null;
        Assert(firstRuntime.TryGetFrameTransform(
            "Root/Child", out sourceAnimatedFrame) &&
            Math.Abs(sourceAnimatedFrame.localPosition.x - 2.0f) < 1e-4f,
            "source Structure.Load AnimationSet did not reach its midpoint pose");

        var routeStates = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 100.0 }
        };
        BveTrackRailGeometry routeRail;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, routeStates, 10.0, out routeRail),
            "animated Structure.Put integration rail was rejected");
        var placements = new BveStructurePlacementCatalog();
        placements.Placements.Add(new BveStructurePlacement
        {
            StructureIndex = 7, RailIndex = 0, TrackPosition = 50.0
        });
        BveStructureModelLoadResult placed =
            BveStructurePlacementSceneBuilder.Build(
                loaded, placements, new List<BveTrackRailGeometry> { routeRail });
        Assert(placed.IsValid && placed.Models.ContainsKey(7) &&
            placed.Models[7].Count == 1,
            "animated Structure.Put did not create its placed model: " +
            string.Join(" | ", placed.Diagnostics));
        BveXAnimationRuntime placedRuntime =
            placed.Models[7][0].GetComponent<BveXAnimationRuntime>();
        UnityEngine.Transform placedAnimatedFrame = null;
        Assert(placedRuntime != null && placedRuntime.IsInitialized &&
            placedRuntime.TryGetFrameTransform(
                "Root/Child", out placedAnimatedFrame) &&
            !object.ReferenceEquals(placedAnimatedFrame, sourceAnimatedFrame) &&
            Math.Abs(placedAnimatedFrame.localPosition.x - 2.0f) < 1e-4f,
            "Structure.Put did not rebind the imported AnimationSet to its cloned Frame pose");
        Assert(firstRuntime.Evaluate(0, 0.0, out diagnostic) &&
            Math.Abs(sourceAnimatedFrame.localPosition.x - 1.0f) < 1e-4f &&
            Math.Abs(placedAnimatedFrame.localPosition.x - 2.0f) < 1e-4f,
            "source Structure.Load animation changed the placed model's independent Frame pose");
        Assert(placedRuntime.Evaluate(0, 0.0, out diagnostic) &&
            Math.Abs(placedAnimatedFrame.localPosition.x - 1.0f) < 1e-4f &&
            Math.Abs(sourceAnimatedFrame.localPosition.x - 1.0f) < 1e-4f,
            "placed Structure.Put AnimationSet could not animate independently");

        UnityEngine.Object.Destroy(placed.Root);
        BveStructureModelLoader.DestroyOwnedResources(placed);
        UnityEngine.Object.Destroy(loaded.Root);
    }

    private static void TestStructureLoadSkinnedModelIntegration()
    {
        var tree = new InMemoryScenarioTree();
        tree.Add("Scenery/route.map", "BveTs Map 2.02:utf-8\n");
        string skinnedModelText =
            "xof 0303txt 0032\n" +
            "AnimTicksPerSecond { 60; } " +
            "Frame RootBone { " +
            "FrameTransformMatrix { " +
            "1;0;0;0; 0;1;0;0; 0;0;1;0; 5;0;0;1;; } " +
            "Frame MeshFrame { " +
            "FrameTransformMatrix { " +
            "1;0;0;0; 0;1;0;0; 0;0;1;0; 2;0;0;1;; } " +
            "Mesh SkinnedPart { 3; 0;0;0;, 1;0;0;, 0;1;0;; " +
            "1; 3; 0,1,2;; " +
            "XSkinMeshHeader { 2; 3; 2; } " +
            "SkinWeights { \"RootBone\"; 2; 0,2; 0.25,1.0; " +
            "1,0,0,0, 0,1,0,0, 0,0,1,0, 2,0,0,1;; } " +
            "SkinWeights { \"SecondBone\"; 1; 0; 0.75; " +
            "1,0,0,0, 0,1,0,0, 0,0,1,0, -3,0,0,1;; } } } } " +
            "Frame SecondBone { " +
            "FrameTransformMatrix { " +
            "1;0;0;0; 0;1;0;0; 0;0;1;0; 10;0;0;1;; } } " +
            "AnimationSet MoveBone { Animation { { RootBone } " +
            "AnimationKey { 2; 2; 0; 3; 5,0,0;; 60; 3; 6,0,0;;; } } }";
        tree.Add("Scenery/Skinned.x", skinnedModelText);

        var structureCatalog = new BveStructureLoadCatalog();
        structureCatalog.Declarations[7] = new BveStructureLoadDeclaration
        {
            Index = 7,
            ModelPath = "Skinned.x",
            SourcePath = "Scenery/route.map"
        };

        int createdBefore = UnityEngine.GameObject.CreatedInstances.Count;
        BveStructureModelLoadResult synchronous =
            BveStructureModelLoader.Load(structureCatalog, tree);
        Assert(synchronous != null && synchronous.IsValid &&
            synchronous.Models.ContainsKey(7) &&
            synchronous.Models[7].Count == 1,
            "Structure.Load did not import the skinned .x hierarchy: " +
            (synchronous == null ? "no result" :
                string.Join(" | ", synchronous.Diagnostics.ToArray())));

        UnityEngine.SkinnedMeshRenderer synchronousRenderer = null;
        UnityEngine.GameObject synchronousMeshObject = null;
        for (int i = createdBefore;
            i < UnityEngine.GameObject.CreatedInstances.Count; i++)
        {
            UnityEngine.GameObject candidate =
                UnityEngine.GameObject.CreatedInstances[i];
            if (candidate == null || candidate.name != "Structure 7 Mesh 0")
                continue;
            synchronousRenderer =
                candidate.GetComponent<UnityEngine.SkinnedMeshRenderer>();
            if (synchronousRenderer != null)
            {
                synchronousMeshObject = candidate;
                break;
            }
        }
        UnityEngine.GameObject synchronousRoot = synchronous.Models[7][0];
        BveXAnimationRuntime synchronousAnimation =
            synchronousRoot.GetComponent<BveXAnimationRuntime>();
        UnityEngine.Transform synchronousRootBone;
        Assert(synchronousRenderer != null &&
            synchronousRenderer.sharedMesh != null &&
            synchronousRenderer.sharedMesh.boneWeights.Length == 3 &&
            synchronousRenderer.bones.Length == 3 &&
            synchronousRenderer.rootBone == synchronousRoot.transform &&
            synchronousMeshObject != null &&
            synchronousMeshObject.GetComponent<UnityEngine.MeshRenderer>() != null &&
            !synchronousMeshObject.GetComponent<UnityEngine.MeshRenderer>().enabled,
            "Structure.Load did not create a root-relative SkinnedMeshRenderer");
        Assert(synchronousAnimation != null &&
            synchronousAnimation.IsInitialized &&
            synchronousAnimation.TryGetBoneTransform(
                "RootBone", out synchronousRootBone) &&
            synchronousAnimation.Evaluate(0, 30.0, out string syncDiagnostic) &&
            Math.Abs(synchronousRootBone.localPosition.x - 5.5f) < 1e-4f,
            "Structure.Load did not animate its skinning bone hierarchy: " +
            (synchronousAnimation == null
                ? "animation runtime missing" : synchronousAnimation.LastDiagnostic));
        UnityEngine.Object.Destroy(synchronous.Root);
        BveStructureModelLoader.DestroyOwnedResources(synchronous);

        // Incremental import must keep the skinned source Mesh as one chunk,
        // otherwise the bone array and per-vertex weights would be fragmented.
        BveStructureModelLoadResult incremental = null;
        int progress = 0, total = 0;
        System.Collections.IEnumerator incrementalOperation =
            BveStructureModelLoader.LoadIncrementally(
                structureCatalog, tree, null,
                delegate(int done, int maximum)
                {
                    progress = done;
                    total = maximum;
                },
                delegate(BveStructureModelLoadResult loaded)
                {
                    incremental = loaded;
                });
        int yields = 0;
        while (incrementalOperation.MoveNext()) yields++;
        Assert(incremental != null && incremental.IsValid &&
            incremental.Models.ContainsKey(7) &&
            incremental.Models[7].Count == 1 &&
            incremental.Meshes.Count == 1 &&
            yields >= 1 && progress == total && total == 1000,
            "incremental Structure.Load lost the skinned model or split its mesh: " +
            (incremental == null ? "no result" :
                string.Join(" | ", incremental.Diagnostics.ToArray())));

        UnityEngine.SkinnedMeshRenderer incrementalRenderer = null;
        UnityEngine.GameObject incrementalMeshObject = null;
        int incrementalStart = Math.Max(0,
            UnityEngine.GameObject.CreatedInstances.Count - 64);
        for (int i = incrementalStart;
            i < UnityEngine.GameObject.CreatedInstances.Count; i++)
        {
            UnityEngine.GameObject candidate =
                UnityEngine.GameObject.CreatedInstances[i];
            if (candidate == null || candidate.name != "Structure 7 Mesh 0")
                continue;
            UnityEngine.SkinnedMeshRenderer renderer =
                candidate.GetComponent<UnityEngine.SkinnedMeshRenderer>();
            if (renderer != null)
            {
                incrementalRenderer = renderer;
                incrementalMeshObject = candidate;
            }
        }
        BveXAnimationRuntime incrementalAnimation =
            incremental.Models[7][0].GetComponent<BveXAnimationRuntime>();
        UnityEngine.Transform incrementalRootBone;
        Assert(incrementalRenderer != null &&
            incrementalRenderer.sharedMesh != null &&
            incrementalRenderer.sharedMesh.boneWeights.Length == 3 &&
            incrementalMeshObject != null &&
            incrementalMeshObject.GetComponent<UnityEngine.MeshRenderer>() != null &&
            !incrementalMeshObject.GetComponent<UnityEngine.MeshRenderer>().enabled &&
            incrementalAnimation != null &&
            incrementalAnimation.TryGetBoneTransform(
                "RootBone", out incrementalRootBone) &&
            incrementalAnimation.Evaluate(0, 30.0, out string incrementalDiagnostic) &&
            Math.Abs(incrementalRootBone.localPosition.x - 5.5f) < 1e-4f,
            "incremental Structure.Load did not preserve skin weights or animate its bones: " +
            (incrementalAnimation == null
                ? "animation runtime missing" : incrementalAnimation.LastDiagnostic));
        UnityEngine.Object.Destroy(incremental.Root);
        BveStructureModelLoader.DestroyOwnedResources(incremental);

        // FreeObj uses the same model loader; verify that its conversion path
        // does not silently fall back to a static MeshRenderer.
        BveRouteDocument freeObjRoute = BveRouteTextParser.Parse(
            "Scenery/route.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Structure.FreeObj(9, \"Skinned.x\")\n");
        BveFreeObjCatalog freeObjCatalog =
            BveFreeObjParser.ParseDocument(freeObjRoute);
        Assert(freeObjCatalog.Declarations.ContainsKey(9),
            "FreeObj fixture declaration could not be parsed");
        BveStructureModelLoadResult freeObjLoaded =
            BveStructureModelLoader.Load(freeObjCatalog, tree);
        Assert(freeObjLoaded.IsValid &&
            freeObjLoaded.Models.ContainsKey(9) &&
            freeObjLoaded.Models[9].Count == 1,
            "FreeObj did not import the skinned .x model: " +
            string.Join(" | ", freeObjLoaded.Diagnostics.ToArray()));
        UnityEngine.SkinnedMeshRenderer freeObjRenderer = null;
        int freeObjStart = Math.Max(0,
            UnityEngine.GameObject.CreatedInstances.Count - 64);
        for (int i = freeObjStart;
            i < UnityEngine.GameObject.CreatedInstances.Count; i++)
        {
            UnityEngine.GameObject candidate =
                UnityEngine.GameObject.CreatedInstances[i];
            if (candidate == null || candidate.name != "Structure 9 Mesh 0")
                continue;
            freeObjRenderer =
                candidate.GetComponent<UnityEngine.SkinnedMeshRenderer>();
            if (freeObjRenderer != null) break;
        }
        Assert(freeObjRenderer != null &&
            freeObjRenderer.sharedMesh.boneWeights.Length == 3,
            "FreeObj did not use the skinned Structure model import path");
        UnityEngine.Object.Destroy(freeObjLoaded.Root);
        BveStructureModelLoader.DestroyOwnedResources(freeObjLoaded);
    }

    private static void TestStructureLoadTgaTextureIntegration()
    {
        var tree = new InMemoryScenarioTree();
        tree.Add("Scenery/route.map", "BveTs Map 2.02:utf-8\n");
        string platformModelText =
            "xof 0303txt 0032\n" +
            "Mesh PlatformLeft { " +
            "3; 0;0;0;, 1;0;0;, 0;1;0;; 1; 3; 0,1,2;; " +
            "MeshMaterialList { 1; 1; 0;; " +
            "Material PlatformMatLeft { 1;1;1;1;; 8; 0;0;0;; 0;0;0;; " +
            "TextureFilename { \"platform.tga\"; } } } } " +
            "Mesh PlatformRight { " +
            "3; 1;0;0;, 2;0;0;, 1;1;0;; 1; 3; 0,1,2;; " +
            "MeshMaterialList { 1; 1; 0;; " +
            "Material PlatformMatRight { 1;1;1;1;; 8; 0;0;0;; 0;0;0;; " +
            "TextureFilename { \"platform.tga\"; } } } }";
        tree.Add("Scenery/Platform.x", platformModelText);
        tree.AddBytes("Scenery/platform.tga", CreateTgaFixture(
            2, 1, 1, 32, 8, new byte[] { 0, 0, 255, 128 }));

        var catalog = new BveStructureLoadCatalog();
        catalog.Declarations[7] = new BveStructureLoadDeclaration
        {
            Index = 7,
            ModelPath = "Platform.x",
            SourcePath = "Scenery/route.map"
        };

        BveStructureModelLoadResult synchronous =
            BveStructureModelLoader.Load(catalog, tree);
        Assert(synchronous.IsValid &&
            synchronous.Models.ContainsKey(7) &&
            synchronous.Models[7].Count == 2 &&
            synchronous.Textures.Count == 1,
            "synchronous Structure.Load did not import multiple meshes with one shared TGA texture: " +
            string.Join(" | ", synchronous.Diagnostics.ToArray()));

        UnityEngine.Material leftMaterial =
            synchronous.Models[7][0].GetComponent<UnityEngine.MeshRenderer>().sharedMaterials[0];
        UnityEngine.Material rightMaterial =
            synchronous.Models[7][1].GetComponent<UnityEngine.MeshRenderer>().sharedMaterials[0];
        UnityEngine.Texture2D synchronousTexture =
            leftMaterial.mainTexture as UnityEngine.Texture2D;
        Assert(synchronousTexture != null &&
            object.ReferenceEquals(synchronousTexture, rightMaterial.mainTexture) &&
            object.ReferenceEquals(synchronousTexture, synchronous.Textures[0]) &&
            synchronousTexture.width == 1 && synchronousTexture.height == 1 &&
            Math.Abs(synchronousTexture.GetPixels()[0].r - 1f) < 0.01f &&
            Math.Abs(synchronousTexture.GetPixels()[0].a - 128f / 255f) < 0.01f &&
            synchronous.Models[7][0].GetComponent<UnityEngine.MeshRenderer>()
                .sharedMaterials[0].renderQueue == 3000,
            "Structure.Load did not resolve and share the decoded TGA texture across mesh materials");
        Assert(synchronous.Models[7][0].GetComponent<UnityEngine.MeshRenderer>()
                .sharedMaterials[0] != null &&
            synchronous.Models[7][0].GetComponent<UnityEngine.MeshRenderer>()
                .sharedMaterials[0].renderQueue == 3000,
            "synchronous TGA with measured alpha was not configured as transparent");
        Assert(leftMaterial.renderQueue == 3000 &&
            leftMaterial.GetTag("RenderType", false, "") == "Transparent" &&
            rightMaterial.renderQueue == 3000 &&
            rightMaterial.GetTag("RenderType", false, "") == "Transparent",
            "synchronous TGA alpha metadata was not applied to both mesh materials");

        UnityEngine.Object.Destroy(synchronous.Root);
        BveStructureModelLoader.DestroyOwnedResources(synchronous);

        BveStructureModelLoadResult incremental = null;
        int progress = 0;
        int total = 0;
        System.Collections.IEnumerator operation =
            BveStructureModelLoader.LoadIncrementally(
                catalog, tree, null,
                delegate(int done, int maximum)
                {
                    progress = done;
                    total = maximum;
                },
                delegate(BveStructureModelLoadResult result)
                {
                    incremental = result;
                });
        int yields = 0;
        while (operation.MoveNext()) yields++;

        Assert(incremental != null && incremental.IsValid &&
            incremental.Models.ContainsKey(7) &&
            incremental.Models[7].Count == 2 &&
            incremental.Textures.Count == 1 &&
            yields >= 3 && progress == total && total == 1000,
            "incremental Structure.Load did not import both meshes and preload one shared TGA texture: " +
            (incremental == null ? "no result" :
                string.Join(" | ", incremental.Diagnostics.ToArray())));

        UnityEngine.Material incrementalLeft =
            incremental.Models[7][0].GetComponent<UnityEngine.MeshRenderer>().sharedMaterials[0];
        UnityEngine.Material incrementalRight =
            incremental.Models[7][1].GetComponent<UnityEngine.MeshRenderer>().sharedMaterials[0];
        UnityEngine.Texture2D incrementalTexture =
            incrementalLeft.mainTexture as UnityEngine.Texture2D;
        Assert(incrementalTexture != null &&
            object.ReferenceEquals(incrementalTexture, incrementalRight.mainTexture) &&
            object.ReferenceEquals(incrementalTexture, incremental.Textures[0]) &&
            Math.Abs(incrementalTexture.GetPixels()[0].a - 128f / 255f) < 0.01f &&
            incrementalLeft.renderQueue == 3000 &&
            incrementalLeft.GetTag("RenderType", false, "") == "Transparent" &&
            incrementalRight.renderQueue == 3000 &&
            incrementalRight.GetTag("RenderType", false, "") == "Transparent" &&
            incremental.Models[7][0].GetComponent<UnityEngine.MeshRenderer>()
                .sharedMaterials[0] != null,
            "incremental Structure.Load did not bind shared TGA texture or retain its alpha transparency");

        UnityEngine.Object.Destroy(incremental.Root);
        BveStructureModelLoader.DestroyOwnedResources(incremental);

        // An opaque 32-bit TGA still has an attribute byte, but its decoded
        // alpha samples are fully opaque. Neither synchronous nor preloaded
        // incremental imports should force these materials into transparent blending.
        var opaqueTree = new InMemoryScenarioTree();
        opaqueTree.Add("Scenery/route.map", "BveTs Map 2.02:utf-8\n");
        opaqueTree.Add("Scenery/Platform.x", platformModelText);
        opaqueTree.AddBytes("Scenery/platform.tga", CreateTgaFixture(
            2, 1, 1, 32, 8, new byte[] { 0, 0, 255, 255 }));

        BveStructureModelLoadResult opaqueSynchronous =
            BveStructureModelLoader.Load(catalog, opaqueTree);
        Assert(opaqueSynchronous.IsValid &&
            opaqueSynchronous.Textures.Count == 1,
            "opaque TGA failed synchronous Structure.Load");
        for (int i = 0; i < opaqueSynchronous.Models[7].Count; i++)
        {
            UnityEngine.Material material = opaqueSynchronous.Models[7][i]
                .GetComponent<UnityEngine.MeshRenderer>().sharedMaterials[0];
            Assert(material.renderQueue != 3000 &&
                material.GetTag("RenderType", false, "") != "Transparent" &&
                object.ReferenceEquals(material.mainTexture, opaqueSynchronous.Textures[0]),
                "opaque TGA was incorrectly forced into transparent mode or lost its texture binding");
        }
        UnityEngine.Object.Destroy(opaqueSynchronous.Root);
        BveStructureModelLoader.DestroyOwnedResources(opaqueSynchronous);

        BveStructureModelLoadResult opaqueIncremental = null;
        System.Collections.IEnumerator opaqueOperation =
            BveStructureModelLoader.LoadIncrementally(
                catalog, opaqueTree, null, delegate { },
                delegate(BveStructureModelLoadResult value)
                {
                    opaqueIncremental = value;
                });
        while (opaqueOperation.MoveNext()) { }
        Assert(opaqueIncremental != null && opaqueIncremental.IsValid &&
            opaqueIncremental.Models[7].Count == 2 &&
            opaqueIncremental.Textures.Count == 1,
            "opaque TGA failed incremental Structure.Load");
        for (int i = 0; i < opaqueIncremental.Models[7].Count; i++)
        {
            UnityEngine.Material material = opaqueIncremental.Models[7][i]
                .GetComponent<UnityEngine.MeshRenderer>().sharedMaterials[0];
            Assert(material.renderQueue != 3000 &&
                material.GetTag("RenderType", false, "") != "Transparent",
                "opaque TGA was incorrectly forced into transparent mode by incremental cache fallback");
        }
        UnityEngine.Object.Destroy(opaqueIncremental.Root);
        BveStructureModelLoader.DestroyOwnedResources(opaqueIncremental);
    }

    private static byte[] CreateTgaFixture(
        byte imageType,
        ushort width,
        ushort height,
        byte pixelDepth,
        byte descriptor,
        byte[] imageData)
    {
        imageData = imageData ?? new byte[0];
        byte[] bytes = new byte[18 + imageData.Length];
        bytes[2] = imageType;
        bytes[12] = (byte)(width & 0xff);
        bytes[13] = (byte)(width >> 8);
        bytes[14] = (byte)(height & 0xff);
        bytes[15] = (byte)(height >> 8);
        bytes[16] = pixelDepth;
        bytes[17] = descriptor;
        Buffer.BlockCopy(imageData, 0, bytes, 18, imageData.Length);
        return bytes;
    }

    private static byte[] CreateBmpFixture()
    {
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write((ushort)0x4d42); // BM
            writer.Write((uint)62); // file size
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((uint)54); // pixel-data offset
            writer.Write((uint)40); // BITMAPINFOHEADER
            writer.Write(2); // width
            writer.Write(1); // bottom-up height
            writer.Write((ushort)1); // planes
            writer.Write((ushort)24); // bits per pixel
            writer.Write((uint)0); // BI_RGB
            writer.Write((uint)8); // padded row size
            writer.Write(2835);
            writer.Write(2835);
            writer.Write((uint)0);
            writer.Write((uint)0);
            // Pixel 0: red, pixel 1: green (BMP stores B,G,R).
            writer.Write(new byte[] { 0, 0, 255, 0, 255, 0, 0, 0 });
            writer.Flush();
            return stream.ToArray();
        }
    }

    private static byte[] CreateBmp8IndexedFixture(bool invalidIndex)
    {
        byte[] bytes = new byte[70];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        SetUInt32(bytes, 2, (uint)bytes.Length);
        SetUInt32(bytes, 10, 62);
        SetUInt32(bytes, 14, 40);
        SetUInt32(bytes, 18, 1);
        SetUInt32(bytes, 22, unchecked((uint)-2)); // top-down, two rows
        bytes[26] = 1;
        bytes[28] = 8;
        SetUInt32(bytes, 30, 0); // BI_RGB
        SetUInt32(bytes, 34, 8); // two padded rows
        SetUInt32(bytes, 46, 2); // two palette entries
        // Palette entry 0: red; entry 1: green. Reserved bytes are nonzero.
        bytes[54] = 0; bytes[55] = 0; bytes[56] = 255; bytes[57] = 127;
        bytes[58] = 0; bytes[59] = 255; bytes[60] = 0; bytes[61] = 63;
        bytes[62] = 1; // top row is green
        bytes[66] = invalidIndex ? (byte)2 : (byte)0; // bottom row is red
        return bytes;
    }

    private static byte[] CreateBmp1IndexedFixture()
    {
        // MSB-first pixels: palette indices 0,1,0,1,1. A five-pixel
        // row occupies four bytes after DWORD alignment.
        byte[] bytes = new byte[66];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        SetUInt32(bytes, 2, (uint)bytes.Length);
        SetUInt32(bytes, 10, 62);
        SetUInt32(bytes, 14, 40);
        SetUInt32(bytes, 18, 5);
        SetUInt32(bytes, 22, 1);
        bytes[26] = 1;
        bytes[28] = 1;
        SetUInt32(bytes, 30, 0); // BI_RGB
        SetUInt32(bytes, 34, 4);
        SetUInt32(bytes, 46, 2);
        // Palette entry 0: red; entry 1: green.
        bytes[56] = 255;
        bytes[59] = 255; bytes[60] = 0;
        bytes[62] = 0x58; // 01011000
        return bytes;
    }

    private static byte[] CreateBmp4IndexedFixture()
    {
        // Three pixels use palette indices 1, 2, 3. The final low nibble
        // and two row-padding bytes must not be treated as extra pixels.
        byte[] bytes = new byte[70 + 4];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        SetUInt32(bytes, 2, (uint)bytes.Length);
        SetUInt32(bytes, 10, 70);
        SetUInt32(bytes, 14, 40);
        SetUInt32(bytes, 18, 3);
        SetUInt32(bytes, 22, 1);
        bytes[26] = 1;
        bytes[28] = 4;
        SetUInt32(bytes, 30, 0); // BI_RGB
        SetUInt32(bytes, 34, 4);
        SetUInt32(bytes, 46, 4);
        // Palette entries: index 0 black, 1 red, 2 green, 3 blue.
        bytes[58] = 0; bytes[59] = 0; bytes[60] = 255;
        bytes[62] = 0; bytes[63] = 255; bytes[64] = 0;
        bytes[66] = 255; bytes[67] = 0; bytes[68] = 0;
        bytes[70] = 0x12;
        bytes[71] = 0x30;
        return bytes;
    }

    private static byte[] CreateBmp8RleFixture(bool truncateEndMarker)
    {
        // Bottom row: red, red, green, green (encoded runs).
        // Top row: green, red, green, red (absolute mode).
        byte[] pixelData = truncateEndMarker
            ? new byte[] { 2, 0, 2, 1, 0, 0, 0, 4, 1, 0, 1, 0, 0, 0 }
            : new byte[] { 2, 0, 2, 1, 0, 0, 0, 4, 1, 0, 1, 0, 0, 0, 0, 1 };
        byte[] bytes = new byte[62 + pixelData.Length];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        SetUInt32(bytes, 2, (uint)bytes.Length);
        SetUInt32(bytes, 10, 62);
        SetUInt32(bytes, 14, 40);
        SetUInt32(bytes, 18, 4);
        SetUInt32(bytes, 22, 2); // RLE8 requires bottom-up rows
        bytes[26] = 1;
        bytes[28] = 8;
        SetUInt32(bytes, 30, 1); // BI_RLE8
        SetUInt32(bytes, 34, (uint)pixelData.Length);
        SetUInt32(bytes, 46, 2);
        bytes[54] = 0; bytes[55] = 0; bytes[56] = 255; bytes[57] = 0;
        bytes[58] = 0; bytes[59] = 255; bytes[60] = 0; bytes[61] = 0;
        Array.Copy(pixelData, 0, bytes, 62, pixelData.Length);
        return bytes;
    }

    private static byte[] CreateBmp4RleFixture(bool truncateEndMarker)
    {
        // Bottom row: four alternating red/green pixels in encoded mode.
        // Top row: four green/red/green/red pixels in absolute mode.
        byte[] pixelData = truncateEndMarker
            ? new byte[] { 4, 0x01, 0, 0, 0, 4, 0x10, 0x10 }
            : new byte[] { 4, 0x01, 0, 0, 0, 4, 0x10, 0x10, 0, 1 };
        byte[] bytes = new byte[62 + pixelData.Length];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        SetUInt32(bytes, 2, (uint)bytes.Length);
        SetUInt32(bytes, 10, 62);
        SetUInt32(bytes, 14, 40);
        SetUInt32(bytes, 18, 4);
        SetUInt32(bytes, 22, 2); // RLE4 requires bottom-up rows
        bytes[26] = 1;
        bytes[28] = 4;
        SetUInt32(bytes, 30, 2); // BI_RLE4
        SetUInt32(bytes, 34, (uint)pixelData.Length);
        SetUInt32(bytes, 46, 2);
        // Palette entry 0 is red; entry 1 is green.
        bytes[56] = 255;
        bytes[58] = 0; bytes[59] = 255;
        Array.Copy(pixelData, 0, bytes, 62, pixelData.Length);
        return bytes;
    }

    private static byte[] CreateBmp16Rgb555Fixture()
    {
        byte[] bytes = new byte[58];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        SetUInt32(bytes, 2, (uint)bytes.Length);
        SetUInt32(bytes, 10, 54);
        SetUInt32(bytes, 14, 40);
        SetUInt32(bytes, 18, 1);
        SetUInt32(bytes, 22, 1);
        bytes[26] = 1; // planes
        bytes[28] = 16; // RGB555
        SetUInt32(bytes, 30, 0); // BI_RGB
        SetUInt32(bytes, 34, 4); // padded row size
        // Red=31, green=31, blue=0, reserved high bit=1.
        bytes[54] = 0xe0;
        bytes[55] = 0xff;
        return bytes;
    }

    private static byte[] CreateBmp16BitfieldFixture(bool invalidMask)
    {
        byte[] bytes = new byte[70];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        SetUInt32(bytes, 2, (uint)bytes.Length);
        SetUInt32(bytes, 10, 66);
        SetUInt32(bytes, 14, 40);
        SetUInt32(bytes, 18, 1);
        SetUInt32(bytes, 22, 1);
        bytes[26] = 1;
        bytes[28] = 16;
        SetUInt32(bytes, 30, 3); // BI_BITFIELDS
        SetUInt32(bytes, 34, 4);
        SetUInt32(bytes, 54, invalidMask ? 0x00010000u : 0xf800u);
        SetUInt32(bytes, 58, 0x07e0u);
        SetUInt32(bytes, 62, 0x001fu);
        bytes[66] = 0xff;
        bytes[67] = 0xff;
        return bytes;
    }

    private static byte[] CreateBmpAlphaBitfieldsFixture(
        bool embeddedMasks, byte alpha)
    {
        const int fileHeaderSize = 14;
        int dibSize = embeddedMasks ? 56 : 40;
        int maskBytes = embeddedMasks ? 0 : 16;
        int pixelOffset = fileHeaderSize + dibSize + maskBytes;
        byte[] bytes = new byte[pixelOffset + 4];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        SetUInt32(bytes, 2, (uint)bytes.Length);
        SetUInt32(bytes, 10, (uint)pixelOffset);
        SetUInt32(bytes, 14, (uint)dibSize);
        SetUInt32(bytes, 18, 1);
        SetUInt32(bytes, 22, 1);
        bytes[26] = 1; // planes
        bytes[28] = 32; // bits per pixel
        SetUInt32(bytes, 30, embeddedMasks ? 3u : 6u);
        SetUInt32(bytes, 34, 4); // image size
        int masks = 54;
        SetUInt32(bytes, masks, 0x00ff0000u);
        SetUInt32(bytes, masks + 4, 0x0000ff00u);
        SetUInt32(bytes, masks + 8, 0x000000ffu);
        SetUInt32(bytes, masks + 12, 0xff000000u);
        // BGRA in little-endian byte order: opaque green with requested alpha.
        SetUInt32(bytes, pixelOffset, ((uint)alpha << 24) | 0x0000ff00u);
        return bytes;
    }

    private static byte[] CreateMsZipXFixture(byte[] source, int blockSize)
    {
        if (source == null || source.Length < 16 || blockSize <= 0 || blockSize > 32768)
            throw new ArgumentException("Invalid MSZIP fixture source.");

        string originalFormat = Encoding.ASCII.GetString(source, 8, 4);
        string compressedFormat = originalFormat == "txt " ? "tzip" :
            originalFormat == "bin " ? "bzip" : null;
        if (compressedFormat == null)
            throw new ArgumentException("MSZIP fixture source must be txt or bin.");

        using (var output = new MemoryStream())
        using (var writer = new BinaryWriter(output))
        {
            writer.Write(Encoding.ASCII.GetBytes(
                Encoding.ASCII.GetString(source, 0, 8) + compressedFormat +
                Encoding.ASCII.GetString(source, 12, 4)));
            writer.Write((uint)source.Length);

            int position = 16;
            while (position < source.Length)
            {
                int count = Math.Min(blockSize, source.Length - position);
                byte[] compressed;
                using (var compressedStream = new MemoryStream())
                {
                    using (var deflater = new DeflateStream(
                        compressedStream, CompressionLevel.Optimal, true))
                        deflater.Write(source, position, count);
                    compressed = compressedStream.ToArray();
                }

                writer.Write((ushort)count);
                writer.Write((ushort)(compressed.Length + 2));
                writer.Write((byte)'C');
                writer.Write((byte)'K');
                writer.Write(compressed);
                position += count;
            }
            writer.Flush();
            return output.ToArray();
        }
    }

    private static byte[] CreateMsZipDictionaryFixture()
    {
        // The second block is a raw DEFLATE stream produced with the first
        // block as its preset dictionary. Its short output intentionally
        // refers backwards into the first block instead of carrying literals.
        byte[] phrase = Encoding.ASCII.GetBytes(
            "CommonBVETextureAndSceneryDictionary_");
        byte[] history = new byte[29600];
        history[0] = (byte)'/';
        history[1] = (byte)'*';
        for (int i = 2; i < history.Length; i++)
            history[i] = phrase[(i - 2) % phrase.Length];

        byte[] secondBlock = Encoding.ASCII.GetBytes(
            "CommonBVETextureAndSceneryDictionary_");
        byte[] meshTail = Encoding.ASCII.GetBytes(
            "*/Mesh CompressedDictionary { 3; 0;0;0;, 1;0;0;, 0;1;0;; " +
            "1; 3; 0,1,2;; }");
        byte[] secondOutput = new byte[phrase.Length * 20 + meshTail.Length];
        for (int i = 0; i < 20; i++)
            Buffer.BlockCopy(secondBlock, 0, secondOutput, i * phrase.Length,
                phrase.Length);
        Buffer.BlockCopy(meshTail, 0, secondOutput, phrase.Length * 20,
            meshTail.Length);

        // Generated as raw DEFLATE with zdict=history. The stream uses
        // distance references to bytes emitted by the previous MSZIP block.
        byte[] dictionaryDeflate = new byte[]
        {
            0x1b, 0x0d, 0xa5, 0x51, 0x45, 0xc3, 0x5d, 0x91,
            0x96, 0xbe, 0x6f, 0x6a, 0x71, 0x86, 0x02, 0x50,
            0x6d, 0x41, 0x51, 0x6a, 0x71, 0x71, 0x6a, 0x0a,
            0x42, 0x4e, 0xa1, 0x5a, 0xc1, 0xd8, 0x5a, 0xc1,
            0xc0, 0x1a, 0x04, 0x75, 0x14, 0x0c, 0xa1, 0xb4,
            0x81, 0x35, 0x88, 0x65, 0x0d, 0xe4, 0x83, 0x65,
            0x75, 0x0c, 0x75, 0x8c, 0x80, 0xbc, 0x5a, 0x00
        };

        using (var output = new MemoryStream())
        using (var writer = new BinaryWriter(output))
        {
            writer.Write(Encoding.ASCII.GetBytes("xof 0303tzip0032"));
            writer.Write((uint)(16 + history.Length + secondOutput.Length));

            byte[] firstCompressed;
            using (var compressed = new MemoryStream())
            {
                using (var deflater = new DeflateStream(
                    compressed, CompressionLevel.Optimal, true))
                    deflater.Write(history, 0, history.Length);
                firstCompressed = compressed.ToArray();
            }

            writer.Write((ushort)history.Length);
            writer.Write((ushort)(firstCompressed.Length + 2));
            writer.Write((byte)'C');
            writer.Write((byte)'K');
            writer.Write(firstCompressed);

            writer.Write((ushort)secondOutput.Length);
            writer.Write((ushort)(dictionaryDeflate.Length + 2));
            writer.Write((byte)'C');
            writer.Write((byte)'K');
            writer.Write(dictionaryDeflate);
            writer.Flush();
            return output.ToArray();
        }
    }

    private static byte[] CreateBinaryXFixture(
        bool doublePrecision, string meshName = "Mesh", Encoding nameEncoding = null)
    {
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write(Encoding.ASCII.GetBytes(
                doublePrecision ? "xof 0303bin 0064" : "xof 0303bin 0032"));
            writer.Write((ushort)1); // NAME: template type
            byte[] meshType = Encoding.UTF8.GetBytes("Mesh");
            writer.Write((uint)meshType.Length);
            writer.Write(meshType);
            writer.Write((ushort)1); // NAME: object instance name
            byte[] meshNameBytes = (nameEncoding ?? Encoding.UTF8).GetBytes(meshName);
            writer.Write((uint)meshNameBytes.Length);
            writer.Write(meshNameBytes);
            writer.Write((ushort)10); // {
            writer.Write((ushort)3); // INTEGER vertex count
            writer.Write((uint)3);
            writer.Write((ushort)7); // FLOAT_LIST vertex coordinates
            writer.Write((uint)9);
            double[] coordinates = { 0, 0, 0, 1, 0, 0, 0, 1, 0 };
            for (int i = 0; i < coordinates.Length; i++)
            {
                if (doublePrecision) writer.Write(coordinates[i]);
                else writer.Write((float)coordinates[i]);
            }
            writer.Write((ushort)3); // INTEGER face count
            writer.Write((uint)1);
            writer.Write((ushort)3); // INTEGER face vertex count
            writer.Write((uint)3);
            writer.Write((ushort)6); // INTEGER_LIST face indices
            writer.Write((uint)3);
            writer.Write((uint)0);
            writer.Write((uint)1);
            writer.Write((uint)2);
            writer.Write((ushort)11); // }
            writer.Flush();
            return stream.ToArray();
        }
    }

    private static void TestBveRuntimeMaterialShaderResource()
    {
        UnityEngine.Rendering.RenderPipelineAsset previousPipeline =
            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        var bundledShader = new UnityEngine.Shader
        {
            name = "BVE/VertexColorStandard"
        };
        try
        {
            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline = null;
            UnityEngine.Resources.SetForValidation(
                "BVE/BveVertexColorStandard", bundledShader);
            string diagnostic;
            UnityEngine.Shader selected =
                BveRuntimeMaterialUtility.FindCompatibleShader(out diagnostic);
            Assert(object.ReferenceEquals(selected, bundledShader) &&
                diagnostic.Contains("(Resources)"),
                "Built-in .x rendering did not prefer the bundled Resources shader");
        }
        finally
        {
            UnityEngine.Resources.SetForValidation(
                "BVE/BveVertexColorStandard", null);
            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline =
                previousPipeline;
        }
    }

    private static void TestXModelUnityMeshBuilder()
    {
        string fixture =
            "xof 0303txt 0032\n" +
            "Mesh Platform { 4; 0;0;0;, 1;0;0;, 1;1;0;, 0;1;0;; " +
            "1; 4; 0,1,2,3;; " +
            "MeshNormals { 4; 0;0;1;, 0;0;1;, 0;0;1;, 0;0;1;; " +
            "1; 4; 0,1,2,3;; } " +
            "MeshTextureCoords { 4; 0;0;, 1;0;, 1;1;, 0;1;; } " +
            "MeshVertexColors { 4; " +
            "0; 1;0;0;1;; 1; 0;1;0;1;; " +
            "2; 0;0;1;1;; 3; 1;1;1;0.5;; } " +
            "MeshMaterialList { 1; 1; 0;; " +
            "Material PlatformMat { 1;1;1;1;; 16; 0;0;0;; 0;0;0;; " +
            "TextureFilename { \"platform.dds\"; } } } }";
        BveXModel parsed = BveXModelParser.Parse(fixture);
        Assert(parsed.IsValid, "mesh builder fixture did not parse: " +
            string.Join(" | ", parsed.Diagnostics));

        // Vertex alpha written as 0 for every vertex (unused-alpha
        // exporter output) must not make the model invisible; a
        // partial zero keeps its fade meaning.
        BveXModel allZeroAlpha = BveXModelParser.Parse(
            fixture.Replace("0; 1;0;0;1;; 1; 0;1;0;1;;",
                    "0; 1;0;0;0;; 1; 0;1;0;0;;")
                .Replace("2; 0;0;1;1;; 3; 1;1;1;0.5;;",
                    "2; 0;0;1;0;; 3; 1;1;1;0;;"));
        Assert(allZeroAlpha.IsValid &&
            allZeroAlpha.Meshes[0].VertexColors.Count == 4 &&
            allZeroAlpha.Meshes[0].VertexColors.TrueForAll(
                delegate(BveXColor c) { return c.Alpha == 1f; }),
            "all-zero vertex alpha was not read back as opaque");
        BveXModel partialZeroAlpha = BveXModelParser.Parse(
            fixture.Replace("3; 1;1;1;0.5;;", "3; 1;1;1;0;;"));
        Assert(partialZeroAlpha.IsValid &&
            partialZeroAlpha.Meshes[0].VertexColors[3].Alpha == 0f &&
            partialZeroAlpha.Meshes[0].VertexColors[0].Alpha == 1f,
            "partial vertex alpha zero lost its fade meaning");

        BveXUnityMeshResult built = BveXUnityMeshBuilder.Build(
            parsed.Meshes[0], "Platform");
        Assert(built.IsValid && built.Mesh != null,
            "valid parsed .x mesh was not converted to Unity Mesh");
        Assert(built.Mesh.name == "Platform" &&
            built.Mesh.Vertices.Count == 4 &&
            built.Mesh.Uvs.Count == 4,
            "Unity mesh lost vertex or UV data");
        Assert(built.Mesh.Colors.Count == 4 &&
            built.Mesh.Colors[0].r > 0.99f &&
            built.Mesh.Colors[0].g < 0.01f &&
            built.Mesh.Colors[1].g > 0.99f &&
            built.Mesh.Colors[2].b > 0.99f &&
            Math.Abs(built.Mesh.Colors[3].a - 0.5f) < 1e-6,
            "Unity mesh did not preserve indexed .x vertex RGBA colors");
        // The source .x data stores Direct3D UVs (top-left origin).
        // The resulting Unity Mesh must have converted V to bottom-left origin.
        Assert(Math.Abs(built.Mesh.Uvs[0].x - 0f) < 1e-6 &&
            Math.Abs(built.Mesh.Uvs[0].y - 1f) < 1e-6 &&
            Math.Abs(built.Mesh.Uvs[1].x - 1f) < 1e-6 &&
            Math.Abs(built.Mesh.Uvs[1].y - 1f) < 1e-6 &&
            Math.Abs(built.Mesh.Uvs[2].x - 1f) < 1e-6 &&
            Math.Abs(built.Mesh.Uvs[2].y - 0f) < 1e-6 &&
            Math.Abs(built.Mesh.Uvs[3].x - 0f) < 1e-6 &&
            Math.Abs(built.Mesh.Uvs[3].y - 0f) < 1e-6,
            "DirectX .x UV V coordinates were not converted to Unity's bottom-left origin");
        Assert(built.Mesh.Normals.Count == 4,
            "Unity mesh did not preserve per-corner normals");

        // DirectX .x vertex RGBA alpha must activate blending even when the
        // material diffuse alpha and referenced texture are fully opaque.
        List<UnityEngine.Material> alphaMaterials;
        List<string> alphaDiagnostics;
        Assert(BveXUnityMaterialBuilder.TryBuild(
            parsed.Meshes[0], out alphaMaterials, out alphaDiagnostics) &&
            alphaMaterials.Count == 1 &&
            alphaMaterials[0].renderQueue == 3000 &&
            alphaMaterials[0].IsKeywordEnabled("_ALPHABLEND_ON"),
            ".x vertex-color alpha was not propagated to transparent material state");
        for (int colorIndex = 0;
            colorIndex < parsed.Meshes[0].VertexColors.Count; colorIndex++)
            parsed.Meshes[0].VertexColors[colorIndex].Alpha = 1f;
        List<UnityEngine.Material> opaqueMaterials;
        List<string> opaqueDiagnostics;
        Assert(BveXUnityMaterialBuilder.TryBuild(
            parsed.Meshes[0], out opaqueMaterials, out opaqueDiagnostics) &&
            opaqueMaterials.Count == 1 &&
            opaqueMaterials[0].renderQueue != 3000,
            "fully opaque .x vertex colors incorrectly forced transparent rendering");
        parsed.Meshes[0].VertexColors[3].Alpha = 0.5f;

        // Exercise the SRP branch with shader properties that differ from
        // Built-in Standard. URP uses _Surface/_Blend and _BaseMap/_BaseColor,
        // not Standard's _Mode/_MainTex/_Color controls.
        float[] savedVertexAlpha = new float[parsed.Meshes[0].VertexColors.Count];
        for (int colorIndex = 0;
            colorIndex < parsed.Meshes[0].VertexColors.Count; colorIndex++)
        {
            savedVertexAlpha[colorIndex] =
                parsed.Meshes[0].VertexColors[colorIndex].Alpha;
            parsed.Meshes[0].VertexColors[colorIndex].Alpha = 1f;
        }
        BveXMaterial urpSourceMaterial = parsed.Meshes[0].Materials[0];
        urpSourceMaterial.TextureHasTransparency = true;
        UnityEngine.Texture2D urpTexture = new UnityEngine.Texture2D(
            4, 4, UnityEngine.TextureFormat.RGBA32, false);
        var urpTextureBindings =
            new Dictionary<BveXMaterial, UnityEngine.Texture2D>
            {
                { urpSourceMaterial, urpTexture }
            };
        UnityEngine.Rendering.RenderPipelineAsset previousPipeline =
            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        float savedUrpSpecularRed = urpSourceMaterial.SpecularRed;
        float savedUrpSpecularGreen = urpSourceMaterial.SpecularGreen;
        float savedUrpSpecularBlue = urpSourceMaterial.SpecularBlue;
        urpSourceMaterial.SpecularRed = 0.2f;
        urpSourceMaterial.SpecularGreen = 0.3f;
        urpSourceMaterial.SpecularBlue = 0.4f;
        try
        {
            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline =
                new UnityEngine.Rendering.RenderPipelineAsset();
            List<UnityEngine.Material> urpMaterials;
            List<string> urpDiagnostics;
            Assert(BveXUnityMaterialBuilder.TryBuild(
                    parsed.Meshes[0], urpTextureBindings,
                    out urpMaterials, out urpDiagnostics) &&
                urpMaterials.Count == 1 &&
                urpMaterials[0].HasProperty("_Surface") &&
                !urpMaterials[0].HasProperty("_Mode") &&
                Math.Abs(urpMaterials[0].GetFloat("_Surface") - 1f) < 1e-6 &&
                Math.Abs(urpMaterials[0].GetFloat("_Blend")) < 1e-6 &&
                Math.Abs(urpMaterials[0].GetFloat("_SrcBlend") - 5f) < 1e-6 &&
                Math.Abs(urpMaterials[0].GetFloat("_DstBlend") - 10f) < 1e-6 &&
                Math.Abs(urpMaterials[0].GetFloat("_ZWrite")) < 1e-6 &&
                urpMaterials[0].renderQueue == 3000 &&
                urpMaterials[0].GetTag("RenderType", false, "") == "Transparent" &&
                urpMaterials[0].IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") &&
                Math.Abs(urpMaterials[0].GetFloat("_WorkflowMode")) < 1e-6 &&
                urpMaterials[0].IsKeywordEnabled("_SPECULAR_SETUP") &&
                Math.Abs(urpMaterials[0].GetColor("_SpecColor").r - 0.05f) < 1e-6 &&
                Math.Abs(urpMaterials[0].GetColor("_SpecColor").g - 0.075f) < 1e-6 &&
                Math.Abs(urpMaterials[0].GetColor("_SpecColor").b - 0.1f) < 1e-6 &&
                Math.Abs(urpMaterials[0].GetFloat("_Smoothness") -
                    BveXUnityMaterialBuilder.ConvertSpecularPowerToSmoothness(
                        urpSourceMaterial.Power)) < 1e-6 &&
                object.ReferenceEquals(urpMaterials[0].mainTexture, urpTexture) &&
                object.ReferenceEquals(
                    urpMaterials[0].GetTexture("_BaseMap"), urpTexture) &&
                Math.Abs(urpMaterials[0].GetColor("_BaseColor").r -
                    urpSourceMaterial.Red) < 1e-6,
                "URP material did not configure its surface, alpha, base color and BaseMap properties");
            for (int materialIndex = 0; materialIndex < urpMaterials.Count; materialIndex++)
                UnityEngine.Object.Destroy(urpMaterials[materialIndex]);
        }
        finally
        {
            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline =
                previousPipeline;
            urpSourceMaterial.SpecularRed = savedUrpSpecularRed;
            urpSourceMaterial.SpecularGreen = savedUrpSpecularGreen;
            urpSourceMaterial.SpecularBlue = savedUrpSpecularBlue;
            urpSourceMaterial.TextureHasTransparency = false;
            for (int colorIndex = 0;
                colorIndex < parsed.Meshes[0].VertexColors.Count; colorIndex++)
                parsed.Meshes[0].VertexColors[colorIndex].Alpha =
                    savedVertexAlpha[colorIndex];
        }
        UnityEngine.Object.Destroy(urpTexture);

        // Imported DirectX normals may not be unit length. Normalize them
        // before passing them to Unity's lighting pipeline.
        parsed.Meshes[0].Normals[0].Z = 2f;
        BveXUnityMeshResult normalizedNormals =
            BveXUnityMeshBuilder.Build(parsed.Meshes[0], "Normalized Normals");
        Assert(normalizedNormals.IsValid &&
            Math.Abs(normalizedNormals.Mesh.Normals[0].z - 1f) < 1e-6,
            "non-unit DirectX vertex normal was not normalized");
        parsed.Meshes[0].Normals[0].Z = 1f;
        parsed.Meshes[0].Normals[0].X = 0f;
        parsed.Meshes[0].Normals[0].Y = 0f;
        parsed.Meshes[0].Normals[0].Z = 0f;
        BveXUnityMeshResult zeroNormal =
            BveXUnityMeshBuilder.Build(parsed.Meshes[0], "Zero Normal");
        Assert(!zeroNormal.IsValid &&
            zeroNormal.Diagnostics.Exists(d => d.Contains("長さゼロ")),
            "zero-length DirectX vertex normal was silently accepted");
        parsed.Meshes[0].Normals[0].Z = 1f;

        List<BveXVector3> savedNormals = parsed.Meshes[0].Normals;
        parsed.Meshes[0].Normals = null;
        BveXUnityMeshResult missingNormalData =
            BveXUnityMeshBuilder.Build(parsed.Meshes[0], "Missing Normal Data");
        Assert(!missingNormalData.IsValid &&
            missingNormalData.Diagnostics.Exists(d => d.Contains("法線データ本体")),
            "mesh conversion did not diagnose missing MeshNormals data");
        parsed.Meshes[0].Normals = savedNormals;

        Assert(built.Mesh.subMeshCount == 1 &&
            built.Mesh.SubmeshTriangles[0].Count == 6,
            "quad was not emitted as two triangles in its material submesh");

        // A DirectX MeshMaterialList assigns each polygon to its own material.
        // Verify parser order, Unity submesh order and renderer material order together.
        string multiMaterialFixture =
            "xof 0303txt 0032\n" +
            "Mesh MultiMaterial { " +
            "6; 0;0;0;, 1;0;0;, 0;1;0;, 2;0;0;, 3;0;0;, 2;1;0;; " +
            "2; 3; 0,1,2;, 3; 3,4,5;; " +
            "MeshMaterialList { 2; 2; 0,1;; " +
            "Material RedMat { 1;0;0;1;; 8; 0;0;0;; 0;0;0;; " +
            "TextureFilename { \"red.png\"; } } " +
            "Material BlueMat { 0;0;1;1;; 8; 0;0;0;; 0;0;0;; " +
            "TextureFilename { \"blue.png\"; } } } }";
        BveXModel multiMaterialModel =
            BveXModelParser.Parse(multiMaterialFixture);
        Assert(multiMaterialModel.IsValid &&
            multiMaterialModel.Meshes[0].Materials.Count == 2 &&
            multiMaterialModel.Meshes[0].FaceMaterialIndices.Count == 2 &&
            multiMaterialModel.Meshes[0].FaceMaterialIndices[0] == 0 &&
            multiMaterialModel.Meshes[0].FaceMaterialIndices[1] == 1 &&
            multiMaterialModel.Meshes[0].Materials[0].TextureFilename == "red.png" &&
            multiMaterialModel.Meshes[0].Materials[1].TextureFilename == "blue.png",
            "two-material .x MeshMaterialList was not parsed in source order");
        BveXUnityMeshResult multiMaterialMesh = BveXUnityMeshBuilder.Build(
            multiMaterialModel.Meshes[0], "MultiMaterial");
        Assert(multiMaterialMesh.IsValid &&
            multiMaterialMesh.Mesh.subMeshCount == 2 &&
            multiMaterialMesh.Mesh.SubmeshTriangles[0].Count == 3 &&
            multiMaterialMesh.Mesh.SubmeshTriangles[1].Count == 3,
            "faces were not assigned to their respective material submeshes");
        BveXUnityModelResult multiMaterialObject =
            BveXUnityModelFactory.Create(
                multiMaterialModel.Meshes[0], "MultiMaterial Object");
        Assert(multiMaterialObject.IsValid &&
            multiMaterialObject.GameObject != null &&
            multiMaterialObject.Materials.Count == 2,
            "two-material .x mesh did not create a Unity model object");
        UnityEngine.MeshRenderer multiMaterialRenderer =
            multiMaterialObject.GameObject.GetComponent<UnityEngine.MeshRenderer>();
        Assert(multiMaterialRenderer != null &&
            multiMaterialRenderer.sharedMaterials.Length == 2 &&
            multiMaterialRenderer.sharedMaterials[0].name == "RedMat" &&
            multiMaterialRenderer.sharedMaterials[1].name == "BlueMat",
            "Unity renderer material slots did not preserve DirectX material order");

        List<UnityEngine.Material> materials;
        List<string> materialDiagnostics;

        // URP Lit reads its diffuse texture from _BaseMap. Assigning only
        // Material.mainTexture can leave this slot unset on some shader paths.
        UnityEngine.Texture2D resolvedTexture =
            new UnityEngine.Texture2D(4, 4,
                UnityEngine.TextureFormat.RGBA32, false);
        UnityEngine.Material urpMaterial = new UnityEngine.Material(
            UnityEngine.Shader.Find("Universal Render Pipeline/Lit"));
        Assert(BveXUnityMaterialBuilder.ApplyResolvedTexture(
                urpMaterial, resolvedTexture) &&
            object.ReferenceEquals(urpMaterial.mainTexture, resolvedTexture) &&
            object.ReferenceEquals(urpMaterial.GetTexture("_BaseMap"), resolvedTexture) &&
            !BveXUnityMaterialBuilder.ApplyResolvedTexture(null, resolvedTexture) &&
            !BveXUnityMaterialBuilder.ApplyResolvedTexture(urpMaterial, null),
            ".x texture binding did not populate URP _BaseMap and mainTexture safely");

        Assert(BveXUnityMaterialBuilder.TryBuild(
            parsed.Meshes[0], out materials, out materialDiagnostics),
            "valid .x diffuse material was not converted");
        Assert(materials.Count == 1 &&
            materials[0].name == "PlatformMat" &&
            Math.Abs(materials[0].color.r - 1f) < 1e-6 &&
            Math.Abs(materials[0].color.a - 1f) < 1e-6,
            "diffuse material name or RGBA values were not preserved");
        // The BVE shader reads the named _Color property; it must be
        // set explicitly, not only through the Material.color alias,
        // and texture binding must pin scale/offset to identity so
        // samples cannot collapse onto one texel.
        Assert(Math.Abs(materials[0].GetColor("_Color").r - 1f) < 1e-6 &&
            Math.Abs(materials[0].GetColor("_Color").a - 1f) < 1e-6,
            "material builder did not set the named _Color property");
        urpMaterial.mainTextureScale = new UnityEngine.Vector2(0f, 0f);
        urpMaterial.mainTextureOffset = new UnityEngine.Vector2(0.5f, 0.5f);
        Assert(BveXUnityMaterialBuilder.ApplyResolvedTexture(
                urpMaterial, resolvedTexture) &&
            Math.Abs(urpMaterial.mainTextureScale.x - 1f) < 1e-6 &&
            Math.Abs(urpMaterial.mainTextureScale.y - 1f) < 1e-6 &&
            Math.Abs(urpMaterial.mainTextureOffset.x) < 1e-6 &&
            Math.Abs(urpMaterial.mainTextureOffset.y) < 1e-6,
            "texture binding did not reset main texture scale/offset");
        Assert(materialDiagnostics.Count == 0,
            "material builder reported a texture limitation now handled by the structure loader");

        // DirectX diffuse alpha must activate Standard's transparent render
        // path; merely copying Color.a leaves Unity's default Opaque mode.
        parsed.Meshes[0].Materials[0].Alpha = 0.35f;
        Assert(BveXUnityMaterialBuilder.TryBuild(
            parsed.Meshes[0], out materials, out materialDiagnostics) &&
            Math.Abs(materials[0].color.a - 0.35f) < 1e-6 &&
            Math.Abs(materials[0].GetFloat("_Mode") - 3f) < 1e-6 &&
            Math.Abs(materials[0].GetFloat("_SrcBlend") - 5f) < 1e-6 &&
            Math.Abs(materials[0].GetFloat("_DstBlend") - 10f) < 1e-6 &&
            Math.Abs(materials[0].GetFloat("_ZWrite")) < 1e-6 &&
            materials[0].renderQueue == 3000 &&
            materials[0].GetTag("RenderType", false, "") == "Transparent" &&
            materials[0].IsKeywordEnabled("_ALPHABLEND_ON"),
            "DirectX diffuse alpha did not configure Unity Standard transparency");
        parsed.Meshes[0].Materials[0].Alpha = 1f;

        // An opaque diffuse material can still reference a PNG/DDS with
        // transparent texels. The material must use alpha blending too.
        parsed.Meshes[0].Materials[0].TextureHasTransparency = true;
        Assert(BveXUnityMaterialBuilder.TryBuild(
            parsed.Meshes[0], out materials, out materialDiagnostics) &&
            Math.Abs(materials[0].color.a - 1f) < 1e-6 &&
            Math.Abs(materials[0].GetFloat("_Mode") - 3f) < 1e-6 &&
            materials[0].renderQueue == 3000 &&
            materials[0].IsKeywordEnabled("_ALPHABLEND_ON"),
            "texture transparency did not configure alpha blending for an otherwise opaque .x material");
        parsed.Meshes[0].Materials[0].TextureHasTransparency = false;

        Assert(Math.Abs(materials[0].GetFloat("_Glossiness") -
            BveXUnityMaterialBuilder.ConvertSpecularPowerToSmoothness(16f)) < 1e-6 &&
            materials[0].GetColor("_SpecColor").r == 0f &&
            materials[0].GetColor("_EmissionColor").r == 0f,
            "DirectX specular power or color channels were not mapped to Unity material properties");
        Assert(BveXUnityMaterialBuilder.ConvertSpecularPowerToSmoothness(0f) == 0f &&
            BveXUnityMaterialBuilder.ConvertSpecularPowerToSmoothness(float.NaN) == 0f &&
            BveXUnityMaterialBuilder.ConvertSpecularPowerToSmoothness(float.PositiveInfinity) == 0f &&
            BveXUnityMaterialBuilder.ConvertSpecularPowerToSmoothness(float.MaxValue) <= 1f,
            "specular power conversion did not safely clamp invalid or extreme values");

        parsed.Meshes[0].Materials[0].SpecularRed = 0.25f;
        parsed.Meshes[0].Materials[0].SpecularGreen = 0.5f;
        parsed.Meshes[0].Materials[0].SpecularBlue = 0.75f;
        parsed.Meshes[0].Materials[0].EmissiveRed = 0.1f;
        parsed.Meshes[0].Materials[0].EmissiveGreen = 0.2f;
        parsed.Meshes[0].Materials[0].EmissiveBlue = 0.3f;
        Assert(BveXUnityMaterialBuilder.TryBuild(
            parsed.Meshes[0], out materials, out materialDiagnostics) &&
            Math.Abs(materials[0].GetColor("_SpecColor").g - 0.125f) < 1e-6 &&
            Math.Abs(materials[0].GetColor("_EmissionColor").b - 0.3f) < 1e-6 &&
            materials[0].IsKeywordEnabled("_EMISSION"),
            "DirectX specular color or emissive color was not applied to Unity material");
        parsed.Meshes[0].Materials[0].SpecularRed = 0f;
        parsed.Meshes[0].Materials[0].SpecularGreen = 0f;
        parsed.Meshes[0].Materials[0].SpecularBlue = 0f;
        parsed.Meshes[0].Materials[0].EmissiveRed = 0f;
        parsed.Meshes[0].Materials[0].EmissiveGreen = 0f;
        parsed.Meshes[0].Materials[0].EmissiveBlue = 0f;

        BveXUnityModelResult modelObject = BveXUnityModelFactory.Create(
            parsed.Meshes[0], "Platform Object");
        Assert(modelObject.IsValid && modelObject.GameObject != null &&
            modelObject.Mesh != null && modelObject.Materials.Count == 1,
            "parsed .x mesh and diffuse material were not connected to a Unity object");
        Assert(modelObject.Diagnostics.Count == 0,
            "Unity model factory retained an obsolete texture limitation diagnostic");

        // Multi-mesh .x files must become one model root with their Frame
        // ancestry retained. Parser-baked geometry is parented under identity
        // Frame nodes so its accumulated transform is not applied twice.
        BveXMesh frameMeshA = new BveXMesh
        {
            Name = "FrameMeshA",
            FramePath = "FrameA",
            Vertices = parsed.Meshes[0].Vertices,
            Faces = parsed.Meshes[0].Faces,
            Normals = parsed.Meshes[0].Normals,
            FaceNormals = parsed.Meshes[0].FaceNormals,
            TextureCoordinates = parsed.Meshes[0].TextureCoordinates,
            VertexColors = parsed.Meshes[0].VertexColors,
            Materials = parsed.Meshes[0].Materials,
            FaceMaterialIndices = parsed.Meshes[0].FaceMaterialIndices
        };
        BveXMesh frameMeshB = new BveXMesh
        {
            Name = "FrameMeshB",
            FramePath = "FrameA/FrameB",
            Vertices = parsed.Meshes[0].Vertices,
            Faces = parsed.Meshes[0].Faces,
            Normals = parsed.Meshes[0].Normals,
            FaceNormals = parsed.Meshes[0].FaceNormals,
            TextureCoordinates = parsed.Meshes[0].TextureCoordinates,
            VertexColors = parsed.Meshes[0].VertexColors,
            Materials = parsed.Meshes[0].Materials,
            FaceMaterialIndices = parsed.Meshes[0].FaceMaterialIndices
        };
        var framedModel = new BveXModel { IsValid = true };
        framedModel.Frames.Add(new BveXFrame
        {
            Name = "FrameA",
            ParentName = string.Empty
        });
        framedModel.Frames.Add(new BveXFrame
        {
            Name = "FrameB",
            ParentName = "FrameA"
        });
        framedModel.Meshes.Add(frameMeshA);
        framedModel.Meshes.Add(frameMeshB);
        int createdBeforeFramedModel = UnityEngine.GameObject.CreatedInstances.Count;
        BveXUnityModelResult framedObject = BveXUnityModelFactory.Create(
            framedModel, "Framed Multi Mesh");
        Assert(framedObject.IsValid && framedObject.GameObject != null &&
            framedObject.Meshes.Count == 2 &&
            framedObject.Mesh == framedObject.Meshes[0],
            "multi-mesh .x model was not assembled under one root");
        UnityEngine.GameObject frameAObject = null;
        UnityEngine.GameObject frameBObject = null;
        UnityEngine.GameObject meshAObject = null;
        UnityEngine.GameObject meshBObject = null;
        for (int i = createdBeforeFramedModel;
            i < UnityEngine.GameObject.CreatedInstances.Count; i++)
        {
            UnityEngine.GameObject created =
                UnityEngine.GameObject.CreatedInstances[i];
            if (created.name == "FrameA") frameAObject = created;
            else if (created.name == "FrameB") frameBObject = created;
            else if (created.name == "FrameMeshA") meshAObject = created;
            else if (created.name == "FrameMeshB") meshBObject = created;
        }
        Assert(frameAObject != null && frameBObject != null &&
            meshAObject != null && meshBObject != null &&
            object.ReferenceEquals(frameAObject.transform.parent,
                framedObject.GameObject.transform) &&
            object.ReferenceEquals(frameBObject.transform.parent,
                frameAObject.transform) &&
            object.ReferenceEquals(meshAObject.transform.parent,
                frameAObject.transform) &&
            object.ReferenceEquals(meshBObject.transform.parent,
                frameBObject.transform),
            "multi-mesh .x Frame ancestry or mesh attachment was not preserved");

        // A concave L-shaped face must be triangulated without the
        // overlapping/outside triangles produced by a simple fan split.
        var concave = new BveXMesh();
        concave.Name = "Concave";
        concave.Vertices.Add(new BveXVector3 { X = 0f, Y = 0f, Z = 0f });
        concave.Vertices.Add(new BveXVector3 { X = 2f, Y = 0f, Z = 0f });
        concave.Vertices.Add(new BveXVector3 { X = 2f, Y = 1f, Z = 0f });
        concave.Vertices.Add(new BveXVector3 { X = 1f, Y = 0.5f, Z = 0f });
        concave.Vertices.Add(new BveXVector3 { X = 0f, Y = 1f, Z = 0f });
        concave.Faces.Add(new[] { 0, 1, 2, 3, 4 });
        BveXUnityMeshResult concaveResult =
            BveXUnityMeshBuilder.Build(concave, "Concave");
        Assert(concaveResult.IsValid &&
            concaveResult.Mesh.SubmeshTriangles[0].Count == 9,
            "concave .x polygon was not split into three triangles");
        double triangleArea = 0.0;
        List<int> concaveIndices = concaveResult.Mesh.SubmeshTriangles[0];
        for (int i = 0; i < concaveIndices.Count; i += 3)
        {
            UnityEngine.Vector3 a = concaveResult.Mesh.Vertices[concaveIndices[i]];
            UnityEngine.Vector3 b = concaveResult.Mesh.Vertices[concaveIndices[i + 1]];
            UnityEngine.Vector3 c = concaveResult.Mesh.Vertices[concaveIndices[i + 2]];
            triangleArea += Math.Abs(((double)b.x - a.x) * (c.y - a.y) -
                ((double)b.y - a.y) * (c.x - a.x)) * 0.5;
        }
        Assert(Math.Abs(triangleArea - 1.5) < 1e-6,
            "concave polygon triangulation changed the source polygon area");
        concave.Faces[0] = new[] { 4, 3, 2, 1, 0 };
        BveXUnityMeshResult reversedConcave =
            BveXUnityMeshBuilder.Build(concave, "Reversed Concave");
        Assert(reversedConcave.IsValid &&
            reversedConcave.Mesh.SubmeshTriangles[0].Count == 9,
            "reversed-winding concave polygon could not be triangulated");
        concave.Faces[0] = new[] { 0, 1, 2, 1, 4 };
        BveXUnityMeshResult degenerateConcave =
            BveXUnityMeshBuilder.Build(concave, "Invalid Concave");
        Assert(!degenerateConcave.IsValid &&
            degenerateConcave.Diagnostics.Count > 0,
            "degenerate concave polygon was accepted");

        parsed.Meshes[0].Materials[0].Red = float.NaN;
        Assert(!BveXUnityMaterialBuilder.TryBuild(
            parsed.Meshes[0], out materials, out materialDiagnostics) &&
            materials.Count == 0 && materialDiagnostics.Count > 0,
            "non-finite diffuse material value was accepted");
        parsed.Meshes[0].Materials[0].Red = 1f;

        // Reject non-finite lighting values as well as diffuse color values:
        // otherwise NaN can reach Unity shader properties and diverge by device.
        float[] invalidLightingValues = {
            float.NaN, float.PositiveInfinity, float.NegativeInfinity
        };
        for (int invalidIndex = 0;
            invalidIndex < invalidLightingValues.Length; invalidIndex++)
        {
            float invalidValue = invalidLightingValues[invalidIndex];
            parsed.Meshes[0].Materials[0].Power = invalidValue;
            Assert(!BveXUnityMaterialBuilder.TryBuild(
                parsed.Meshes[0], out materials, out materialDiagnostics) &&
                materials.Count == 0,
                "non-finite DirectX specular power was accepted");
            parsed.Meshes[0].Materials[0].Power = 16f;

            parsed.Meshes[0].Materials[0].SpecularGreen = invalidValue;
            Assert(!BveXUnityMaterialBuilder.TryBuild(
                parsed.Meshes[0], out materials, out materialDiagnostics) &&
                materials.Count == 0,
                "non-finite DirectX specular color was accepted");
            parsed.Meshes[0].Materials[0].SpecularGreen = 0f;

            parsed.Meshes[0].Materials[0].EmissiveBlue = invalidValue;
            Assert(!BveXUnityMaterialBuilder.TryBuild(
                parsed.Meshes[0], out materials, out materialDiagnostics) &&
                materials.Count == 0,
                "non-finite DirectX emissive color was accepted");
            parsed.Meshes[0].Materials[0].EmissiveBlue = 0f;
        }

        parsed.Meshes[0].FaceMaterialIndices[0] = 4;
        BveXUnityMeshResult invalid = BveXUnityMeshBuilder.Build(
            parsed.Meshes[0], "Invalid");
        Assert(!invalid.IsValid && invalid.Mesh == null &&
            invalid.Diagnostics.Count > 0,
            "out-of-range face material index was accepted");

        BveXUnityMeshResult missing = BveXUnityMeshBuilder.Build(null, "Missing");
        Assert(!missing.IsValid && missing.Diagnostics.Count > 0,
            "null source mesh was accepted");
    }


    private static void TestTrackRibbonMeshBuilder()
    {
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 20.0 }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(0, states, 10.0, out geometry),
            "track ribbon fixture geometry could not be built");

        UnityEngine.Mesh mesh;
        string diagnostic;
        const float railHeadWidth = 0.07f;
        Assert(BveTrackRibbonMeshBuilder.TryBuild(
            geometry, 1.067f, railHeadWidth, out mesh, out diagnostic),
            "valid rail geometry was not converted to a profiled render mesh: " + diagnostic);
        int expectedVertices = geometry.Samples.Count * 24;
        int expectedTriangles = (geometry.Samples.Count - 1) * 144;
        Assert(mesh != null && mesh.Vertices.Count == expectedVertices,
            "profiled rail mesh does not contain 12 cross-section points for each of two rails at every sample");
        Assert(mesh.subMeshCount == 1 &&
            mesh.SubmeshTriangles[0].Count == expectedTriangles,
            "rail-head, web and foot cross-sections were not connected into continuous faces");
        Assert(mesh.Uvs.Count == mesh.Vertices.Count,
            "profiled rails did not provide UV coordinates for every cross-section point");

        float headDx = mesh.Vertices[6].x - mesh.Vertices[5].x;
        float headDy = mesh.Vertices[6].y - mesh.Vertices[5].y;
        float headDz = mesh.Vertices[6].z - mesh.Vertices[5].z;
        float headWidth = (float)Math.Sqrt(
            headDx * headDx + headDy * headDy + headDz * headDz);
        float footDx = mesh.Vertices[11].x - mesh.Vertices[0].x;
        float footDy = mesh.Vertices[11].y - mesh.Vertices[0].y;
        float footDz = mesh.Vertices[11].z - mesh.Vertices[0].z;
        float footWidth = (float)Math.Sqrt(
            footDx * footDx + footDy * footDy + footDz * footDz);
        float gaugeDx = mesh.Vertices[12].x - mesh.Vertices[0].x;
        float gaugeDy = mesh.Vertices[12].y - mesh.Vertices[0].y;
        float gaugeDz = mesh.Vertices[12].z - mesh.Vertices[0].z;
        float railCenterSeparation = (float)Math.Sqrt(
            gaugeDx * gaugeDx + gaugeDy * gaugeDy + gaugeDz * gaugeDz);
        Assert(Math.Abs(headWidth - railHeadWidth) < 1e-5f &&
            footWidth > headWidth &&
            Math.Abs(railCenterSeparation - (float)geometry.Samples[0].Gauge) < 1e-4f,
            "rail cross-section did not create a narrow head, wider foot and gauge-correct two-rail spacing");
        Assert(Math.Abs(mesh.Vertices[5].y -
                ((float)geometry.Samples[0].Position.Y + 0.16f)) < 1e-5f &&
            mesh.Vertices[0].y < mesh.Vertices[5].y,
            "rail head and foot heights were not extruded around the rail alignment");
        Assert(Math.Abs(mesh.Uvs[mesh.Uvs.Count - 1].y - 2f) < 1e-5f,
            "rail longitudinal UVs did not repeat once per ten metres");

        Assert(!BveTrackRibbonMeshBuilder.TryBuild(
            geometry, 0f, railHeadWidth, out mesh, out diagnostic) &&
            mesh == null && !string.IsNullOrEmpty(diagnostic),
            "invalid gauge was accepted by the track mesh builder");

        BveRouteVector3 originalNormal = geometry.Samples[0].Normal;
        geometry.Samples[0].Normal = new BveRouteVector3(
            double.NaN, originalNormal.Y, originalNormal.Z);
        Assert(!BveTrackRibbonMeshBuilder.TryBuild(
            geometry, 1.067f, railHeadWidth, out mesh, out diagnostic) &&
            mesh == null && diagnostic.Contains("方向ベクトル"),
            "non-finite rail normal was accepted by the track mesh builder");
        geometry.Samples[0].Normal = originalNormal;

        BveRouteVector3 originalBinormal = geometry.Samples[0].Binormal;
        geometry.Samples[0].Binormal = new BveRouteVector3(0.0, 0.0, 0.0);
        Assert(!BveTrackRibbonMeshBuilder.TryBuild(
            geometry, 1.067f, railHeadWidth, out mesh, out diagnostic) &&
            mesh == null && diagnostic.Contains("ゼロ"),
            "zero rail binormal was accepted by the track mesh builder");
        geometry.Samples[0].Binormal = originalBinormal;

        BveRouteVector3 originalPosition = geometry.Samples[0].Position;
        geometry.Samples[0].Position = new BveRouteVector3(
            1e100, originalPosition.Y, originalPosition.Z);
        Assert(!BveTrackRibbonMeshBuilder.TryBuild(
            geometry, 1.067f, railHeadWidth, out mesh, out diagnostic) &&
            mesh == null && diagnostic.Contains("floatで表現できない"),
            "out-of-range double rail position was accepted by Unity mesh builder");
        geometry.Samples[0].Position = originalPosition;

        double originalTrackPosition = geometry.Samples[0].TrackPosition;
        geometry.Samples[0].TrackPosition = 1e100;
        Assert(!BveTrackRibbonMeshBuilder.TryBuild(
            geometry, 1.067f, railHeadWidth, out mesh, out diagnostic) &&
            mesh == null && diagnostic.Contains("floatで表現できない"),
            "out-of-range track distance was accepted for rail UV conversion");
        geometry.Samples[0].TrackPosition = originalTrackPosition;

        Assert(BveTrackRibbonMeshBuilder.TryBuild(
            geometry, 1.067f, railHeadWidth, out mesh, out diagnostic),
            "restored valid rail frame could not be rendered: " + diagnostic);
    }


    private static void TestTrackSleeperMeshBuilder()
    {
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 12.0 }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(0, states, 2.0, out geometry),
            "sleeper fixture rail geometry could not be built");

        UnityEngine.Mesh mesh;
        string diagnostic;
        Assert(BveTrackSleeperMeshBuilder.TryBuild(
            geometry, 0.6f, 1.067f, 0.24f, 0.14f, out mesh, out diagnostic),
            "valid sleeper mesh was not generated: " + diagnostic);
        Assert(mesh != null && mesh.Vertices.Count > 0 &&
            mesh.Vertices.Count % 8 == 0,
            "sleeper mesh does not contain complete eight-corner blocks");
        Assert(mesh.subMeshCount == 1 &&
            mesh.SubmeshTriangles[0].Count == mesh.Vertices.Count / 8 * 36,
            "sleeper mesh box faces were not fully triangulated");
        Assert(Math.Abs(mesh.Vertices[1].y) < 1e-5f &&
            Math.Abs(mesh.Vertices[0].y + 0.14f) < 1e-5f,
            "sleeper top was not aligned with the rail foot or its base depth was incorrect");

        // Split at 6m with an overlapping boundary sample. The sleeper at
        // exactly 6m must belong to the first chunk and not be duplicated.
        var firstSleeperChunk = new BveTrackRailGeometry { RailIndex = 0 };
        var secondSleeperChunk = new BveTrackRailGeometry { RailIndex = 0 };
        for (int i = 0; i <= 3; i++)
            firstSleeperChunk.Samples.Add(geometry.Samples[i]);
        for (int i = 3; i < geometry.Samples.Count; i++)
            secondSleeperChunk.Samples.Add(geometry.Samples[i]);
        UnityEngine.Mesh firstSleeperMesh, secondSleeperMesh;
        Assert(BveTrackSleeperMeshBuilder.TryBuildRange(
            firstSleeperChunk, 0.6f, 1.067f, 0.24f, 0.14f,
            true, out firstSleeperMesh, out diagnostic),
            "first sleeper chunk failed: " + diagnostic);
        Assert(BveTrackSleeperMeshBuilder.TryBuildRange(
            secondSleeperChunk, 0.6f, 1.067f, 0.24f, 0.14f,
            false, out secondSleeperMesh, out diagnostic),
            "second sleeper chunk failed: " + diagnostic);
        int firstSleeperCount = firstSleeperMesh.Vertices.Count / 8;
        int secondSleeperCount = secondSleeperMesh.Vertices.Count / 8;
        Assert(firstSleeperCount == 11 && secondSleeperCount == 10 &&
            firstSleeperCount + secondSleeperCount == mesh.Vertices.Count / 8,
            "chunked sleeper generation omitted or duplicated the sleeper on the shared boundary");

        var irregularSleeperGeometry = new BveTrackRailGeometry
        {
            RailIndex = 0,
            Samples = new List<BveRailSample>
            {
                new BveRailSample
                {
                    TrackPosition = 0.0,
                    Position = new BveRouteVector3(0.0, 0.0, 0.0),
                    Tangent = new BveRouteVector3(0.0, 0.0, 1.0),
                    Normal = new BveRouteVector3(0.0, 1.0, 0.0),
                    Binormal = new BveRouteVector3(1.0, 0.0, 0.0),
                    Gauge = 1.435
                },
                new BveRailSample
                {
                    TrackPosition = 3.0,
                    Position = new BveRouteVector3(6.0, 0.0, 3.0),
                    Tangent = new BveRouteVector3(0.0, 0.0, 1.0),
                    Normal = new BveRouteVector3(0.0, 1.0, 0.0),
                    Binormal = new BveRouteVector3(1.0, 0.0, 0.0),
                    Gauge = 1.435
                },
                new BveRailSample
                {
                    TrackPosition = 9.0,
                    Position = new BveRouteVector3(18.0, 0.0, 9.0),
                    Tangent = new BveRouteVector3(0.0, 0.0, 1.0),
                    Normal = new BveRouteVector3(0.0, 1.0, 0.0),
                    Binormal = new BveRouteVector3(1.0, 0.0, 0.0),
                    Gauge = 1.435
                }
            }
        };
        Assert(BveTrackSleeperMeshBuilder.TryBuild(
            irregularSleeperGeometry, 2.0f, 1.067f, 0.24f, 0.14f,
            out mesh, out diagnostic) && mesh.Vertices.Count == 40,
            "binary-search sleeper sampling failed on irregular route intervals: " + diagnostic);
        double interpolatedSleeperX = 0.0;
        double interpolatedSleeperY = 0.0;
        double interpolatedSleeperZ = 0.0;
        for (int i = 8; i < 16; i++)
        {
            interpolatedSleeperX += mesh.Vertices[i].x / 8.0;
            interpolatedSleeperY += mesh.Vertices[i].y / 8.0;
            interpolatedSleeperZ += mesh.Vertices[i].z / 8.0;
        }
        Assert(Math.Abs(interpolatedSleeperX - 4.0) < 1e-5 &&
            Math.Abs(interpolatedSleeperY + 0.07) < 1e-5 &&
            Math.Abs(interpolatedSleeperZ - 2.0) < 1e-5,
            "binary-search sleeper sampling interpolated the wrong route interval");

        Assert(!BveTrackSleeperMeshBuilder.TryBuild(
            geometry, 0f, 1.067f, 0.24f, 0.14f, out mesh, out diagnostic) &&
            mesh == null && !string.IsNullOrEmpty(diagnostic),
            "invalid sleeper spacing was accepted");

        double originalSecondPosition = geometry.Samples[1].TrackPosition;
        geometry.Samples[1].TrackPosition = geometry.Samples[0].TrackPosition;
        Assert(!BveTrackSleeperMeshBuilder.TryBuild(
            geometry, 0.6f, 1.067f, 0.24f, 0.14f, out mesh, out diagnostic) &&
            mesh == null && !string.IsNullOrEmpty(diagnostic),
            "out-of-order sleeper rail samples were accepted");
        geometry.Samples[1].TrackPosition = originalSecondPosition;

        double originalX = geometry.Samples[1].Position.X;
        geometry.Samples[1].Position = new BveRouteVector3(double.MaxValue,
            geometry.Samples[1].Position.Y, geometry.Samples[1].Position.Z);
        Assert(!BveTrackSleeperMeshBuilder.TryBuild(
            geometry, 0.6f, 1.067f, 0.24f, 0.14f, out mesh, out diagnostic) &&
            mesh == null && !string.IsNullOrEmpty(diagnostic),
            "sleeper coordinates outside Unity float range were accepted");
        geometry.Samples[1].Position = new BveRouteVector3(originalX,
            geometry.Samples[1].Position.Y, geometry.Samples[1].Position.Z);
    }

    private static void TestIncrementalTrackMeshChunking()
    {
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 5000.0 }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            4, states, 2.0, out geometry) &&
            geometry.Samples.Count > 2048,
            "long-route chunking fixture did not exceed one mesh batch");

        var runtime = new BveWorldRuntime();
        var root = new UnityEngine.GameObject("chunk validation root");
        var meshes = new List<UnityEngine.Mesh>();
        var materials = new List<UnityEngine.Material>();
        var diagnostics = new List<string>();
        bool completed = false;
        bool succeeded = false;
        System.Reflection.MethodInfo append =
            typeof(BveWorldRuntime).GetMethod(
                "AppendRailGeometryInChunks",
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic);
        Assert(append != null,
            "incremental track renderer method was not found");
        System.Collections.IEnumerator operation =
            (System.Collections.IEnumerator)append.Invoke(
                runtime,
                new object[]
                {
                    geometry, true, root, meshes, materials, diagnostics,
                    new Action<bool>(delegate(bool value)
                    {
                        completed = true;
                        succeeded = value;
                    })
                });

        int yields = 0;
        while (operation.MoveNext())
            yields++;

        Assert(completed && succeeded && yields == 2,
            "long-route track rendering did not complete in two yielding chunks: " +
            string.Join(" | ", diagnostics));
        Assert(meshes.Count == 8,
            "rail, ground, sleepers and ballast were not all split into two meshes");
        Assert(materials.Count == 4,
            "long-route mesh chunks allocated duplicate per-chunk materials");
        for (int i = 0; i < meshes.Count; i++)
        {
            Assert(meshes[i] != null && meshes[i].Vertices.Count > 0 &&
                meshes[i].Vertices.Count <= 65535,
                "chunked track mesh exceeded the 16-bit vertex budget or was empty (mesh " + i + ")");
        }

        // The mesh order for each chunk is rail, ground, sleepers, ballast.
        Assert(meshes[0].Vertices.Count == 2048 * 24 &&
            meshes[1].Vertices.Count == 2048 * 2 &&
            meshes[3].Vertices.Count == 2048 * 4,
            "first track chunk did not contain the expected rail, ground and ballast geometry");
    }

    private static void TestTrackBallastMeshBuilder()
    {
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 10.0 }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(0, states, 2.0, out geometry),
            "ballast fixture rail geometry could not be built");

        UnityEngine.Mesh mesh;
        string diagnostic;
        Assert(BveTrackBallastMeshBuilder.TryBuild(
            geometry, 1.067f, 0.48f, 0.22f, out mesh, out diagnostic),
            "valid ballast mesh was not generated: " + diagnostic);
        Assert(mesh != null && mesh.Vertices.Count == geometry.Samples.Count * 4,
            "ballast mesh does not have four cross-section vertices per sample");
        Assert(mesh.subMeshCount == 1 &&
            mesh.SubmeshTriangles[0].Count == (geometry.Samples.Count - 1) * 24,
            "ballast top, sides, and underside were not triangulated");
        Assert(mesh.Uvs.Count == geometry.Samples.Count * 4,
            "ballast mesh did not provide UVs for all cross-section vertices");
        Assert(Math.Abs(mesh.Uvs[0].x) < 0.0001f &&
            Math.Abs(mesh.Uvs[1].x - 1f) < 0.0001f &&
            Math.Abs(mesh.Uvs[(geometry.Samples.Count - 1) * 4].y - 1f) < 0.0001f,
            "ballast UVs did not span the width or repeat once per ten metres");

        float topDx = mesh.Vertices[1].x - mesh.Vertices[0].x;
        float topDy = mesh.Vertices[1].y - mesh.Vertices[0].y;
        float topDz = mesh.Vertices[1].z - mesh.Vertices[0].z;
        float topWidth = (float)Math.Sqrt(
            topDx * topDx + topDy * topDy + topDz * topDz);
        float baseDx = mesh.Vertices[3].x - mesh.Vertices[2].x;
        float baseDy = mesh.Vertices[3].y - mesh.Vertices[2].y;
        float baseDz = mesh.Vertices[3].z - mesh.Vertices[2].z;
        float baseWidth = (float)Math.Sqrt(
            baseDx * baseDx + baseDy * baseDy + baseDz * baseDz);
        Assert(baseWidth > topWidth + 0.3f &&
            Math.Abs(baseWidth -
                ((float)geometry.Samples[0].Gauge + 0.96f)) < 0.001f,
            "ballast bed did not form a wider trapezoidal base beneath its narrower top");

        UnityEngine.Mesh sleeperMesh;
        Assert(BveTrackSleeperMeshBuilder.TryBuild(
            geometry, 0.6f, 1.067f, 0.24f, 0.14f,
            out sleeperMesh, out diagnostic),
            "sleeper fixture for ballast contact test could not be generated");
        float sleeperBottom = float.MaxValue;
        for (int i = 0; i < 8; i++)
            sleeperBottom = Math.Min(sleeperBottom, sleeperMesh.Vertices[i].y);
        float ballastTop = (mesh.Vertices[0].y + mesh.Vertices[1].y) * 0.5f;
        Assert(Math.Abs(sleeperBottom - ballastTop) < 1e-5f &&
            Math.Abs(ballastTop + 0.14f) < 1e-5f,
            "ballast top did not contact the underside of the sleeper bed");

        Assert(!BveTrackBallastMeshBuilder.TryBuild(
            geometry, 1.067f, -0.1f, 0.22f, out mesh, out diagnostic) &&
            mesh == null && !string.IsNullOrEmpty(diagnostic),
            "invalid ballast shoulder width was accepted");
    }

    private static void TestRouteGroundMeshBuilder()
    {
        var states = new List<BveRailState>
        {
            new BveRailState
            {
                TrackPosition = 0.0, Gradient = 0.02,
                CurveRadius = 500.0, Cant = 0.12
            },
            new BveRailState
            {
                TrackPosition = 20.0, Gradient = 0.02,
                CurveRadius = 500.0, Cant = 0.12
            }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(0, states, 5.0, out geometry),
            "route ground fixture geometry could not be built");

        UnityEngine.Mesh mesh;
        string diagnostic;
        Assert(BveRouteGroundMeshBuilder.TryBuild(
            geometry, 80f, 0.75f, out mesh, out diagnostic),
            "valid route ground mesh was not generated: " + diagnostic);
        Assert(mesh != null && mesh.Vertices.Count == geometry.Samples.Count * 2,
            "route ground mesh does not contain two vertices per rail sample");
        Assert(mesh.Uvs.Count == geometry.Samples.Count * 2,
            "route ground mesh does not contain texture coordinates");
        Assert(Math.Abs(mesh.Uvs[0].x) < 0.0001f &&
            Math.Abs(mesh.Uvs[1].y - 1f) < 0.0001f &&
            Math.Abs(mesh.Uvs[2].x - 0.5f) < 0.0001f,
            "route ground UVs do not repeat once per ten metres or span the width");
        Assert(mesh.subMeshCount == 1 &&
            mesh.SubmeshTriangles[0].Count == (geometry.Samples.Count - 1) * 6,
            "route ground strip was not triangulated between adjacent samples");
        // With positive cant the ground plane rolls right, so its left
        // edge rises; the centre must still sit below the rail.
        Assert((mesh.Vertices[0].y + mesh.Vertices[1].y) * 0.5f <
            (float)geometry.Samples[0].Position.Y,
            "route ground surface was not placed below the rail alignment");
        BveRailSample firstGroundSample = geometry.Samples[0];
        float groundCenterX = (mesh.Vertices[0].x + mesh.Vertices[1].x) * 0.5f;
        float groundCenterY = (mesh.Vertices[0].y + mesh.Vertices[1].y) * 0.5f;
        float groundCenterZ = (mesh.Vertices[0].z + mesh.Vertices[1].z) * 0.5f;
        BveRouteVector3 groundDisplacement = new BveRouteVector3(
            groundCenterX - firstGroundSample.Position.X,
            groundCenterY - firstGroundSample.Position.Y,
            groundCenterZ - firstGroundSample.Position.Z);
        BveRouteVector3 groundNormal = firstGroundSample.Normal.Normalized;
        double normalOffset = groundDisplacement.X * groundNormal.X +
            groundDisplacement.Y * groundNormal.Y +
            groundDisplacement.Z * groundNormal.Z;
        Assert(Math.Abs(normalOffset + 0.75) < 0.001,
            "route ground offset was not applied along the banked track normal");
        Assert(Math.Abs(mesh.Uvs[mesh.Uvs.Count - 2].x - 2f) < 0.0001f,
            "route ground longitudinal UV did not reach two repeats at 20 metres");
        float groundWidthX = mesh.Vertices[1].x - mesh.Vertices[0].x;
        float groundWidthY = mesh.Vertices[1].y - mesh.Vertices[0].y;
        float groundWidthZ = mesh.Vertices[1].z - mesh.Vertices[0].z;
        float measuredGroundWidth = (float)Math.Sqrt(
            groundWidthX * groundWidthX +
            groundWidthY * groundWidthY +
            groundWidthZ * groundWidthZ);
        Assert(Math.Abs(measuredGroundWidth - 80f) < 0.01f,
            "route ground width does not match its requested 80 metres");
        for (int triangleIndex = 0;
            triangleIndex < mesh.SubmeshTriangles[0].Count;
            triangleIndex++)
        {
            int vertexIndex = mesh.SubmeshTriangles[0][triangleIndex];
            Assert(vertexIndex >= 0 && vertexIndex < mesh.Vertices.Count,
                "route ground triangle references a vertex outside the mesh");
        }

        Assert(!BveRouteGroundMeshBuilder.TryBuild(
            geometry, 0f, 0.75f, out mesh, out diagnostic) &&
            mesh == null && !string.IsNullOrEmpty(diagnostic),
            "invalid route ground width was accepted");
        Assert(!BveRouteGroundMeshBuilder.TryBuild(
            geometry, 80f, -1f, out mesh, out diagnostic) &&
            mesh == null && !string.IsNullOrEmpty(diagnostic),
            "negative route ground offset was accepted");

        double originalSecondDistance = geometry.Samples[1].TrackPosition;
        geometry.Samples[1].TrackPosition = geometry.Samples[0].TrackPosition;
        Assert(!BveRouteGroundMeshBuilder.TryBuild(
            geometry, 80f, 0.75f, out mesh, out diagnostic) &&
            mesh == null && !string.IsNullOrEmpty(diagnostic),
            "non-increasing route sample distances were accepted");
        geometry.Samples[1].TrackPosition = originalSecondDistance;

        geometry.Samples[0].TrackPosition = -1.0;
        Assert(!BveRouteGroundMeshBuilder.TryBuild(
            geometry, 80f, 0.75f, out mesh, out diagnostic) &&
            mesh == null && !string.IsNullOrEmpty(diagnostic),
            "negative route sample distances were accepted");
        geometry.Samples[0].TrackPosition = 0.0;

        BveRailSample originalFirstSample = geometry.Samples[0];
        geometry.Samples[0] = null;
        Assert(!BveRouteGroundMeshBuilder.TryBuild(
            geometry, 80f, 0.75f, out mesh, out diagnostic) &&
            mesh == null && !string.IsNullOrEmpty(diagnostic),
            "null route samples were accepted");
        geometry.Samples[0] = originalFirstSample;

        BveRouteVector3 originalPosition = geometry.Samples[1].Position;
        geometry.Samples[1].Position = new BveRouteVector3(
            double.NaN, originalPosition.Y, originalPosition.Z);
        Assert(!BveRouteGroundMeshBuilder.TryBuild(
            geometry, 80f, 0.75f, out mesh, out diagnostic) &&
            mesh == null && !string.IsNullOrEmpty(diagnostic),
            "non-finite route sample coordinates were accepted");
        geometry.Samples[1].Position = originalPosition;
    }

    private static void TestDistanceLodLevels()
    {
        Assert(BveDistanceLodController.EvaluateLevel(0f) ==
            BveDistanceLodController.LodLevel.Near &&
            BveDistanceLodController.EvaluateLevel(64.9f) ==
            BveDistanceLodController.LodLevel.Near,
            "distance LOD did not keep close scenery at full quality");
        Assert(BveDistanceLodController.EvaluateLevel(65f) ==
            BveDistanceLodController.LodLevel.Middle &&
            BveDistanceLodController.EvaluateLevel(1499.9f) ==
            BveDistanceLodController.LodLevel.Middle,
            "distance LOD did not select the middle-distance level");
        Assert(BveDistanceLodController.EvaluateLevel(1500f) ==
            BveDistanceLodController.LodLevel.Far &&
            BveDistanceLodController.EvaluateLevel(float.NaN) ==
            BveDistanceLodController.LodLevel.Near &&
            BveDistanceLodController.EvaluateLevel(-1f) ==
            BveDistanceLodController.LodLevel.Near,
            "distance LOD far threshold or invalid-distance fallback failed");

        int cellX, cellY, cellZ;
        Assert(BveDistanceLodController.TryGetSpatialCellCoordinates(
                -0.01f, 0.01f, 128.01f,
                out cellX, out cellY, out cellZ) &&
            cellX == -1 && cellY == 0 && cellZ == 1,
            "spatial LOD cell coordinates did not floor negative and positive positions");

        // PutBetween meshes are emitted with world-space vertex coordinates,
        // so their GameObject pivot can remain at the origin. Spatial LOD must
        // use the renderer bounds centre rather than that unrelated pivot.
        var boundsTarget = new UnityEngine.Transform();
        boundsTarget.position = new UnityEngine.Vector3(0f, 0f, 0f);
        var boundsRenderer = new UnityEngine.MeshRenderer
        {
            bounds = new UnityEngine.Bounds(
                new UnityEngine.Vector3(512f, 4f, -128f),
                new UnityEngine.Vector3(20f, 8f, 12f))
        };
        UnityEngine.Vector3 lodPosition;
        Assert(BveDistanceLodController.TryGetRendererLodPosition(
                boundsTarget, boundsRenderer, out lodPosition) &&
            lodPosition.x == 512f && lodPosition.y == 4f &&
            lodPosition.z == -128f &&
            BveDistanceLodController.TryGetSpatialCellCoordinates(
                lodPosition.x, lodPosition.y, lodPosition.z,
                out cellX, out cellY, out cellZ) &&
            cellX == 4 && cellY == 0 && cellZ == -1,
            "spatial LOD registered a world-space PutBetween mesh at its origin pivot");

        boundsRenderer.bounds = new UnityEngine.Bounds(
            new UnityEngine.Vector3(float.NaN, 0f, 0f),
            new UnityEngine.Vector3(10f, 10f, 10f));
        Assert(BveDistanceLodController.TryGetRendererLodPosition(
                boundsTarget, boundsRenderer, out lodPosition) &&
            lodPosition.x == 0f && lodPosition.y == 0f && lodPosition.z == 0f,
            "spatial LOD did not fall back to the transform pivot for invalid renderer bounds");

        float cellRadius =
            BveDistanceLodController.SpatialCellHalfDiagonalMeters;
        Assert(BveDistanceLodController.ShouldProcessSpatialCell(
                1000f, false, true),
            "spatial LOD skipped a cell's required initial visibility pass");
        Assert(BveDistanceLodController.ShouldProcessSpatialCell(
                1000f, true, false),
            "active spatial LOD cell was not processed for its final far-cull transition");
        Assert(BveDistanceLodController.ShouldProcessSpatialCell(
                cellRadius + 169f, false, false, 180f) &&
            !BveDistanceLodController.ShouldProcessSpatialCell(
                cellRadius + 171f, false, false, 180f),
            "inactive spatial LOD cell did not use the conservative re-entry radius");
        Assert(BveDistanceLodController.IsSpatialCellActiveAtDistance(
                cellRadius + 189f, 180f) &&
            !BveDistanceLodController.IsSpatialCellActiveAtDistance(
                cellRadius + 191f, 180f),
            "spatial LOD cell active shell did not include its full cube radius");
        Assert(BveDistanceLodController.DefaultFarDistance == 1500f,
            "distance LOD fallback draw distance is not the practical 1500 m default");

        Assert(BveDistanceLodController.SpatialCellSearchRadiusInCells == 3,
            "spatial LOD neighbourhood search radius changed without a matching coverage test");

        // The far cull follows the graphics draw distance (default level 8
        // is ~1500 m; the Osaka Monorail map requests 1230 m). Scenery at
        // 500 m must not be culled by the historical fixed 180 m threshold.
        Assert(BveDistanceLodController.EvaluateLevel(500f, 1230f) ==
            BveDistanceLodController.LodLevel.Middle &&
            BveDistanceLodController.EvaluateLevel(1229.9f, 1230f) ==
            BveDistanceLodController.LodLevel.Middle &&
            BveDistanceLodController.EvaluateLevel(1230f, 1230f) ==
            BveDistanceLodController.LodLevel.Far &&
            BveDistanceLodController.EvaluateLevel(500f, float.NaN) ==
            BveDistanceLodController.LodLevel.Middle &&
            BveDistanceLodController.EvaluateLevel(1600f, float.NaN) ==
            BveDistanceLodController.LodLevel.Far,
            "distance LOD ignored the configured draw distance");
        Assert(BveDistanceLodController.ShouldProcessSpatialCell(
                cellRadius + 1219f, false, false, 1230f) &&
            !BveDistanceLodController.ShouldProcessSpatialCell(
                cellRadius + 1221f, false, false, 1230f) &&
            BveDistanceLodController.IsSpatialCellActiveAtDistance(
                cellRadius + 1239f, 1230f) &&
            !BveDistanceLodController.IsSpatialCellActiveAtDistance(
                cellRadius + 1241f, 1230f),
            "spatial LOD cell shell did not follow the configured draw distance");
        Assert(BveDistanceLodController
                .SpatialCellSearchRadiusForDistance(180f) == 3 &&
            BveDistanceLodController
                .SpatialCellSearchRadiusForDistance(1500f) >= 12,
            "spatial LOD search radius did not cover the draw distance");
        BveDistanceLodController.SetDrawDistanceMeters(1230f);
        Assert(BveDistanceLodController.DrawDistanceMeters == 1230f,
            "distance LOD draw distance was not stored");
        BveDistanceLodController.SetDrawDistanceMeters(float.NaN);
        Assert(BveDistanceLodController.DrawDistanceMeters ==
            BveDistanceLodController.DefaultFarDistance,
            "invalid distance LOD draw distance did not fall back to default");
        // Exponential 250-2500 m mapping: the default level 8 is
        // ~1500 m (the old quadratic mapping gave 955 m at 8/10,
        // where the track visibly ended on device).
        Assert(BveGraphicsSettingsRuntime.DrawDistanceMeters(10) == 2500f &&
            BveGraphicsSettingsRuntime.DrawDistanceMeters(1) == 250f &&
            Math.Abs(BveGraphicsSettingsRuntime.DrawDistanceMeters(
                BveGraphicsSettingsRuntime.DefaultDrawDistanceLevel) -
                1499f) < 2f &&
            BveGraphicsSettingsRuntime.DrawDistanceMeters(8) >
                BveGraphicsSettingsRuntime.DrawDistanceMeters(7) &&
            BveGraphicsSettingsRuntime.CameraFarClipMeters(250f) ==
                1500f &&
            BveGraphicsSettingsRuntime.CameraFarClipMeters(2500f) ==
                2650f &&
            BveGraphicsSettingsRuntime.DrawDistanceLabelText(8)
                .Contains("1499m"),
            "graphics draw-distance levels changed unexpectedly");

        var manager = new BveDistanceLodController();
        var target = new UnityEngine.Transform();
        var renderer = new UnityEngine.MeshRenderer
        {
            enabled = true,
            shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided,
            receiveShadows = true
        };
        manager.Register(target, renderer);
        Assert(manager.RegisteredRendererCount == 1 &&
            manager.SpatialCellCount == 1 &&
            manager.PendingInitialSpatialCellCount == 1 &&
            manager.ActiveSpatialCellCount == 0,
            "distance LOD renderer was not queued into one initial spatial cell");
        renderer.enabled = false;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        manager.RestoreAll();
        Assert(renderer.enabled &&
            renderer.shadowCastingMode ==
                UnityEngine.Rendering.ShadowCastingMode.TwoSided &&
            renderer.receiveShadows &&
            manager.PendingInitialSpatialCellCount == 1 &&
            manager.ActiveSpatialCellCount == 0,
            "distance LOD cleanup did not restore renderer state and reset cell activation");
    }

    private static void TestBveShadowRuntime()
    {
        var light = new UnityEngine.Light();
        BveShadowRuntime.ConfigureLight(light);
        Assert(light.type == UnityEngine.LightType.Directional &&
            light.shadows == UnityEngine.LightShadows.Soft &&
            UnityEngine.QualitySettings.shadowDistance ==
                BveShadowRuntime.DefaultShadowDistance &&
            BveShadowRuntime.CurrentMode ==
                BveShadowRuntime.ShadowMode.Medium &&
            light.shadowCustomResolution == 2048 &&
            UnityEngine.QualitySettings.shadowCascades == 4 &&
            UnityEngine.QualitySettings.shadowProjection ==
                UnityEngine.ShadowProjection.StableFit &&
            Math.Abs(UnityEngine.QualitySettings
                .shadowCascade4Split.x - 0.05f) < 1e-6f &&
            light.shadowNormalBias < 0.4f &&
            BveShadowRuntime.DiagnosticText.Contains("解像度2048") &&
            BveShadowRuntime.DiagnosticText.Contains("カスケード4"),
            "directional real-time shadow settings were not configured");

        var renderer = new UnityEngine.MeshRenderer();
        BveShadowRuntime.ConfigureRenderer(renderer);
        Assert(renderer.shadowCastingMode ==
            UnityEngine.Rendering.ShadowCastingMode.On &&
            renderer.receiveShadows,
            "renderer did not cast and receive shadows");

        // Off must disable the shadow map entirely; low/high must
        // bound distance, resolution and cascades as documented.
        BveShadowRuntime.SetMode(BveShadowRuntime.ShadowMode.Off);
        Assert(UnityEngine.QualitySettings.shadows ==
                UnityEngine.ShadowQuality.Disable &&
            light.shadows == UnityEngine.LightShadows.None &&
            BveShadowRuntime.DiagnosticText.Contains("影: オフ"),
            "shadow off mode did not disable shadows");
        BveShadowRuntime.SetMode(BveShadowRuntime.ShadowMode.Low);
        Assert(UnityEngine.QualitySettings.shadowDistance == 60f &&
            UnityEngine.QualitySettings.shadowCascades == 2 &&
            light.shadows == UnityEngine.LightShadows.Soft &&
            light.shadowCustomResolution == 1024,
            "shadow low mode was not bounded");
        BveShadowRuntime.SetMode(BveShadowRuntime.ShadowMode.High);
        Assert(UnityEngine.QualitySettings.shadowDistance == 200f &&
            UnityEngine.QualitySettings.shadowCascades == 4 &&
            light.shadowCustomResolution == 4096 &&
            BveShadowRuntime.DiagnosticText.Contains("影: 高") &&
            BveShadowRuntime.DiagnosticText.Contains("解像度4096"),
            "shadow high mode was not configured");
        BveShadowRuntime.SetUnderground(true);
        Assert(BveShadowRuntime.DiagnosticText.Contains("地下"),
            "underground shadow gate was not reported");
        BveShadowRuntime.SetUnderground(false);
        Assert(BveDistanceLodController.ShadowNearDistance == 200f,
            "shadow near band did not follow the shadow distance");
        BveShadowRuntime.SetMode(BveShadowRuntime.ShadowMode.Off);
        Assert(BveDistanceLodController.ShadowNearDistance ==
            BveDistanceLodController.DefaultNearDistance,
            "shadow off did not restore the near band");
    }

    private static void TestBveRouteTimetableParser()
    {
        BveRouteDocument route = BveRouteTextParser.Parse(
            "timetable-test.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Station(0).DepartureTime(08:15:30)\n" +
            "100; .Station(1).DepartureTime(08, 20, 0)\n" +
            "200; .Station(2).DepartureTime(08:30)\n");
        BveRouteTimetable timetable = BveRouteTimetableParser.Parse(route);
        Assert(timetable.HasFirstDepartureTime &&
            timetable.FirstDepartureStationIndex == 0 &&
            Math.Abs(timetable.FirstDepartureTimeHours -
                (8f + 15f / 60f + 30f / 3600f)) < 1e-5,
            "route timetable parser did not select the earliest departure time");

        // Real maps start the first station far into the distance scale
        // (Osaka Monorail: 9981 m, no scenery before 9506 m). The player
        // train must start at that stop, not at distance zero.
        string startReason;
        var monorailStops = new List<BveRouteTimetableStop>
        {
            new BveRouteTimetableStop
            {
                StationName = "千里中央", TrackPosition = 9981.0
            },
            new BveRouteTimetableStop
            {
                StationName = "万博記念公園", TrackPosition = 13365.0
            },
            new BveRouteTimetableStop
            {
                StationName = "通過駅", TrackPosition = 5000.0,
                IsPassThrough = true
            }
        };
        double startPosition = BveTrainStartPositionSelector.Select(
            0.0, 18000.0, null, monorailStops, out startReason);
        Assert(Math.Abs(startPosition - 9981.0) < 1e-9 &&
            startReason.Contains("千里中央"),
            "train start position did not select the first station stop: " +
            startPosition + " (" + startReason + ")");

        double fallbackStart = BveTrainStartPositionSelector.Select(
            250.0, 18000.0, null, null, out startReason);
        Assert(Math.Abs(fallbackStart - 250.0) < 1e-9,
            "train start position without stops did not fall back to route start");

        double outOfRangeStart = BveTrainStartPositionSelector.Select(
            0.0, 9000.0, null, monorailStops, out startReason);
        Assert(Math.Abs(outOfRangeStart - 0.0) < 1e-9,
            "train start position accepted a stop beyond the sampled rail");

        BveRouteDocument stationTimes = BveRouteTextParser.Parse(
            "timetable-stations.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Station(0).Name(\"Central Station\").ArrivalTime(08:00).DepartureTime(08:02)\n" +
            "100; .Station(1)\n" +
            "100; .ArrivalTime(08, 10, 0)\n" +
            "100; .DepartureTime(08, 11, 30)\n" +
            "200; .Station(2).Name(\"Untimed Station\")\n");
        BveRouteTimetable stationTimetable =
            BveRouteTimetableParser.Parse(stationTimes);
        Assert(stationTimetable.Stops.Count == 3 &&
            stationTimetable.Stops[0].StationName == "Central Station" &&
            stationTimetable.Stops[0].HasArrivalTime &&
            stationTimetable.Stops[0].HasDepartureTime &&
            Math.Abs(stationTimetable.Stops[0].DwellSeconds - 120.0) < 0.01 &&
            Math.Abs(stationTimetable.Stops[1].DwellSeconds - 90.0) < 0.01 &&
            stationTimetable.Stops[2].StationName == "Untimed Station" &&
            !stationTimetable.Stops[2].HasArrivalTime &&
            !stationTimetable.Stops[2].HasDepartureTime,
            "station times, untimed station or dwell duration were not parsed");
        Assert(stationTimetable.FindNextStop(25.0, 1).StationIndex == 1 &&
            stationTimetable.FindNextStop(125.0, -1).StationIndex == 1 &&
            stationTimetable.FindNextStop(125.0, 1).StationIndex == 2,
            "next-station lookup did not respect direction or omitted timetable times");

        BveRouteDocument midnight = BveRouteTextParser.Parse(
            "timetable-midnight.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Station(0)\n" +
            "0; .ArrivalTime(23:58)\n" +
            "0; .DepartureTime(00:03)\n");
        BveRouteTimetable midnightTimetable =
            BveRouteTimetableParser.Parse(midnight);
        Assert(midnightTimetable.Stops.Count == 1 &&
            Math.Abs(midnightTimetable.Stops[0].DwellSeconds - 300.0) < 0.01,
            "station dwell duration did not account for midnight rollover");

        BveRouteDocument extendedHours = BveRouteTextParser.Parse(
            "timetable-extended-hours.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Station(0).ArrivalTime(24:02:00).DepartureTime(24:04:00)\n");
        BveRouteTimetable extendedHoursTimetable =
            BveRouteTimetableParser.Parse(extendedHours);
        Assert(extendedHoursTimetable.Stops.Count == 1 &&
            extendedHoursTimetable.Stops[0].HasArrivalTime &&
            extendedHoursTimetable.Stops[0].HasDepartureTime &&
            Math.Abs(extendedHoursTimetable.Stops[0].ArrivalTimeHours -
                (24f + 2f / 60f)) < 1e-5 &&
            Math.Abs(extendedHoursTimetable.Stops[0].DwellSeconds - 120.0) < 0.01 &&
            Math.Abs(extendedHoursTimetable.FirstDepartureTimeHours -
                (24f + 4f / 60f)) < 1e-5,
            "route timetable parser did not retain explicit post-midnight hours");

        BveRouteDocument decimalExtendedHours = BveRouteTextParser.Parse(
            "timetable-decimal-extended-hours.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Station(0).ArrivalTime(25.5).DepartureTime(25.75)\n");
        BveRouteTimetable decimalExtendedHoursTimetable =
            BveRouteTimetableParser.Parse(decimalExtendedHours);
        Assert(decimalExtendedHoursTimetable.Stops.Count == 1 &&
            Math.Abs(decimalExtendedHoursTimetable.Stops[0].ArrivalTimeHours - 25.5f) < 1e-5 &&
            Math.Abs(decimalExtendedHoursTimetable.Stops[0].DwellSeconds - 900.0) < 0.01,
            "legacy decimal-hour timetable values at or beyond 24 hours were rejected");

        BveRouteDocument invalid = BveRouteTextParser.Parse(
            "timetable-invalid.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Station(0).DepartureTime(25:70:90)\n");
        Assert(!BveRouteTimetableParser.Parse(invalid).HasFirstDepartureTime,
            "invalid route departure time was accepted");

        double afterMidnightLate =
            BveRouteTimetableParser.GetScheduleDeviationSeconds(
                5f / 60f, 23f + 58f / 60f);
        Assert(Math.Abs(afterMidnightLate - 420.0) < 0.01,
            "schedule deviation did not report a seven-minute delay across midnight");
        double beforeMidnightEarly =
            BveRouteTimetableParser.GetScheduleDeviationSeconds(
                23f + 55f / 60f, 5f / 60f);
        Assert(Math.Abs(beforeMidnightEarly + 600.0) < 0.01,
            "schedule deviation did not report an early arrival across midnight");
        Assert(Math.Abs(BveRouteTimetableParser.GetScheduleDeviationSeconds(
            8.0f, 8.0f)) < 0.01,
            "matching actual and scheduled times did not report zero deviation");
    }

    private static void TestBveDayNightLightingRuntime()
    {
        var runtime = new BveDayNightLightingRuntime();
        var light = new UnityEngine.Light();
        runtime.ConfigureLight(light);

        runtime.SetMorning();
        Assert(Math.Abs(runtime.TimeOfDayHours - 7.5f) < 1e-6 &&
            light.intensity > 0.25f && light.shadowStrength > 0.5f &&
            light.enabled,
            "morning preset did not apply warm daylight and shadows");

        runtime.SetEvening();
        float eveningIntensity = light.intensity;
        runtime.SetNight();
        Assert(eveningIntensity > light.intensity &&
            light.intensity < 0.25f && light.shadowStrength < 0.3f &&
            !light.enabled,
            "night preset did not reduce direct light and shadow strength");

        runtime.SetNoon();
        Assert(UnityEngine.RenderSettings.ambientMode ==
                UnityEngine.Rendering.AmbientMode.Flat,
            "ambient colour was set without selecting Flat (Color) ambient mode");
        // The unlit scenery shader takes its day/night level from the
        // _BveLightColor global: near authored brightness at noon and
        // clearly dimmer at night, never zero/black by accident.
        UnityEngine.Color noonTint =
            UnityEngine.Shader.GetGlobalColor("_BveLightColor");
        Assert(noonTint.r > 0.8f && noonTint.r <= 1.15f &&
            noonTint.g > 0.8f && noonTint.b > 0.8f,
            "noon scenery light tint was not near authored brightness: " +
            noonTint.r + "," + noonTint.g + "," + noonTint.b);
        runtime.SetNight();
        UnityEngine.Color nightTint =
            UnityEngine.Shader.GetGlobalColor("_BveLightColor");
        Assert(nightTint.r > 0f && nightTint.r < noonTint.r * 0.5f,
            "night scenery light tint did not dim below noon: " +
            nightTint.r + " vs " + noonTint.r);
        runtime.SetNoon();
        Assert(light.intensity > eveningIntensity &&
            Math.Abs(runtime.TimeOfDayHours - 12f) < 1e-6,
            "noon preset did not restore strong overhead daylight");

        runtime.SetTimeOfDay(6.5f);
        Assert(BveDayNightLightingRuntime.FormatTime(runtime.TimeOfDayHours) == "06:30",
            "custom time selection did not preserve minute precision");

        runtime.SetTimeMode(true);
        runtime.SetScheduleStartTime(17.5f);
        runtime.AdvanceScheduleClock(1800.0);
        Assert(runtime.ScheduleLinked &&
            Math.Abs(runtime.TimeOfDayHours - 18.0f) < 1e-5,
            "schedule-linked clock did not advance from its departure time");

        runtime.AdvanceScheduleClock(6.0 * 3600.0);
        Assert(Math.Abs(runtime.TimeOfDayHours - 0.0f) < 1e-5,
            "schedule-linked clock did not wrap to the next day");

        runtime.BeginDrivingSession(true, 8.5f);
        Assert(Math.Abs(runtime.TimeOfDayHours - 8.5f) < 1e-5,
            "route departure time was not applied to a new driving session");
        runtime.AdvanceScheduleClock(1800.0);
        Assert(Math.Abs(runtime.TimeOfDayHours - 9.0f) < 1e-5,
            "schedule clock did not advance from the route departure time");

        runtime.BeginDrivingSession(true, 24f + 5f / 60f);
        Assert(Math.Abs(runtime.TimeOfDayHours - 5f / 60f) < 1e-5 &&
            BveDayNightLightingRuntime.FormatTime(runtime.TimeOfDayHours) == "00:05",
            "a 24:05 timetable departure was not displayed as 00:05 on the following day");
        runtime.AdvanceScheduleClock(60.0);
        Assert(Math.Abs(runtime.TimeOfDayHours - 6f / 60f) < 1e-5 &&
            BveDayNightLightingRuntime.FormatTime(24f) == "00:00",
            "the schedule clock or midnight display did not wrap correctly");

        runtime.SetScheduleStartTime(17.5f);
        runtime.AdvanceScheduleClock(1800.0);
        runtime.BeginDrivingSession();
        Assert(Math.Abs(runtime.TimeOfDayHours - 17.5f) < 1e-5,
            "a new driving session did not reset the schedule clock to departure time");

        runtime.SetTimeMode(false);
        float manualTime = runtime.TimeOfDayHours;
        runtime.AdvanceScheduleClock(3600.0);
        Assert(!runtime.ScheduleLinked &&
            Math.Abs(runtime.TimeOfDayHours - manualTime) < 1e-5,
            "manual clock advanced while schedule mode was disabled");

        Assert(BveDayNightLightingRuntime.NormalizeHour(27f) == 24f &&
            BveDayNightLightingRuntime.NormalizeHour(float.NaN) == 12f,
            "time-of-day input normalization failed");
    }

    private static void TestStationListParser()
    {
        BveStationListDocument parsed = BveStationListParser.Parse(
            "Routes/Stations/List.txt",
            "BveTs Station List 2.00:UTF-8\n" +
            "Umeda,\"大阪,梅田\",08:30:00,08:31:30,90,08:29:00,1,12,0.65,DoorOpen,DoorClose,0.2,2\n" +
            "Pass,通過,p,09:20:00,,,,,,,,,\n" +
            "# ignored comment\n");
        Assert(parsed.Stations.Count == 2 &&
            parsed.ByKey["Umeda"].Name == "大阪,梅田" &&
            parsed.ByKey["Umeda"].HasArrivalTime &&
            parsed.ByKey["Umeda"].HasDepartureTime &&
            Math.Abs(parsed.ByKey["Umeda"].StoppageTimeSeconds - 90.0) < 1e-9 &&
            parsed.ByKey["Umeda"].SignalFlag == 1 &&
            Math.Abs(parsed.ByKey["Umeda"].Passengers - 0.65) < 1e-9 &&
            parsed.ByKey["Umeda"].ArrivalSoundKey == "DoorOpen" &&
            Math.Abs(parsed.ByKey["Umeda"].DoorReopen - 0.2) < 1e-9,
            "BVE Station List columns, quoted commas or station metadata were not parsed");
        Assert(parsed.ByKey["Pass"].IsPassThrough &&
            parsed.ByKey["Pass"].HasDepartureTime,
            "Station List pass-through marker or following departure time was not retained");

        BveStationListDocument invalid = BveStationListParser.Parse(
            "Stations/invalid.txt",
            "BveTs Station List 2.00:UTF-8\n" +
            "Umeda,First,08:00,08:01\n" +
            "Umeda,Duplicate,08:02,08:03\n" +
            "BadTime,Bad,25:99,08:04\n");
        Assert(invalid.Stations.Count == 2 &&
            invalid.Diagnostics.Count >= 2 &&
            invalid.ByKey["Umeda"].Name == "First",
            "duplicate station keys or invalid time fields were not diagnosed safely");

        BveStationListDocument overnight = BveStationListParser.Parse(
            "Stations/overnight.txt",
            "BveTs Station List 2.00:UTF-8\n" +
            "NextDay,翌日,24:02:00,24:04:00,0,24:00:00,,,,,,,\n");
        Assert(overnight.Stations.Count == 1 &&
            overnight.Diagnostics.Count == 0 &&
            overnight.ByKey["NextDay"].HasArrivalTime &&
            overnight.ByKey["NextDay"].ArrivalTimeSecondsOfDay == 24 * 3600 + 2 * 60 &&
            overnight.ByKey["NextDay"].DepartureTimeSecondsOfDay == 24 * 3600 + 4 * 60 &&
            Math.Abs(overnight.ByKey["NextDay"].ArrivalTimeHours -
                (24f + 2f / 60f)) < 1e-5 &&
            Math.Abs(overnight.ByKey["NextDay"].DefaultTimeHours - 24f) < 1e-5,
            "Station List did not preserve timetable times at or beyond 24:00");

        var overnightStop = new BveRouteTimetableStop
        {
            HasPreciseArrivalTime = true,
            HasPreciseDepartureTime = true,
            ArrivalTimeSecondsOfDay =
                overnight.ByKey["NextDay"].ArrivalTimeSecondsOfDay,
            DepartureTimeSecondsOfDay =
                overnight.ByKey["NextDay"].DepartureTimeSecondsOfDay
        };
        Assert(Math.Abs(overnightStop.DwellSeconds - 120.0) < 1e-9,
            "Station List dwell calculation failed for absolute service-day times after midnight");

        var tree = new InMemoryScenarioTree();
        tree.Add("Routes/Stations/List.txt",
            "BveTs Station List 2.00:UTF-8\n" +
            "Umeda,大阪梅田,08:30,08:31,60,,,,,,,,\n");
        BveRouteDocument route = BveRouteTextParser.Parse(
            "Routes/main.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Station.Load(\"Stations/List.txt\")\n");
        BveStationListLoadResult loaded = BveStationListLoader.Load(route, tree);
        Assert(loaded.References.Count == 1 &&
            loaded.Lists.Count == 1 &&
            loaded.StationCount == 1 &&
            loaded.Lists[0].ByKey.ContainsKey("Umeda"),
            "Station.Load did not resolve and read a list relative to its Map file");
    }

    private static void TestStationPlacementParser()
    {
        BveRouteDocument route = BveRouteTextParser.Parse(
            "Routes/stations.map",
            "BveTs Map 2.02:utf-8\n" +
            "100; .Station['Umeda'].Put(1, -5, 8)\n" +
            "250; .Station[\"Namba\"].Put(-1, -4.5, 6)\n" +
            "300; .Station['Bad'].Put(0, -1, 1)\n" +
            "350; .Station['BadMargin'].Put(1, 2, -1)\n");
        BveStationPlacementCatalog parsed =
            BveStationPlacementParser.ParseDocument(route);
        Assert(parsed.Placements.Count == 2 &&
            parsed.Placements[0].StationKey == "Umeda" &&
            parsed.Placements[0].DoorDirection == 1 &&
            parsed.Placements[0].TrackPosition == 100.0 &&
            parsed.Placements[0].RearStopMarginM == -5.0 &&
            parsed.Placements[0].ForwardStopMarginM == 8.0 &&
            parsed.Placements[1].StationKey == "Namba" &&
            parsed.Placements[1].DoorDirection == -1,
            "Station[key].Put did not preserve stop position, door side or margins");
        Assert(parsed.Diagnostics.Count == 2,
            "invalid Station.Put door or stopping margin was not diagnosed");

        var tree = new InMemoryScenarioTree();
        tree.Add("Routes/Stations/List.txt",
            "BveTs Station List 2.00:UTF-8\n" +
            "Umeda,大阪梅田,08:30,08:31:30,90,08:29,1,10,0.5,Open,Close,0.1,2\n" +
            "Namba,なんば,08:40,08:42,120,08:39,1,15,0.6,,,,\n");
        BveRouteDocument loadedRoute = BveRouteTextParser.Parse(
            "Routes/main.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Station.Load(\"Stations/List.txt\")\n" +
            "100; .Station['Umeda'].Put(1, -5, 8)\n");
        BveStationListLoadResult lists = BveStationListLoader.Load(loadedRoute, tree);
        BveStationPlacementCatalog placements =
            BveStationPlacementParser.ParseDocument(loadedRoute);
        Assert(BveStationPlacementParser.Validate(placements, lists).Count == 0,
            "valid Station.Put key was not found in Station.Load list");

        BveRouteTimetable timetable = BveRouteTimetableParser.Parse(loadedRoute);
        var mergeDiagnostics = new List<string>();
        List<BveRouteTimetableStop> merged = timetable.MergeStationListStops(
            lists, placements, mergeDiagnostics);
        Assert(merged.Count == 1 &&
            merged[0].StationKey == "Umeda" &&
            merged[0].StationName == "大阪梅田" &&
            merged[0].TrackPosition == 100.0 &&
            merged[0].DoorDirection == 1 &&
            Math.Abs(merged[0].DwellSeconds - 90.0) < 1e-6 &&
            timetable.HasFirstDepartureTime &&
            Math.Abs(timetable.FirstDepartureTimeHours -
                (8f + 31f / 60f + 30f / 3600f)) < 1e-5,
            "Station List timetable and Station.Put stop position were not merged: " +
            "merged=" + merged.Count +
            (merged.Count > 0
                ? ", key=" + merged[0].StationKey +
                  ", name=" + merged[0].StationName +
                  ", pos=" + merged[0].TrackPosition +
                  ", door=" + merged[0].DoorDirection +
                  ", dwell=" + merged[0].DwellSeconds +
                  ", arr=" + merged[0].HasArrivalTime + "/" + merged[0].ArrivalTimeHours +
                  ", dep=" + merged[0].HasDepartureTime + "/" + merged[0].DepartureTimeHours
                : string.Empty) +
            ", first=" + timetable.HasFirstDepartureTime +
            "/" + timetable.FirstDepartureTimeHours +
            ", expected=" + (8f + 31f / 60f + 30f / 3600f) +
            ", diagnostics=" + string.Join(" | ", mergeDiagnostics));
        Assert(timetable.FindNextStop(0.0, 1) == merged[0] &&
            timetable.FindNextStop(150.0, -1) == merged[0],
            "modern Station.Put stop was not included in next-stop lookup");

        BveStationPlacementCatalog unknown = BveStationPlacementParser.ParseDocument(
            BveRouteTextParser.Parse("Routes/unknown.map",
                "BveTs Map 2.02:utf-8\n" +
                "0; .Station['Missing'].Put(-1, -2, 3)\n"));
        Assert(BveStationPlacementParser.Validate(unknown, lists).Count == 1,
            "Station.Put referencing a missing station key was not diagnosed");

        BveRouteTrackStateResult geometry =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(loadedRoute));
        Assert(!geometry.Diagnostics.Exists(delegate(string message)
            {
                return message != null &&
                    (message.Contains("Station.Load") ||
                     message.Contains("Station["));
            }),
            "Station.Load or Station.Put was incorrectly reported as an unsupported geometry command");
    }

    private static void TestBveStationListParser()
    {
        const string stationListText =
            "BveTs Station List 2.00:utf-8\n" +
            "# key,name,arrival,departure,stoppage,default,signal,alighting,passengers,sounds,door settings\n" +
            "Central,Central Station,08:00:00,08:02:00,120,08:00:00,1,25,0.4,arrive,depart,0.05,2\n" +
            "Express,Express Station,p,08:10:00,0,,,,,,,,\n" +
            "Terminal,Terminal Station,,t,180,,,,,,,,\n" +
            "Unscheduled,Unscheduled Station,,,,,,,,,,,\n";

        BveStationListDocument parsed = BveStationListParser.Parse(
            "Routes/Stations/List.txt", stationListText);
        Assert(parsed.Stations.Count == 4 &&
            parsed.ByKey.ContainsKey("Central") &&
            parsed.ByKey["Central"].Name == "Central Station" &&
            parsed.ByKey["Central"].HasArrivalTime &&
            parsed.ByKey["Central"].HasDepartureTime &&
            Math.Abs(parsed.ByKey["Central"].StoppageTimeSeconds - 120.0) < 1e-9 &&
            parsed.ByKey["Central"].SignalFlag == 1 &&
            Math.Abs(parsed.ByKey["Central"].Passengers - 0.4) < 1e-9 &&
            parsed.ByKey["Central"].ArrivalSoundKey == "arrive" &&
            parsed.ByKey["Central"].DepartureSoundKey == "depart" &&
            Math.Abs(parsed.ByKey["Central"].DoorReopen - 0.05) < 1e-9 &&
            Math.Abs(parsed.ByKey["Central"].StuckInDoorSeconds - 2.0) < 1e-9,
            "BVE Station List columns were not parsed into their named fields");
        Assert(parsed.ByKey["Express"].IsPassThrough &&
            parsed.ByKey["Express"].HasDepartureTime &&
            parsed.ByKey["Terminal"].IsTerminal &&
            !parsed.ByKey["Terminal"].HasArrivalTime,
            "Station List pass-through and terminal markers were not preserved");
        Assert(parsed.Diagnostics.Count == 0,
            "valid BVE Station List generated diagnostics");

        BveStationListDocument duplicate = BveStationListParser.Parse(
            "Routes/Stations/duplicate.txt",
            "BveTs Station List 2.00:utf-8\n" +
            "Central,Central\n" +
            "Central,Duplicate\n");
        Assert(duplicate.Stations.Count == 1 &&
            duplicate.Diagnostics.Count == 1,
            "duplicate Station List keys were not rejected");

        var tree = new SelectiveInMemoryScenarioTree();
        tree.Add("Routes/Stations/List.txt", stationListText);
        BveRouteDocument route = BveRouteTextParser.Parse(
            "Routes/route.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Station.Load(\"Stations/List.txt\")\n" +
            "50; .Station['Central'].Put(1, -5, 10)\n" +
            "75; .Station['Unscheduled'].Put(-1, -3, 4)\n");
        BveStationListLoadResult loaded = BveStationListLoader.Load(route, tree);
        Assert(loaded.References.Count == 1 &&
            loaded.Lists.Count == 1 &&
            loaded.StationCount == 4 &&
            tree.ReadPaths.Count == 1 &&
            tree.ReadPaths[0] == "Routes/Stations/List.txt" &&
            tree.RecursiveEnumerationCount == 0,
            "Station.Load did not resolve its relative list path without a recursive scan");

        BveStationPlacementCatalog placements =
            BveStationPlacementParser.ParseDocument(route);
        Assert(placements.Placements.Count == 2 &&
            placements.Placements[0].StationKey == "Central" &&
            placements.Placements[0].DoorDirection == 1 &&
            Math.Abs(placements.Placements[0].TrackPosition - 50.0) < 1e-9 &&
            Math.Abs(placements.Placements[0].RearStopMarginM + 5.0) < 1e-9 &&
            Math.Abs(placements.Placements[0].ForwardStopMarginM - 10.0) < 1e-9 &&
            placements.Placements[1].StationKey == "Unscheduled" &&
            placements.Placements[1].DoorDirection == -1,
            "Station.Put did not preserve scheduled and untimed stop data");
        Assert(BveStationPlacementParser.Validate(placements, loaded).Count == 0,
            "valid Station.Put key was not linked to the loaded Station List");

        BveRouteTimetable timetable = new BveRouteTimetable();
        List<BveRouteTimetableStop> merged = timetable.MergeStationListStops(
            loaded, placements, new List<string>());
        Assert(merged.Count == 2 &&
            timetable.Stops.Count == 2 &&
            timetable.Stops[0].StationName == "Central Station" &&
            timetable.Stops[0].StationKey == "Central" &&
            timetable.Stops[0].IsStationListStop &&
            timetable.Stops[0].DoorDirection == 1 &&
            timetable.Stops[0].HasSignalFlag &&
            timetable.Stops[0].SignalFlag == 1 &&
            Math.Abs(timetable.Stops[0].DwellSeconds - 120.0) < 1e-9 &&
            timetable.Stops[1].StationName == "Unscheduled Station" &&
            timetable.Stops[1].IsStationListStop &&
            !timetable.Stops[1].HasArrivalTime &&
            !timetable.Stops[1].HasDepartureTime &&
            timetable.FindNextStop(0.0, 1).StationKey == "Central" &&
            timetable.FindNextStop(51.0, 1).StationKey == "Unscheduled",
            "Station List merge lost a scheduled or untimed station");

        BveRouteDocument invalidRoute = BveRouteTextParser.Parse(
            "Routes/invalid.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Station['Missing'].Put(1, -1, 1)\n" +
            "10; .Station['BadDoor'].Put(0, -1, 1)\n");
        BveStationPlacementCatalog invalidPlacements =
            BveStationPlacementParser.ParseDocument(invalidRoute);
        Assert(invalidPlacements.Placements.Count == 1 &&
            invalidPlacements.Diagnostics.Count == 1,
            "invalid Station.Put door direction was accepted");
    }

    private static void TestBveStationStopRuntime()
    {
        var passThrough = new BveRouteTimetableStop
        {
            StationKey = "Express",
            StationName = "Express",
            TrackPosition = 80.0,
            IsPassThrough = true
        };
        var central = new BveRouteTimetableStop
        {
            StationKey = "Central",
            StationName = "Central",
            TrackPosition = 100.0,
            RearStopMarginM = -5.0,
            ForwardStopMarginM = 10.0,
            HasStoppageTime = true,
            StoppageTimeSeconds = 3.0
        };
        var terminal = new BveRouteTimetableStop
        {
            StationKey = "Terminal",
            StationName = "Terminal",
            TrackPosition = 200.0,
            IsTerminal = true,
            HasStoppageTime = true,
            StoppageTimeSeconds = 1.0
        };

        var runtime = new BveStationStopRuntime();
        runtime.Configure(new[] { passThrough, central, terminal });
        runtime.Update(0.0, 1, 0.0, 0.1);
        Assert(runtime.NextStop == central &&
            Math.Abs(runtime.DistanceToNextStopMeters - 100.0) < 1e-9 &&
            !runtime.IsWithinStopTolerance &&
            !runtime.IsStoppedAtStop,
            "station runtime did not select the next non-pass-through stop");

        runtime.Update(97.0, 1, 0.0, 1.0);
        Assert(runtime.NextStop == central &&
            runtime.IsWithinStopTolerance &&
            runtime.IsStoppedAtStop &&
            Math.Abs(runtime.DwellElapsedSeconds - 1.0) < 1e-9 &&
            Math.Abs(runtime.RemainingDwellSeconds - 2.0) < 1e-9 &&
            !runtime.CanDepart,
            "station stop tolerance or dwell timer did not start at a valid stop position");

        runtime.Update(97.0, 1, 0.5, 1.0);
        Assert(!runtime.IsStoppedAtStop &&
            Math.Abs(runtime.DwellElapsedSeconds) < 1e-9 &&
            Math.Abs(runtime.RemainingDwellSeconds - 3.0) < 1e-9,
            "station dwell time advanced while the train was moving");

        runtime.Update(97.0, 1, 0.0, 1.0);
        runtime.Update(97.0, 1, 0.0, 1.0);
        runtime.Update(97.0, 1, 0.0, 1.0);
        Assert(runtime.IsStoppedAtStop && runtime.CanDepart &&
            Math.Abs(runtime.RemainingDwellSeconds) < 1e-9,
            "station runtime did not complete the configured stopping time");

        runtime.Update(150.0, -1, 0.0, 0.1);
        Assert(runtime.NextStop == central &&
            Math.Abs(runtime.DistanceToNextStopMeters - 50.0) < 1e-9,
            "station runtime did not select the next stop in reverse direction");

        runtime.Update(200.0, -1, 0.0, 1.0);
        Assert(runtime.NextStop == terminal &&
            runtime.IsWithinStopTolerance &&
            runtime.IsStoppedAtStop &&
            !runtime.CanDepart,
            "terminal station incorrectly allowed departure after its dwell time");

        runtime.Update(205.0, -1, 0.0, 1.0);
        Assert(!runtime.IsWithinStopTolerance,
            "station runtime accepted a position outside Station.Put margins");
    }

    // 2026-12-29a: stop position bar data (signed distance, direction
    // dependent tolerance interval, marker mapping, setting clamp)
    // and the other-track frame / cant / half-sine fixes.
    private static void TestStopPositionBarAndTrackFrameFixes()
    {
        var central = new BveRouteTimetableStop
        {
            StationIndex = 3,
            StationName = "",
            TrackPosition = 100.0,
            RearStopMarginM = -5.0,
            ForwardStopMarginM = 10.0
        };
        var runtime = new BveStationStopRuntime();
        runtime.Configure(new[] { central });

        runtime.Update(0.0, 1, 5.0, 0.1);
        Assert(runtime.NextStop == central &&
            Math.Abs(runtime.SignedDistanceToNextStopMeters - 100.0) < 1e-9 &&
            Math.Abs(runtime.NextStopToleranceMinSignedMeters + 10.0) < 1e-9 &&
            Math.Abs(runtime.NextStopToleranceMaxSignedMeters - 5.0) < 1e-9 &&
            !runtime.IsWithinStopTolerance,
            "signed distance or forward tolerance interval is wrong");
        runtime.Update(97.0, 1, 0.0, 0.1);
        Assert(Math.Abs(runtime.SignedDistanceToNextStopMeters - 3.0) < 1e-9 &&
            runtime.IsWithinStopTolerance && runtime.IsStoppedAtStop,
            "signed distance inside the tolerance was clamped or not green");
        runtime.Update(108.0, 1, 0.0, 0.1);
        Assert(Math.Abs(runtime.SignedDistanceToNextStopMeters + 8.0) < 1e-9 &&
            runtime.IsWithinStopTolerance,
            "overshoot inside the forward margin was not reported signed");

        // Reverse direction: s flips sign and the interval is
        // [Rear, Forward] instead of [-Forward, -Rear].
        runtime.Update(150.0, -1, 5.0, 0.1);
        Assert(runtime.NextStop == central &&
            Math.Abs(runtime.SignedDistanceToNextStopMeters - 50.0) < 1e-9 &&
            Math.Abs(runtime.NextStopToleranceMinSignedMeters + 5.0) < 1e-9 &&
            Math.Abs(runtime.NextStopToleranceMaxSignedMeters - 10.0) < 1e-9 &&
            !runtime.IsWithinStopTolerance,
            "reverse signed distance or tolerance interval is wrong");
        runtime.Update(97.0, -1, 0.0, 0.1);
        Assert(Math.Abs(runtime.SignedDistanceToNextStopMeters + 3.0) < 1e-9 &&
            runtime.IsWithinStopTolerance,
            "reverse in-tolerance position was not green");

        // Marker mapping: centre = target, left = short, right = past,
        // square root over +/-300 m.
        Assert(Math.Abs(BveDrivingInputRuntime
                .StopBarMarkerFraction(0.0) - 0.5) < 1e-9 &&
            Math.Abs(BveDrivingInputRuntime
                .StopBarMarkerFraction(300.0)) < 1e-9 &&
            Math.Abs(BveDrivingInputRuntime
                .StopBarMarkerFraction(-300.0) - 1.0) < 1e-9 &&
            Math.Abs(BveDrivingInputRuntime
                .StopBarMarkerFraction(75.0) - 0.25) < 1e-9 &&
            Math.Abs(BveDrivingInputRuntime
                .StopBarMarkerFraction(-75.0) - 0.75) < 1e-9 &&
            Math.Abs(BveDrivingInputRuntime
                .StopBarMarkerFraction(10000.0)) < 1e-9,
            "stop bar marker fraction mapping is wrong");
        Assert(BveDrivingInputRuntime.FormatStopBarDistanceMeters(123.4) == "123" &&
            BveDrivingInputRuntime.FormatStopBarDistanceMeters(12.34) == "12.3" &&
            BveDrivingInputRuntime.FormatStopBarDistanceMeters(-2.26) == "2.3" &&
            BveDrivingInputRuntime.StopBarStationName(central) == "駅3",
            "stop bar distance or empty station name formatting is wrong");
        Assert(BveCabDisplaySettingsRuntime.ClampStopPositionBarMode(-1) == 0 &&
            BveCabDisplaySettingsRuntime.ClampStopPositionBarMode(1) == 1 &&
            BveCabDisplaySettingsRuntime.ClampStopPositionBarMode(5) == 2 &&
            BveCabDisplaySettingsRuntime.DefaultStopPositionBarMode == 1,
            "stop position bar mode clamp or default is wrong");

        // Half-sine function 0: (1-cos(pi*p))/2, not sin(pi*p/2).
        Assert(Math.Abs(BveTrackGeometryBuilder
                .HalfSineInterpolation(0.0)) < 1e-12 &&
            Math.Abs(BveTrackGeometryBuilder
                .HalfSineInterpolation(0.5) - 0.5) < 1e-12 &&
            Math.Abs(BveTrackGeometryBuilder
                .HalfSineInterpolation(1.0) - 1.0) < 1e-12 &&
            Math.Abs(BveTrackGeometryBuilder
                .HalfSineInterpolation(0.25) -
                (1.0 - Math.Cos(Math.PI * 0.25)) * 0.5) < 1e-12,
            "half-sine interpolation is not (1-cos(pi*p))/2");

        // Derived other track: tangent follows the centreline, so a
        // RadiusH that never unwinds cannot skew a parallel track,
        // and the frame returns to parallel after an authored slew.
        var straightPlayerStates = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 1000.0 }
        };
        BveTrackRailGeometry straightPlayer;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, straightPlayerStates, 10.0, out straightPlayer),
            "straight player rail for derived-frame test was rejected");
        var slewStates = new List<BveRailState>
        {
            new BveRailState
            {
                TrackPosition = 0.0, LateralOffset = 4.0,
                RelativeHorizontalRadius = 100.0,
                ExplicitTrackPositionMask = 3
            },
            new BveRailState
            {
                TrackPosition = 400.0, LateralOffset = 4.0,
                RelativeHorizontalRadius = 100.0,
                ExplicitTrackPositionMask = 3
            },
            new BveRailState
            {
                TrackPosition = 600.0, LateralOffset = 8.0,
                ExplicitTrackPositionMask = 3
            },
            new BveRailState
            {
                TrackPosition = 1000.0, LateralOffset = 8.0,
                ExplicitTrackPositionMask = 3
            }
        };
        BveTrackRailGeometry derived;
        Assert(BveTrackGeometryBuilder.TryBuildDerivedRail(
            1, slewStates, straightPlayer, 10.0, 1000.0, out derived),
            "derived rail for frame test was rejected");
        Func<double, BveRailSample> derivedAt = delegate(double probe)
        {
            foreach (BveRailSample sample in derived.Samples)
                if (Math.Abs(sample.TrackPosition - probe) < 1e-9)
                    return sample;
            return null;
        };
        BveRailSample parallelBefore = derivedAt(200.0);
        BveRailSample slewing = derivedAt(500.0);
        BveRailSample parallelAfter = derivedAt(800.0);
        Assert(parallelBefore != null && slewing != null &&
            parallelAfter != null &&
            Math.Abs(Math.Atan2(parallelBefore.Tangent.X,
                parallelBefore.Tangent.Z)) < 1e-6 &&
            Math.Abs(parallelBefore.Position.X - 4.0) < 1e-6 &&
            Math.Abs(parallelBefore.Position.Y) < 1e-6 &&
            Math.Abs(Math.Atan2(slewing.Tangent.X, slewing.Tangent.Z) -
                Math.Atan2(4.0, 200.0)) < 1e-3 &&
            Math.Abs(Math.Atan2(parallelAfter.Tangent.X,
                parallelAfter.Tangent.Z)) < 1e-6 &&
            Math.Abs(parallelAfter.Position.X - 8.0) < 1e-6,
            "derived frame did not follow the centreline direction");

        // Offset must not ride the player rail's cant: a parallel
        // track authored at Y = 0 stays at the player's height even
        // on a canted curve (previously lifted by ~1 m at X = 10).
        var cantedPlayerStates = new List<BveRailState>
        {
            new BveRailState
            {
                TrackPosition = 0.0, CurveRadius = 500.0,
                Cant = 0.15, Gauge = 1.435
            },
            new BveRailState
            {
                TrackPosition = 1000.0, CurveRadius = 500.0,
                Cant = 0.15, Gauge = 1.435
            }
        };
        BveTrackRailGeometry cantedPlayer;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, cantedPlayerStates, 10.0, out cantedPlayer),
            "canted player rail for offset test was rejected");
        var parallelStates = new List<BveRailState>
        {
            new BveRailState
            {
                TrackPosition = 0.0, LateralOffset = 10.0,
                ExplicitTrackPositionMask = 3
            },
            new BveRailState
            {
                TrackPosition = 1000.0, LateralOffset = 10.0,
                ExplicitTrackPositionMask = 3
            }
        };
        BveTrackRailGeometry parallelDerived;
        Assert(BveTrackGeometryBuilder.TryBuildDerivedRail(
            1, parallelStates, cantedPlayer, 10.0, 1000.0,
            out parallelDerived),
            "derived rail for cant-offset test was rejected");
        BveRailSample playerProbe = null, derivedProbe = null;
        foreach (BveRailSample sample in cantedPlayer.Samples)
            if (Math.Abs(sample.TrackPosition - 500.0) < 1e-9)
                playerProbe = sample;
        foreach (BveRailSample sample in parallelDerived.Samples)
            if (Math.Abs(sample.TrackPosition - 500.0) < 1e-9)
                derivedProbe = sample;
        Assert(playerProbe != null && derivedProbe != null &&
            Math.Abs(derivedProbe.Position.Y - playerProbe.Position.Y) < 0.01 &&
            Math.Abs(Math.Atan2(derivedProbe.Tangent.X,
                    derivedProbe.Tangent.Z) -
                Math.Atan2(playerProbe.Tangent.X,
                    playerProbe.Tangent.Z)) < 0.01,
            "derived offset rode the player cant or frame skewed on a curve");

        // Player Curve / Curve.End / Curve.SetFunction must not
        // overwrite another track's authored cant or function.
        BveRouteDocument cantDocument = BveRouteTextParser.Parse(
            "cant-no-overwrite.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Track['Outer'].Position(4, 0); " +
            ".Track['Outer'].Cant.Begin(0.12)\n" +
            "100; .Curve.Begin(500, 0.08)\n" +
            "200; .Curve.End()\n" +
            "300; .Curve.SetFunction(1)\n");
        BveRouteTrackStateResult cantResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(cantDocument));
        List<BveRailState> outerStates =
            cantResult.RailStates[cantResult.TrackKeyToRailIndex["Outer"]];
        bool outerCantKept = outerStates.Count > 0;
        foreach (BveRailState state in outerStates)
            if (Math.Abs(state.Cant - 0.12) > 1e-9 ||
                state.CurveInterpolationFunction != 0)
                outerCantKept = false;
        Assert(outerCantKept,
            "player curve commands overwrote the named track's cant or function");
        BveRouteDocument legacyCantDocument = BveRouteTextParser.Parse(
            "legacy-cant-no-overwrite.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Curve.Begin(500, 0.08)\n" +
            "100; .Rail(1).Curve(-300, -0.05)\n" +
            "200; .Rail(0).Curve.End()\n");
        BveRouteTrackStateResult legacyCantResult =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(legacyCantDocument));
        List<BveRailState> legacyRail1 = legacyCantResult.RailStates[1];
        Assert(Math.Abs(legacyRail1[legacyRail1.Count - 1].Cant + 0.05) < 1e-9,
            "player Curve.End overwrote a legacy rail's cant");

        // Rear streaming window covers the full draw distance.
        double loadMin, loadMax, evictMin, evictMax;
        BveSceneryChunkPlanner.ComputeLoadWindow(
            10000.0, 1499.0, 0.0, 1, out loadMin, out loadMax);
        BveSceneryChunkPlanner.ComputeEvictWindow(
            10000.0, 1499.0, 0.0, 1, out evictMin, out evictMax);
        Assert(Math.Abs((10000.0 - loadMin) - 1499.0) < 1e-9 &&
            10000.0 - evictMin > 1499.0,
            "rear streaming window is shorter than the draw distance");
    }

    private static void TestBveBackgroundChange()
    {
        BveRouteDocument route = BveRouteTextParser.Parse(
            "Routes/background.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Background.Change('SkyDay')\n" +
            "100; .Background.Change(\"SkyNight\")\n" +
            "100; .Background.Change('SkyRain')\n" +
            "150; .Background.Change('MissingSky')\n" +
            "200; .Background.Change()\n");
        BveBackgroundChangeCatalog catalog =
            BveBackgroundChangeParser.ParseDocument(route);
        Assert(catalog.Changes.Count == 4 &&
            catalog.Changes[0].StructureKey == "SkyDay" &&
            catalog.Changes[0].TrackPosition == 0.0 &&
            catalog.Changes[1].StructureKey == "SkyNight" &&
            catalog.Changes[1].TrackPosition == 100.0 &&
            catalog.Changes[2].StructureKey == "SkyRain" &&
            catalog.Changes[2].SourceOrder > catalog.Changes[1].SourceOrder &&
            catalog.Diagnostics.Count == 1,
            "Background.Change keys, route positions or invalid-command diagnostics were not parsed");

        BveRouteTrackStateResult geometry =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(route));
        Assert(!geometry.Diagnostics.Exists(delegate(string message)
        {
            return message != null && message.Contains("Background.Change");
        }), "Background.Change was incorrectly reported as an unsupported geometry command");

        var sourceModels = new BveStructureModelLoadResult { IsValid = true };
        sourceModels.StructureKeyToIndex.Add("SkyDay", 0);
        sourceModels.StructureKeyToIndex.Add("SkyNight", 1);
        sourceModels.StructureKeyToIndex.Add("SkyRain", 2);
        sourceModels.Templates.Add(0, new List<UnityEngine.GameObject>
        {
            CreateBackgroundTestTemplate("SkyDay")
        });
        sourceModels.Templates.Add(1, new List<UnityEngine.GameObject>
        {
            CreateBackgroundTestTemplate("SkyNight")
        });
        sourceModels.Templates.Add(2, new List<UnityEngine.GameObject>
        {
            CreateBackgroundTestTemplate("SkyRain")
        });

        var parent = new UnityEngine.GameObject("Background Test Camera");
        var diagnostics = new List<string>();
        BveBackgroundSceneController controller =
            BveBackgroundSceneController.Build(
                catalog, sourceModels, parent.transform, 0.0, diagnostics);
        Assert(controller != null &&
            controller.Root != null &&
            controller.LoadedBackgroundCount == 3 &&
            controller.HasActiveBackground &&
            controller.ActiveStructureKey == "SkyDay",
            "Background.Change did not create and activate the first camera-centred background");

        Assert(controller.ApplyTrackPosition(99.0) &&
            controller.ActiveStructureKey == "SkyDay",
            "Background.Change switched too early before its route distance");
        Assert(controller.ApplyTrackPosition(100.0) &&
            controller.ActiveStructureKey == "SkyRain",
            "same-distance Background.Change did not let the last map command win");
        Assert(controller.ApplyTrackPosition(50.0) &&
            controller.ActiveStructureKey == "SkyDay",
            "reverse travel did not restore the preceding route background");
        Assert(controller.ApplyTrackPosition(150.0) &&
            controller.ActiveStructureKey == "SkyRain" &&
            controller.HasActiveBackground,
            "a missing Background.Change model blanked the last valid background");
        Assert(!controller.ApplyTrackPosition(double.NaN) &&
            controller.ActiveStructureKey == "SkyRain",
            "invalid route position changed the active background");
        Assert(diagnostics.Count == 2 &&
            diagnostics.Exists(delegate(string message)
            {
                return message != null && message.Contains("MissingSky");
            }) &&
            diagnostics.Exists(delegate(string message)
            {
                return message != null && message.Contains("背景モデルを読み込みました");
            }),
            "missing background models were not diagnosed while valid models remained usable");

        UnityEngine.Object.Destroy(controller.Root);
        for (int i = 0; i < sourceModels.Templates.Count; i++)
            foreach (UnityEngine.GameObject template in sourceModels.Templates[i])
                if (template != null) UnityEngine.Object.Destroy(template);
        UnityEngine.Object.Destroy(parent);
    }

    private static void TestBveMapSound()
    {
        // Mirrors the Hankyu 普通1130 shape: Sound.Load + Sound3D.Load in
        // the wrapper map, announcements as Sound['key'].Play() at
        // distances, one intentionally silent key (empty path), one
        // missing file, and a Sound3D crossing that must not be treated
        // as a map-sound Play event.
        var tree = new SelectiveInMemoryScenarioTree();
        tree.Add("L53/hankyu_new/Sounds1130.csv",
            "BveTs Sound List 2.00:shift_jis,\n" +
            "kawanishi_1,Sounds\\kawanishi_1.wav\n" +
            "A-forOU,Sounds\\A-forOU.wav\n" +
            "umeda_1a,\n" +
            "missing_key,Sounds\\nope.wav\n" +
            "kawanishi_1,Sounds\\duplicate.wav\n");
        tree.AddBytes("L53/hankyu_new/Sounds/kawanishi_1.wav",
            new byte[] { 1, 2, 3 });
        tree.AddBytes("L53/hankyu_new/Sounds/A-forOU.wav",
            new byte[] { 4, 5, 6 });
        // Sound3D list mirrors 202212_Sounds3D_1130.csv: crossing has
        // no radius column, chime carries radius 30, one file missing.
        tree.Add("L53/hankyu_new/Sounds3D.csv",
            "BveTs Sound List 2.00:shift_jis,\n" +
            "crossing,Sounds\\crossing.wav\n" +
            "chime,Sounds\\chime.wav,30\n" +
            "gone,Sounds\\gone.wav,10\n");
        tree.AddBytes("L53/hankyu_new/Sounds/crossing.wav",
            new byte[] { 7, 8, 9 });
        tree.AddBytes("L53/hankyu_new/Sounds/chime.wav",
            new byte[] { 10, 11, 12 });

        BveRouteDocument route = BveRouteTextParser.Parse(
            "L53/hankyu_new/Map1130.txt",
            "BveTs Map 2.02:utf-8\n" +
            "Sound.Load('Sounds1130.csv');\n" +
            "Sound3D.Load('Sounds3D.csv');\n" +
            "6675;\tSound['kawanishi_1'].Play();\n" +
            "7130;\tSound['A-forOU'].Play();\n" +
            "9000;\tSound3D['crossing'].Put(-3.5, 3);\n" +
            "9500;\tSound3D['chime'].Put(6, 3);\n" +
            "9600;\tSound3D['gone'].Put(0, 2);\n" +
            "9700;\tSound3D['unknown3d'].Put(1, 1);\n" +
            "10000;\tSound['unknown_key'].Play();\n" +
            "11000;\tSound['missing_key'].Play();\n" +
            "24340;\tSound['umeda_1a'].Play();\n");
        BveMapSoundCatalog catalog = BveMapSoundLoader.Load(route, tree);
        Assert(catalog.Entries.Count == 4 &&
            catalog.ByKey["kawanishi_1"].Exists &&
            catalog.ByKey["kawanishi_1"].ResolvedPath ==
                "L53/hankyu_new/Sounds/kawanishi_1.wav" &&
            catalog.ByKey["A-forOU"].Exists &&
            !catalog.ByKey["umeda_1a"].Exists &&
            string.IsNullOrEmpty(catalog.ByKey["umeda_1a"].Diagnostic) &&
            !catalog.ByKey["missing_key"].Exists,
            "Sound List entries, duplicate keys or silent keys were not parsed/resolved");
        Assert(catalog.PlayEvents.Count == 5 &&
            catalog.PlayEvents[0].Key == "kawanishi_1" &&
            catalog.PlayEvents[0].TrackPosition == 6675.0 &&
            catalog.PlayableEventCount == 2 &&
            catalog.Diagnostics.Exists(delegate(string message)
            {
                return message != null &&
                    message.Contains("unknown_key");
            }) &&
            catalog.Diagnostics.Exists(delegate(string message)
            {
                return message != null &&
                    message.Contains("missing_key");
            }) &&
            !catalog.Diagnostics.Exists(delegate(string message)
            {
                return message != null && message.Contains("umeda_1a");
            }),
            "Sound['key'].Play events or their diagnostics were not collected");
        Assert(tree.RecursiveEnumerationCount == 0,
            "map sound loading enumerated the whole selective (SAF) tree");

        // Sound3D: separate namespace, radius column, Put placements.
        Assert(catalog.Sound3DEntries.Count == 3 &&
            catalog.Sound3DByKey["crossing"].Exists &&
            catalog.Sound3DByKey["crossing"].Radius == 0.0 &&
            catalog.Sound3DByKey["chime"].Exists &&
            catalog.Sound3DByKey["chime"].Radius == 30.0 &&
            !catalog.Sound3DByKey["gone"].Exists &&
            catalog.Sound3DPlacements.Count == 4 &&
            catalog.Sound3DPlacements[0].Key == "crossing" &&
            catalog.Sound3DPlacements[0].TrackPosition == 9000.0 &&
            catalog.Sound3DPlacements[0].X == -3.5 &&
            catalog.Sound3DPlacements[0].Y == 3.0 &&
            catalog.Sound3DPlacements[1].Key == "chime" &&
            catalog.PlayableSound3DPlacementCount == 2 &&
            catalog.Diagnostics.Exists(delegate(string message)
            {
                return message != null && message.Contains("unknown3d");
            }),
            "Sound3D list/placements were not parsed/resolved");

        // Gain curve: full at the source, half at the radius, below
        // the audible threshold past AudibleRange, default radius for
        // rows that omit it (crossing), invalid input silent.
        Assert(Math.Abs(BveSound3DGain.Compute(30.0, 0.0) - 1.0) < 1e-9 &&
            Math.Abs(BveSound3DGain.Compute(30.0, 30.0) - 0.5) < 1e-9 &&
            BveSound3DGain.Compute(30.0, 60.0) <
                BveSound3DGain.Compute(30.0, 30.0) &&
            BveSound3DGain.Compute(30.0,
                BveSound3DGain.AudibleRange(30.0) + 1.0) <
                BveSound3DGain.AudibleGainThreshold &&
            Math.Abs(BveSound3DGain.Compute(0.0,
                    BveSound3DGain.DefaultRadiusMeters) - 0.5) < 1e-9 &&
            BveSound3DGain.Compute(30.0, double.NaN) == 0.0,
            "Sound3D distance gain curve is wrong");

        // Station sound trigger: silent at scenario start (already
        // stopped at the origin), departure key once when the dwell
        // ends, arrival key once on stopping at the next station, no
        // refire on creep/re-stop.
        var trigger = new BveStationSoundTrigger();
        object origin = new object();
        object nextStation = new object();
        Assert(trigger.Update(origin, true, false,
                null, "hibarigaoka_tojime").Count == 0 &&
            trigger.Update(origin, true, true,
                null, "hibarigaoka_tojime").Count == 1 &&
            trigger.Update(origin, true, true,
                null, "hibarigaoka_tojime").Count == 0 &&
            trigger.Update(nextStation, false, false,
                "umeda_t", "tojime_2").Count == 0 &&
            trigger.Update(nextStation, true, false,
                "umeda_t", "tojime_2")[0] == "umeda_t" &&
            trigger.Update(nextStation, false, false,
                "umeda_t", "tojime_2").Count == 0 &&
            trigger.Update(nextStation, true, false,
                "umeda_t", "tojime_2").Count == 0 &&
            trigger.Update(nextStation, true, true,
                "umeda_t", "tojime_2")[0] == "tojime_2" &&
            trigger.Update(null, false, false, null, null).Count == 0,
            "station arrival/departure sound trigger fired wrongly");

        BveRouteTrackStateResult geometry =
            BveRouteTrackStateInterpreter.Interpret(
                BveRouteTimelineBuilder.Build(route));
        Assert(!geometry.Diagnostics.Exists(delegate(string message)
        {
            return message != null && message.Contains("Sound[");
        }), "Sound['key'].Play was reported as an unsupported geometry command");

        // Scheduler: events behind the start never fire late, crossing
        // fires once in order, teleports do not burst-fire, and a
        // backward jump re-arms later events.
        var scheduler = new BveMapSoundEventScheduler();
        scheduler.Configure(catalog.PlayEvents, 7000.0);
        Assert(scheduler.NextEvent != null &&
            scheduler.NextEvent.Key == "A-forOU" &&
            scheduler.Advance(7129.0).Count == 0,
            "map sound scheduler fired an event behind the start or too early");
        List<BveMapSoundPlayEvent> due = scheduler.Advance(7130.0);
        Assert(due.Count == 1 && due[0].Key == "A-forOU" &&
            scheduler.Advance(7200.0).Count == 0,
            "map sound scheduler did not fire exactly once at the event distance");
        Assert(scheduler.Advance(20000.0).Count == 0 &&
            scheduler.NextEvent != null &&
            scheduler.NextEvent.Key == "umeda_1a",
            "a forward teleport burst-fired skipped announcements");
        Assert(scheduler.Advance(6000.0).Count == 0 &&
            scheduler.NextEvent != null &&
            scheduler.NextEvent.Key == "kawanishi_1" &&
            scheduler.Advance(6675.0).Count == 1,
            "a backward jump did not re-arm later announcements");
        Assert(scheduler.Advance(double.NaN).Count == 0,
            "an invalid position fired a map sound event");

        // Track noise: RollingNoise.Change selects the [Run] band,
        // JointNoise.Play fires [Joint] keys, floor(rand(6)+20)
        // evaluates into 20-25, FlangeNoise.Change selects the
        // [Flange] loop and an unevaluable argument is diagnosed,
        // not guessed.
        BveRouteDocument noiseRoute = BveRouteTextParser.Parse(
            "L53/hankyu_new/Map1130_common.txt",
            "BveTs Map 2.02:utf-8\n" +
            "0;\tRollingNoise.Change(7);\n" +
            "100;\tJointNoise.Play(0);\n" +
            "200;\tJointNoise.Play(floor(rand(6)+20));\n" +
            "300;\tRollingNoise.Change(0);\n" +
            "400;\tFlangeNoise.Change(1);\n" +
            "500;\tJointNoise.Play(bogus);\n" +
            "600;\tJointNoise.Play(32);\n");
        BveMapSoundCatalog noiseCatalog =
            BveMapSoundLoader.Load(noiseRoute, tree);
        Assert(noiseCatalog.TrackNoiseEvents.Count == 6 &&
            noiseCatalog.RollingNoiseChangeCount == 2 &&
            noiseCatalog.JointNoisePlayCount == 3 &&
            noiseCatalog.FlangeNoiseChangeCount == 1 &&
            noiseCatalog.TrackNoiseEvents[0].Kind ==
                BveTrackNoiseKind.Rolling &&
            noiseCatalog.TrackNoiseEvents[0].Index == 7 &&
            noiseCatalog.TrackNoiseEvents[2].Index >= 20 &&
            noiseCatalog.TrackNoiseEvents[2].Index <= 25 &&
            noiseCatalog.Diagnostics.Exists(delegate(string message)
            {
                return message != null &&
                    message.Contains("JointNoise.Play") &&
                    message.Contains("bogus");
            }),
            "RollingNoise/JointNoise commands were not collected");

        // Scheduler: the band in effect at the start applies at once,
        // joints behind the start never fire, crossing fires once,
        // teleports re-derive the band without burst-firing joints.
        // The flange index is state like the rolling band: -1 before
        // its Change at 400 m, 1 after it, re-derived on teleport.
        var noiseScheduler = new BveTrackNoiseScheduler();
        noiseScheduler.Configure(noiseCatalog.TrackNoiseEvents, 150.0);
        Assert(noiseScheduler.CurrentFlangeIndex == -1 &&
            noiseScheduler.NextFlangeEvent != null &&
            noiseScheduler.NextFlangeEvent.Index == 1 &&
            noiseScheduler.NextFlangeEvent.TrackPosition == 400.0 &&
            noiseScheduler.CurrentRollingIndex == 7 &&
            noiseScheduler.NextRollingEvent != null &&
            noiseScheduler.NextRollingEvent.Index == 0 &&
            noiseScheduler.NextRollingEvent.TrackPosition == 300.0 &&
            noiseScheduler.NextJointEvent != null &&
            noiseScheduler.NextJointEvent.TrackPosition == 200.0 &&
            noiseScheduler.Advance(199.0).Count == 0,
            "track noise scheduler lost the initial band or fired early");
        List<BveTrackNoiseEvent> jointDue = noiseScheduler.Advance(250.0);
        Assert(jointDue.Count == 1 && jointDue[0].Index >= 20 &&
            jointDue[0].Index <= 25 &&
            noiseScheduler.Advance(350.0).Count == 0 &&
            noiseScheduler.CurrentRollingIndex == 0 &&
            noiseScheduler.CurrentFlangeIndex == -1 &&
            noiseScheduler.Advance(450.0).Count == 0 &&
            noiseScheduler.CurrentFlangeIndex == 1,
            "joint play or rolling/flange change did not fire at its distance");
        Assert(noiseScheduler.Advance(20000.0).Count == 0 &&
            noiseScheduler.CurrentRollingIndex == 0 &&
            noiseScheduler.CurrentFlangeIndex == 1 &&
            noiseScheduler.NextJointEvent == null &&
            noiseScheduler.Advance(50.0).Count == 0 &&
            noiseScheduler.CurrentRollingIndex == 7 &&
            noiseScheduler.CurrentFlangeIndex == -1 &&
            noiseScheduler.Advance(100.0).Count == 1,
            "track noise teleport/backward jump handling is wrong");

        // Flange: no authored curve, so volume 1 / pitch 1 on
        // curves, silent on straight track and at a stand.
        Assert(BveFlangeNoiseGain.ComputeVolume(0.0, 12.5) == 0.0 &&
            BveFlangeNoiseGain.ComputeVolume(1.0 / 300.0, 0.0) == 0.0 &&
            BveFlangeNoiseGain.ComputeVolume(1.0 / 300.0, 12.5) == 1.0 &&
            BveFlangeNoiseGain.ComputeVolume(-1.0 / 300.0, 12.5) == 1.0 &&
            BveFlangeNoiseGain.ComputeVolume(double.NaN, 12.5) == 0.0 &&
            BveFlangeNoiseGain.ComputePitch(12.5) == 1.0 &&
            BveFlangeNoiseGain.ComputePitch(0.0) == 1.0,
            "flange noise volume/pitch is not authored-only");

        // Vehicle runtime: bands decode lazily on selection, an
        // undefined band falls back to the lowest defined one, joint
        // clips play by key, and the HUD line names all three states.
        var audioTree = new SelectiveInMemoryScenarioTree();
        byte[] bandWav = BuildTestWav(1, 22050, 8,
            new byte[] { 128, 160, 192, 224 });
        audioTree.AddBytes("Vehicle/Run1.wav", bandWav);
        audioTree.AddBytes("Vehicle/Run7.wav", bandWav);
        audioTree.AddBytes("Vehicle/Joint21.wav", bandWav);
        audioTree.AddBytes("Vehicle/Flange0.wav", bandWav);
        var audioObject = new UnityEngine.GameObject("Track Noise Audio");
        BVE.Unity.BveVehicleAudioRuntime audio =
            audioObject.AddComponent<BVE.Unity.BveVehicleAudioRuntime>();
        audio.Configure(new List<BVE.Unity.Import.BveVehicleSoundEntry>
        {
            new BVE.Unity.Import.BveVehicleSoundEntry
            {
                Section = "Run", Key = "1", Exists = true,
                ResolvedPath = "Vehicle/Run1.wav"
            },
            new BVE.Unity.Import.BveVehicleSoundEntry
            {
                Section = "Run", Key = "7", Exists = true,
                ResolvedPath = "Vehicle/Run7.wav"
            },
            new BVE.Unity.Import.BveVehicleSoundEntry
            {
                Section = "Switch", Key = "21", Exists = true,
                ResolvedPath = "Vehicle/Joint21.wav"
            },
            new BVE.Unity.Import.BveVehicleSoundEntry
            {
                Section = "Flange", Key = "0", Exists = true,
                ResolvedPath = "Vehicle/Flange0.wav"
            }
        }, audioTree);
        audio.SetRollingBand(7);
        audio.UpdateTrainState(12f, 0, 0);
        audio.PlayJoint(21);
        string summary = audio.BuildDiagnosticSummary();
        Assert(summary.Contains("走行・継目音: 帯域7") &&
            summary.Contains("読込 1/2帯域") &&
            summary.Contains("継目 再生1件") &&
            summary.Contains("直近21"),
            "track noise HUD diagnostic is wrong: " + summary);
        audio.SetRollingBand(0);
        summary = audio.BuildDiagnosticSummary();
        Assert(summary.Contains("帯域0は車両に未定義") &&
            summary.Contains("帯域1で代替"),
            "undefined rolling band did not fall back: " + summary);
        audio.PlayJoint(99);
        Assert(audio.BuildDiagnosticSummary().Contains("未定義1件"),
            "undefined joint key was not counted in the HUD diagnostic");

        // Flange: an index the vehicle does not define falls back to
        // the lowest defined loop; on an R300 curve at speed the HUD
        // line names the radius and a non-zero volume, and on
        // straight track it reports silence by design.
        audio.SetFlangeBand(1);
        audio.SetCurveCurvature(1.0 / 300.0);
        for (int i = 0; i < 40; i++)
            audio.UpdateTrainState(12.5f, 0, 0);
        summary = audio.BuildDiagnosticSummary();
        Assert(summary.Contains("フランジ音: 帯域1は車両に未定義") &&
            summary.Contains("帯域0で代替") &&
            summary.Contains("R約300m") &&
            !summary.Contains("音量0%"),
            "flange HUD diagnostic is wrong: " + summary);
        audio.SetCurveCurvature(0.0);
        for (int i = 0; i < 80; i++)
            audio.UpdateTrainState(12.5f, 0, 0);
        summary = audio.BuildDiagnosticSummary();
        Assert(summary.Contains("直線(無音)") &&
            summary.Contains("音量0%"),
            "flange did not fall silent on straight track: " + summary);
    }

    private static UnityEngine.GameObject CreateBackgroundTestTemplate(string name)
    {
        var template = new UnityEngine.GameObject(name);
        template.AddComponent<UnityEngine.MeshFilter>().sharedMesh =
            new UnityEngine.Mesh();
        UnityEngine.MeshRenderer renderer =
            template.AddComponent<UnityEngine.MeshRenderer>();
        renderer.enabled = false;
        return template;
    }

    private static void TestWorldRuntimeRoutePipeline()
    {
        BveRouteDocument route = BveRouteTextParser.Parse(
            "runtime-test.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Structure.Load(7, \"Structures/Platform.x\")\n" +
            "0; .Structure(7).Put(1.5, 2, 3)\n" +
            "0; .Rail(0).Curve(500)\n" +
            "100; .Curve(0)\n" +
            "200; .Gradient(5)\n");
        var world = new BveWorldRuntime();
        List<string> diagnostics;
        Assert(world.LoadRoute(route, out diagnostics),
            "Unity world runtime did not render interpreted route geometry: " +
            string.Join(" | ", diagnostics));
        Assert(world.StructureCatalog != null &&
            world.StructureCatalog.Declarations.Count == 1 &&
            world.StructureCatalog.Declarations[7].ModelPath == "Structures/Platform.x" &&
            world.StructureCatalog.Declarations[7].TrackPosition == 0.0,
            "route document Structure.Load declarations were not connected to the Unity world runtime");
        Assert(world.StructurePlacementCatalog != null &&
            world.StructurePlacementCatalog.Placements.Count == 1 &&
            world.StructurePlacementCatalog.Placements[0].StructureIndex == 7 &&
            Math.Abs(world.StructurePlacementCatalog.Placements[0].X - 1.5) < 1e-9 &&
            world.StructurePlacementCatalog.Placements[0].TrackPosition == 0.0,
            "route document Structure.Put placements were not connected to the Unity world runtime");

        System.Reflection.FieldInfo previewRootField =
            typeof(BveWorldRuntime).GetField(
                "trackRoot",
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic);
        Assert(previewRootField != null &&
            previewRootField.GetValue(world) == null &&
            diagnostics.Exists(x => x.Contains("Structure List") &&
                x.Contains(".x")),
            "BVE route loading kept synthetic preview rails instead of reserving visible track for referenced .x assets");
    }


    private static void TestScenarioToWorldLaunch()
    {
        BveScenarioInfo scenario = BveScenarioParser.Parse(
            "Sample/scenario.txt",
            "BveTs Scenario\n" +
            "Title = World Launch Test\n" +
            "Route = route.map\n" +
            "Vehicle = Vehicle/Vehicle.txt\n");

        var available = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Sample/scenario.txt",
            "Sample/route.map",
            "Sample/Vehicle/Vehicle.txt"
        };
        scenario.ResolvedRoutes = BveScenarioReferenceResolver.Resolve(
            scenario.SourceName, scenario.Routes, available);
        scenario.ResolvedVehicles = BveScenarioReferenceResolver.Resolve(
            scenario.SourceName, scenario.Vehicles, available);

        var tree = new InMemoryScenarioTree();
        tree.Add("Sample/route.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Structure.Load(7, \"Structures/Platform.x\")\n" +
            "0; .Structure.Load(\"../Shared/List.txt\")\n" +
            "0; .Background.Change('Rail')\n" +
            "0; .Station.Load(\"Stations/List.txt\")\n" +
            "0; .Station['Osaka'].Put(1, -5, 5)\n" +
            "0; .Structure(7).Put(0, 0, 0)\n" +
            "0; .Structure['Rail'].Put('0', 0, 0, 0, 0, 0, 0, 3, 20)\n" +
            "0; .Repeater['Sleepers'].Begin0('0', 3, 20, 50, 'Rail')\n" +
            "0; .Structure.FreeObj(3, \"Structures/Platform.x\")\n" +
            "0; .Rail(0).Curve(0)\n" +
            "25; .Rail(0).FreeObj(3).Put(2, 0, 10)\n" +
            "100; .Repeater['Sleepers'].End()\n" +
            "100; .Curve(0)\n");
        tree.Add("Sample/Stations/List.txt",
            "BveTs Station List 2.00:utf-8\n" +
            "Osaka,大阪,08:30:00,08:31:00,60,08:29:00,1,8,0.5,Open,Close,0.1,2\n");
        tree.Add("Sample/Structures/Platform.x",
            "xof 0303txt 0032\n" +
            "Mesh Platform {\n" +
            "4; 0;0;0;, 1;0;0;, 1;1;0;, 0;1;0;;\n" +
            "1; 4; 0,1,2,3;;\n" +
            " MeshNormals { 4; 0;0;1;, 0;0;1;, 0;0;1;, 0;0;1;; " +
            "1; 4; 0,1,2,3;; }\n" +
            " MeshTextureCoords { 4; 0;0;, 1;0;, 1;1;, 0;1;; }\n" +
            " MeshMaterialList { 1; 1; 0;; " +
            "Material PlatformMat { 1;1;1;1;; 16; 0;0;0;; 0;0;0;; } }\n" +
            "}\n");
        tree.Add("Shared/List.txt",
            "BveTs Structure List 2.00:utf-8\n" +
            "Rail, ../Models/Rail.x\n");
        tree.Add("Models/Rail.x",
            "xof 0303txt 0032\n" +
            "Mesh Rail {\n" +
            "4; -0.5;0;0;, 0.5;0;0;, 0.5;0.2;0;, -0.5;0.2;0;;\n" +
            "1; 4; 0,1,2,3;;\n" +
            " MeshNormals { 4; 0;0;1;, 0;0;1;, 0;0;1;, 0;0;1;; " +
            "1; 4; 0,1,2,3;; }\n" +
            " MeshTextureCoords { 4; 0;0;, 1;0;, 1;1;, 0;1;; }\n" +
            " MeshMaterialList { 1; 1; 0;; " +
            "Material RailMat { 0.3;0.3;0.3;1;; 16; 0;0;0;; 0;0;0;; } }\n" +
            "}\n");
        tree.Add("Sample/Vehicle/Vehicle.txt",
            "BveTs Vehicle 2.00:utf-8\n" +
            "PerformanceCurve = Performance/curve.txt\n" +
            "Parameters = Parameters.txt\n" +
            "Sound = Sound.cfg\n");
        tree.Add("Sample/Vehicle/Performance/curve.txt",
            "[Power]\n" +
            "Force = power/force.csv\n" +
            "MaxForce = power/max-force.csv\n" +
            "Current = power/current.csv\n" +
            "MaxCurrent = power/max-current.csv\n" +
            "NoLoadCurrent = power/no-load-current.csv\n" +
            "Params = power/params.csv\n" +
            "[Brake]\n" +
            "Force = brake/force.csv\n" +
            "MaxForce = brake/max-force.csv\n" +
            "Current = brake/current.csv\n" +
            "MaxCurrent = brake/max-current.csv\n" +
            "NoLoadCurrent = brake/no-load-current.csv\n" +
            "Params = brake/params.csv\n");
        tree.Add("Sample/Vehicle/Performance/power/force.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n" +
            "0,100000,80000\n50,75000,60000\n100,50000,40000\n");
        tree.Add("Sample/Vehicle/Performance/power/current.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n" +
            "0,1000,800\n50,750,600\n100,500,400\n");
        tree.Add("Sample/Vehicle/Performance/brake/force.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n" +
            "0,90000\n50,60000\n100,30000\n");
        tree.Add("Sample/Vehicle/Performance/brake/current.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n" +
            "0,800\n50,500\n100,200\n");
        tree.Add("Sample/Vehicle/Performance/power/max-force.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n0,110000,90000\n50,80000,65000\n100,55000,45000\n");
        tree.Add("Sample/Vehicle/Performance/power/max-current.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n0,1100,900\n50,850,700\n100,600,500\n");
        tree.Add("Sample/Vehicle/Performance/power/no-load-current.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n0,100,100\n50,100,100\n100,100,100\n");
        tree.Add("Sample/Vehicle/Performance/power/params.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n" +
            "BreakerDelay_On,0.1,0.1\n" +
            "BreakerDelay_Off,0.1,0.1\n" +
            "RequiredNotch_Up,1,2\n");
        tree.Add("Sample/Vehicle/Performance/brake/max-force.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n0,95000\n50,65000\n100,35000\n");
        tree.Add("Sample/Vehicle/Performance/brake/max-current.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n0,850\n50,550\n100,250\n");
        tree.Add("Sample/Vehicle/Performance/brake/no-load-current.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n0,0\n50,0\n100,0\n");
        tree.Add("Sample/Vehicle/Performance/brake/params.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n" +
            "BreakerDelay_On,0.2\n" +
            "BreakerDelay_Off,0.2\n" +
            "CurrentReducingTime,0.5\n");
        tree.Add("Sample/Vehicle/Parameters.txt",
            "BveTs Vehicle Parameters 2.01:utf-8\n" +
            "FirstCar = M\n" +
            "LoadCompensating = true\n" +
            "[Cab]\n" +
            "PowerNotchCount = 6\n" +
            "BrakeNotchCount = 7\n" +
            "HoldingSpeedNotchCount = 2\n" +
            "[Ecb]\n" +
            "MaximumPressure = 440000\n" +
            "[Dynamics]\n" +
            "MotorcarWeight = 40000\n" +
            "TrailerWeight = 35000\n" +
            "MotorcarCount = 4\n" +
            "TrailerCount = 2\n" +
            "MotorcarInertiaFactor = 0.12\n" +
            "TrailerInertiaFactor = 0.06\n" +
            "CarLength = 19.5\n");
        tree.Add("Sample/Vehicle/Sound.cfg",
            "[Horn]\nBegin = Sound/horn.wav\n");
        tree.Add("Sample/Vehicle/Sound/horn.wav", "audio");

        var world = new BveWorldRuntime();
        BveScenarioWorldLoadResult opened = BveScenarioWorldLauncher.Open(
            scenario, 0, 0, tree, world);

        Assert(opened.Success,
            "scenario -> route loader -> Unity world launch failed: " +
            string.Join(" | ", opened.Diagnostics));
        Assert(opened.Plan != null &&
            opened.Plan.RoutePath == "Sample/route.map" &&
            opened.Plan.VehiclePath == "Sample/Vehicle/Vehicle.txt",
            "scenario launch plan paths were not preserved");
        Assert(opened.Vehicle != null &&
            opened.Vehicle.Get("PerformanceCurve") != null &&
            opened.Vehicle.Get("PerformanceCurve").Exists,
            "scenario launch did not load and resolve Vehicle.txt references");
        Assert(opened.VehiclePerformance != null &&
            opened.VehiclePerformance.Tables.ContainsKey("Power.Force") &&
            opened.VehiclePerformance.Tables.ContainsKey("Power.Current") &&
            opened.VehiclePerformance.Tables.ContainsKey("Brake.Force") &&
            opened.VehiclePerformance.Tables.ContainsKey("Power.MaxForce") &&
            opened.VehiclePerformance.Tables.ContainsKey("Power.MaxCurrent") &&
            opened.VehiclePerformance.Tables.ContainsKey("Power.NoLoadCurrent") &&
            opened.VehiclePerformance.StepParameters.ContainsKey("Power.Params") &&
            opened.VehiclePerformance.StepParameters.ContainsKey("Brake.Params"),
            "scenario launch did not load vehicle performance and step parameter tables");
        double interpolatedForce;
        string performanceDiagnostic;
        Assert(opened.VehiclePerformance.Tables["Power.Force"].TrySample(
            25.0, 0, out interpolatedForce, out performanceDiagnostic) &&
            Math.Abs(interpolatedForce - 87500.0) < 1e-6,
            "scenario-loaded tractive force table did not interpolate correctly");
        Assert(opened.VehicleSound != null &&
            opened.VehicleSound.Entries.Count == 1 &&
            opened.VehicleSound.Entries[0].Exists,
            "scenario launch did not load and resolve the vehicle Sound.cfg");
        Assert(opened.VehicleParameters != null &&
            opened.VehicleParameters.CabSection == "Cab" &&
            opened.VehicleParameters.BrakeSystemSection == "Ecb",
            "scenario launch did not parse vehicle control and brake parameters");
        Assert(opened.VehicleMotionConfig != null &&
            Math.Abs(opened.VehicleMotionConfig.MassKg - 230000.0) < 1e-6 &&
            opened.VehicleMotionConfig.PowerNotchCount == 6 &&
            opened.VehicleMotionConfig.BrakeNotchCount == 7,
            "scenario launch did not prepare motion config from vehicle parameters");
        Assert(opened.Route != null && opened.Route.Document.Commands.Count == 17,
            "route commands did not reach the world launch result");
        Assert(opened.StationLists != null &&
            opened.StationLists.StationCount == 1 &&
            opened.StationPlacements != null &&
            opened.StationPlacements.Placements.Count == 1 &&
            opened.StationStops.Count == 1 &&
            opened.StationStops[0].StationKey == "Osaka" &&
            opened.StationStops[0].StationName == "大阪" &&
            opened.StationStops[0].TrackPosition == 0.0 &&
            opened.StationStops[0].DoorDirection == 1 &&
            Math.Abs(opened.StationStops[0].DwellSeconds - 60.0) < 1e-6,
            "scenario launch did not load Station.List and bind Station.Put into its timetable");
        Assert(opened.BackgroundChanges != null &&
            opened.BackgroundChanges.Changes.Count == 1 &&
            opened.BackgroundChanges.Changes[0].StructureKey == "Rail" &&
            world.BackgroundSceneController != null &&
            world.BackgroundSceneController.LoadedBackgroundCount == 1 &&
            world.BackgroundSceneController.ActiveStructureKey == "Rail" &&
            world.BackgroundSceneController.HasActiveBackground,
            "scenario launch did not load and activate the Structure List background model");
        // Scenery now streams in distance chunks: the snapshot exposes
        // templates for signal/background use, and placed instances live
        // under the loaded chunk roots near the start position.
        Assert(world.StructureStreaming != null &&
            world.StructureStreaming.LoadedChunkCount > 0 &&
            world.StructureStreaming.LoadedInstanceCount > 0 &&
            world.StructureModels != null && world.StructureModels.IsValid &&
            world.StructureModels.Templates.ContainsKey(7),
            "scenario launch did not stream Structure.Load .x scenery near the start: " +
            string.Join(" | ", opened.Diagnostics));
        List<UnityEngine.GameObject> placedObjects =
            CollectChunkObjects(world.StructureStreaming);
        List<UnityEngine.GameObject> placedStructure =
            placedObjects.FindAll(
                t => t.name != null && t.name.StartsWith("Structure 7 @"));
        Assert(placedStructure.Count == 1 &&
            Math.Abs(placedStructure[0].transform.position.z) < 1e-6,
            "scenario-launched Structure.Put model was not placed at its declared track position: count=" +
            placedStructure.Count + " names=" +
            string.Join(",", placedObjects.ConvertAll(
                t => t.name + "@" + t.transform.position.z)) + " diag=" +
            string.Join(" | ", opened.Diagnostics));

        int railIndex = world.StructureModels.StructureKeyToIndex["Rail"];
        List<UnityEngine.GameObject> placedRailObjects =
            placedObjects.FindAll(
                t => t.name != null &&
                    t.name.StartsWith("Structure " + railIndex + " @"));
        placedRailObjects.Sort(
            (a, b) => a.transform.position.z.CompareTo(
                b.transform.position.z));
        Assert(world.StructureModels.Templates.ContainsKey(railIndex) &&
            placedRailObjects.Count == 4 &&
            Math.Abs(placedRailObjects[0].transform.position.z) < 1e-5 &&
            Math.Abs(placedRailObjects[1].transform.position.z) < 1e-5 &&
            Math.Abs(placedRailObjects[2].transform.position.z - 50.0f) < 1e-5 &&
            Math.Abs(placedRailObjects[3].transform.position.z - 100.0f) < 1e-5,
            "BVE named rail Put and Repeater instances did not follow their declared route positions");
        Assert(world.FreeObjStreaming != null &&
            world.FreeObjStreaming.LoadedInstanceCount > 0 &&
            world.FreeObjModels != null && world.FreeObjModels.IsValid &&
            world.FreeObjModels.Templates.ContainsKey(3),
            "scenario launch did not stream Structure.FreeObj scenery");
        List<UnityEngine.GameObject> placedFreeObj =
            CollectChunkObjects(world.FreeObjStreaming).FindAll(
                t => t.name != null && t.name.StartsWith("Structure 3 @"));
        Assert(placedFreeObj.Count == 1 &&
            Math.Abs(placedFreeObj[0].transform.position.z - 35.0) < 1e-4,
            "scenario-launched FreeObj was not positioned using track distance and longitudinal offset");
    }

    private static List<UnityEngine.GameObject> CollectChunkObjects(
        BveSceneryStreamingController streaming)
    {
        var objects = new List<UnityEngine.GameObject>();
        if (streaming == null) return objects;
        var roots = new HashSet<UnityEngine.Transform>();
        foreach (UnityEngine.GameObject root in
            streaming.GetLoadedChunkRoots())
            roots.Add(root.transform);
        foreach (UnityEngine.GameObject candidate in
            UnityEngine.GameObject.CreatedInstances)
        {
            if (candidate == null || candidate.IsDestroyed) continue;
            UnityEngine.Transform current = candidate.transform;
            while (current != null)
            {
                if (roots.Contains(current))
                {
                    objects.Add(candidate);
                    break;
                }
                current = current.parent;
            }
        }
        return objects;
    }


    private static void RunCoroutineSynchronously(
        System.Collections.IEnumerator operation)
    {
        var stack = new Stack<System.Collections.IEnumerator>();
        stack.Push(operation);
        int guard = 0;
        while (stack.Count > 0)
        {
            Assert(++guard < 1000000, "coroutine did not terminate");
            System.Collections.IEnumerator current = stack.Peek();
            if (!current.MoveNext())
            {
                stack.Pop();
                IDisposable disposable = current as IDisposable;
                if (disposable != null) disposable.Dispose();
                continue;
            }
            System.Collections.IEnumerator nested =
                current.Current as System.Collections.IEnumerator;
            if (nested != null)
                stack.Push(nested);
        }
    }

    private static void TestSceneryStreaming()
    {
        // Chunk planner math: window follows draw distance, speed and
        // direction; the evict window is strictly wider (hysteresis).
        Assert(BveSceneryChunkPlanner.ChunkIndexFor(0.0) == 0 &&
            BveSceneryChunkPlanner.ChunkIndexFor(249.9) == 0 &&
            BveSceneryChunkPlanner.ChunkIndexFor(250.0) == 1 &&
            BveSceneryChunkPlanner.ChunkIndexFor(-1.0) == -1,
            "scenery chunk index mapping is wrong");
        double min, max;
        BveSceneryChunkPlanner.ComputeLoadWindow(
            10000.0, 1500.0, 0.0, 1, out min, out max);
        // Changed 2026-12-29: behind covers the full 1500 m draw
        // distance (min 8500), not half of it (was 9250), so scenery
        // still inside the draw distance behind the train is loaded.
        Assert(Math.Abs(max - 12250.0) < 1e-9 &&
            Math.Abs(min - 8500.0) < 1e-9,
            "streaming load window does not cover draw distance plus margin");
        double fastMin, fastMax;
        BveSceneryChunkPlanner.ComputeLoadWindow(
            10000.0, 1500.0, 30.0, 1, out fastMin, out fastMax);
        Assert(fastMax > max, "speed lookahead did not extend the window");
        double reverseMin, reverseMax;
        BveSceneryChunkPlanner.ComputeLoadWindow(
            10000.0, 1500.0, 0.0, -1, out reverseMin, out reverseMax);
        Assert(reverseMin < min && reverseMax < max,
            "reverse direction did not flip the streaming window");
        double evictMin, evictMax;
        BveSceneryChunkPlanner.ComputeEvictWindow(
            10000.0, 1500.0, 0.0, 1, out evictMin, out evictMax);
        Assert(evictMin < min && evictMax > max,
            "evict window is not wider than the load window");

        // Integration: placements spread over 30 km must not all load at
        // start; chunks load as the train approaches, evict behind it, and
        // rebuild when revisited.
        BveDistanceLodController.SetDrawDistanceMeters(1500f);
        try
        {
            BveRouteDocument route = BveRouteTextParser.Parse(
                "Sample/route.map",
                "BveTs Map 2.02:utf-8\n" +
                "0; .Structure.Load(7, \"Structures/Platform.x\")\n" +
                "0; .Rail(0).Curve(0)\n" +
                "0; .Structure(7).Put(0, 0, 0)\n" +
                "5000; .Structure(7).Put(0, 0, 0)\n" +
                "20000; .Structure(7).Put(0, 0, 0)\n" +
                "30000; .Curve(0)\n");
            // Selective tree = Android SAF path used on device; streaming
            // must import templates through lazy resolution, not an index.
            var tree = new SelectiveInMemoryScenarioTree();
            tree.Add("Sample/Structures/Platform.x",
                "xof 0303txt 0032\n" +
                "Mesh Platform {\n" +
                "4; 0;0;0;, 1;0;0;, 1;1;0;, 0;1;0;;\n" +
                "1; 4; 0,1,2,3;;\n" +
                " MeshNormals { 4; 0;0;1;, 0;0;1;, 0;0;1;, 0;0;1;; " +
                "1; 4; 0,1,2,3;; }\n" +
                " MeshTextureCoords { 4; 0;0;, 1;0;, 1;1;, 0;1;; }\n" +
                " MeshMaterialList { 1; 1; 0;; " +
                "Material PlatformMat { 1;1;1;1;; 16; 0;0;0;; 0;0;0;; } }\n" +
                "}\n");

            var world = new BveWorldRuntime();
            List<string> diagnostics;
            Assert(world.LoadRoute(route, out diagnostics),
                "streaming test route did not load: " +
                string.Join(" | ", diagnostics));
            bool started = false;
            List<string> streamDiagnostics = null;
            RunCoroutineSynchronously(
                world.BeginStructureStreamingIncrementally(
                    tree, 0.0, null,
                    delegate(int done, int total) { },
                    delegate(bool success, List<string> messages)
                    {
                        started = success;
                        streamDiagnostics = messages;
                    }));
            BveSceneryStreamingController streaming =
                world.StructureStreaming;
            Assert(started && streaming != null &&
                streaming.TotalPlacementCount == 3 &&
                streaming.TotalChunkCount == 3 &&
                streaming.LoadedChunkCount == 1 &&
                streaming.LoadedInstanceCount == 1,
                "initial streaming window loaded more than the start area: " +
                (streaming == null ? "no controller"
                    : streaming.BuildStatusSummary()) + " / " +
                string.Join(" | ", streamDiagnostics ?? new List<string>()));

            // Moving to 5000 m streams that chunk in and evicts the start
            // chunk behind the train, so counts stay at one loaded chunk.
            for (int i = 0; i < 50; i++)
                streaming.Tick(5000.0, 25.0, 1, 1000.0);
            Assert(streaming.LoadedChunkCount == 1 &&
                streaming.LoadedInstanceCount == 1 &&
                streaming.GetLoadedChunkRoots().Count == 1 &&
                streaming.GetLoadedChunkRoots()[0].name.Contains("(5000m)") &&
                streaming.LoadedAheadMeters > 0.0,
                "chunk ahead of the train did not stream in: " +
                streaming.BuildStatusSummary());

            for (int i = 0; i < 50; i++)
                streaming.Tick(20000.0, 25.0, 1, 1000.0);
            Assert(streaming.LoadedInstanceCount == 1 &&
                streaming.LoadedChunkCount == 1 &&
                streaming.GetLoadedChunkRoots()[0].name.Contains("(20000m)"),
                "far-behind chunks were not evicted: " +
                streaming.BuildStatusSummary());

            for (int i = 0; i < 50; i++)
                streaming.Tick(0.0, 0.0, 1, 1000.0);
            Assert(streaming.LoadedInstanceCount == 1 &&
                streaming.LoadedTemplateCount >= 1 &&
                streaming.GetLoadedChunkRoots()[0].name.Contains("(0m)"),
                "revisited chunk did not rebuild: " +
                streaming.BuildStatusSummary());
            Assert(streaming.BuildStatusSummary().Contains("チャンク") &&
                streaming.BuildStatusSummary().Contains("描画距離 1500m") &&
                streaming.BuildStatusSummary().Contains("先読み到達") &&
                streaming.LoadWindowAheadTargetMeters > 1500.0,
                "streaming status summary is missing chunk counts");
        }
        finally
        {
            BveDistanceLodController.SetDrawDistanceMeters(float.NaN);
        }
    }

    private sealed class SizedInMemoryScenarioTree : IBveScenarioSelectiveTree, IBveScenarioFileSizeProvider
    {
        private readonly Dictionary<string, byte[]> files =
            new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        public void Add(string path, byte[] bytes) { files[path] = bytes; }
        public IEnumerable<string> EnumerateRootTextFiles()
        {
            foreach (string path in files.Keys)
                if (path.IndexOf('/') < 0 && path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                    yield return path;
        }
        public bool FileExists(string path) { return files.ContainsKey(path); }
        public IEnumerable<string> EnumerateFilesRecursively() { return files.Keys; }
        public byte[] ReadAllBytes(string path) { return files[path]; }
        public bool TryGetFileSize(string path, out long sizeBytes)
        {
            byte[] bytes;
            if (!files.TryGetValue(path, out bytes)) { sizeBytes = -1; return false; }
            sizeBytes = bytes == null ? 0 : bytes.Length;
            return true;
        }
    }

    private sealed class SelectiveInMemoryScenarioTree : IBveScenarioSelectiveTree
    {
        private readonly Dictionary<string, byte[]> files =
            new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> ReadPaths = new List<string>();
        public int RecursiveEnumerationCount;
        public int ExistenceChecks;

        public void Add(string path, string text)
        {
            files[path] = Encoding.UTF8.GetBytes(text);
        }

        public void AddBytes(string path, byte[] bytes)
        {
            files[path] = bytes == null ? null : (byte[])bytes.Clone();
        }

        public IEnumerable<string> EnumerateRootTextFiles()
        {
            foreach (string path in files.Keys)
                if (path.IndexOf('/') < 0 &&
                    path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                    yield return path;
        }

        public bool FileExists(string relativePath)
        {
            ExistenceChecks++;
            return files.ContainsKey(relativePath);
        }

        public IEnumerable<string> EnumerateFilesRecursively()
        {
            RecursiveEnumerationCount++;
            return files.Keys;
        }

        public byte[] ReadAllBytes(string relativePath)
        {
            ReadPaths.Add(relativePath);
            byte[] bytes;
            if (!files.TryGetValue(relativePath, out bytes))
                throw new FileNotFoundException(relativePath);
            return bytes;
        }
    }


    private sealed class CaseSensitiveScenarioTree : IBveScenarioTree
    {
        private readonly Dictionary<string, byte[]> files =
            new Dictionary<string, byte[]>(StringComparer.Ordinal);

        public void Add(string path, string text)
        {
            files[path] = System.Text.Encoding.UTF8.GetBytes(text);
        }

        public IEnumerable<string> EnumerateFilesRecursively()
        {
            return files.Keys;
        }

        public byte[] ReadAllBytes(string relativePath)
        {
            byte[] bytes;
            if (!files.TryGetValue(relativePath, out bytes))
                throw new InvalidOperationException(
                    "Missing test file: " + relativePath);
            return bytes;
        }
    }

    private sealed class InMemoryScenarioTree : IBveScenarioTree
    {
        private readonly Dictionary<string, byte[]> files =
            new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> unreadableFiles =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public void Add(string path, string text)
        {
            files[path] = System.Text.Encoding.UTF8.GetBytes(text);
            unreadableFiles.Remove(path);
        }

        public void AddBytes(string path, byte[] bytes)
        {
            files[path] = bytes == null ? null : (byte[])bytes.Clone();
            unreadableFiles.Remove(path);
        }

        public void AddUnreadable(string path)
        {
            files[path] = new byte[0];
            unreadableFiles.Add(path);
        }

        public IEnumerable<string> EnumerateFilesRecursively()
        {
            return files.Keys;
        }

        public byte[] ReadAllBytes(string relativePath)
        {
            if (unreadableFiles.Contains(relativePath))
                throw new IOException("Simulated read failure");
            byte[] bytes;
            if (!files.TryGetValue(relativePath, out bytes))
                throw new InvalidOperationException("Missing test file: " + relativePath);
            return bytes;
        }
    }



    private static void TestScenarioScanSkipsOversizedText()
    {
        var tree = new SizedInMemoryScenarioTree();
        tree.Add("huge.txt", new byte[8 * 1024 * 1024 + 1]);
        tree.Add("valid.txt", Encoding.UTF8.GetBytes(
            "BveTs Scenario 2.00\nTitle = Valid\nRoute = map.txt\nVehicle = vehicle.txt\n"));
        tree.Add("map.txt", Encoding.UTF8.GetBytes("BveTs Map 2.02\n"));
        tree.Add("vehicle.txt", Encoding.UTF8.GetBytes("BveTs Vehicle 2.00\n"));
        var found = new List<BveScenarioInfo>();
        var diagnostics = new List<string>();
        var iterator = BveScenarioCatalog.ScanIncrementally(
            tree, found, diagnostics, null);
        while (iterator.MoveNext()) { }
        Assert(found.Count == 1 && found[0].Title == "Valid",
            "oversized Scenario TXT prevented valid Scenario files from being scanned");
        Assert(diagnostics.Exists(x => x.Contains("huge.txt") && x.Contains("8 MB")),
            "oversized Scenario TXT was not reported in scan diagnostics");
    }

    private static void TestScenarioSessionWorkflow()
    {
        var tree = new InMemoryScenarioTree();
        tree.Add("scenario.txt",
            "BveTs Scenario\n" +
            "Title = Session Workflow Test\n" +
            "Route = Sample/route.map\n" +
            "Vehicle = Sample/Vehicle/Vehicle.txt\n");
        tree.Add("Sample/route.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Rail(0).Curve(0)\n" +
            "100; .Curve(0)\n");
        tree.Add("Sample/Vehicle/Vehicle.txt",
            "BveTs Vehicle 2.00:utf-8\n");

        var session = new BveScenarioSession();
        bool rejectedMissingTree = false;
        try { session.RefreshCatalog(); }
        catch (InvalidOperationException) { rejectedMissingTree = true; }
        Assert(rejectedMissingTree, "scenario session accepted refresh without a tree");

        session.AttachTree(tree);
        List<BveScenarioInfo> catalog = session.RefreshCatalog();
        Assert(catalog.Count == 1 &&
            catalog[0].Title == "Session Workflow Test",
            "scenario session did not populate the catalog");
        Assert(catalog[0].ResolvedRoutes.Count == 1 &&
            catalog[0].ResolvedRoutes[0].Exists,
            "scenario session did not resolve route path");
        Assert(catalog[0].ResolvedVehicles.Count == 1 &&
            catalog[0].ResolvedVehicles[0].Exists &&
            catalog[0].ResolvedVehicles[0].ResolvedPath == "Sample/Vehicle/Vehicle.txt",
            "scenario session did not resolve vehicle path");

        var world = new BveWorldRuntime();
        BveScenarioWorldLoadResult launch = session.OpenScenario(0, 0, 0, world);
        Assert(launch.Success,
            "catalog -> selected scenario -> Unity world failed: " +
            string.Join(" | ", launch.Diagnostics));

        BveScenarioWorldLoadResult badIndex = session.OpenScenario(4, 0, 0, world);
        Assert(!badIndex.Success && badIndex.Diagnostics.Count > 0,
            "scenario session accepted an invalid selected index");

        session.DetachTree();
        Assert(!session.IsAttached && session.Scenarios.Count == 0,
            "scenario session did not clear detached catalog");
    }

    private static void TestScenarioKeepsUsableWeightedAlternatives()
    {
        var tree = new InMemoryScenarioTree();
        tree.Add("HankyuAlternatives.txt",
            "BveTs Scenario 2.00\n" +
            "Title = Hankyu Alternatives\n" +
            "Route = Routes/Good.map * 5 | Routes/Missing.map * 2\n" +
            "Vehicle = Vehicles/Good/Vehicle.txt * 4 | Vehicles/Missing/Vehicle.txt * 2 | Vehicles/Bad/Vehicle.txt * 1\n");
        tree.Add("Routes/Good.map", "BveTs Map 2.02:utf-8\n");
        tree.Add("Vehicles/Good/Vehicle.txt", "BveTs Vehicle 2.00:utf-8\n");
        tree.Add("Vehicles/Bad/Vehicle.txt", "Not a BVE vehicle file\n");

        var session = new BveScenarioSession();
        session.AttachTree(tree);
        List<BveScenarioInfo> scenarios = session.RefreshCatalog();
        Assert(scenarios.Count == 1 &&
            scenarios[0].SourceName == "HankyuAlternatives.txt",
            "Scenario was hidden even though at least one Route and Vehicle alternative was valid");
        Assert(scenarios[0].ResolvedRoutes.Count == 2 &&
            scenarios[0].ResolvedRoutes[0].Exists &&
            !scenarios[0].ResolvedRoutes[1].Exists,
            "Route alternatives were not individually preserved and validated");
        Assert(scenarios[0].ResolvedVehicles.Count == 3 &&
            scenarios[0].ResolvedVehicles[0].Exists &&
            !scenarios[0].ResolvedVehicles[1].Exists &&
            !scenarios[0].ResolvedVehicles[2].Exists,
            "unavailable or invalid Vehicle alternatives were not excluded from weighted selection");
        Assert(BveScenarioLaunchPlanBuilder.GetWeightedIndex(
            scenarios[0].ResolvedRoutes, 0.99) == 0 &&
            BveScenarioLaunchPlanBuilder.GetWeightedIndex(
                scenarios[0].ResolvedVehicles, 0.99) == 0,
            "weighted selection chose an unavailable Route or Vehicle alternative");
    }

    private static void TestManualVehicleCatalogSelection()
    {
        var tree = new InMemoryScenarioTree();
        tree.Add("MissingVehicle.txt",
            "BveTs Scenario\n" +
            "Title = Missing Vehicle Must Be Hidden\n" +
            "Route = Routes/Route.map\n");
        tree.Add("MissingRoute.txt",
            "BveTs Scenario\n" +
            "Title = Missing Route Must Be Hidden\n" +
            "Route = Routes/NotFound.map\n" +
            "Vehicle = Vehicles/TestTrain/Vehicle.txt\n");
        tree.Add("ValidScenario.txt",
            "BveTs Scenario\n" +
            "Title = Valid Linked Scenario\n" +
            "Route = Routes/Route.map\n" +
            "Vehicle = Vehicles/TestTrain/Vehicle.txt\n");
        tree.Add("Routes/Route.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Rail(0).Curve(0)\n" +
            "100; .Curve(0)\n");
        tree.Add("Vehicles/TestTrain/Vehicle.txt",
            "BveTs Vehicle 2.00:utf-8\n");

        var session = new BveScenarioSession();
        session.AttachTree(tree);
        List<BveScenarioInfo> scenarios = session.RefreshCatalog();
        Assert(scenarios.Count == 1 &&
            scenarios[0].SourceName == "ValidScenario.txt",
            "scenario list did not hide entries missing a valid Route or Vehicle reference");
        Assert(session.VehicleFiles.Count == 1 &&
            session.VehicleFiles[0].RelativePath == "Vehicles/TestTrain/Vehicle.txt",
            "scenario catalog did not index the referenced Vehicle.txt");
        Assert(session.VehiclePicker.SelectedEntry == session.VehicleFiles[0],
            "session did not preserve referenced vehicle metadata");

        var world = new BveWorldRuntime();
        BveScenarioWorldLoadResult launch = session.OpenScenario(0, 0, 0, world);
        Assert(launch.Success && launch.Plan != null &&
            launch.Plan.RoutePath == "Routes/Route.map" &&
            launch.Plan.VehiclePath == "Vehicles/TestTrain/Vehicle.txt" &&
            launch.VehicleRuntimeStarted,
            "Scenario launch did not automatically use its declared Route/Vehicle pair: " +
            string.Join(" | ", launch.Diagnostics));

        session.DetachTree();
        Assert(session.VehicleFiles.Count == 0 &&
            !session.VehiclePicker.HasEntries,
            "vehicle metadata remained after detaching the Scenarios tree");
    }

    private static void TestVehiclePickerModel()
    {
        var standard = new BveVehicleCatalogEntry
        {
            RelativePath = "Vehicles/Standard/Vehicle.txt",
            DisplayName = "Vehicles/Standard / Vehicle.txt",
            HasPerformanceCurve = true,
            HasParameters = true
        };
        var simple = new BveVehicleCatalogEntry
        {
            RelativePath = "Vehicles/Simple/Vehicle.txt",
            DisplayName = "Vehicles/Simple / Vehicle.txt",
            HasPerformanceCurve = false,
            HasParameters = false
        };

        var picker = new BveVehiclePickerModel();
        picker.SetEntries(new[] { standard, simple });
        Assert(picker.VisibleEntries.Count == 2 &&
            picker.SelectedEntry == standard &&
            picker.SelectionSummary.Contains("性能・車両設定あり"),
            "Vehicle picker did not select and summarize the first available vehicle");
        Assert(picker.Select(1) && picker.SelectedEntry == simple &&
            picker.SelectionSummary.Contains("基本設定のみ・簡易走行"),
            "Vehicle picker did not expose the selected vehicle readiness");
        picker.SetFilter("Standard");
        Assert(picker.VisibleEntries.Count == 1 &&
            picker.SelectedEntry == standard,
            "Vehicle picker filter did not retain a matching selection");
        Assert(!picker.Select(1) && !picker.SelectNext() == false,
            "Vehicle picker rejected valid navigation unexpectedly");
        picker.SetFilter("not-found");
        Assert(picker.VisibleEntries.Count == 0 &&
            picker.SelectedEntry == null &&
            picker.EmptyMessage.Contains("検索条件"),
            "Vehicle picker did not explain an empty filtered result");
        picker.SetEntries(null);
        Assert(picker.EmptyMessage.Contains("有効な Vehicle.txt") &&
            !picker.SelectPrevious(),
            "Vehicle picker did not handle an empty catalog safely");
    }

    private static void TestAndroidSafPathValidation()
    {
        string normalized;
        Assert(BveAndroidSafScenarioTree.TryNormalizeRelativePath(
            "Routes\\\\Main\\\\route.map", out normalized) &&
            normalized == "Routes/Main/route.map",
            "SAF path normalization did not convert Windows separators");
        Assert(!BveAndroidSafScenarioTree.TryNormalizeRelativePath(
            "../../outside.map", out normalized),
            "SAF path traversal was accepted");
        Assert(!BveAndroidSafScenarioTree.TryNormalizeRelativePath(
            "C:\\\\outside.map", out normalized),
            "SAF absolute drive path was accepted");
        Assert(!BveAndroidSafScenarioTree.TryNormalizeRelativePath(
            "/outside.map", out normalized),
            "SAF absolute path was accepted");
    }


    private static void TestIncrementalAssetPathIndex()
    {
        var tree = new InMemoryScenarioTree();
        for (int i = 0; i < 600; i++)
            tree.Add("assets/model" + i + ".x", string.Empty);

        HashSet<string> indexed = null;
        List<string> diagnostics = null;
        int lastProgress = 0;
        int lastTotal = 0;
        System.Collections.IEnumerator routine =
            BveStructureModelLoader.BuildAssetPathIndexIncrementally(
                tree, 128,
                delegate(int done, int total)
                {
                    lastProgress = done;
                    lastTotal = total;
                },
                delegate(HashSet<string> paths, List<string> messages)
                {
                    indexed = paths;
                    diagnostics = messages;
                });
        int yields = 0;
        while (routine.MoveNext()) yields++;
        Assert(indexed != null && indexed.Count == 600 && yields == 4 &&
            lastProgress == 600 && lastTotal == 600 &&
            diagnostics != null && diagnostics.Count == 0,
            "incremental asset path indexing failed: paths=" +
            (indexed == null ? -1 : indexed.Count) + ", yields=" + yields +
            ", progress=" + lastProgress + "/" + lastTotal + ", diagnostics=" +
            (diagnostics == null ? "none" : string.Join(" | ", diagnostics.ToArray())));
    }

    private static void TestStructureLoadParser()
    {
        var inputs = new List<BveStructureLoadInput>
        {
            new BveStructureLoadInput
            {
                CommandText = ".Structure.Load(12, \"Nagoya_Common\\\\Structures\\\\Platform.x\")",
                SourcePath = "route/main.map",
                LineNumber = 42,
                TrackPosition = 1250.5
            },
            new BveStructureLoadInput
            {
                CommandText = ".Structure.Load(12, \"duplicate.x\")",
                SourcePath = "route/main.map",
                LineNumber = 43,
                TrackPosition = 1260.0
            },
            new BveStructureLoadInput
            {
                CommandText = ".Structure.Load(13, \"../../outside.x\")",
                SourcePath = "route/main.map",
                LineNumber = 44,
                TrackPosition = 1270.0
            },
            new BveStructureLoadInput
            {
                CommandText = ".Structure.Load(-1, \"bad.x\")",
                SourcePath = "route/main.map",
                LineNumber = 45,
                TrackPosition = 1280.0
            },
            new BveStructureLoadInput
            {
                CommandText = ".Structure.Load(14, \"bad.x\" ) trailing",
                SourcePath = "route/main.map",
                LineNumber = 46,
                TrackPosition = 1290.0
            }
        };

        BveStructureLoadCatalog catalog = BveStructureLoadParser.Build(inputs);
        Assert(catalog.Declarations.Count == 1 &&
            catalog.Declarations.ContainsKey(12),
            "Structure.Load catalog retained invalid or duplicate declarations");
        BveStructureLoadDeclaration declaration = catalog.Declarations[12];
        Assert(declaration.ModelPath == "Nagoya_Common/Structures/Platform.x" &&
            declaration.SourcePath == "route/main.map" &&
            declaration.LineNumber == 42 &&
            Math.Abs(declaration.TrackPosition - 1250.5) < 1e-9,
            "Structure.Load path normalization or source provenance failed");
        Assert(catalog.Diagnostics.Count == 4,
            "Structure.Load duplicate and malformed declarations were not diagnosed");

        BveStructureLoadCatalog routeCatalog = BveStructureLoadParser.ParseRouteText(
            "Routes/sample.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Structure.Load(20, \"Shared/Platform.x\")\n" +
            "250; .Structure.Load(21, \"Shared/Platform;Upper.x\")\n" +
            "// 300; .Structure.Load(22, \"ignored.x\")\n");
        Assert(routeCatalog.Declarations.Count == 2 &&
            routeCatalog.Declarations[20].TrackPosition == 0.0 &&
            routeCatalog.Declarations[21].TrackPosition == 250.0 &&
            routeCatalog.Declarations[21].ModelPath == "Shared/Platform;Upper.x" &&
            routeCatalog.Declarations[21].LineNumber == 3,
            "Structure.Load declarations were not extracted from route text with positions and source lines");

        BveStructureLoadDeclaration quoted;
        string diagnostic;
        Assert(BveStructureLoadParser.TryParse(
            new BveStructureLoadInput
            {
                CommandText = ".Structure.Load(15, \"Models/Platform, Upper.x\")",
                TrackPosition = 10
            }, out quoted, out diagnostic) &&
            quoted.ModelPath == "Models/Platform, Upper.x",
            "quoted comma in Structure.Load filename was split incorrectly");
        Assert(BveStructureLoadParser.TryParse(
            new BveStructureLoadInput
            {
                CommandText = ".Structure.Load(17, \"../Common/Platform.x\")",
                SourcePath = "Routes/Sub/main.map",
                TrackPosition = 20
            }, out quoted, out diagnostic) &&
            quoted.ModelPath == "../Common/Platform.x",
            "Structure.Load rejected a shared BVE asset in a sibling Scenarios folder");

        Assert(!BveStructureLoadParser.TryParse(
            new BveStructureLoadInput
            {
                CommandText = ".Structure.Load(16, \"bad.x\")",
                TrackPosition = double.NaN
            }, out quoted, out diagnostic) &&
            !string.IsNullOrEmpty(diagnostic),
            "non-finite Structure.Load track position was accepted");
    }


    private static void TestStructureListParser()
    {
        BveStructureLoadCatalog loadCatalog = BveStructureLoadParser.ParseRouteText(
            "Routes/main.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Structure.Load(\"Structures\\\\List.txt\")\n");
        Assert(loadCatalog.StructureLists.Count == 1 &&
            loadCatalog.StructureLists[0].ListPath == "Structures/List.txt",
            "BVE 5.8 one-argument Structure.Load list reference was not parsed");
        BveStructureLoadCatalog parentListCatalog =
            BveStructureLoadParser.ParseRouteText(
                "Routes/Sub/objects.map",
                "BveTs Map 2.02:utf-8\n" +
                "0; .Structure.Load(\"../Structures/List.txt\")\n");
        Assert(parentListCatalog.StructureLists.Count == 1 &&
            parentListCatalog.StructureLists[0].ListPath == "../Structures/List.txt",
            "BVE Structure.Load rejected an in-tree parent-folder Structure List reference");

        BveStructureListDocument parsed = BveStructureListParser.Parse(
            "Routes/Structures/List.txt",
            "BveTs Structure List 2.00:UTF-8\n" +
            "platform,models/platform.x\n" +
            "bridge,\"models/bridge, upper.x\" # inline comment\n" +
            "# ignored comment\n");
        Assert(parsed.Entries.Count == 2 &&
            parsed.Entries["platform"].Index == 0 &&
            parsed.Entries["platform"].ModelPath == "models/platform.x" &&
            parsed.Entries["bridge"].Index == 1 &&
            parsed.Entries["bridge"].ModelPath == "models/bridge, upper.x",
            "BVE 5.8 structure list entries, quoted commas or comments were not parsed");
        BveStructureListDocument shared = BveStructureListParser.Parse(
            "Routes/Structures/List.txt",
            "BveTs Structure List 2.00:UTF-8\n" +
            "rail,../Shared/Rail.x\n");
        Assert(shared.Entries.ContainsKey("rail") &&
            shared.Entries["rail"].ModelPath == "../Shared/Rail.x",
            "Structure List rejected a model path into a sibling shared-assets folder");

        // An included Map keeps its own source path. Structure.Load resolves the
        // list relative to that Map, then each list entry resolves relative to
        // the Structure List file rather than the original top-level Map.
        var includedAssetPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Routes/parts/Structures/List.txt",
            "Routes/parts/Structures/models/platform.x"
        };
        BveAssetReferenceResult includedList = BveAssetReferenceResolver.Resolve(
            "Routes/parts/objects.map", "Structures/List.txt", includedAssetPaths);
        Assert(includedList.Exists &&
            includedList.ResolvedPath == "Routes/parts/Structures/List.txt",
            "Structure.Load list path was not resolved relative to the included Map");
        BveAssetReferenceResult listedModel = BveAssetReferenceResolver.Resolve(
            includedList.ResolvedPath,
            parsed.Entries["platform"].ModelPath,
            includedAssetPaths);
        Assert(listedModel.Exists &&
            listedModel.ResolvedPath == "Routes/parts/Structures/models/platform.x",
            "Structure List model path was not resolved relative to the list file");
        var sharedAssets = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Routes/Shared/Rail.x"
        };
        BveAssetReferenceResult sharedModel = BveAssetReferenceResolver.Resolve(
            "Routes/parts/Structures/List.txt", "../../Shared/Rail.x", sharedAssets);
        Assert(sharedModel.Exists && sharedModel.ResolvedPath == "Routes/Shared/Rail.x",
            "BVE shared model path into a sibling folder was not resolved");
        BveAssetReferenceResult outsideModel = BveAssetReferenceResolver.Resolve(
            "Routes/parts/Structures/List.txt", "../../../../outside.x", sharedAssets);
        Assert(!outsideModel.Exists,
            "asset resolver accepted a path escaping the Scenarios tree");

        BveStructureListDocument invalid = BveStructureListParser.Parse(
            "Routes/Structures/invalid.txt",
            "BveTs Structure List 2.00:UTF-8\n" +
            "platform,models/platform.x\n" +
            "platform,models/duplicate.x\n" +
            "bad,../../../outside.x\n");
        Assert(invalid.Entries.Count == 1 && invalid.Diagnostics.Count >= 2,
            "duplicate keys or paths escaping the Scenarios tree were accepted");

        // Measured in the Hankyu pack: every one of the 27 structure lists
        // uses the 1.00 header with CSV padding commas, and rows carry
        // trailing empty fields. Rejecting either made every Structure key
        // unresolvable, so no track/scenery model could be placed.
        BveStructureListDocument hankyu = BveStructureListParser.Parse(
            "Routes/Structures/List.csv",
            "BveTs Structure List 1.00:shift_jis,,,,,,\n" +
            "ballast,Structures\\Default\\Ballast.x,,,,,\n" +
            "rail,Structures\\Default\\Rail.x,,\n" +
            "platform,Structures\\Station\\Platform.x\n");
        Assert(hankyu.Entries.Count == 3 && hankyu.Diagnostics.Count == 0 &&
            hankyu.Entries["ballast"].ModelPath ==
                "Structures/Default/Ballast.x" &&
            hankyu.Entries["RAIL"].Index == 1,
            "Hankyu 1.00 structure list with padding commas was rejected: " +
            string.Join(" | ", hankyu.Diagnostics.ToArray()));
        Assert(BveStructureListParser.IsSupportedHeader(
                "BveTs Structure List 1.00:shift_jis,,,,,,") &&
            BveStructureListParser.IsSupportedHeader(
                "BveTs Structure List 2.00:utf-8") &&
            !BveStructureListParser.IsSupportedHeader(
                "BveTs Structure List 9.99:utf-8"),
            "structure list header set is wrong");
    }

    private static void TestStructurePlacementParser()
    {
        BveRouteDocument route = BveRouteTextParser.Parse(
            "Structures/placement-test.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Structure(4).Put(1.5, 2, 3)\n" +
            "100; .Rail(1).Structure(7).Put(-4, 0.25, 12.5)\n" +
            "150; .Put(1, 2)\n" +
            "200; .Structure(8).Put(1, NaN, 3)\n");
        BveStructurePlacementCatalog placements =
            BveStructurePlacementParser.ParseDocument(route);

        BveRouteDocument modernRoute = BveRouteTextParser.Parse(
            "Structures/named-placement.map",
            "BveTs Map 2.02:utf-8\n" +
            "50; .Structure['platform'].Put('Right', 1, 2, 3, 10, 20, 30, 3, 25)\n" +
            "60; .Structure['platform'].Put0('Right', 1, 15)\n" +
            "70; .Structure['platform'].PutBetween('Right', 'Left', 1)\n");
        BveStructurePlacementCatalog modernPlacements =
            BveStructurePlacementParser.ParseDocument(modernRoute);
        Assert(modernPlacements.Placements.Count == 3 &&
            modernPlacements.Placements[0].StructureKey == "platform" &&
            modernPlacements.Placements[0].RailKey == "Right" &&
            modernPlacements.Placements[0].X == 1 &&
            modernPlacements.Placements[0].Y == 2 &&
            modernPlacements.Placements[0].Z == 3 &&
            modernPlacements.Placements[0].RotationX == 10 &&
            modernPlacements.Placements[0].RotationY == 20 &&
            modernPlacements.Placements[0].RotationZ == 30 &&
            modernPlacements.Placements[0].Tilt == 3 &&
            modernPlacements.Placements[0].Span == 25,
            "named BVE 5.8 Structure[key].Put arguments were not preserved; " +
            "commands=" + modernRoute.Commands.Count +
            ", parsed=" + modernPlacements.Placements.Count +
            ", diagnostics=" + string.Join(" | ", modernPlacements.Diagnostics) +
            ", names=" + string.Join(" | ", modernRoute.Commands.ConvertAll(x => x.CommandName + "(" + string.Join(",", x.Arguments) + ")")));
        Assert(modernPlacements.Placements[1].RailKey == "Right" &&
            modernPlacements.Placements[1].X == 0 &&
            modernPlacements.Placements[1].RotationX == 0 &&
            modernPlacements.Placements[1].Tilt == 1 &&
            modernPlacements.Placements[1].Span == 15,
            "BVE 5.8 Structure[key].Put0 did not apply zero defaults");
        Assert(modernPlacements.Placements[2].IsBetween &&
            modernPlacements.Placements[2].RailKey == "Right" &&
            modernPlacements.Placements[2].RailKey2 == "Left" &&
            modernPlacements.Placements[2].BetweenFlag == 1,
            "BVE 5.8 Structure[key].PutBetween was not parsed");

        BveRouteDocument repeaterRoute = BveRouteTextParser.Parse(
            "Structures/repeater-placement.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Repeater['Sleepers'].Begin0('0', 3, 5, 10, 'SleeperA', 'SleeperB')\n" +
            "35; .Repeater['Sleepers'].End()\n" +
            "40; .Repeater['Fence'].Begin('Right', 1, 2, 0, 0, 0, 0, 3, 20, 10, 'Fence')\n" +
            "60; .Repeater['Fence'].End()\n" +
            "43; .Repeater['Late'].Begin0(, 3, 20, 10, 'FenceA', 'FenceB')\n" +
            "66; .Repeater['Late'].End()\n");
        BveStructurePlacementCatalog repeaterPlacements =
            BveStructurePlacementParser.ParseDocument(repeaterRoute);
        Assert(repeaterPlacements.Placements.Count == 9,
            "Repeater Begin/End did not expand each interval into placements: " +
            repeaterPlacements.Placements.Count + " / " +
            string.Join(" | ", repeaterPlacements.Diagnostics));
        Assert(repeaterPlacements.Placements[0].TrackPosition == 0 &&
            repeaterPlacements.Placements[1].TrackPosition == 10 &&
            repeaterPlacements.Placements[2].TrackPosition == 20 &&
            repeaterPlacements.Placements[3].TrackPosition == 30 &&
            repeaterPlacements.Placements[0].StructureKey == "SleeperA" &&
            repeaterPlacements.Placements[1].StructureKey == "SleeperB" &&
            repeaterPlacements.Placements[2].StructureKey == "SleeperA" &&
            repeaterPlacements.Placements[3].StructureKey == "SleeperB" &&
            repeaterPlacements.Placements[0].Tilt == 3 &&
            repeaterPlacements.Placements[0].HasBveOrientation,
            "Repeater.Begin0 spacing, structure cycling or orientation was not preserved");
        Assert(repeaterPlacements.Placements[4].TrackPosition == 40 &&
            repeaterPlacements.Placements[5].TrackPosition == 50 &&
            repeaterPlacements.Placements[6].TrackPosition == 60 &&
            repeaterPlacements.Placements[4].StructureKey == "Fence" &&
            repeaterPlacements.Placements[4].RailKey == "Right" &&
            repeaterPlacements.Placements[4].X == 1 &&
            repeaterPlacements.Placements[4].Y == 2 &&
            repeaterPlacements.Placements[4].Span == 20,
            "Repeater.Begin full form did not preserve track offsets and span");

        Assert(repeaterPlacements.Placements[7].TrackPosition == 50 &&
            repeaterPlacements.Placements[8].TrackPosition == 60 &&
            repeaterPlacements.Placements[7].StructureKey == "FenceB" &&
            repeaterPlacements.Placements[8].StructureKey == "FenceA" &&
            repeaterPlacements.Placements[7].RailKey == "0",
            "Repeater placements were not aligned to absolute interval multiples " +
            "or did not accept an empty main-track key");

        BveRouteDocument largeDistanceRepeaterRoute = BveRouteTextParser.Parse(
            "Structures/repeater-large-distance.map",
            "BveTs Map 2.02:utf-8\n" +
            "30000000010; .Repeater['Large'].Begin0('0', 3, 20, 10, 'FenceA', 'FenceB')\n" +
            "30000000020; .Repeater['Large'].End()\n");
        BveStructurePlacementCatalog largeDistanceRepeater =
            BveStructurePlacementParser.ParseDocument(largeDistanceRepeaterRoute);
        Assert(largeDistanceRepeater.Placements.Count == 2 &&
            largeDistanceRepeater.Placements[0].TrackPosition == 30000000010.0 &&
            largeDistanceRepeater.Placements[1].TrackPosition == 30000000020.0 &&
            largeDistanceRepeater.Placements[0].StructureKey == "FenceB" &&
            largeDistanceRepeater.Placements[1].StructureKey == "FenceA",
            "Repeater key cycling overflowed when the absolute interval index exceeded Int32");

        // Hankyu 1130 leaves Ground/Rail0 repeaters open; in BVE a repeater
        // without End() stays active to the end of the route.
        BveRouteDocument missingRepeaterEndRoute = BveRouteTextParser.Parse(
            "Structures/repeater-missing-end.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Repeater['Unclosed'].Begin0('0', 3, 5, 5, 'Sleeper')\n" +
            "20; .Structure['Sign'].Put('', 0, 0, 0, 0, 0, 0, 1, 24.99)\n");
        BveStructurePlacementCatalog missingRepeaterEnd =
            BveStructurePlacementParser.ParseDocument(missingRepeaterEndRoute);
        Assert(missingRepeaterEnd.Placements.Count == 6 &&
            missingRepeaterEnd.Placements.Exists(x =>
                x.StructureKey == "Sleeper" && x.TrackPosition == 0) &&
            missingRepeaterEnd.Placements.Exists(x =>
                x.StructureKey == "Sleeper" && x.TrackPosition == 20) &&
            missingRepeaterEnd.Diagnostics.Count == 0,
            "Repeater without End did not expand to the end of the route: " +
            missingRepeaterEnd.Placements.Count + " / " +
            string.Join(" | ", missingRepeaterEnd.Diagnostics));

        // Regression fixture from Hankyu 普通1130 (202212_Map1130_common):
        // empty trackKey '' is the player's own track, an omitted numeric
        // argument is 0, and Begin on an active repeater replaces it from
        // that distance (ballast -> 'null'/'' gap -> ballast, pole swaps).
        // Before the fix this route produced 3,793 placement diagnostics
        // and dropped 5,173 placements (17,510 -> 22,683 measured).
        BveRouteDocument hankyuPlacementRoute = BveRouteTextParser.Parse(
            "Structures/hankyu-1130-placement.map",
            "BveTs Map 2.02:utf-8\n" +
            "5875; .Repeater['Rail0'].Begin0('', 1, 24.99, 25, '1603ballast')\n" +
            "5900; .Repeater['Pole2'].Begin('2', 0, 0, 0, 0, 0, 0, 1, 24.99, 25, 'kyotopole1-2')\n" +
            "5925; .Repeater['Pole2'].Begin('2', 0, 0, 0, 0, 0, 0, 1, 24.99, 25, 'jusopole3-15')\n" +
            "5925; .Structure['limit30'].Put('', 0, 0, 0, 0, 0, 0, 1, 24.99)\n" +
            "5950; .Repeater['Rail0'].Begin0('', 1, 24.99, 25, 'null')\n" +
            "6000; .Repeater['Rail0'].Begin0('', 1, 24.99, 25, '')\n" +
            "6025; .Structure['2212Form10dR_st'].Put0('', 1, 24.99)\n" +
            "6050; .Structure['crastl'].PutBetween('', '12', 1)\n" +
            "6075; .Structure['2212hibari_staboard2'].Put('1', 3, 0, 15, 0, , 0, 1, 24.99)\n" +
            "6100; .Repeater['Rail0'].Begin0('', 1, 24.99, 25, '1603ballast')\n" +
            "6150; .Repeater['Pole2'].End()\n" +
            "6200; .Repeater['Rail0'].End()\n");
        BveStructurePlacementCatalog hankyuPlacements =
            BveStructurePlacementParser.ParseDocument(hankyuPlacementRoute);
        Assert(hankyuPlacements.Diagnostics.Count == 0,
            "Hankyu 1130 placement fixture produced diagnostics: " +
            string.Join(" | ", hankyuPlacements.Diagnostics));
        var hankyuByKey = new Dictionary<string, List<double>>();
        foreach (BveStructurePlacement placement in hankyuPlacements.Placements)
        {
            List<double> distances;
            if (!hankyuByKey.TryGetValue(placement.StructureKey, out distances))
                hankyuByKey[placement.StructureKey] = distances = new List<double>();
            distances.Add(placement.TrackPosition);
        }
        Assert(hankyuByKey["1603ballast"].Count == 8 &&
            hankyuByKey["1603ballast"].Contains(5875) &&
            hankyuByKey["1603ballast"].Contains(5925) &&
            !hankyuByKey["1603ballast"].Contains(5950) &&
            hankyuByKey["1603ballast"].Contains(6100) &&
            hankyuByKey["1603ballast"].Contains(6200),
            "Repeater re-Begin did not replace ballast with the null/empty gap segment");
        Assert(hankyuByKey["kyotopole1-2"].Count == 1 &&
            hankyuByKey["kyotopole1-2"][0] == 5900 &&
            hankyuByKey["jusopole3-15"].Count == 10 &&
            hankyuByKey["jusopole3-15"][0] == 5925,
            "Repeater re-Begin point was not owned by the new segment exactly once");
        Assert(hankyuPlacements.Placements.Exists(x =>
                x.StructureKey == "limit30" && x.RailKey == "0") &&
            hankyuPlacements.Placements.Exists(x =>
                x.StructureKey == "2212Form10dR_st" && x.RailKey == "0") &&
            hankyuPlacements.Placements.Exists(x =>
                x.StructureKey == "crastl" && x.IsBetween &&
                x.RailKey == "0" && x.RailKey2 == "12") &&
            hankyuPlacements.Placements.Exists(x =>
                x.StructureKey == "2212hibari_staboard2" &&
                x.RotationY == 0 && x.RailKey == "1"),
            "Empty trackKey or omitted numeric argument was not accepted as own track / 0");

        BveRouteDocument orphanRepeaterEndRoute = BveRouteTextParser.Parse(
            "Structures/repeater-orphan-end.map",
            "BveTs Map 2.02:utf-8\n" +
            "20; .Repeater['Orphan'].End()\n");
        BveStructurePlacementCatalog orphanRepeaterEnd =
            BveStructurePlacementParser.ParseDocument(orphanRepeaterEndRoute);
        Assert(orphanRepeaterEnd.Placements.Count == 0 &&
            orphanRepeaterEnd.Diagnostics.Exists(x =>
                x.Contains("対応する Repeater.Begin がありません")),
            "Repeater End without Begin was not diagnosed");

        BveRouteDocument namedTracksRoute = BveRouteTextParser.Parse(
            "Structures/named-tracks.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Track['Right'].Position(3.8, 0)\n" +
            "0; .Track['Left'].Position(-3.8, 0)\n");
        BveRouteTrackStateResult namedTrackStates = BveRouteTrackStateInterpreter.Interpret(
            BveRouteTimelineBuilder.Build(namedTracksRoute));
        Assert(namedTrackStates.TrackKeyToRailIndex.ContainsKey("Right") &&
            namedTrackStates.TrackKeyToRailIndex.ContainsKey("Left") &&
            namedTrackStates.TrackKeyToRailIndex["Right"] !=
                namedTrackStates.TrackKeyToRailIndex["Left"],
            "named Track keys were not mapped to independent rail geometry indexes");

        Assert(placements.Placements.Count == 2,
            "valid Structure.Put commands were not collected");
        Assert(placements.Placements[0].StructureIndex == 4 &&
            Math.Abs(placements.Placements[0].X - 1.5) < 1e-9 &&
            Math.Abs(placements.Placements[0].Y - 2.0) < 1e-9 &&
            Math.Abs(placements.Placements[0].Z - 3.0) < 1e-9 &&
            placements.Placements[0].TrackPosition == 0.0,
            "first Structure.Put coordinates or route distance were not preserved");
        Assert(placements.Placements[1].StructureIndex == 7 &&
            placements.Placements[1].RailIndex == 1 &&
            placements.Placements[1].TrackPosition == 100.0 &&
            Math.Abs(placements.Placements[1].X + 4.0) < 1e-9,
            "second Structure.Put selection or coordinates were not preserved");
        Assert(placements.Diagnostics.Count == 2,
            "invalid Structure.Put commands were not diagnosed");
    }

    private static void TestStructurePlacementTransform()
    {
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0, CurveRadius = 0.0, Gradient = 0.0 },
            new BveRailState { TrackPosition = 100.0, CurveRadius = 0.0, Gradient = 0.0 }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(0, states, 10.0, out geometry),
            "reference rail geometry for Structure.Put transform was rejected");

        var placement = new BveStructurePlacement
        {
            StructureIndex = 3,
            RailIndex = 1,
            TrackPosition = 50.0,
            X = 2.0,
            Y = 1.0,
            Z = 3.0
        };
        BveRouteVector3 position, forward, up;
        string diagnostic;
        Assert(BveStructurePlacementTransform.TryEvaluate(
            geometry, placement, out position, out forward, out up, out diagnostic),
            "valid Structure.Put placement could not be transformed: " + diagnostic);
        Assert(Math.Abs(position.X - 2.0) < 1e-6 &&
            Math.Abs(position.Y - 1.0) < 1e-6 &&
            Math.Abs(position.Z - 53.0) < 1e-6,
            "Structure.Put local offsets were not applied in the rail frame");
        Assert(Math.Abs(forward.Z - 1.0) < 1e-6 &&
            Math.Abs(up.Y - 1.0) < 1e-6,
            "Structure.Put orientation frame was not interpolated");

        BveRailSample intervalA, intervalB;
        double intervalT;
        Assert(BveStructurePlacementTransform.TryFindSampleInterval(
            geometry.Samples, 50.0, out intervalA, out intervalB, out intervalT) &&
            intervalA != null && intervalB != null &&
            Math.Abs(intervalA.TrackPosition - 50.0) < 1e-6 &&
            ReferenceEquals(intervalA, intervalB) && intervalT == 0.0,
            "placement sample lookup did not return an exact sample hit");
        Assert(BveStructurePlacementTransform.TryFindSampleInterval(
            geometry.Samples, 47.5, out intervalA, out intervalB, out intervalT) &&
            intervalB.TrackPosition > intervalA.TrackPosition &&
            Math.Abs(intervalA.TrackPosition + intervalT *
                (intervalB.TrackPosition - intervalA.TrackPosition) - 47.5) < 1e-6,
            "binary-search placement lookup did not interpolate the requested distance");
        Assert(!BveStructurePlacementTransform.TryFindSampleInterval(
            geometry.Samples, -1.0, out intervalA, out intervalB, out intervalT) &&
            !BveStructurePlacementTransform.TryFindSampleInterval(
            geometry.Samples, 101.0, out intervalA, out intervalB, out intervalT),
            "placement sample lookup accepted a distance outside the rail");

        // Curved and graded rails must retain a stable orthogonal placement frame.
        var curvedStates = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0, CurveRadius = 180.0, Gradient = 0.04 },
            new BveRailState { TrackPosition = 120.0, CurveRadius = 180.0, Gradient = 0.04 }
        };
        BveTrackRailGeometry curvedGeometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            2, curvedStates, 5.0, out curvedGeometry),
            "curved/graded reference rail geometry was rejected");
        placement.RailIndex = 2;
        placement.TrackPosition = 63.0;
        Assert(BveStructurePlacementTransform.TryEvaluate(
            curvedGeometry, placement, out position, out forward, out up, out diagnostic),
            "curved/graded Structure.Put pose failed: " + diagnostic);
        BveRouteVector3 lateral = BveRouteVector3.Cross(up, forward).Normalized;
        double frameDotForwardUp =
            forward.X * up.X + forward.Y * up.Y + forward.Z * up.Z;
        double frameDotForwardLateral =
            forward.X * lateral.X + forward.Y * lateral.Y + forward.Z * lateral.Z;
        double frameDotUpLateral =
            up.X * lateral.X + up.Y * lateral.Y + up.Z * lateral.Z;
        Assert(Math.Abs(forward.Magnitude - 1.0) < 1e-6 &&
            Math.Abs(up.Magnitude - 1.0) < 1e-6 &&
            Math.Abs(lateral.Magnitude - 1.0) < 1e-6 &&
            Math.Abs(frameDotForwardUp) < 1e-6 &&
            Math.Abs(frameDotForwardLateral) < 1e-6 &&
            Math.Abs(frameDotUpLateral) < 1e-6,
            "curved/graded rail placement frame is not orthonormal");

        var bankedStates = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0, CurveRadius = 160.0,
                Gradient = 0.02, Cant = 0.12, Gauge = 1.067 },
            new BveRailState { TrackPosition = 100.0, CurveRadius = 160.0,
                Gradient = 0.02, Cant = 0.12, Gauge = 1.067 }
        };
        BveTrackRailGeometry bankedGeometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            5, bankedStates, 5.0, out bankedGeometry),
            "banked rail geometry for Structure.Put was rejected");
        placement.RailIndex = 5;
        placement.TrackPosition = 50.0;
        Assert(BveStructurePlacementTransform.TryEvaluate(
            bankedGeometry, placement, out position, out forward, out up, out diagnostic),
            "banked Structure.Put pose failed: " + diagnostic);
        Assert(up.X > 0.01 && up.Y > 0.99 &&
            Math.Abs(forward.X * up.X + forward.Y * up.Y +
                forward.Z * up.Z) < 1e-6,
            "Structure.Put did not inherit the rail cant orientation");

        placement.HasBveOrientation = true;
        placement.X = placement.Y = placement.Z = 0.0;
        placement.Tilt = 0;
        Assert(BveStructurePlacementTransform.TryEvaluate(
            bankedGeometry, placement, out position, out forward, out up, out diagnostic) &&
            Math.Abs(up.X) < 1e-6 && Math.Abs(up.Y - 1.0) < 1e-6 &&
            Math.Abs(forward.Y) < 1e-6,
            "BVE Structure tilt=0 did not remain horizontal");
        placement.Tilt = 1;
        Assert(BveStructurePlacementTransform.TryEvaluate(
            bankedGeometry, placement, out position, out forward, out up, out diagnostic) &&
            forward.Y > 0.01,
            "BVE Structure tilt=1 did not inherit gradient only: " + diagnostic);
        BveRouteVector3 tiltOneHorizontal =
            new BveRouteVector3(forward.X, 0.0, forward.Z).Normalized;
        BveRouteVector3 tiltOneRight =
            BveRouteVector3.Cross(new BveRouteVector3(0.0, 1.0, 0.0),
                tiltOneHorizontal).Normalized;
        Assert(Math.Abs(up.X * tiltOneRight.X + up.Y * tiltOneRight.Y +
            up.Z * tiltOneRight.Z) < 1e-6,
            "BVE Structure tilt=1 did not remove cant roll");
        placement.Tilt = 2;
        Assert(BveStructurePlacementTransform.TryEvaluate(
            bankedGeometry, placement, out position, out forward, out up, out diagnostic) &&
            Math.Abs(forward.Y) < 1e-6 && up.X > 0.01,
            "BVE Structure tilt=2 did not inherit cant only");
        placement.Tilt = 3;
        Assert(BveStructurePlacementTransform.TryEvaluate(
            bankedGeometry, placement, out position, out forward, out up, out diagnostic) &&
            forward.Y > 0.01 && up.X > 0.01,
            "BVE Structure tilt=3 did not inherit gradient and cant");

        // Reject malformed orientation values instead of creating a NaN pose
        // or passing an invalid tilt through to Unity's quaternion builder.
        double savedRotationY = placement.RotationY;
        placement.RotationY = double.NaN;
        Assert(!BveStructurePlacementTransform.TryEvaluate(
            bankedGeometry, placement, out position, out forward, out up, out diagnostic) &&
            diagnostic.Contains("回転"),
            "Structure.Put accepted a non-finite rotation");
        placement.RotationY = savedRotationY;
        int savedTilt = placement.Tilt;
        placement.Tilt = 4;
        Assert(!BveStructurePlacementTransform.TryEvaluate(
            bankedGeometry, placement, out position, out forward, out up, out diagnostic) &&
            diagnostic.Contains("tilt"),
            "Structure.Put accepted a tilt outside the supported range");
        placement.Tilt = savedTilt;

        // With a span, the chord runs from the current route position to
        // span metres ahead and z offsets the origin along that chord
        // direction (not along the arc to TrackPosition + z).
        placement.TrackPosition = 50.0;
        placement.Z = 10.0;
        placement.Span = 20.0;
        Assert(BveStructurePlacementTransform.TryEvaluate(
            bankedGeometry, placement, out position, out forward, out up, out diagnostic),
            "BVE Structure span placement failed: " + diagnostic);
        BveRailSample sampleAt50 = null;
        BveRailSample sampleAt70 = null;
        for (int i = 0; i < bankedGeometry.Samples.Count; i++)
        {
            if (Math.Abs(bankedGeometry.Samples[i].TrackPosition - 50.0) < 1e-6)
                sampleAt50 = bankedGeometry.Samples[i];
            if (Math.Abs(bankedGeometry.Samples[i].TrackPosition - 70.0) < 1e-6)
                sampleAt70 = bankedGeometry.Samples[i];
        }
        BveRouteVector3 chordDirection = new BveRouteVector3(
            sampleAt70.Position.X - sampleAt50.Position.X,
            sampleAt70.Position.Y - sampleAt50.Position.Y,
            sampleAt70.Position.Z - sampleAt50.Position.Z).Normalized;
        BveRouteVector3 expectedSpanZ = new BveRouteVector3(
            sampleAt50.Position.X + chordDirection.X * 10.0,
            sampleAt50.Position.Y + chordDirection.Y * 10.0,
            sampleAt50.Position.Z + chordDirection.Z * 10.0);
        Assert(sampleAt50 != null && sampleAt70 != null &&
            Math.Abs(position.X - expectedSpanZ.X) < 0.05 &&
            Math.Abs(position.Y - expectedSpanZ.Y) < 0.05 &&
            Math.Abs(position.Z - expectedSpanZ.Z) < 0.05,
            "BVE Structure span+z did not anchor the chord at the current distance with z along the chord");
        placement.TrackPosition = 0.0;
        placement.Z = 0.0;
        placement.Span = 20.0;
        Assert(BveStructurePlacementTransform.TryEvaluate(
            bankedGeometry, placement, out position, out forward, out up, out diagnostic) &&
            Math.Abs(position.Z - bankedGeometry.Samples[0].Position.Z) < 1e-5 &&
            Math.Abs(forward.Magnitude - 1.0) < 1e-6,
            "BVE Structure span at the first route sample did not use a forward chord: " +
            diagnostic);

        placement.TrackPosition = 5.0;
        Assert(BveStructurePlacementTransform.TryEvaluate(
            bankedGeometry, placement, out position, out forward, out up, out diagnostic) &&
            Math.Abs(forward.Magnitude - 1.0) < 1e-6,
            "BVE Structure span near the first route sample was rejected instead of using a one-sided chord: " +
            diagnostic);

        placement.TrackPosition = 100.0;
        Assert(BveStructurePlacementTransform.TryEvaluate(
            bankedGeometry, placement, out position, out forward, out up, out diagnostic) &&
            Math.Abs(position.Z - bankedGeometry.Samples[
                bankedGeometry.Samples.Count - 1].Position.Z) < 1e-5 &&
            Math.Abs(forward.Magnitude - 1.0) < 1e-6,
            "BVE Structure span at the final route sample did not use a backward chord: " +
            diagnostic);

        placement.TrackPosition = 5.0;
        placement.Span = 200.0;
        Assert(!BveStructurePlacementTransform.TryEvaluate(
            bankedGeometry, placement, out position, out forward, out up, out diagnostic) &&
            diagnostic.Contains("span"),
            "BVE Structure span larger than the available route geometry was not rejected");

        // Span is the forward chord from the placement point (models
        // extend forward from their origin). On a tight right-hand curve
        // the forward direction must yaw toward the curve centre by
        // roughly half the subtended angle, not stay on the tangent as
        // a centred chord would.
        var tightCurveGeometry = new BveTrackRailGeometry { RailIndex = 9 };
        const double tightCurveRadius = 10.0;
        for (int sampleIndex = 0; sampleIndex <= 60; sampleIndex++)
        {
            double distance = sampleIndex;
            double angle = (distance - 30.0) / tightCurveRadius;
            tightCurveGeometry.Samples.Add(new BveRailSample
            {
                TrackPosition = distance,
                Position = new BveRouteVector3(
                    tightCurveRadius * (1.0 - Math.Cos(angle)),
                    0.0,
                    tightCurveRadius * Math.Sin(angle)),
                Tangent = new BveRouteVector3(
                    Math.Sin(angle), 0.0, Math.Cos(angle)),
                Normal = new BveRouteVector3(0.0, 1.0, 0.0),
                Binormal = new BveRouteVector3(
                    Math.Cos(angle), 0.0, -Math.Sin(angle)),
                Gauge = 1.435,
                Gradient = 0.0,
                CantAngle = 0.0
            });
        }
        var tightCurvePlacement = new BveStructurePlacement
        {
            TrackPosition = 30.0,
            HasBveOrientation = true,
            Tilt = 0,
            Span = 19.9
        };
        Assert(BveStructurePlacementTransform.TryEvaluate(
                tightCurveGeometry, tightCurvePlacement,
                out position, out forward, out up, out diagnostic) &&
            forward.X > 0.9 && forward.Z > 0.0 && forward.Z < 0.3,
            "Structure.Put span did not use the forward chord on a tight curve: " +
            diagnostic);

        placement.TrackPosition = 120.0;
        Assert(!BveStructurePlacementTransform.TryEvaluate(
            geometry, placement, out position, out forward, out up, out diagnostic) &&
            !string.IsNullOrEmpty(diagnostic),
            "Structure.Put beyond the generated rail extent was accepted");
    }

    private static void TestStructurePlacementSceneBuilder()
    {
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 100.0 }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(1, states, 10.0, out geometry),
            "reference rail for Structure scene builder was rejected");
        var betweenStates = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0, LateralOffset = 4.0, VerticalOffset = 2.0 },
            new BveRailState { TrackPosition = 100.0, LateralOffset = 4.0, VerticalOffset = 2.0 }
        };
        BveTrackRailGeometry betweenGeometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            2, betweenStates, 10.0, out betweenGeometry),
            "second reference rail for PutBetween was rejected");

        var source = new BveStructureModelLoadResult { IsValid = true };
        source.Root = new UnityEngine.GameObject("source");
        var template = new UnityEngine.GameObject("template");
        UnityEngine.Mesh sourceMesh = new UnityEngine.Mesh();
        sourceMesh.vertices = new[]
        {
            new UnityEngine.Vector3(-1.0f, 0.0f, 0.0f),
            new UnityEngine.Vector3( 1.0f, 0.0f, 0.0f),
            new UnityEngine.Vector3(-1.0f, 1.0f, 0.0f),
            new UnityEngine.Vector3( 1.0f, 1.0f, 0.0f)
        };
        sourceMesh.colors = new[]
        {
            new UnityEngine.Color(1f, 0f, 0f, 1f),
            new UnityEngine.Color(0f, 1f, 0f, 0.75f),
            new UnityEngine.Color(0f, 0f, 1f, 1f),
            new UnityEngine.Color(1f, 1f, 1f, 0.5f)
        };
        template.AddComponent<UnityEngine.MeshFilter>().sharedMesh = sourceMesh;
        UnityEngine.Material sourceMaterial =
            new UnityEngine.Material(UnityEngine.Shader.Find("Standard"));
        template.AddComponent<UnityEngine.MeshRenderer>().sharedMaterials =
            new[] { sourceMaterial };
        source.Meshes.Add(sourceMesh);
        source.Materials.Add(sourceMaterial);
        source.StructureKeyToIndex["SceneKey"] = 3;
        source.Models[3] = new List<UnityEngine.GameObject> { template };

        var placements = new BveStructurePlacementCatalog();
        placements.Placements.Add(new BveStructurePlacement
        {
            StructureIndex = 3,
            RailIndex = 1,
            TrackPosition = 50.0,
            X = 2.0,
            Y = 1.0,
            Z = 3.0
        });
        placements.Placements.Add(new BveStructurePlacement
        {
            StructureIndex = 3,
            RailIndex = 1,
            TrackPosition = 75.0,
            X = -1.0,
            Y = 0.5,
            Z = 0.0
        });
        placements.TrackKeyToRailIndex["Right"] = 1;
        placements.TrackKeyToRailIndex["Left"] = 2;
        placements.Placements.Add(new BveStructurePlacement
        {
            StructureIndex = 3,
            IsBetween = true,
            RailKey = "Right",
            RailKey2 = "Left",
            BetweenFlag = 0,
            TrackPosition = 50.0
        });
        placements.Placements.Add(new BveStructurePlacement
        {
            StructureIndex = 3,
            IsBetween = true,
            RailKey = "Right",
            RailKey2 = "Left",
            BetweenFlag = 1,
            TrackPosition = 50.0
        });
        // Real BVE5 routes use numeric track keys (Track['7'] etc.). The
        // named-track map must win over parsing "7" as legacy Rail(7),
        // which has no geometry here; the named geometry is RailIndex 2
        // at lateral offset 4.
        placements.TrackKeyToRailIndex["7"] = 2;
        placements.Placements.Add(new BveStructurePlacement
        {
            StructureIndex = 3,
            RailKey = "7",
            TrackPosition = 50.0,
            X = 0.0,
            Y = 0.0,
            Z = 0.0,
            HasBveOrientation = true,
            Tilt = 3,
            Span = 1.0
        });
        // A missing rail must be diagnosed without preventing valid placements.
        placements.Placements.Add(new BveStructurePlacement
        {
            StructureIndex = 3,
            RailIndex = 99,
            TrackPosition = 75.0
        });

        BveStructureModelLoadResult placed =
            BveStructurePlacementSceneBuilder.Build(source, placements,
                new List<BveTrackRailGeometry> { geometry, betweenGeometry });
        Assert(placed.IsValid && placed.Root != null &&
            placed.Models.ContainsKey(3) && placed.Models[3].Count == 5 &&
            placed.TotalPlacementCommandCount == 6 &&
            placed.CreatedMeshInstanceCount == 5 &&
            placed.Diagnostics.Count > 0,
            "Structure.Put scene builder did not create valid placements, count rendered instances, deform PutBetween meshes or report the missing rail");
        UnityEngine.GameObject instance = placed.Models[3][0];
        UnityEngine.MeshFilter filter = instance.GetComponent<UnityEngine.MeshFilter>();
        Assert(filter != null && object.ReferenceEquals(filter.sharedMesh, sourceMesh),
            "placed model did not reuse the parsed source mesh");
        Assert(Math.Abs(instance.transform.position.x - 2.0f) < 1e-6 &&
            Math.Abs(instance.transform.position.y - 1.0f) < 1e-6 &&
            Math.Abs(instance.transform.position.z - 53.0f) < 1e-6,
            "placed model did not receive the calculated world position");
        UnityEngine.GameObject secondInstance = placed.Models[3][1];
        Assert(Math.Abs(secondInstance.transform.position.x + 1.0f) < 1e-6 &&
            Math.Abs(secondInstance.transform.position.y - 0.5f) < 1e-6 &&
            Math.Abs(secondInstance.transform.position.z - 75.0f) < 1e-6,
            "second Structure.Put placement was not independently positioned");

        UnityEngine.GameObject numericKeyInstance = placed.Models[3][4];
        Assert(Math.Abs(numericKeyInstance.transform.position.x - 4.0f) < 1e-6 &&
            Math.Abs(numericKeyInstance.transform.position.y - 2.0f) < 1e-6 &&
            Math.Abs(numericKeyInstance.transform.position.z - 50.0f) < 1e-6,
            "numeric track key placement did not resolve through the named-track map: " +
            numericKeyInstance.transform.position);

        UnityEngine.MeshFilter betweenFlag0 =
            placed.Models[3][2].GetComponent<UnityEngine.MeshFilter>();
        UnityEngine.MeshFilter betweenFlag1 =
            placed.Models[3][3].GetComponent<UnityEngine.MeshFilter>();
        UnityEngine.Mesh betweenOwnedMesh0 = betweenFlag0.sharedMesh;
        UnityEngine.Mesh betweenOwnedMesh1 = betweenFlag1.sharedMesh;
        Assert(placed.Meshes.Count == 3 &&
            object.ReferenceEquals(placed.Meshes[0], sourceMesh) &&
            object.ReferenceEquals(placed.Meshes[1], betweenOwnedMesh0) &&
            object.ReferenceEquals(placed.Meshes[2], betweenOwnedMesh1) &&
            placed.Materials.Count == 1 &&
            object.ReferenceEquals(placed.Materials[0], sourceMaterial) &&
            placed.StructureKeyToIndex.ContainsKey("SceneKey"),
            "synchronous placement lost or duplicated source asset ownership metadata");
        Assert(betweenFlag0.sharedMesh != null &&
            !object.ReferenceEquals(betweenFlag0.sharedMesh, sourceMesh) &&
            Math.Abs(betweenFlag0.sharedMesh.vertices[1].x - 4.0f) < 1e-5 &&
            Math.Abs(betweenFlag0.sharedMesh.vertices[1].y - 2.0f) < 1e-5,
            "PutBetween flag=0 did not deform mesh across both horizontal and vertical rail separation");
        Assert(betweenFlag1.sharedMesh != null &&
            Math.Abs(betweenFlag1.sharedMesh.vertices[1].x - 4.0f) < 1e-5 &&
            Math.Abs(betweenFlag1.sharedMesh.vertices[1].y) < 1e-5,
            "PutBetween flag=1 did not restrict deformation to the horizontal direction");

        // BVE PutBetween's X/Y deformation is expressed in the reference
        // track's local frame, not world X/Y. Include a banked frame and a
        // longitudinal difference between the two tracks to catch both cases.
        double bankSin = Math.Sin(Math.PI / 6.0);
        double bankCos = Math.Cos(Math.PI / 6.0);
        BveRouteVector3 tiltedUp = new BveRouteVector3(-bankSin, bankCos, 0.0);
        BveRouteVector3 tiltedForward = new BveRouteVector3(0.0, 0.0, 1.0);
        BveRouteVector3 tiltedRight =
            BveRouteVector3.Cross(tiltedUp, tiltedForward).Normalized;
        BveRouteVector3 tiltedTrackSeparation =
            tiltedRight * 4.0 + tiltedUp * 2.0 + tiltedForward * 3.0;
        var tiltedReference = new BveTrackRailGeometry { RailIndex = 10 };
        var tiltedBetween = new BveTrackRailGeometry { RailIndex = 11 };
        for (int sampleIndex = 0; sampleIndex < 2; sampleIndex++)
        {
            double distance = sampleIndex * 100.0;
            BveRouteVector3 basePosition = new BveRouteVector3(0.0, 0.0, distance);
            tiltedReference.Samples.Add(new BveRailSample
            {
                TrackPosition = distance,
                Position = basePosition,
                Tangent = tiltedForward,
                Normal = tiltedUp,
                Binormal = tiltedRight
            });
            tiltedBetween.Samples.Add(new BveRailSample
            {
                TrackPosition = distance,
                Position = basePosition + tiltedTrackSeparation,
                Tangent = tiltedForward,
                Normal = tiltedUp,
                Binormal = tiltedRight
            });
        }

        var tiltedSource = new BveStructureModelLoadResult { IsValid = true };
        var tiltedTemplate = new UnityEngine.GameObject("tilted-template");
        UnityEngine.Mesh tiltedMesh = new UnityEngine.Mesh();
        tiltedMesh.vertices = new[]
        {
            new UnityEngine.Vector3(-1.0f, 0.0f, 0.0f),
            new UnityEngine.Vector3( 1.0f, 0.0f, 0.0f),
            new UnityEngine.Vector3(-1.0f, 1.0f, 0.0f),
            new UnityEngine.Vector3( 1.0f, 1.0f, 0.0f)
        };
        tiltedTemplate.AddComponent<UnityEngine.MeshFilter>().sharedMesh = tiltedMesh;
        tiltedTemplate.AddComponent<UnityEngine.MeshRenderer>().sharedMaterials =
            new[] { sourceMaterial };
        tiltedSource.Models[10] = new List<UnityEngine.GameObject> { tiltedTemplate };
        var tiltedPlacements = new BveStructurePlacementCatalog();
        tiltedPlacements.TrackKeyToRailIndex["BankedA"] = 10;
        tiltedPlacements.TrackKeyToRailIndex["BankedB"] = 11;
        tiltedPlacements.Placements.Add(new BveStructurePlacement
        {
            StructureIndex = 10, IsBetween = true, RailKey = "BankedA",
            RailKey2 = "BankedB", BetweenFlag = 0, TrackPosition = 50.0
        });
        tiltedPlacements.Placements.Add(new BveStructurePlacement
        {
            StructureIndex = 10, IsBetween = true, RailKey = "BankedA",
            RailKey2 = "BankedB", BetweenFlag = 1, TrackPosition = 50.0
        });
        BveStructureModelLoadResult tiltedPlaced =
            BveStructurePlacementSceneBuilder.Build(
                tiltedSource, tiltedPlacements,
                new List<BveTrackRailGeometry> { tiltedReference, tiltedBetween });
        Assert(tiltedPlaced.CreatedMeshInstanceCount == 2 &&
            tiltedPlaced.Models.ContainsKey(10) && tiltedPlaced.Models[10].Count == 2,
            "PutBetween failed to create meshes for a banked track frame");
        UnityEngine.Mesh tiltedFlag0 =
            tiltedPlaced.Models[10][0].GetComponent<UnityEngine.MeshFilter>().sharedMesh;
        UnityEngine.Mesh tiltedFlag1 =
            tiltedPlaced.Models[10][1].GetComponent<UnityEngine.MeshFilter>().sharedMesh;
        // Mesh deformation is expressed relative to the route origin at 50m.
        UnityEngine.Vector3 expectedFlag0 = new UnityEngine.Vector3(
            (float)(tiltedRight.X * 4.0 + tiltedUp.X * 2.0),
            (float)(tiltedRight.Y * 4.0 + tiltedUp.Y * 2.0), 50.0f);
        UnityEngine.Vector3 expectedFlag1 = new UnityEngine.Vector3(
            (float)(tiltedRight.X * 4.0),
            (float)(tiltedRight.Y * 4.0), 50.0f);
        Assert(Math.Abs(tiltedFlag0.vertices[1].x - expectedFlag0.x) < 1e-5 &&
            Math.Abs(tiltedFlag0.vertices[1].y - expectedFlag0.y) < 1e-5 &&
            Math.Abs(tiltedFlag0.vertices[1].z - expectedFlag0.z) < 1e-5,
            "PutBetween flag=0 did not deform only in the track-local X/Y plane. Actual=(" +
            tiltedFlag0.vertices[1].x + "," + tiltedFlag0.vertices[1].y + "," +
            tiltedFlag0.vertices[1].z + ") expected=(" + expectedFlag0.x + "," +
            expectedFlag0.y + "," + expectedFlag0.z + ")");
        Assert(Math.Abs(tiltedFlag1.vertices[1].x - expectedFlag1.x) < 1e-5 &&
            Math.Abs(tiltedFlag1.vertices[1].y - expectedFlag1.y) < 1e-5 &&
            Math.Abs(tiltedFlag1.vertices[1].z - expectedFlag1.z) < 1e-5,
            "PutBetween flag=1 did not deform only along the banked track-local X axis");
        Assert(betweenFlag0.sharedMesh.colors.Length == sourceMesh.colors.Length &&
            Math.Abs(betweenFlag0.sharedMesh.colors[1].g - 1f) < 1e-6 &&
            Math.Abs(betweenFlag0.sharedMesh.colors[1].a - 0.75f) < 1e-6 &&
            Math.Abs(betweenFlag0.sharedMesh.colors[3].a - 0.5f) < 1e-6,
            "PutBetween mesh deformation lost source per-vertex RGBA colors");
        // Exercise the complete route-command -> Repeater expansion ->
        // structure-key resolution -> rail pose -> Unity mesh placement path.
        source.StructureKeyToIndex["RepeaterA"] = 3;
        source.StructureKeyToIndex["RepeaterB"] = 3;
        BveRouteDocument repeaterRoute = BveRouteTextParser.Parse(
            "Structures/repeater-scene.map",
            "BveTs Map 2.02:utf-8\n" +
            "43; .Repeater['Scenery'].Begin0('1', 3, 20, 10, 'RepeaterA', 'RepeaterB')\n" +
            "66; .Repeater['Scenery'].End()\n");
        BveStructurePlacementCatalog repeaterCatalog =
            BveStructurePlacementParser.ParseDocument(repeaterRoute);
        BveStructureModelLoadResult repeaterWorld =
            BveStructurePlacementSceneBuilder.Build(
                source, repeaterCatalog,
                new List<BveTrackRailGeometry> { geometry });
        Assert(repeaterCatalog.Placements.Count == 2 &&
            repeaterWorld.IsValid && repeaterWorld.Root != null &&
            repeaterWorld.CreatedMeshInstanceCount == 2 &&
            repeaterWorld.Models.ContainsKey(3) &&
            repeaterWorld.Models[3].Count == 2,
            "Repeater placements did not create real Structure mesh instances: " +
            "parsed=" + repeaterCatalog.Placements.Count +
            ", valid=" + repeaterWorld.IsValid +
            ", root=" + (repeaterWorld.Root != null) +
            ", rendered=" + repeaterWorld.CreatedMeshInstanceCount +
            ", models=" + (repeaterWorld.Models.ContainsKey(3)
                ? repeaterWorld.Models[3].Count : 0) +
            ", diagnostics=" + string.Join(" | ", repeaterWorld.Diagnostics));
        Assert(Math.Abs(repeaterWorld.Models[3][0].transform.position.z - 50.0f) < 1e-5 &&
            Math.Abs(repeaterWorld.Models[3][1].transform.position.z - 60.0f) < 1e-5,
            "Repeater scene instances did not use their route-aligned distances");
        BveRouteDocument boundaryRepeaterRoute = BveRouteTextParser.Parse(
            "Structures/repeater-boundary-scene.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Repeater['Boundary'].Begin0('1', 3, 20, 10, 'RepeaterA')\n" +
            "20; .Repeater['Boundary'].End()\n");
        BveStructurePlacementCatalog boundaryRepeaterCatalog =
            BveStructurePlacementParser.ParseDocument(boundaryRepeaterRoute);
        BveStructureModelLoadResult boundaryRepeaterWorld =
            BveStructurePlacementSceneBuilder.Build(
                source, boundaryRepeaterCatalog,
                new List<BveTrackRailGeometry> { geometry });
        Assert(boundaryRepeaterCatalog.Placements.Count == 3 &&
            boundaryRepeaterWorld.IsValid && boundaryRepeaterWorld.Root != null &&
            boundaryRepeaterWorld.CreatedMeshInstanceCount == 3 &&
            boundaryRepeaterWorld.Models.ContainsKey(3) &&
            boundaryRepeaterWorld.Models[3].Count == 3,
            "Repeater beginning at 0m did not instantiate the boundary mesh: " +
            string.Join(" | ", boundaryRepeaterWorld.Diagnostics));
        Assert(Math.Abs(boundaryRepeaterWorld.Models[3][0].transform.position.z) < 1e-5 &&
            Math.Abs(boundaryRepeaterWorld.Models[3][1].transform.position.z - 10.0f) < 1e-5 &&
            Math.Abs(boundaryRepeaterWorld.Models[3][2].transform.position.z - 20.0f) < 1e-5,
            "Repeater scenery at the route boundary was not placed at its exact interval distances");
        BveRouteDocument terminalRepeaterRoute = BveRouteTextParser.Parse(
            "Structures/repeater-terminal-scene.map",
            "BveTs Map 2.02:utf-8\n" +
            "80; .Repeater['Terminal'].Begin0('1', 3, 20, 10, 'RepeaterA')\n" +
            "100; .Repeater['Terminal'].End()\n");
        BveStructurePlacementCatalog terminalRepeaterCatalog =
            BveStructurePlacementParser.ParseDocument(terminalRepeaterRoute);
        BveStructureModelLoadResult terminalRepeaterWorld =
            BveStructurePlacementSceneBuilder.Build(
                source, terminalRepeaterCatalog,
                new List<BveTrackRailGeometry> { geometry });
        Assert(terminalRepeaterCatalog.Placements.Count == 3 &&
            terminalRepeaterWorld.IsValid && terminalRepeaterWorld.Root != null &&
            terminalRepeaterWorld.CreatedMeshInstanceCount == 3 &&
            terminalRepeaterWorld.Models.ContainsKey(3) &&
            terminalRepeaterWorld.Models[3].Count == 3,
            "Repeater ending at the final route sample did not instantiate all meshes: " +
            string.Join(" | ", terminalRepeaterWorld.Diagnostics));
        Assert(Math.Abs(terminalRepeaterWorld.Models[3][0].transform.position.z - 80.0f) < 1e-5 &&
            Math.Abs(terminalRepeaterWorld.Models[3][1].transform.position.z - 90.0f) < 1e-5 &&
            Math.Abs(terminalRepeaterWorld.Models[3][2].transform.position.z - 100.0f) < 1e-5,
            "Repeater scenery at the route terminus was not placed at its exact interval distances");

        // Runtime-generated PutBetween meshes must follow the same explicit
        // ownership/teardown path as imported meshes and textures.
        UnityEngine.Object.Destroy(placed.Root);
        BveStructureModelLoader.DestroyOwnedResources(placed);
        Assert(betweenOwnedMesh0.IsDestroyed && betweenOwnedMesh1.IsDestroyed &&
            placed.Meshes.Count == 0,
            "DestroyOwnedResources did not release generated PutBetween meshes");
        UnityEngine.Object.Destroy(tiltedPlaced.Root);
        BveStructureModelLoader.DestroyOwnedResources(tiltedPlaced);
        UnityEngine.Object.Destroy(repeaterWorld.Root);
        BveStructureModelLoader.DestroyOwnedResources(repeaterWorld);
        UnityEngine.Object.Destroy(boundaryRepeaterWorld.Root);
        BveStructureModelLoader.DestroyOwnedResources(boundaryRepeaterWorld);
        UnityEngine.Object.Destroy(terminalRepeaterWorld.Root);
        BveStructureModelLoader.DestroyOwnedResources(terminalRepeaterWorld);
        UnityEngine.Object.Destroy(source.Root);
        UnityEngine.Object.Destroy(tiltedSource.Root);
    }

    private static void TestStructurePlacementFrameHierarchy()
    {
        var railStates = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 100.0 }
        };
        var betweenStates = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0, LateralOffset = 6.0 },
            new BveRailState { TrackPosition = 100.0, LateralOffset = 6.0 }
        };
        BveTrackRailGeometry rail = null, secondRail = null;
        Assert(BveTrackGeometryBuilder.TryBuildRail(1, railStates, 10.0, out rail) &&
            BveTrackGeometryBuilder.TryBuildRail(2, betweenStates, 10.0, out secondRail),
            "rail geometry for Frame hierarchy Structure placement was rejected");

        var source = new BveStructureModelLoadResult { IsValid = true };
        source.Root = new UnityEngine.GameObject("Frame hierarchy source");
        var template = new UnityEngine.GameObject("Frame hierarchy template");
        template.transform.SetParent(source.Root.transform, false);
        var frameA = new UnityEngine.GameObject("FrameA");
        frameA.transform.SetParent(template.transform, false);
        var frameB = new UnityEngine.GameObject("FrameB");
        frameB.transform.SetParent(template.transform, false);
        var bone = new UnityEngine.GameObject("Bone");
        bone.transform.SetParent(frameA.transform, false);

        var meshAObject = new UnityEngine.GameObject("MeshA");
        meshAObject.transform.SetParent(frameA.transform, false);
        var meshA = new UnityEngine.Mesh();
        meshA.vertices = new[]
        {
            new UnityEngine.Vector3(-1f, 0f, 0f),
            new UnityEngine.Vector3(1f, 0f, 0f),
            new UnityEngine.Vector3(0f, 1f, 0f)
        };
        meshAObject.AddComponent<UnityEngine.MeshFilter>().sharedMesh = meshA;
        var rendererA = meshAObject.AddComponent<UnityEngine.MeshRenderer>();
        rendererA.sharedMaterials = new[]
        {
            new UnityEngine.Material(UnityEngine.Shader.Find("Standard"))
        };

        var meshBObject = new UnityEngine.GameObject("MeshB");
        meshBObject.transform.SetParent(frameB.transform, false);
        var meshB = new UnityEngine.Mesh();
        meshB.vertices = new[]
        {
            new UnityEngine.Vector3(-2f, 0f, 0f),
            new UnityEngine.Vector3(2f, 0f, 0f),
            new UnityEngine.Vector3(0f, 2f, 0f)
        };
        meshBObject.AddComponent<UnityEngine.MeshFilter>().sharedMesh = meshB;
        var rendererB = meshBObject.AddComponent<UnityEngine.MeshRenderer>();
        rendererB.enabled = false;
        rendererB.sharedMaterials = rendererA.sharedMaterials;

        var skinObject = new UnityEngine.GameObject("SkinnedMesh");
        skinObject.transform.SetParent(template.transform, false);
        var skinMesh = new UnityEngine.Mesh();
        skinMesh.vertices = new[]
        {
            new UnityEngine.Vector3(-0.5f, 0f, 0f),
            new UnityEngine.Vector3(0.5f, 0f, 0f),
            new UnityEngine.Vector3(0f, 0.5f, 0f)
        };
        var skinRenderer = skinObject.AddComponent<UnityEngine.SkinnedMeshRenderer>();
        skinRenderer.sharedMesh = skinMesh;
        skinRenderer.sharedMaterials = rendererA.sharedMaterials;
        skinRenderer.bones = new[] { bone.transform };
        skinRenderer.rootBone = template.transform;

        source.Models[31] = new List<UnityEngine.GameObject> { template };
        source.Meshes.Add(meshA);
        source.Meshes.Add(meshB);
        source.Meshes.Add(skinMesh);
        var placements = new BveStructurePlacementCatalog();
        placements.Placements.Add(new BveStructurePlacement
        {
            StructureIndex = 31, RailIndex = 1, TrackPosition = 25.0
        });

        BveStructureModelLoadResult placed =
            BveStructurePlacementSceneBuilder.Build(
                source, placements, new List<BveTrackRailGeometry> { rail, secondRail });
        Assert(placed.IsValid && placed.Models.ContainsKey(31) &&
            placed.Models[31].Count == 1,
            "Structure.Put did not create one complete Frame-root model instance: " +
            string.Join(" | ", placed.Diagnostics));
        UnityEngine.GameObject instance = placed.Models[31][0];
        UnityEngine.MeshFilter[] clonedFilters =
            instance.GetComponentsInChildren<UnityEngine.MeshFilter>(true);
        UnityEngine.Renderer[] clonedRenderers =
            instance.GetComponentsInChildren<UnityEngine.Renderer>(true);
        Assert(instance.GetComponent<UnityEngine.MeshFilter>() == null &&
            clonedFilters.Length == 2 && clonedRenderers.Length == 3,
            "Frame-root Structure.Put lost child MeshFilters or Renderers");
        Assert(clonedFilters[0].transform.parent != null &&
            clonedFilters[1].transform.parent != null &&
            object.ReferenceEquals(clonedFilters[0].sharedMesh, meshA) &&
            object.ReferenceEquals(clonedFilters[1].sharedMesh, meshB),
            "Structure.Put did not preserve child Frame nodes or shared source meshes");
        Assert(clonedRenderers[0].enabled && !clonedRenderers[1].enabled &&
            clonedRenderers[2].enabled &&
            rendererA.enabled && !rendererB.enabled && skinRenderer.enabled &&
            !template.activeSelf,
            "Structure.Put did not preserve authored renderer states while hiding the source template root");
        UnityEngine.SkinnedMeshRenderer clonedSkin =
            instance.GetComponentsInChildren<UnityEngine.SkinnedMeshRenderer>(true)[0];
        Assert(clonedSkin.bones != null && clonedSkin.bones.Length == 1 &&
            !object.ReferenceEquals(clonedSkin.bones[0], bone.transform) &&
            object.ReferenceEquals(clonedSkin.rootBone, instance.transform),
            "Structure.Put did not rebind the cloned SkinnedMeshRenderer bones");
        BveDistanceLodController hierarchyLod =
            placed.Root.GetComponent<BveDistanceLodController>();
        Assert(hierarchyLod != null && hierarchyLod.RegisteredRendererCount == 2,
            "Frame hierarchy placement did not register all enabled child renderers with LOD");
        UnityEngine.Object.Destroy(placed.Root);
        BveStructureModelLoader.DestroyOwnedResources(placed);
        UnityEngine.Object.Destroy(source.Root);

        var betweenSource = new BveStructureModelLoadResult { IsValid = true };
        betweenSource.Root = new UnityEngine.GameObject("PutBetween Frame source");
        var betweenTemplate = new UnityEngine.GameObject("PutBetween Frame template");
        betweenTemplate.transform.SetParent(betweenSource.Root.transform, false);
        var betweenFrameA = new UnityEngine.GameObject("PlatformFrameA");
        betweenFrameA.transform.SetParent(betweenTemplate.transform, false);
        var betweenFrameB = new UnityEngine.GameObject("PlatformFrameB");
        betweenFrameB.transform.SetParent(betweenTemplate.transform, false);
        UnityEngine.Mesh[] betweenMeshes = new UnityEngine.Mesh[2];
        for (int i = 0; i < betweenMeshes.Length; i++)
        {
            var meshObject = new UnityEngine.GameObject("PlatformMesh" + i);
            meshObject.transform.SetParent(
                i == 0 ? betweenFrameA.transform : betweenFrameB.transform, false);
            var mesh = new UnityEngine.Mesh();
            mesh.vertices = i == 0
                ? new[]
                {
                    new UnityEngine.Vector3(-5f, 0f, 0f),
                    new UnityEngine.Vector3(-3f, 0f, 0f),
                    new UnityEngine.Vector3(-4f, 1f, 0f)
                }
                : new[]
                {
                    new UnityEngine.Vector3(3f, 0f, 0f),
                    new UnityEngine.Vector3(5f, 0f, 0f),
                    new UnityEngine.Vector3(4f, 1f, 2f)
                };
            meshObject.AddComponent<UnityEngine.MeshFilter>().sharedMesh = mesh;
            meshObject.AddComponent<UnityEngine.MeshRenderer>().sharedMaterials =
                rendererA.sharedMaterials;
            betweenMeshes[i] = mesh;
            betweenSource.Meshes.Add(mesh);
        }
        betweenSource.Models[32] =
            new List<UnityEngine.GameObject> { betweenTemplate };
        var betweenCatalog = new BveStructurePlacementCatalog();
        betweenCatalog.Placements.Add(new BveStructurePlacement
        {
            StructureIndex = 32, RailIndex = 1, RailKey2 = "2",
            IsBetween = true, BetweenFlag = 0, TrackPosition = 30.0
        });

        BveStructureModelLoadResult betweenPlaced =
            BveStructurePlacementSceneBuilder.Build(
                betweenSource, betweenCatalog,
                new List<BveTrackRailGeometry> { rail, secondRail });
        Assert(betweenPlaced.IsValid && betweenPlaced.Models.ContainsKey(32) &&
            betweenPlaced.Models[32].Count == 1 &&
            betweenPlaced.CreatedMeshInstanceCount == 2,
            "PutBetween did not create all child Frame mesh instances: " +
            string.Join(" | ", betweenPlaced.Diagnostics));
        UnityEngine.GameObject betweenInstance = betweenPlaced.Models[32][0];
        UnityEngine.MeshFilter[] placedBetweenFilters =
            betweenInstance.GetComponentsInChildren<UnityEngine.MeshFilter>(true);
        Assert(placedBetweenFilters.Length == 2 &&
            !object.ReferenceEquals(placedBetweenFilters[0].sharedMesh, betweenMeshes[0]) &&
            !object.ReferenceEquals(placedBetweenFilters[1].sharedMesh, betweenMeshes[1]) &&
            placedBetweenFilters[0].transform.parent != null &&
            placedBetweenFilters[1].transform.parent != null,
            "PutBetween did not deform each descendant mesh while preserving Frame parents");
        UnityEngine.Vector3 leftPartVertex =
            placedBetweenFilters[0].sharedMesh.vertices[1];
        UnityEngine.Vector3 rightPartVertex =
            placedBetweenFilters[1].sharedMesh.vertices[0];
        Assert(Math.Abs(leftPartVertex.x - 1.2f) < 1e-4 &&
            Math.Abs(rightPartVertex.x - 4.8f) < 1e-4,
            "PutBetween did not use the shared model X bounds across split Frame meshes");
        Assert(betweenPlaced.Meshes.Count == 4 &&
            betweenPlaced.Root.GetComponent<BveDistanceLodController>().RegisteredRendererCount == 2,
            "PutBetween child meshes were not registered or their generated meshes were not owned");
        UnityEngine.Object.Destroy(betweenPlaced.Root);
        BveStructureModelLoader.DestroyOwnedResources(betweenPlaced);
        UnityEngine.Object.Destroy(betweenSource.Root);

        // The no-Frame .x loader exposes sibling meshes as separate template
        // GameObjects. PutBetween must still normalize them against their common
        // Structure bounds instead of stretching each piece across the full gap.
        var splitSource = new BveStructureModelLoadResult { IsValid = true };
        splitSource.Root = new UnityEngine.GameObject("Split mesh PutBetween source");
        var splitTemplates = new List<UnityEngine.GameObject>();
        UnityEngine.Mesh[] splitMeshes = new UnityEngine.Mesh[2];
        for (int i = 0; i < 2; i++)
        {
            var splitTemplate = new UnityEngine.GameObject("SplitTemplate" + i);
            splitTemplate.transform.SetParent(splitSource.Root.transform, false);
            var splitMesh = new UnityEngine.Mesh();
            splitMesh.vertices = i == 0
                ? new[]
                {
                    new UnityEngine.Vector3(-5f, 0f, 0f),
                    new UnityEngine.Vector3(-3f, 0f, 0f),
                    new UnityEngine.Vector3(-4f, 1f, 0f)
                }
                : new[]
                {
                    new UnityEngine.Vector3(3f, 0f, 0f),
                    new UnityEngine.Vector3(5f, 0f, 0f),
                    new UnityEngine.Vector3(4f, 1f, 0f)
                };
            splitTemplate.AddComponent<UnityEngine.MeshFilter>().sharedMesh = splitMesh;
            splitTemplate.AddComponent<UnityEngine.MeshRenderer>().sharedMaterials =
                rendererA.sharedMaterials;
            splitTemplates.Add(splitTemplate);
            splitMeshes[i] = splitMesh;
            splitSource.Meshes.Add(splitMesh);
        }
        splitSource.Models[33] = splitTemplates;
        var splitCatalog = new BveStructurePlacementCatalog();
        splitCatalog.Placements.Add(new BveStructurePlacement
        {
            StructureIndex = 33, RailIndex = 1, RailKey2 = "2",
            IsBetween = true, BetweenFlag = 0, TrackPosition = 40.0
        });
        BveStructureModelLoadResult splitPlaced =
            BveStructurePlacementSceneBuilder.Build(
                splitSource, splitCatalog,
                new List<BveTrackRailGeometry> { rail, secondRail });
        Assert(splitPlaced.IsValid && splitPlaced.Models.ContainsKey(33) &&
            splitPlaced.Models[33].Count == 2 &&
            splitPlaced.CreatedMeshInstanceCount == 2,
            "PutBetween did not preserve separate no-Frame template meshes: " +
            string.Join(" | ", splitPlaced.Diagnostics));
        UnityEngine.Vector3 splitLeft = splitPlaced.Models[33][0]
            .GetComponent<UnityEngine.MeshFilter>().sharedMesh.vertices[1];
        UnityEngine.Vector3 splitRight = splitPlaced.Models[33][1]
            .GetComponent<UnityEngine.MeshFilter>().sharedMesh.vertices[0];
        Assert(Math.Abs(splitLeft.x - 1.2f) < 1e-4 &&
            Math.Abs(splitRight.x - 4.8f) < 1e-4,
            "PutBetween stretched separate mesh templates independently instead of using the common Structure bounds");
        UnityEngine.Object.Destroy(splitPlaced.Root);
        BveStructureModelLoader.DestroyOwnedResources(splitPlaced);
        UnityEngine.Object.Destroy(splitSource.Root);
    }

    private static void TestIncrementalStructurePlacementBuilder()
    {
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 100.0 }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(0, states, 10.0, out geometry),
            "rail for incremental Structure placement was rejected");

        var source = new BveStructureModelLoadResult { IsValid = true };
        source.Root = new UnityEngine.GameObject("incremental source");
        var template = new UnityEngine.GameObject("incremental template");
        var mesh = new UnityEngine.Mesh();
        mesh.vertices = new[]
        {
            new UnityEngine.Vector3(-1.0f, 0.0f, 0.0f),
            new UnityEngine.Vector3( 1.0f, 0.0f, 0.0f),
            new UnityEngine.Vector3( 0.0f, 1.0f, 0.0f)
        };
        template.AddComponent<UnityEngine.MeshFilter>().sharedMesh = mesh;
        template.AddComponent<UnityEngine.MeshRenderer>().sharedMaterials =
            new[] { new UnityEngine.Material(UnityEngine.Shader.Find("Standard")) };
        source.Models[1] = new List<UnityEngine.GameObject> { template };

        var placements = new BveStructurePlacementCatalog();
        for (int i = 0; i < 35; i++)
        {
            placements.Placements.Add(new BveStructurePlacement
            {
                StructureIndex = 1,
                RailIndex = 0,
                TrackPosition = 10.0 + i,
                X = i * 0.1
            });
        }

        BveStructureModelLoadResult built = null;
        int reportedDone = -1;
        int reportedTotal = -1;
        int yields = 0;
        System.Collections.IEnumerator operation =
            BveStructurePlacementSceneBuilder.BuildIncrementally(
                source, placements, new List<BveTrackRailGeometry> { geometry },
                delegate(int done, int total)
                {
                    reportedDone = done;
                    reportedTotal = total;
                },
                delegate(BveStructureModelLoadResult value) { built = value; });
        while (operation.MoveNext()) yields++;

        Assert(yields == 2,
            "incremental placement did not yield once per 32-placement batch");
        Assert(built != null && built.IsValid && built.Root != null &&
            built.TotalPlacementCommandCount == 35 &&
            built.CreatedMeshInstanceCount == 35 &&
            built.Models.ContainsKey(1) && built.Models[1].Count == 35,
            "incremental placement did not preserve all created instances and counts");
        BveDistanceLodController sharedLodManager =
            built.Root.GetComponent<BveDistanceLodController>();
        Assert(sharedLodManager != null &&
            sharedLodManager.RegisteredRendererCount == 35,
            "incremental placement did not share one scene-wide LOD manager across its batches");
        Assert(reportedDone == 35 && reportedTotal == 35,
            "incremental placement progress did not report the final completed count");

        var secondRailStates = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0, LateralOffset = 4.0 },
            new BveRailState { TrackPosition = 100.0, LateralOffset = 4.0 }
        };
        BveTrackRailGeometry secondGeometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            1, secondRailStates, 10.0, out secondGeometry),
            "second rail for incremental PutBetween placement was rejected");

        var betweenSource = new BveStructureModelLoadResult { IsValid = true };
        var betweenTemplate = new UnityEngine.GameObject("incremental between template");
        var betweenSourceMesh = new UnityEngine.Mesh();
        betweenSourceMesh.vertices = new[]
        {
            new UnityEngine.Vector3(-1.0f, 0.0f, 0.0f),
            new UnityEngine.Vector3( 1.0f, 0.0f, 0.0f),
            new UnityEngine.Vector3( 0.0f, 1.0f, 0.0f)
        };
        betweenTemplate.AddComponent<UnityEngine.MeshFilter>().sharedMesh = betweenSourceMesh;
        betweenTemplate.AddComponent<UnityEngine.MeshRenderer>().sharedMaterials =
            new[] { new UnityEngine.Material(UnityEngine.Shader.Find("Standard")) };
        betweenSource.Models[1] = new List<UnityEngine.GameObject> { betweenTemplate };
        betweenSource.Meshes.Add(betweenSourceMesh);
        betweenSource.StructureKeyToIndex["BetweenKey"] = 1;

        var betweenCatalog = new BveStructurePlacementCatalog();
        betweenCatalog.TrackKeyToRailIndex["BetweenRail"] = 1;
        for (int i = 0; i < 35; i++)
        {
            betweenCatalog.Placements.Add(new BveStructurePlacement
            {
                StructureIndex = 1,
                RailIndex = 0,
                RailKey2 = "BetweenRail",
                IsBetween = true,
                BetweenFlag = i % 2,
                TrackPosition = 10.0 + i
            });
        }

        BveStructureModelLoadResult builtBetween = null;
        System.Collections.IEnumerator betweenOperation =
            BveStructurePlacementSceneBuilder.BuildIncrementally(
                betweenSource, betweenCatalog,
                new List<BveTrackRailGeometry> { geometry, secondGeometry },
                delegate { },
                delegate(BveStructureModelLoadResult value) { builtBetween = value; });
        int betweenYields = 0;
        while (betweenOperation.MoveNext()) betweenYields++;
        Assert(builtBetween != null && builtBetween.IsValid &&
            builtBetween.CreatedMeshInstanceCount == 35 &&
            builtBetween.TotalPlacementCommandCount == 35 &&
            builtBetween.Models.ContainsKey(1) &&
            builtBetween.Models[1].Count == 35 &&
            builtBetween.Meshes.Count == 36 &&
            object.ReferenceEquals(builtBetween.Meshes[0], betweenSourceMesh) &&
            builtBetween.StructureKeyToIndex.ContainsKey("BetweenKey") &&
            builtBetween.Root.GetComponent<BveDistanceLodController>() != null &&
            builtBetween.Root.GetComponent<BveDistanceLodController>().RegisteredRendererCount == 35 &&
            betweenYields == 2,
            "incremental PutBetween batches lost generated mesh ownership or instances: " +
            "instances=" + (builtBetween == null ? -1 : builtBetween.CreatedMeshInstanceCount) +
            ", meshes=" + (builtBetween == null ? -1 : builtBetween.Meshes.Count) +
            ", yields=" + betweenYields);

        var generatedMeshes = new List<UnityEngine.Mesh>(builtBetween.Meshes);
        UnityEngine.Object.Destroy(builtBetween.Root);
        BveStructureModelLoader.DestroyOwnedResources(builtBetween);
        Assert(generatedMeshes.Count == 36 &&
            object.ReferenceEquals(generatedMeshes[0], betweenSourceMesh) &&
            generatedMeshes.GetRange(1, 35).TrueForAll(x => x != null && x.IsDestroyed) &&
            betweenSourceMesh.IsDestroyed,
            "incremental PutBetween meshes or transferred source resources were not released during teardown");

        int createdGameObjectStart = UnityEngine.GameObject.CreatedInstances.Count;
        int createdMeshStart = UnityEngine.Mesh.CreatedInstances.Count;
        bool cancellationCallbackCalled = false;
        System.Collections.IEnumerator cancellableOperation =
            BveStructurePlacementSceneBuilder.BuildIncrementally(
                source, betweenCatalog,
                new List<BveTrackRailGeometry> { geometry, secondGeometry },
                delegate { },
                delegate(BveStructureModelLoadResult value)
                {
                    cancellationCallbackCalled = true;
                });
        Assert(cancellableOperation.MoveNext(),
            "incremental PutBetween did not reach its first frame boundary");
        IDisposable cancellableDisposable = cancellableOperation as IDisposable;
        Assert(cancellableDisposable != null,
            "incremental placement coroutine does not expose cancellation disposal");
        cancellableDisposable.Dispose();

        UnityEngine.GameObject cancelledRoot = null;
        for (int i = createdGameObjectStart;
            i < UnityEngine.GameObject.CreatedInstances.Count; i++)
        {
            UnityEngine.GameObject candidate =
                UnityEngine.GameObject.CreatedInstances[i];
            if (candidate != null &&
                candidate.name == "BVE Placed Structure World (Incremental)")
                cancelledRoot = candidate;
        }
        var cancelledMeshes = new List<UnityEngine.Mesh>();
        for (int i = createdMeshStart;
            i < UnityEngine.Mesh.CreatedInstances.Count; i++)
            cancelledMeshes.Add(UnityEngine.Mesh.CreatedInstances[i]);
        Assert(!cancellationCallbackCalled &&
            cancelledRoot != null && cancelledRoot.IsDestroyed &&
            cancelledMeshes.Count == 32 &&
            cancelledMeshes.TrueForAll(x => x != null && x.IsDestroyed) &&
            !mesh.IsDestroyed,
            "cancelling incremental placement left partial roots or PutBetween meshes alive, or destroyed a source mesh");

        UnityEngine.Object.Destroy(built.Root);
        BveStructureModelLoader.DestroyOwnedResources(built);
        UnityEngine.Object.Destroy(source.Root);
    }

    private static void TestNoLoadCurrentAtZeroForce()
    {
        var performance = new BveVehiclePerformanceLoader.Result();
        performance.Tables.Add("Power.Force", CreateRuntimeTestTable(0.0, 0.0));
        performance.Tables.Add("Power.Current", CreateRuntimeTestTable(80.0, 100.0));
        performance.Tables.Add("Power.NoLoadCurrent", CreateRuntimeTestTable(12.0, 15.0));

        BveVehiclePerformanceSample sample;
        string diagnostic;
        Assert(BveVehiclePerformanceEvaluator.TryEvaluate(
            performance, "Power", 25.0, 1, 0.75,
            out sample, out diagnostic),
            "NoLoadCurrent zero-force evaluation failed: " + diagnostic);
        Assert(sample.HasNoLoadCurrent &&
            Math.Abs(sample.NoLoadCurrentA - 15.0) < 1e-9 &&
            Math.Abs(sample.MotorCurrentA - 100.0) < 1e-9 &&
            Math.Abs(sample.AppliedCurrentA - 15.0) < 1e-9,
            "NoLoadCurrent was not selected as applied current at zero force");
    }

    private static void TestVehicleModelManifest()
    {
        BveVehicleModelManifest manifest = BveVehicleModelManifestParser.Parse(
            "Scenario/Models/consist.txt",
            "BveTs VehicleModels 1.0\n" +
            "# car order is front to rear\n" +
            "Car = \"front.x\"\n" +
            "Car = ../Shared/middle.x\n" +
            "Car = rear.x\n");
        Assert(manifest.IsValid && manifest.CarModelPaths.Count == 3 &&
            manifest.CarModelPaths[0] == "Scenario/Models/front.x" &&
            manifest.CarModelPaths[1] == "Scenario/Shared/middle.x" &&
            manifest.CarModelPaths[2] == "Scenario/Models/rear.x",
            "vehicle model manifest did not resolve paths relative to its own folder");

        BveVehicleModelManifest escaped = BveVehicleModelManifestParser.Parse(
            "Scenario/consist.txt",
            "BveTs VehicleModels 1.0\nCar = ../../outside/car.x\n");
        Assert(!escaped.IsValid && escaped.Diagnostics.Count > 0,
            "vehicle model manifest accepted a path outside Scenarios");

        BveVehicleModelManifest badHeader = BveVehicleModelManifestParser.Parse(
            "Scenario/consist.txt", "Not a vehicle manifest\nCar = car.x\n");
        Assert(!badHeader.IsValid,
            "vehicle model manifest accepted an unknown format header");
    }

    private static void TestVehicleRuntimeController()
    {
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 100.0 },
            new BveRailState { TrackPosition = 200.0 }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, states, 10.0, out geometry),
            "runtime controller reference rail was rejected");

        var vehicleObject = new UnityEngine.GameObject("Validation Vehicle");
        vehicleObject.AddComponent<BVE.Unity.BveVehicleAudioRuntime>();
        var controller = new BveVehicleRuntimeController();
        var config = new BveVehicleMotionConfig
        {
            MassKg = 30000.0,
            PowerNotchCount = 5,
            BrakeNotchCount = 8
        };
        Assert(controller.Initialize(vehicleObject, geometry, 100.0, config),
            "runtime controller initialization failed");
        var nextStationStop = new BveRouteTimetableStop
        {
            StationKey = "Central",
            StationName = "Central",
            TrackPosition = 150.0,
            RearStopMarginM = -5.0,
            ForwardStopMarginM = 10.0,
            HasStoppageTime = true,
            StoppageTimeSeconds = 30.0
        };
        controller.ConfigureStationStops(new[] { nextStationStop });
        Assert(controller.NextStationStop == nextStationStop &&
            Math.Abs(controller.DistanceToNextStationStopMeters - 50.0) < 1e-9 &&
            !controller.IsWithinStationStopTolerance &&
            !controller.CanDepartStation,
            "vehicle runtime did not expose its next Station.Put stop");
        Assert(controller.AudioRuntime != null,
            "runtime controller did not discover attached vehicle audio runtime");

        var performance = new BveVehiclePerformanceLoader.Result();
        performance.Tables.Add("Power.Force", CreateRuntimeTestTable(10000.0, 20000.0));
        performance.Tables.Add("Power.Current", CreateRuntimeTestTable(100.0, 200.0));
        performance.Tables.Add("Power.MaxForce", CreateRuntimeTestTable(30000.0, 30000.0));
        performance.Tables.Add("Power.MaxCurrent", CreateRuntimeTestTable(200.0, 400.0));
        performance.Tables.Add("Brake.Force", CreateRuntimeTestTable(60000.0, 60000.0));
        performance.Tables.Add("Brake.Current", CreateRuntimeTestTable(0.0, 0.0));
        var powerParameters = new BveVehicleStepParameterTable { CurveCount = 2 };
        powerParameters.Rows.Add("RequiredNotch_Up", new BveVehicleStepParameterRow
        {
            Name = "RequiredNotch_Up", Values = new[] { 5.0, 5.0 }
        });
        powerParameters.Rows.Add("RequiredNotch_Down", new BveVehicleStepParameterRow
        {
            Name = "RequiredNotch_Down", Values = new[] { -1.0, -1.0 }
        });
        powerParameters.Rows.Add("StepDelay_Up", new BveVehicleStepParameterRow
        {
            Name = "StepDelay_Up", Values = new[] { 0.5, 0.5 }
        });
        powerParameters.Rows.Add("StepDelay_Down", new BveVehicleStepParameterRow
        {
            Name = "StepDelay_Down", Values = new[] { 0.5, 0.5 }
        });
        performance.StepParameters.Add("Power.Params", powerParameters);
        string diagnostic;
        Assert(controller.ConfigurePerformance(performance, true, out diagnostic),
            "runtime controller rejected valid BVE performance tables: " + diagnostic);
        Assert(controller.SetPassengerLoad(50, 100) &&
            controller.PassengerCount == 50 &&
            controller.PassengerCapacity == 100 &&
            Math.Abs(controller.LoadCompensationRatio - 0.5) < 1e-9,
            "runtime controller did not derive the half-load ratio from passenger count");
        Assert(controller.SetPassengerLoad(120, 100) &&
            Math.Abs(controller.LoadCompensationRatio - 1.0) < 1e-9,
            "runtime controller did not cap an over-capacity load ratio");
        Assert(!controller.SetPassengerLoad(-1, 100) &&
            !controller.SetPassengerLoad(10, 0),
            "runtime controller accepted an invalid passenger load");
        Assert(controller.SetPassengerLoad(50, 100),
            "runtime controller could not restore a valid half-load ratio");
        controller.SetHornHeld(true);
        controller.SetController(5, 0, 1);
        Assert(controller.Step(1.0, out diagnostic),
            "runtime controller simulation step failed: " + diagnostic);
        Assert(controller.NextStationStop == nextStationStop &&
            controller.DistanceToNextStationStopMeters < 50.0 &&
            controller.DistanceToNextStationStopMeters > 0.0,
            "vehicle runtime station distance did not follow the simulated train position");
        Assert(controller.MotionState.SpeedMps > 0.0 &&
            controller.CurrentPose.TrackPosition > 100.0 &&
            Math.Abs(vehicleObject.transform.position.z -
                controller.CurrentPose.Position.Z) < 1e-5,
            "runtime controller did not synchronize motion and Unity transform");
        Assert(controller.PowerStepState != null &&
            controller.PowerStepState.CurveIndex == 1 &&
            controller.LastPowerSample != null,
            "runtime controller did not select the expected BVE power curve");
        Assert(Math.Abs(controller.LastPowerSample.TractiveOrBrakeForceN - 20000.0) < 1e-6,
            "runtime controller changed the source empty-load Force sample");
        Assert(Math.Abs(controller.LastPowerSample.MaximumForceN - 30000.0) < 1e-6,
            "runtime controller did not retain the full-load MaxForce sample");
        Assert(Math.Abs(controller.LastPowerSample.AppliedForceN - 25000.0) < 1e-6,
            "runtime controller did not interpolate empty/full-load Force samples");
        Assert(Math.Abs(controller.LastPowerSample.AppliedCurrentA - 300.0) < 1e-6,
            "runtime controller did not interpolate empty/full-load Current samples");
        Assert(controller.HasPowerCurrent &&
            Math.Abs(controller.PowerCurrentA - 300.0) < 1e-6,
            "runtime controller did not expose applied power current for cab telemetry");
        Assert(!controller.HasBrakeCurrent,
            "runtime controller reported brake current before a brake sample existed");

        controller.SetAtsMode(BveAtsMode.AtsSx);
        Assert(controller.SetAtsSignalAspect(BveAtsSignalAspect.Stop) &&
            controller.NotifyAtsStopSignalBeacon(),
            "ATS-Sx did not trip on a stop-signal beacon");
        double speedBeforeAtsBrake = controller.MotionState.SpeedMps;
        controller.SetController(5, 0, 1);
        Assert(controller.Step(0.1, out diagnostic) &&
            controller.MotionState.SpeedMps < speedBeforeAtsBrake &&
            controller.LastPowerSample == null &&
            controller.LastBrakeSample != null &&
            Math.Abs(controller.LastBrakeSample.AppliedForceN - 60000.0) < 1e-6,
            "ATS-Sx did not cut traction and apply the maximum BVE brake curve");

        double speedBeforeBveBrake = controller.MotionState.SpeedMps;
        controller.SetController(0, 8, 1);
        Assert(controller.Step(0.5, out diagnostic),
            "runtime controller braking step failed: " + diagnostic);
        Assert(controller.MotionState.SpeedMps >= 0.0 &&
            controller.MotionState.SpeedMps < speedBeforeBveBrake &&
            controller.LastBrakeSample != null &&
            Math.Abs(controller.LastBrakeSample.TractiveOrBrakeForceN - 60000.0) < 1e-6,
            "runtime controller did not apply the selected BVE Brake.Force value");
        for (int i = 0; i < 40 && controller.MotionState.SpeedMps > 0.05; i++)
            Assert(controller.Step(0.5, out diagnostic),
                "runtime controller braking-to-stop step failed: " + diagnostic);
        Assert(controller.SetAtsSignalAspect(BveAtsSignalAspect.Clear) &&
            controller.ResetAts(),
            "ATS-Sx did not permit a reset after the train stopped and signal cleared");

        var boundaryVehicle = new UnityEngine.GameObject("Route End Vehicle");
        var boundaryController = new BveVehicleRuntimeController();
        Assert(boundaryController.Initialize(
            boundaryVehicle, geometry, 199.9, config),
            "route-end controller initialization failed");
        Assert(boundaryController.ConfigurePerformance(performance,
                out diagnostic),
            "route-end performance rejected: " + diagnostic);
        boundaryController.SetController(5, 0, 1);
        Assert(boundaryController.Step(1.0, out diagnostic) &&
            Math.Abs(boundaryController.CurrentPose.TrackPosition - 200.0) < 1e-6 &&
            Math.Abs(boundaryController.MotionState.SpeedMps) < 1e-9,
            "vehicle did not stop cleanly at the end of sampled route geometry");
        Assert(boundaryController.Step(0.1, out diagnostic) &&
            Math.Abs(boundaryController.CurrentPose.TrackPosition - 200.0) < 1e-6,
            "vehicle could not remain stable after reaching the route boundary");

        boundaryController.SetController(0, 0, -1);
        Assert(boundaryController.Step(0.1, out diagnostic) &&
            Math.Abs(boundaryController.CurrentPose.TrackPosition - 200.0) < 1e-6,
            "direction selection at standstill moved the vehicle unexpectedly");
        boundaryController.SetController(5, 0, -1);
        Assert(boundaryController.Step(0.1, out diagnostic) &&
            boundaryController.CurrentPose.TrackPosition < 200.0 &&
            boundaryController.CurrentPose.TrackPosition >= 100.0 &&
            boundaryController.MotionState.TrackDistanceM > 0.0,
            "reversing at a route boundary did not re-anchor travel at the current position");
        boundaryController.SetController(0, 8, -1);
        Assert(boundaryController.Step(1.0, out diagnostic) &&
            boundaryController.MotionState.SpeedMps < 1e-9,
            "vehicle did not stop before changing direction again");
        double reversePosition = boundaryController.CurrentPose.TrackPosition;
        boundaryController.SetController(5, 0, 1);
        Assert(boundaryController.Step(0.1, out diagnostic) &&
            boundaryController.CurrentPose.TrackPosition > reversePosition &&
            boundaryController.CurrentPose.TrackPosition <= 200.0,
            "changing direction at standstill did not preserve the current absolute position");
    }


    private static void TestRouteSafetyEventParser()
    {
        string map =
            "BveTs Map 2.02:utf-8\n" +
            "0; Section.Begin(0, 1, 2); Section.SetSpeedLimit(25, null, 80); Beacon.Put(3, 0, 123);\n" +
            "100; Beacon.Put(4, 1, -7);\n" +
            "200; Beacon.Put(2, 0, invalid);\n";
        BveRouteDocument document = BveRouteTextParser.Parse("Routes/Safety.map", map);
        BveRouteTimeline timeline = BveRouteTimelineBuilder.Build(document);
        BveRouteSafetyEventCatalog catalog = BveRouteSafetyEventParser.Parse(timeline);

        Assert(catalog.Events.Count == 4,
            "route safety parser did not retain Section and valid Beacon events");
        Assert(catalog.Events[0].CommandName == "Section.Begin" &&
            catalog.Events[0].SignalAspectIndexes.Count == 3 &&
            catalog.Events[0].SignalAspectIndexes[2] == 2,
            "Section.Begin signal aspect indexes were not preserved");
        Assert(catalog.Events[1].CommandName == "Section.SetSpeedLimit" &&
            catalog.Events[1].SignalSpeedLimitsKph.Count == 3 &&
            catalog.Events[1].SignalSpeedLimitsKph[0].Value == 25.0 &&
            !catalog.Events[1].SignalSpeedLimitsKph[1].HasValue &&
            catalog.Events[1].SignalSpeedLimitsKph[2].Value == 80.0,
            "Section.SetSpeedLimit numeric/null entries were not preserved");
        Assert(catalog.Events[2].CommandName == "Beacon.Put" &&
            catalog.Events[2].Type == 3 && catalog.Events[2].Section == 0 &&
            catalog.Events[2].SendData == 123 &&
            catalog.Events[2].TrackPosition == 0.0,
            "Beacon.Put first event values or zero-distance position were not preserved");
        Assert(catalog.Events[3].Type == 4 &&
            catalog.Events[3].Section == 1 &&
            catalog.Events[3].SendData == -7 &&
            catalog.Events[3].TrackPosition == 100.0,
            "Beacon.Put second event values or distance were not preserved");
        Assert(catalog.Diagnostics.Count == 1 &&
            catalog.Diagnostics[0].Contains("Beacon.Put"),
            "invalid Beacon.Put did not produce a route-line diagnostic");

        var ats = new BveAtsRuntime();
        var received = new List<int>();
        ats.RouteBeaconReceived += delegate(int type, int section, int data)
        {
            received.Add(type * 100000 + section * 1000 + data);
        };
        var dispatcher = new BveRouteSafetyEventDispatcher(catalog);
        Assert(dispatcher.AdvanceTo(0.0, ats) == 1 &&
            ats.RouteBeaconCount == 1 && ats.LastRouteBeaconType == 3 &&
            ats.LastRouteBeaconSection == 0 && ats.LastRouteBeaconSendData == 123,
            "route dispatcher did not deliver a beacon at the initial position");
        Assert(dispatcher.AdvanceTo(100.0, ats) == 1 &&
            ats.RouteBeaconCount == 2 && ats.LastRouteBeaconType == 4 &&
            ats.LastRouteBeaconSection == 1 && ats.LastRouteBeaconSendData == -7,
            "route dispatcher did not deliver a beacon when crossing its position");
        Assert(dispatcher.AdvanceTo(100.0, ats) == 0 &&
            dispatcher.AdvanceTo(150.0, ats) == 0 &&
            ats.RouteBeaconCount == 2 && received.Count == 2,
            "route dispatcher delivered the same beacon more than once");
        Assert(dispatcher.AdvanceTo(90.0, ats) == 1 &&
            ats.RouteBeaconCount == 3 && ats.LastRouteBeaconType == 4,
            "route dispatcher did not redeliver a beacon when reversing across it");
        dispatcher.Reset();
        Assert(dispatcher.AdvanceTo(100.0, ats) == 1 &&
            ats.RouteBeaconCount == 4,
            "route dispatcher did not dispatch the beacon at its initial position");
        Assert(dispatcher.AdvanceTo(0.0, ats) == 1 &&
            ats.RouteBeaconCount == 5 &&
            ats.LastRouteBeaconType == 3 &&
            ats.LastRouteBeaconSendData == 123,
            "route dispatcher did not deliver a beacon while travelling in reverse");
        Assert(dispatcher.AdvanceTo(0.0, ats) == 0 &&
            ats.RouteBeaconCount == 5,
            "route dispatcher duplicated a reverse-direction beacon");
    }

    private static void TestRouteSignalRuntime()
    {
        string routeText =
            "BveTs Map 2.02:utf-8\n" +
            "0; Section.Begin(2, 1, 0); Section.SetSpeedLimit(null, 80, 0)\n" +
            "100; Section.Begin(2, 1, 0); Section.SetSpeedLimit(null, 80, 0)\n" +
            "200; Section.Begin(2, 1, 0); Section.SetSpeedLimit(null, 80, 0)\n";
        BveRouteDocument route = BveRouteTextParser.Parse(
            "Routes/Blocks.map", routeText);
        BveRouteSafetyEventCatalog events = BveRouteSafetyEventParser.Parse(
            BveRouteTimelineBuilder.Build(route));
        BveSignalAspectListDocument aspectList = BveSignalAspectListParser.Parse(
            "Signals/Aspects.txt",
            "BveTs Signal Aspects List 2.00:UTF-8\n" +
            "Clear,green\nCaution,yellow\nStop,red\n");
        var aspects = new BveSignalAspectLoadResult();
        aspects.Lists.Add(aspectList);

        var runtime = new BveRouteSignalRuntime(events, aspects);
        Assert(runtime.SectionCount == 3 && runtime.Diagnostics.Count == 0,
            "route signal runtime did not build three valid block sections");
        IList<BveRouteSignalState> stableStateView = runtime.States;
        Assert(object.ReferenceEquals(stableStateView, runtime.States),
            "route signal runtime allocated a new read-only state wrapper on each access");

        Assert(runtime.Update(50.0) == 3,
            "route signal runtime did not calculate every signal state");
        int absoluteBlockIndex;
        Assert(runtime.TryResolveSectionIndex(50.0, 0, out absoluteBlockIndex) &&
            absoluteBlockIndex == 0,
            "Signal.Put section 0 did not resolve to the containing block");
        Assert(runtime.TryResolveSectionIndex(50.0, 1, out absoluteBlockIndex) &&
            absoluteBlockIndex == 1,
            "Signal.Put section 1 did not resolve to the next block");
        Assert(runtime.TryResolveSectionIndex(150.0, 0, out absoluteBlockIndex) &&
            absoluteBlockIndex == 1,
            "Signal.Put section 0 at a later distance did not resolve to its containing block");
        Assert(!runtime.TryResolveSectionIndex(50.0, -1, out absoluteBlockIndex),
            "Signal.Put section -1 incorrectly resolved before the first block");
        BveRouteSignalState state;
        bool hasOccupiedState = runtime.TryGetSectionState(0, out state);
        string occupiedStateDescription = !hasOccupiedState ? "missing" :
            "occupied=" + state.OccupiedBlocksAhead +
            ", aspectIndex=" + state.AspectIndex +
            ", aspectKey=" + state.AspectKey +
            ", speed=" + (state.SpeedLimitKph.HasValue
                ? state.SpeedLimitKph.Value.ToString() : "null");
        Assert(hasOccupiedState &&
            state.OccupiedBlocksAhead == 0 &&
            state.AspectIndex == 2 && state.AspectKey == "Stop" &&
            state.SpeedLimitKph.HasValue && state.SpeedLimitKph.Value == 0.0,
            "signal for the occupied block did not select signal0: " +
            occupiedStateDescription);
        Assert(runtime.TryGetSectionState(1, out state) &&
            state.OccupiedBlocksAhead == 0 &&
            state.AspectIndex == 0 && state.AspectKey == "Clear" &&
            !state.SpeedLimitKph.HasValue,
            "signal ahead of the train did not select the farthest clear aspect");
        BveRouteSignalState cachedFirstState;
        int firstStateRevision = runtime.StateRevision;
        Assert(runtime.TryGetSectionState(0, out cachedFirstState) &&
            runtime.Update(60.0) == 3 &&
            runtime.TryGetSectionState(0, out state) &&
            object.ReferenceEquals(cachedFirstState, state) &&
            runtime.StateRevision == firstStateRevision,
            "signal states were rebuilt while the consist remained in the same blocks");

        Assert(runtime.Update(150.0) == 3 &&
            runtime.StateRevision > firstStateRevision &&
            runtime.TryGetSectionState(0, out state) &&
            state.OccupiedBlocksAhead == 1 &&
            state.AspectIndex == 1 && state.AspectKey == "Caution" &&
            state.SpeedLimitKph.HasValue && state.SpeedLimitKph.Value == 80.0,
            "signal one block behind the train did not select signal1");
        Assert(runtime.TryGetSectionState(1, out state) &&
            state.OccupiedBlocksAhead == 0 &&
            state.AspectIndex == 2 && state.AspectKey == "Stop",
            "signal for the occupied block did not remain at signal0");

        Assert(runtime.Update(100.0) == 3 &&
            runtime.TryGetSectionState(1, out state) &&
            state.OccupiedBlocksAhead == 0 &&
            state.AspectKey == "Stop",
            "block aspect did not switch at an exact section boundary");
        Assert(runtime.Update(-10.0) == 3 &&
            runtime.TryGetSectionState(0, out state) &&
            state.OccupiedBlocksAhead == 0 &&
            state.AspectIndex == 0 && state.AspectKey == "Clear",
            "train before the first block did not leave all sections unoccupied");
        int beforeInvalidPositionRevision = runtime.StateRevision;
        Assert(runtime.Update(double.NaN) == 0 && runtime.States.Count == 0 &&
            runtime.StateRevision > beforeInvalidPositionRevision,
            "invalid train position left stale signal states visible or failed to publish the clear-state revision");

        // Long routes can contain thousands of Section.Begin commands. This
        // regression case exercises the suffix-based lookup used to avoid a
        // quadratic scan for every simulation frame.
        var longRouteEvents = new BveRouteSafetyEventCatalog();
        const int longRouteSectionCount = 4096;
        for (int i = 0; i < longRouteSectionCount; i++)
        {
            longRouteEvents.Events.Add(new BveRouteSafetyEvent
            {
                CommandName = "Section.Begin",
                TrackPosition = i * 10.0,
                SignalAspectIndexes = new List<int> { 2, 1, 0 }
            });
        }
        var longRouteRuntime = new BveRouteSignalRuntime(
            longRouteEvents, aspects);
        Assert(longRouteRuntime.Update(20485.0) == longRouteSectionCount &&
            longRouteRuntime.TryGetSectionState(0, out state) &&
            state.OccupiedBlocksAhead == 2048 &&
            state.AspectKey == "Clear" &&
            longRouteRuntime.TryGetSectionState(2048, out state) &&
            state.OccupiedBlocksAhead == 0 &&
            state.AspectKey == "Stop",
            "long-route signal calculation returned incorrect occupied-block aspects");
        Assert(longRouteRuntime.Update(100.0, 20485.0) == longRouteSectionCount &&
            longRouteRuntime.TryGetSectionState(0, out state) &&
            state.AspectKey == "Clear" &&
            longRouteRuntime.TryGetSectionState(10, out state) &&
            state.AspectKey == "Stop" &&
            longRouteRuntime.TryGetSectionState(2048, out state) &&
            state.AspectKey == "Stop" &&
            longRouteRuntime.TryGetSectionState(2049, out state) &&
            state.AspectKey == "Clear",
            "long-route consist interval did not resolve its first and last occupied blocks");

        Assert(runtime.TryResolveSectionIndex(150.0, -1, out absoluteBlockIndex) &&
            absoluteBlockIndex == 0,
            "Signal.Put relative section -1 was not resolved to the preceding block");
        Assert(runtime.TryResolveSectionIndex(150.0, 0, out absoluteBlockIndex) &&
            absoluteBlockIndex == 1,
            "Signal.Put relative section 0 was not resolved to the current block");
        Assert(runtime.TryResolveSectionIndex(150.0, 1, out absoluteBlockIndex) &&
            absoluteBlockIndex == 2,
            "Signal.Put relative section +1 was not resolved to the following block");
        Assert(!runtime.TryResolveSectionIndex(150.0, 2, out absoluteBlockIndex) &&
            !runtime.TryResolveSectionIndex(-10.0, 0, out absoluteBlockIndex),
            "Signal.Put relative section outside the route was accepted");

        Assert(runtime.Update(90.0, 110.0) == 3 &&
            runtime.TryGetSectionState(0, out state) &&
            state.AspectKey == "Stop" &&
            runtime.TryGetSectionState(1, out state) &&
            state.AspectKey == "Stop" &&
            runtime.TryGetSectionState(2, out state) &&
            state.AspectKey == "Clear",
            "a consist spanning a block boundary did not occupy both blocks");
        Assert(runtime.Update(110.0, 90.0) == 3 &&
            runtime.TryGetSectionState(0, out state) &&
            state.AspectKey == "Stop" &&
            runtime.TryGetSectionState(1, out state) &&
            state.AspectKey == "Stop" &&
            runtime.TryGetSectionState(2, out state) &&
            state.AspectKey == "Clear",
            "reverse-direction consist bounds changed block occupancy");
        Assert(runtime.Update(110.0, 190.0) == 3 &&
            runtime.TryGetSectionState(0, out state) &&
            state.AspectKey == "Caution" &&
            runtime.TryGetSectionState(1, out state) &&
            state.AspectKey == "Stop",
            "signal aspects did not update after the consist rear cleared the previous block");
        Assert(runtime.Update(0.0, 100.0) == 3 &&
            runtime.TryGetSectionState(0, out state) &&
            state.AspectKey == "Stop" &&
            runtime.TryGetSectionState(1, out state) &&
            state.AspectKey == "Clear",
            "a consist ending exactly at a block boundary occupied the next block");

        var signalPlacements = new BveSignalPlacementCatalog();
        signalPlacements.Placements.Add(new BveSignalPlacement
        {
            SignalAspectKey = "Stop",
            SectionIndex = -1,
            TrackPosition = 150.0,
            TrackKey = "0"
        });
        signalPlacements.Placements.Add(new BveSignalPlacement
        {
            SignalAspectKey = "Clear",
            SectionIndex = 2,
            TrackPosition = 150.0,
            TrackKey = "0"
        });
        var signalBindingDiagnostics = new List<string>();
        List<BveSignalStructureBinding> signalBindings =
            BveSignalStructureResolver.Resolve(
                signalPlacements, aspects, null, runtime,
                signalBindingDiagnostics);
        Assert(signalBindings.Count == 2 &&
            signalBindings[0].HasResolvedSection &&
            signalBindings[0].ResolvedSectionIndex == 0 &&
            !signalBindings[1].HasResolvedSection,
            "Signal.Put bindings did not resolve relative block indices to absolute sections");

        var malformedTopologyEvents = new BveRouteSafetyEventCatalog();
        malformedTopologyEvents.Events.Add(new BveRouteSafetyEvent
        {
            CommandName = "Section.Begin",
            TrackPosition = 100.0,
            SignalAspectIndexes = new List<int> { 2, 1, 0 }
        });
        malformedTopologyEvents.Events.Add(new BveRouteSafetyEvent
        {
            CommandName = "Section.Begin",
            TrackPosition = 50.0,
            SignalAspectIndexes = new List<int> { 2, 1, 0 }
        });
        var malformedTopology = new BveRouteSignalRuntime(
            malformedTopologyEvents, aspects);
        Assert(malformedTopology.SectionCount == 2 &&
            malformedTopology.Diagnostics.Count > 0 &&
            malformedTopology.Update(75.0) == 0 &&
            !malformedTopology.TryResolveSectionIndex(
                75.0, 0, out absoluteBlockIndex),
            "unordered block boundaries were used for signal rendering or placement");

        // Invalid aspect references can leave gaps in the emitted state list.
        // Lookup must still find later sections without assuming dense indices.
        var sparseStateEvents = new BveRouteSafetyEventCatalog();
        sparseStateEvents.Events.Add(new BveRouteSafetyEvent
        {
            CommandName = "Section.Begin",
            TrackPosition = 0.0,
            SignalAspectIndexes = new List<int> { 2, 1, 0 }
        });
        sparseStateEvents.Events.Add(new BveRouteSafetyEvent
        {
            CommandName = "Section.Begin",
            TrackPosition = 10.0,
            SignalAspectIndexes = new List<int> { 99, 1, 0 }
        });
        sparseStateEvents.Events.Add(new BveRouteSafetyEvent
        {
            CommandName = "Section.Begin",
            TrackPosition = 20.0,
            SignalAspectIndexes = new List<int> { 2, 1, 0 }
        });
        var sparseStateRuntime = new BveRouteSignalRuntime(
            sparseStateEvents, aspects);
        // Signal indexes are columns, not aspect rows: 99/255/101-107
        // are valid indexes even with a 3-row aspects list.
        Assert(sparseStateRuntime.Update(15.0) == 3 &&
            sparseStateRuntime.TryGetSectionState(0, out state) &&
            sparseStateRuntime.TryGetSectionState(1, out state) &&
            state.AspectIndex == 99 &&
            sparseStateRuntime.TryGetSectionState(2, out state),
            "signal index columns were discarded as invalid aspect rows");

        var missingList = new BveRouteSignalRuntime(events,
            new BveSignalAspectLoadResult());
        Assert(missingList.SectionCount > 0 &&
            missingList.Update(50.0) > 0,
            "sections without Signal.Load (monorail ATC) were discarded");
    }

    private static void TestSignalSceneController()
    {
        var root = new UnityEngine.GameObject("Signal Scene Test");
        BveSignalSceneController controller =
            root.AddComponent<BveSignalSceneController>();
        UnityEngine.GameObject stop = controller.GetOrCreateAspectRoot(
            "signal-0", 0, 0);
        UnityEngine.GameObject caution = controller.GetOrCreateAspectRoot(
            "signal-0", 0, 1);
        UnityEngine.GameObject clear = controller.GetOrCreateAspectRoot(
            "signal-0", 0, 2);
        Assert(stop != null && caution != null && clear != null &&
            !stop.activeSelf && !caution.activeSelf && !clear.activeSelf,
            "signal aspect groups were not initially hidden");

        controller.ApplyStates(new List<BveRouteSignalState>
        {
            new BveRouteSignalState
            {
                SectionIndex = 0,
                AspectIndex = 1,
                AspectKey = "Caution"
            }
        });
        Assert(!stop.activeSelf && caution.activeSelf && !clear.activeSelf,
            "signal scene did not display only the selected aspect");

        controller.ApplyStates(new List<BveRouteSignalState>
        {
            new BveRouteSignalState
            {
                SectionIndex = 0,
                AspectIndex = 0,
                AspectKey = "Stop"
            }
        });
        Assert(stop.activeSelf && !caution.activeSelf && !clear.activeSelf,
            "signal scene did not switch from caution to stop");

        controller.ApplyStates(new List<BveRouteSignalState>
        {
            new BveRouteSignalState
            {
                SectionIndex = 0,
                AspectIndex = 3,
                AspectKey = "Restricted"
            }
        });
        UnityEngine.GameObject lateRegisteredAspect = controller.GetOrCreateAspectRoot(
            "signal-0", 0, 3);
        Assert(lateRegisteredAspect != null && lateRegisteredAspect.activeSelf,
            "a newly registered model did not inherit the current active aspect");

        controller.ApplyStates(null);
        Assert(!stop.activeSelf && !caution.activeSelf && !clear.activeSelf,
            "signal scene did not hide aspects when no runtime state exists");
    }

    private static void TestSignalPlacementSceneBuilder()
    {
        var modelResult = new BveStructureModelLoadResult { IsValid = true };
        var frameRoot = new UnityEngine.GameObject("signal-frame-model");
        var frame = new UnityEngine.GameObject("signal-frame");
        frame.transform.SetParent(frameRoot.transform, false);

        // A valid Frame-based .x structure has no MeshFilter on its model root.
        // Its geometry is attached to descendants, including possible skinned
        // meshes, and those renderers must survive Signal.Put instantiation.
        var firstMesh = new UnityEngine.GameObject("signal-head-mesh");
        firstMesh.transform.SetParent(frame.transform, false);
        var firstFilter = firstMesh.AddComponent<UnityEngine.MeshFilter>();
        firstFilter.sharedMesh = new UnityEngine.Mesh();
        var firstRenderer = firstMesh.AddComponent<UnityEngine.MeshRenderer>();
        firstRenderer.enabled = false;
        firstRenderer.sharedMaterials = new[]
        {
            new UnityEngine.Material(UnityEngine.Shader.Find("Standard"))
        };

        var secondFrame = new UnityEngine.GameObject("signal-lamp-frame");
        secondFrame.transform.SetParent(frameRoot.transform, false);
        var skinnedMesh = new UnityEngine.GameObject("signal-skinned-lamp");
        skinnedMesh.transform.SetParent(secondFrame.transform, false);
        var skinnedRenderer =
            skinnedMesh.AddComponent<UnityEngine.SkinnedMeshRenderer>();
        skinnedRenderer.sharedMesh = new UnityEngine.Mesh();
        skinnedRenderer.enabled = false;

        modelResult.Models[7] = new List<UnityEngine.GameObject> { frameRoot };
        var placement = new BveSignalPlacement
        {
            SignalAspectKey = "Clear",
            SectionIndex = 0,
            // Empty trackKey (own track) must resolve to rail geometry 0,
            // as in Hankyu Signal.Put(99, '', ...).
            TrackKey = string.Empty,
            TrackPosition = 50.0,
            X = 1.0,
            Y = 2.0,
            SourcePath = "Signals/route.map",
            LineNumber = 12
        };
        var binding = new BveSignalStructureBinding
        {
            Placement = placement,
            Aspect = new BveSignalAspectEntry { Key = "Clear", Index = 0 },
            HasRenderableStructure = true,
            HasResolvedSection = true,
            ResolvedSectionIndex = 0
        };
        binding.StructureModelIndices.Add(7);

        var routeStates = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 100.0 }
        };
        BveTrackRailGeometry rail;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, routeStates, 10.0, out rail),
            "signal hierarchy fixture rail was rejected");

        // Prepare the AnimationSet before Signal.Put clones its Structure.Load
        // template so the builder must rebind the runtime to the cloned Frames.
        var animatedSignalModel = new BveXModel
        {
            AnimationTicksPerSecond = 60,
            IsValid = true
        };
        float[] identityFrameMatrix =
        {
            1f, 0f, 0f, 0f,
            0f, 1f, 0f, 0f,
            0f, 0f, 1f, 0f,
            0f, 0f, 0f, 1f
        };
        animatedSignalModel.Frames.Add(new BveXFrame
        {
            Name = "signal-frame",
            LocalTransform = (float[])identityFrameMatrix.Clone(),
            WorldTransform = (float[])identityFrameMatrix.Clone()
        });
        var animatedSignalTrack = new BveXAnimationTrack
        {
            FrameName = "signal-frame",
            BoundFramePath = "signal-frame",
            KeyType = 2
        };
        animatedSignalTrack.Keys.Add(new BveXAnimationKey
        {
            Time = 0,
            Values = new[] { 0f, 0f, 0f }
        });
        animatedSignalTrack.Keys.Add(new BveXAnimationKey
        {
            Time = 60,
            Values = new[] { 2f, 0f, 0f }
        });
        var animatedSignalSet = new BveXAnimationSet
        {
            Name = "SignalLampMotion"
        };
        animatedSignalSet.Tracks.Add(animatedSignalTrack);
        animatedSignalModel.AnimationSets.Add(animatedSignalSet);

        BveXAnimationRuntime sourceSignalAnimation =
            frameRoot.AddComponent<BveXAnimationRuntime>();
        string animationDiagnostic;
        Assert(sourceSignalAnimation.Initialize(
                animatedSignalModel,
                new Dictionary<string, UnityEngine.Transform>
                {
                    { "signal-frame", frame.transform }
                },
                out animationDiagnostic) &&
            sourceSignalAnimation.Evaluate(0, 30.0, out animationDiagnostic) &&
            Math.Abs(frame.transform.localPosition.x - 1f) < 1e-5f,
            "signal AnimationSet fixture did not evaluate before placement: " +
            animationDiagnostic);

        var diagnostics = new List<string>();
        UnityEngine.GameObject built = BveSignalPlacementSceneBuilder.Build(
            modelResult,
            new List<BveSignalStructureBinding> { binding },
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase),
            new List<BveTrackRailGeometry> { rail },
            null,
            diagnostics);
        Assert(built != null &&
            built.GetComponent<BveSignalSceneController>() != null,
            "Signal.Put did not create a scene for a Frame-root model with descendant renderers: " +
            string.Join(" | ", diagnostics.ToArray()));

        // Instantiate now creates an independent cloned Frame hierarchy.
        // Inspect the actual placed children, while confirming that the source
        // templates retain their authored disabled renderer states.
        UnityEngine.MeshRenderer[] placedMeshRenderers =
            built.GetComponentsInChildren<UnityEngine.MeshRenderer>(true);
        UnityEngine.SkinnedMeshRenderer[] placedSkinnedRenderers =
            built.GetComponentsInChildren<UnityEngine.SkinnedMeshRenderer>(true);
        UnityEngine.MeshFilter[] placedFilters =
            built.GetComponentsInChildren<UnityEngine.MeshFilter>(true);
        Assert(placedMeshRenderers.Length == 1 &&
            placedSkinnedRenderers.Length == 1 &&
            placedMeshRenderers[0].enabled && placedSkinnedRenderers[0].enabled &&
            placedMeshRenderers[0].receiveShadows &&
            placedSkinnedRenderers[0].receiveShadows &&
            placedMeshRenderers[0].shadowCastingMode ==
                UnityEngine.Rendering.ShadowCastingMode.On &&
            placedSkinnedRenderers[0].shadowCastingMode ==
                UnityEngine.Rendering.ShadowCastingMode.On,
            "Signal.Put did not enable/configure cloned descendant MeshRenderer and SkinnedMeshRenderer nodes");
        Assert(placedFilters.Length == 1 &&
            placedFilters[0].sharedMesh != null &&
            placedSkinnedRenderers[0].sharedMesh != null &&
            !firstRenderer.enabled && !skinnedRenderer.enabled,
            "signal hierarchy instance lost its meshes or modified source template renderer states");

        BveXAnimationRuntime[] placedSignalAnimations =
            built.GetComponentsInChildren<BveXAnimationRuntime>(true);
        UnityEngine.Transform placedSignalFrame = null;
        UnityEngine.Transform[] placedSignalTransforms =
            built.GetComponentsInChildren<UnityEngine.Transform>(true);
        for (int i = 0; i < placedSignalTransforms.Length; i++)
        {
            if (placedSignalTransforms[i] != null &&
                placedSignalTransforms[i].name == "signal-frame")
            {
                placedSignalFrame = placedSignalTransforms[i];
                break;
            }
        }
        UnityEngine.Transform reboundSignalFrame;
        Assert(placedSignalAnimations.Length == 1 &&
            placedSignalAnimations[0].IsInitialized &&
            placedSignalAnimations[0].TryGetFrameTransform(
                "signal-frame", out reboundSignalFrame) &&
            placedSignalFrame != null &&
            object.ReferenceEquals(placedSignalFrame, reboundSignalFrame) &&
            !object.ReferenceEquals(placedSignalFrame, frame.transform) &&
            Math.Abs(placedSignalFrame.localPosition.x - 1f) < 1e-5f &&
            !diagnostics.Exists(delegate(string message)
            {
                return message != null &&
                    message.Contains("AnimationSetを複製先へ再結合できません");
            }),
            "Signal.Put did not rebind the animated Frame to its independent placed hierarchy");

        Assert(sourceSignalAnimation.Evaluate(
                0, 0.0, out animationDiagnostic) &&
            Math.Abs(frame.transform.localPosition.x) < 1e-5f &&
            Math.Abs(placedSignalFrame.localPosition.x - 1f) < 1e-5f,
            "changing the source signal AnimationSet also changed the placed signal pose");
        Assert(placedSignalAnimations[0].Evaluate(
                0, 60.0, out animationDiagnostic) &&
            Math.Abs(placedSignalFrame.localPosition.x - 2f) < 1e-5f &&
            Math.Abs(frame.transform.localPosition.x) < 1e-5f,
            "the placed signal AnimationSet did not animate independently of its source template");
        Assert(sourceSignalAnimation.Evaluate(
                0, 60.0, out animationDiagnostic) &&
            placedSignalAnimations[0].Evaluate(
                0, 30.0, out animationDiagnostic) &&
            Math.Abs(frame.transform.localPosition.x - 2f) < 1e-5f &&
            Math.Abs(placedSignalFrame.localPosition.x - 1f) < 1e-5f,
            "two signal instances could not retain independently sampled AnimationSet poses");

        UnityEngine.Object.Destroy(built);
    }

    private static void TestSignalAspectListParser()
    {
        string routeText =
            "BveTs Map 2.02:utf-8\n" +
            "0; .Signal.Load(\"Signals/List.txt\")\n";
        BveRouteDocument route = BveRouteTextParser.Parse(
            "Routes/main.map", routeText);
        Assert(route.Commands.Count == 1 &&
            route.Commands[0].CommandName == "Signal.Load" &&
            route.Commands[0].Arguments.Count == 1 &&
            route.Commands[0].Arguments[0] == "Signals/List.txt",
            "Signal.Load path was not preserved by route tokenizer");

        var tree = new SelectiveInMemoryScenarioTree();
        tree.Add("Routes/Signals/List.txt",
            "BveTs Signal Aspects List 2.00:UTF-8\n" +
            "Stop,red,red2\n" +
            ",glare-red\n" +
            "Caution,\"yellow,large\",\n" +
            "Clear,green # inline comment\n");
        BveSignalAspectLoadResult loaded =
            BveSignalAspectListLoader.Load(route, tree);
        Assert(loaded.References.Count == 1 &&
            loaded.Lists.Count == 1 &&
            loaded.AspectCount == 3,
            "Signal.Load did not resolve and load its signal aspect list");
        BveSignalAspectListDocument parsed = loaded.Lists[0];
        Assert(parsed.Aspects[0].Key == "Stop" &&
            parsed.Aspects[0].Index == 0 &&
            parsed.Aspects[0].StructureKeys.Count == 2 &&
            parsed.Aspects[0].StructureKeys[0] == "red" &&
            parsed.Aspects[0].StructureKeys[1] == "red2" &&
            parsed.Aspects[0].GlareStructureKeys.Count == 1 &&
            parsed.Aspects[0].GlareStructureKeys[0] == "glare-red",
            "signal aspect order or glare structure row was not parsed");
        Assert(parsed.Aspects[1].Key == "Caution" &&
            parsed.Aspects[1].Index == 1 &&
            parsed.Aspects[1].StructureKeys.Count == 2 &&
            parsed.Aspects[1].StructureKeys[0] == "yellow,large" &&
            parsed.Aspects[1].StructureKeys[1] == string.Empty,
            "quoted commas or empty signal structure placeholders were not preserved");
        Assert(parsed.Aspects[2].Key == "Clear" &&
            parsed.Aspects[2].Index == 2 &&
            parsed.Aspects[2].StructureKeys.Count == 1 &&
            parsed.Aspects[2].StructureKeys[0] == "green",
            "inline comments corrupted signal aspect data");
        Assert(tree.RecursiveEnumerationCount == 0 &&
            tree.ReadPaths.Count == 1 &&
            tree.ReadPaths[0] == "Routes/Signals/List.txt",
            "selective Scenario tree performed an unnecessary recursive scan");

        BveSignalAspectListDocument invalid = BveSignalAspectListParser.Parse(
            "Signals/invalid.txt",
            "BveTs Signal Aspects List 2.00:UTF-8\n" +
            ",orphan-glare\n" +
            "Stop,red\n" +
            "Stop,duplicate\n");
        Assert(invalid.Aspects.Count == 1 &&
            invalid.Diagnostics.Count >= 2,
            "orphan glare row or duplicate signal aspect name was accepted");

        BveSignalAspectLoadResult missing =
            BveSignalAspectListLoader.Load(route,
                new SelectiveInMemoryScenarioTree());
        Assert(missing.References.Count == 1 &&
            missing.Lists.Count == 0 &&
            missing.Diagnostics.Count == 1,
            "missing Signal.Load file was not reported clearly");

        BveRouteDocument validSignalRoute = BveRouteTextParser.Parse(
            "Routes/main.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Signal.Load(\"Signals/List.txt\"); Section.Begin(0, 2); " +
            "Section.SetSpeedLimit(15, null, 50)\n");
        BveRouteSafetyEventCatalog validEvents =
            BveRouteSafetyEventParser.Parse(
                BveRouteTimelineBuilder.Build(validSignalRoute));
        Assert(BveRouteSignalAspectValidator.Validate(validEvents, loaded).Count == 0,
            "valid Section.Begin indexes and speed limits were rejected");

        BveRouteDocument invalidSignalRoute = BveRouteTextParser.Parse(
            "Routes/main.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Section.Begin(0, 3); Section.SetSpeedLimit(15, 30)\n");
        BveRouteSafetyEventCatalog invalidEvents =
            BveRouteSafetyEventParser.Parse(
                BveRouteTimelineBuilder.Build(invalidSignalRoute));
        List<string> signalDiagnostics =
            BveRouteSignalAspectValidator.Validate(invalidEvents, loaded);
        Assert(signalDiagnostics.Count == 2 &&
            signalDiagnostics[0].Contains("範囲外") &&
            signalDiagnostics[1].Contains("一致しません"),
            "invalid Section.Begin index or mismatched Section.SetSpeedLimit count was not diagnosed");

        BveRouteSafetyEventCatalog sectionOnlyEvents =
            BveRouteSafetyEventParser.Parse(
                BveRouteTimelineBuilder.Build(invalidSignalRoute));
        List<string> noListDiagnostics =
            BveRouteSignalAspectValidator.Validate(sectionOnlyEvents, missing);
        Assert(noListDiagnostics.Count == 1 &&
            noListDiagnostics[0].Contains("Signal.Load"),
            "missing Signal.Load was not reported when Section.Begin exists");
    }

    private static void TestSignalPlacementParser()
    {
        var tree = new SelectiveInMemoryScenarioTree();
        tree.Add("Routes/Signals/List.txt",
            "BveTs Signal Aspects List 2.00:UTF-8\n" +
            "Stop,red\n" +
            "Caution,yellow\n");

        BveRouteDocument route = BveRouteTextParser.Parse(
            "Routes/main.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; .Signal.Load(\"Signals/List.txt\"); " +
            "Signal['Stop'].Put(0, 'Right', 1, 2);\n" +
            "100; Signal[\"Caution\"].Put(1, \"Right\", 3, 4, 5, 6, 7, 8, 3, 20)\n");
        BveSignalPlacementCatalog placements =
            BveSignalPlacementParser.ParseDocument(route);
        Assert(placements.Placements.Count == 2 &&
            placements.Diagnostics.Count == 0,
            "named Signal.Put commands were not parsed");
        Assert(placements.Placements[0].SignalAspectKey == "Stop" &&
            placements.Placements[0].SectionIndex == 0 &&
            placements.Placements[0].TrackKey == "Right" &&
            placements.Placements[0].X == 1 &&
            placements.Placements[0].Y == 2 &&
            !placements.Placements[0].HasBveOrientation,
            "four-argument Signal.Put placement values were not preserved");
        Assert(placements.Placements[1].SignalAspectKey == "Caution" &&
            placements.Placements[1].SectionIndex == 1 &&
            placements.Placements[1].TrackKey == "Right" &&
            placements.Placements[1].X == 3 &&
            placements.Placements[1].Y == 4 &&
            placements.Placements[1].Z == 5 &&
            placements.Placements[1].RotationX == 6 &&
            placements.Placements[1].RotationY == 7 &&
            placements.Placements[1].RotationZ == 8 &&
            placements.Placements[1].Tilt == 3 &&
            placements.Placements[1].Span == 20 &&
            placements.Placements[1].HasBveOrientation,
            "ten-argument Signal.Put placement values were not preserved");

        // Empty trackKey is the player's own track; the Hankyu pack writes
        // Signal.Put(99, '', ...) for 67 of 70 signals on the 1130 route.
        BveRouteDocument ownTrackRoute = BveRouteTextParser.Parse(
            "Routes/own-track-signal.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; Signal['Type5'].Put(99, '', -2, 4.7, 5, 0, 0, 0, 1, 24.99);\n");
        BveSignalPlacementCatalog ownTrackPlacements =
            BveSignalPlacementParser.ParseDocument(ownTrackRoute);
        Assert(ownTrackPlacements.Placements.Count == 1 &&
            ownTrackPlacements.Diagnostics.Count == 0 &&
            ownTrackPlacements.Placements[0].TrackKey == string.Empty &&
            ownTrackPlacements.Placements[0].SectionIndex == 99,
            "Signal.Put with empty own-track trackKey was rejected: " +
            string.Join(" | ", ownTrackPlacements.Diagnostics.ToArray()));

        BveSignalAspectLoadResult aspects =
            BveSignalAspectListLoader.Load(route, tree);
        Assert(BveSignalPlacementValidator.Validate(placements, aspects).Count == 0,
            "valid Signal.Put aspect names were not resolved from Signal.Load");

        // Resolve named aspect structures to the same integer-indexed model
        // catalog used by the Structure renderer, including glare models.
        var modelCatalog = new BveStructureModelLoadResult();
        modelCatalog.StructureKeyToIndex["red"] = 7;
        modelCatalog.StructureKeyToIndex["glare-red"] = 8;
        modelCatalog.StructureKeyToIndex["yellow"] = 9;
        modelCatalog.Models[7] = new List<UnityEngine.GameObject>
        {
            new UnityEngine.GameObject("red signal model")
        };
        modelCatalog.Models[8] = new List<UnityEngine.GameObject>
        {
            new UnityEngine.GameObject("red glare model")
        };
        modelCatalog.Models[9] = new List<UnityEngine.GameObject>
        {
            new UnityEngine.GameObject("yellow signal model")
        };
        // The fixture above has a primary structure but no glare row. Add the
        // glare key explicitly to verify both model lists are resolved.
        aspects.Lists[0].ByKey["Stop"].GlareStructureKeys.Add("glare-red");
        List<string> bindingDiagnostics = new List<string>();
        List<BveSignalStructureBinding> bindings =
            BveSignalStructureResolver.Resolve(
                placements, aspects, modelCatalog, bindingDiagnostics);
        Assert(bindings.Count == 2 &&
            bindings[0].HasRenderableStructure &&
            bindings[0].StructureModelIndices.Count == 1 &&
            bindings[0].StructureModelIndices[0] == 7 &&
            bindings[0].GlareStructureModelIndices.Count == 1 &&
            bindings[0].GlareStructureModelIndices[0] == 8 &&
            bindings[1].HasRenderableStructure &&
            bindings[1].StructureModelIndices.Count == 1 &&
            bindings[1].StructureModelIndices[0] == 9 &&
            bindingDiagnostics.Count == 0,
            "Signal.Put aspect structures were not linked to loaded structure models");

        var missingModels = new BveStructureModelLoadResult();
        List<string> missingModelDiagnostics = new List<string>();
        List<BveSignalStructureBinding> unresolvedBindings =
            BveSignalStructureResolver.Resolve(
                placements, aspects, missingModels, missingModelDiagnostics);
        Assert(unresolvedBindings.Count == 2 &&
            !unresolvedBindings[0].HasRenderableStructure &&
            missingModelDiagnostics.Count >= 2,
            "missing signal structure models were not reported");

        BveRouteDocument unknownRoute = BveRouteTextParser.Parse(
            "Routes/main.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; Signal['Unknown'].Put(0, 'Right', 0, 0)\n");
        BveSignalPlacementCatalog unknown =
            BveSignalPlacementParser.ParseDocument(unknownRoute);
        List<string> unknownDiagnostics =
            BveSignalPlacementValidator.Validate(unknown, aspects);
        Assert(unknown.Placements.Count == 1 &&
            unknownDiagnostics.Count == 1 &&
            unknownDiagnostics[0].Contains("Unknown"),
            "unknown Signal.Put aspect key was not diagnosed");

        BveRouteDocument invalidRoute = BveRouteTextParser.Parse(
            "Routes/main.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; Signal['Stop'].Put(0, 'Right', 0, 0, 0, 0, 0, 0, 4, 10)\n");
        BveSignalPlacementCatalog invalid =
            BveSignalPlacementParser.ParseDocument(invalidRoute);
        Assert(invalid.Placements.Count == 0 &&
            invalid.Diagnostics.Count == 1 &&
            invalid.Diagnostics[0].Contains("tilt"),
            "invalid Signal.Put tilt value was accepted");
    }

    private static void TestAtsRuntime()
    {
        var atsSx = new BveAtsRuntime();
        atsSx.SetMode(BveAtsMode.AtsSx);
        Assert(atsSx.SetSignalAspect(BveAtsSignalAspect.Stop) &&
            atsSx.NotifyStopSignalBeacon() &&
            atsSx.IsEmergencyBrakeLatched &&
            atsSx.IsPowerCutActive,
            "ATS-Sx did not latch emergency braking at a stop beacon");
        // Reset requires standstill; signal state may be unknown on
        // device, so it is not a reset precondition any more.
        Assert(!atsSx.TryReset(1.0),
            "ATS-Sx reset was allowed while moving");
        atsSx.SetSignalAspect(BveAtsSignalAspect.Clear);
        Assert(!atsSx.TryReset(1.0) && atsSx.TryReset(0.0) &&
            !atsSx.IsBrakeInterventionActive,
            "ATS-Sx reset did not require standstill and a clear signal");

        // Type17 speed check judged exactly at the check speed;
        // sendData 5/0 are not interpreted; no re-trigger in Update.
        var atsCheck = new BveAtsRuntime();
        atsCheck.Update(60.0 / 3.6);
        Assert(atsCheck.NotifyRouteBeacon(17, 1, 3) &&
            atsCheck.CheckSpeedKph == 50.0 &&
            atsCheck.IsConfirmRequired,
            "type17 50 km/h check did not require confirmation at 60");
        Assert(atsCheck.Confirm() && !atsCheck.IsConfirmRequired,
            "ATS confirmation did not clear the request");
        atsCheck.Update(90.0 / 3.6);
        Assert(!atsCheck.IsConfirmRequired,
            "ATS confirmation re-triggered in Update");
        Assert(atsCheck.NotifyRouteBeacon(17, 1, 5) &&
            atsCheck.CheckSpeedKph == 50.0 &&
            !atsCheck.IsConfirmRequired,
            "type17 sendData 5 was interpreted as a check speed");
        Assert(atsCheck.NotifyRouteBeacon(17, 1, 0) &&
            atsCheck.CheckSpeedKph == 50.0,
            "type17 sendData 0 was interpreted as a release");
        var atsExact = new BveAtsRuntime();
        atsExact.Update(50.0 / 3.6);
        atsExact.NotifyRouteBeacon(17, 1, 3);
        Assert(!atsExact.IsConfirmRequired,
            "type17 check triggered at exactly the check speed");
        // Route speed limit judged exactly, no +1 km/h tolerance.
        var atsLimit = new BveAtsRuntime();
        atsLimit.SetRouteSpeedLimit(45.0);
        atsLimit.Update(45.5 / 3.6);
        Assert(atsLimit.IsOverspeedWarning,
            "overspeed warning kept a tolerance");
    }

    private static void TestScenarioVehicleRuntimeInitialization()
    {
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 100.0 }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(0, states, 10.0, out geometry),
            "scenario runtime reference rail was rejected");

        var performance = new BveVehiclePerformanceLoader.Result();
        performance.Tables.Add("Power.Force", CreateRuntimeTestTable(10000.0, 20000.0));
        performance.Tables.Add("Power.Current", CreateRuntimeTestTable(100.0, 200.0));
        performance.Tables.Add("Brake.Force", CreateRuntimeTestTable(30000.0, 30000.0));
        performance.Tables.Add("Brake.Current", CreateRuntimeTestTable(0.0, 0.0));

        var parameters = new BveVehicleParametersDocument
        {
            LoadCompensating = true,
            MotorcarWeightKg = 32000.0,
            TrailerWeightKg = 28000.0,
            MotorcarCount = 2,
            TrailerCount = 1,
            PowerNotchCount = 5,
            BrakeNotchCount = 8
        };
        // Keep this route fixture focused on safety command parsing.
        // Track geometry is supplied independently to the vehicle controller.
        BveRouteDocument signalRouteDocument = BveRouteTextParser.Parse(
            "route.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; Section.Begin(2, 1, 0); Section.SetSpeedLimit(null, 80, 0)\n" +
            "100; Section.Begin(2, 1, 0); Section.SetSpeedLimit(null, 80, 0)\n");
        BveRouteSafetyEventCatalog routeSafetyEvents =
            BveRouteSafetyEventParser.Parse(
                BveRouteTimelineBuilder.Build(signalRouteDocument));
        Assert(routeSafetyEvents.Events.Count == 4,
            "scenario fixture did not preserve Section.Begin and speed-limit events: " +
            routeSafetyEvents.Events.Count);
        var routeSignalAspects = new BveSignalAspectLoadResult();
        routeSignalAspects.Lists.Add(BveSignalAspectListParser.Parse(
            "Signals/Aspects.txt",
            "BveTs Signal Aspects List 2.00:UTF-8\n" +
            "Clear,green\nCaution,yellow\nStop,red\n"));
        var loadResult = new BveScenarioWorldLoadResult
        {
            Plan = new BveScenarioLaunchPlan { RoutePath = "route.map", VehiclePath = "vehicle/Vehicle.txt" },
            Vehicle = new BveVehicleFileDocument(),
            Route = new BveRouteLoadResult
            {
                Document = signalRouteDocument
            },
            RouteSafetyEvents = routeSafetyEvents,
            SignalAspects = routeSignalAspects,
            WorldRendered = true,
            VehicleParameters = parameters,
            VehicleMotionConfig = new BveVehicleMotionConfig
            {
                MassKg = parameters.TotalMassKg,
                PowerNotchCount = 5,
                BrakeNotchCount = 8
            },
            VehiclePerformance = performance
        };
        var vehicleObject = new UnityEngine.GameObject("Scenario Vehicle");
        var controller = new BveVehicleRuntimeController();
        string diagnostic;
        Assert(controller.InitializeFromScenarioLoadResult(
            vehicleObject, geometry, 50.0, loadResult, out diagnostic),
            "controller did not initialize from scenario vehicle data: " + diagnostic);
        Assert(Math.Abs(controller.MotionConfig.MassKg - 92000.0) < 1e-6 &&
            controller.LoadCompensatingEnabled,
            "scenario Dynamics mass or LoadCompensating setting was not connected");
        Assert(controller.VehiclePerformance == performance,
            "scenario PerformanceCurve data was not attached to the runtime");
        Assert(controller.RouteSafetyEventDispatcher != null,
            "scenario Beacon.Put dispatcher was not connected to the vehicle controller");
        Assert(controller.RouteSignalRuntime != null,
            "scenario block signal runtime was not connected to the vehicle controller");
        Assert(controller.RouteSignalRuntime.SectionCount == 2,
            "scenario block signal section count was " +
            controller.RouteSignalRuntime.SectionCount);
        Assert(controller.RouteSignalRuntime.Update(50.0) == 2,
            "scenario block signal runtime did not calculate a state");
        Assert(controller.ConsistLayout != null &&
            controller.ConsistLayout.Cars.Count == 3 &&
            !controller.ConsistLayout.Cars[0].IsMotorcar &&
            Math.Abs(controller.ConsistLayout.TotalMassKg - 92000.0) < 1e-6,
            "scenario Dynamics consist layout was not connected to the runtime");
        BveVehiclePose firstCarPose = null;
        BveVehiclePose lastCarPose = null;
        bool firstCarPoseValid = controller.TryGetConsistCarPose(
            0, out firstCarPose, out diagnostic);
        Assert(firstCarPoseValid,
            "first car route pose could not be evaluated: " + diagnostic);
        bool lastCarPoseValid = controller.TryGetConsistCarPose(
            2, out lastCarPose, out diagnostic);
        Assert(lastCarPoseValid,
            "last car route pose could not be evaluated: " + diagnostic);
        Assert(Math.Abs(firstCarPose.TrackPosition - 70.0) < 1e-6 &&
            Math.Abs(lastCarPose.TrackPosition - 30.0) < 1e-6 &&
            firstCarPose.TrackPosition > lastCarPose.TrackPosition,
            "per-car positions were not distributed around the consist center");

        var shortRouteVehicle = new UnityEngine.GameObject("Short Route Vehicle");
        var shortRouteController = new BveVehicleRuntimeController();
        Assert(shortRouteController.InitializeFromScenarioLoadResult(
            shortRouteVehicle, geometry, 5.0, loadResult, out diagnostic),
            "short-route consist controller initialization failed: " + diagnostic);
        BveVehiclePose edgeCarPose;
        Assert(shortRouteController.TryGetConsistCarPose(
            2, out edgeCarPose, out diagnostic) &&
            Math.Abs(edgeCarPose.TrackPosition - 0.0) < 1e-6,
            "a consist car extending before the route start was not kept on the rail range");
        Assert(shortRouteController.TryGetConsistCarFeaturePose(
            2, -shortRouteController.ConsistLayout.CarLengthM * 0.5,
            0.0, 0.0, out edgeCarPose, out diagnostic) &&
            Math.Abs(edgeCarPose.TrackPosition - 0.0) < 1e-6,
            "a rear coupler extending beyond the route start was not clamped to the rail range");
        Assert(!controller.TryGetConsistCarPose(
            3, out firstCarPose, out diagnostic),
            "out-of-range consist car index was accepted");

        var consistVisual = new BveVehicleConsistVisualRuntime();
        var carModels = new[]
        {
            new UnityEngine.GameObject("Car 1"),
            new UnityEngine.GameObject("Car 2"),
            new UnityEngine.GameObject("Car 3")
        };
        Assert(consistVisual.Configure(controller, carModels, out diagnostic),
            "consist visual runtime could not bind one model per car: " + diagnostic);
        Assert(consistVisual.ConfiguredCarCount == 3 &&
            consistVisual.RefreshPoses(out diagnostic),
            "consist visual runtime could not refresh all car poses: " + diagnostic);

        double quarterCarLength = controller.ConsistLayout.CarLengthM * 0.25;
        var bogies = new[]
        {
            new[] { new UnityEngine.GameObject("Car 1 Bogie A"), new UnityEngine.GameObject("Car 1 Bogie B") },
            new[] { new UnityEngine.GameObject("Car 2 Bogie A"), new UnityEngine.GameObject("Car 2 Bogie B") },
            new[] { new UnityEngine.GameObject("Car 3 Bogie A"), new UnityEngine.GameObject("Car 3 Bogie B") }
        };
        var bogieOffsets = new[]
        {
            new[] { -quarterCarLength, quarterCarLength },
            new[] { -quarterCarLength, quarterCarLength },
            new[] { -quarterCarLength, quarterCarLength }
        };
        var frontCouplers = new[]
        {
            new UnityEngine.GameObject("Car 1 Front Coupler"),
            new UnityEngine.GameObject("Car 2 Front Coupler"),
            new UnityEngine.GameObject("Car 3 Front Coupler")
        };
        var rearCouplers = new[]
        {
            new UnityEngine.GameObject("Car 1 Rear Coupler"),
            new UnityEngine.GameObject("Car 2 Rear Coupler"),
            new UnityEngine.GameObject("Car 3 Rear Coupler")
        };
        Assert(consistVisual.ConfigureRunningGear(
            bogies, bogieOffsets, frontCouplers, rearCouplers, out diagnostic),
            "bogie/coupler model bindings failed: " + diagnostic);
        Assert(consistVisual.HasBogieBindings && consistVisual.HasCouplerBindings &&
            consistVisual.RefreshPoses(out diagnostic),
            "bogie/coupler transforms could not be refreshed: " + diagnostic);
        BveVehiclePose expectedBogiePose;
        Assert(controller.TryGetConsistCarFeaturePose(
            0, quarterCarLength, 0.0, 0.0,
            out expectedBogiePose, out diagnostic) &&
            Math.Abs(bogies[0][1].transform.position.z -
                (float)expectedBogiePose.Position.Z) < 1e-4,
            "front bogie did not follow its model-defined longitudinal offset");
        BveVehiclePose expectedCouplerPose;
        Assert(controller.TryGetConsistCarFeaturePose(
            0, controller.ConsistLayout.CarLengthM * 0.5, 0.0, 0.0,
            out expectedCouplerPose, out diagnostic) &&
            Math.Abs(frontCouplers[0].transform.position.z -
                (float)expectedCouplerPose.Position.Z) < 1e-4,
            "front coupler did not follow the car end position");
        Assert(Math.Abs(rearCouplers[0].transform.position.z -
            frontCouplers[1].transform.position.z) < 1e-4,
            "adjacent car couplers were not aligned at the shared car boundary");
        Assert(!consistVisual.ConfigureRunningGear(
            null, null, new[] { frontCouplers[0] }, null, out diagnostic),
            "running gear accepted a coupler count mismatch");
        Assert(consistVisual.RefreshPoses(out diagnostic),
            "valid running gear bindings were lost after rejecting invalid configuration");
        Assert(!consistVisual.ConfigureRunningGear(
            new[] { new[] { new UnityEngine.GameObject("Invalid Bogie") } },
            new[] { new[] { double.NaN } }, null, null, out diagnostic),
            "running gear accepted an invalid bogie offset");
        Assert(!consistVisual.Configure(controller,
            new[] { carModels[0], carModels[1] }, out diagnostic),
            "consist visual runtime accepted a model count mismatch");
        consistVisual.Clear();
        Assert(consistVisual.ConfiguredCarCount == 0 &&
            !consistVisual.RefreshPoses(out diagnostic),
            "cleared consist visual runtime retained stale model bindings");

        string carModelText =
            "xof 0303txt 0032\n" +
            "Mesh CarBody { 4; 0;0;0;, 1;0;0;, 1;1;0;, 0;1;0;; " +
            "1; 4; 0,1,2,3;; " +
            "MeshNormals { 4; 0;0;1;, 0;0;1;, 0;0;1;, 0;0;1;; " +
            "1; 4; 0,1,2,3;; } " +
            "MeshTextureCoords { 4; 0;0;, 1;0;, 1;1;, 0;1;; } }";
        BveXModel parsedCarModel = BveXModelParser.Parse(carModelText);
        Assert(parsedCarModel.IsValid,
            "simple vehicle body .x model did not parse: " +
            string.Join(" | ", parsedCarModel.Diagnostics));
        var autoVisual = new BveVehicleConsistVisualRuntime();
        Assert(autoVisual.ConfigureFromModels(controller,
            new[] { parsedCarModel, parsedCarModel, parsedCarModel },
            out diagnostic),
            "parsed per-car .x models were not automatically built and bound: " + diagnostic);
        Assert(autoVisual.ConfiguredCarCount == 3 &&
            autoVisual.RefreshPoses(out diagnostic),
            "generated car model roots did not follow the consist poses");
        autoVisual.Clear();
        Assert(autoVisual.ConfiguredCarCount == 0,
            "generated model roots were not released by Clear");

        string animatedCarModelText =
            "xof 0303txt 0032\n" +
            "AnimTicksPerSecond { 60; } " +
            "Frame CarRoot { Frame Wheel { " +
            "Mesh WheelMesh { 3; 0;0;0;, 1;0;0;, 0;1;0;; " +
            "1; 3; 0,1,2;; } } } " +
            "AnimationSet WheelTravel { Animation { { CarRoot/Wheel } " +
            "AnimationKey { 2; 2; 0; 3; 0,0,0;; 60; 3; 1,0,0;;; } } }";
        BveXModel animatedCarModel =
            BveXModelParser.Parse(animatedCarModelText);
        Assert(animatedCarModel.IsValid && animatedCarModel.Frames.Count == 2 &&
            animatedCarModel.AnimationSets.Count == 1,
            "animated vehicle .x fixture did not parse: " +
            string.Join(" | ", animatedCarModel.Diagnostics.ToArray()));
        var animatedVehicleTree = new InMemoryScenarioTree();
        animatedVehicleTree.Add("Vehicles/animated-car.x", animatedCarModelText);
        var animatedVisual = new BveVehicleConsistVisualRuntime();
        Assert(animatedVisual.ConfigureFromScenarioTree(controller,
            animatedVehicleTree,
            new[] { "Vehicles/animated-car.x", "Vehicles/animated-car.x",
                "Vehicles/animated-car.x" },
            out diagnostic),
            "vehicle scenario-tree import did not preserve/initialize .x animation: " +
            diagnostic);
        BveXAnimationRuntime firstCarAnimation = null;
        BveXAnimationRuntime secondCarAnimation = null;
        Assert(animatedVisual.TryGetCarAnimationRuntime(
            0, out firstCarAnimation, out diagnostic) &&
            animatedVisual.TryGetCarAnimationRuntime(
            1, out secondCarAnimation, out diagnostic) &&
            !object.ReferenceEquals(firstCarAnimation, secondCarAnimation) &&
            firstCarAnimation.IsInitialized && secondCarAnimation.IsInitialized,
            "per-car .x animation runtimes were not independently initialized: " +
            diagnostic);
        int wheelTravelAnimationIndex;
        Assert(firstCarAnimation.AnimationSetCount == 1 &&
            firstCarAnimation.TryGetAnimationSetIndex(
                "wheeltravel", out wheelTravelAnimationIndex) &&
            wheelTravelAnimationIndex == 0,
            "vehicle .x AnimationSet name could not be resolved case-insensitively");
        Assert(animatedVisual.TryPlayCarAnimationSet(
            0, "WheelTravel", false, out diagnostic) &&
            firstCarAnimation.IsPlaying,
            "consist visual could not start a named car .x AnimationSet: " + diagnostic);
        UnityEngine.Transform animatedWheelTransform = null;
        UnityEngine.Transform secondCarWheelTransform = null;
        Assert(firstCarAnimation.TryGetFrameTransform(
            "CarRoot/Wheel", out animatedWheelTransform) &&
            secondCarAnimation.TryGetFrameTransform(
            "CarRoot/Wheel", out secondCarWheelTransform) &&
            Math.Abs(animatedWheelTransform.localPosition.x) < 0.001 &&
            Math.Abs(secondCarWheelTransform.localPosition.x) < 0.001,
            "vehicle animation Frame path did not resolve to independent Unity Transforms");
        Assert(firstCarAnimation.Advance(0.5, out diagnostic) &&
            firstCarAnimation.IsPlaying &&
            Math.Abs(animatedWheelTransform.localPosition.x - 0.5) < 0.001 &&
            Math.Abs(secondCarWheelTransform.localPosition.x) < 0.001,
            "loaded vehicle .x animation did not interpolate its Wheel Frame independently: " +
            diagnostic);
        Assert(firstCarAnimation.Advance(0.5, out diagnostic) &&
            !firstCarAnimation.IsPlaying &&
            Math.Abs(animatedWheelTransform.localPosition.x - 1.0) < 0.001,
            "non-looping vehicle .x animation did not clamp at its final key and stop: " +
            diagnostic);
        Assert(animatedVisual.TryPlayCarAnimationSet(
            0, "WheelTravel", true, out diagnostic) &&
            firstCarAnimation.IsPlaying &&
            firstCarAnimation.Advance(1.25, out diagnostic) &&
            firstCarAnimation.IsPlaying &&
            Math.Abs(animatedWheelTransform.localPosition.x - 0.25) < 0.001,
            "looping vehicle .x animation did not wrap to the expected interpolated tick: " +
            diagnostic);
        Assert(animatedVisual.TryStopCarAnimation(0, out diagnostic) &&
            !firstCarAnimation.IsPlaying,
            "consist visual could not stop a car's .x AnimationSet: " + diagnostic);
        Assert(!animatedVisual.TryPlayCarAnimationSet(
            4, 0, false, out diagnostic),
            "consist visual accepted an out-of-range car animation index");
        animatedVisual.Clear();

        UnityEngine.GameObject[] partialRoots;
        List<UnityEngine.Mesh> partialMeshes;
        List<UnityEngine.Material> partialMaterials;
        List<string> modelDiagnostics;
        Assert(!BveVehicleConsistModelFactory.TryCreateCarRoots(
            new[] { parsedCarModel, (BveXModel)null, parsedCarModel },
            out partialRoots, out partialMeshes, out partialMaterials,
            out modelDiagnostics) &&
            partialRoots == null && partialMeshes.Count == 0 &&
            partialMaterials.Count == 0 && modelDiagnostics.Count > 0,
            "invalid per-car model array left a partial consist hierarchy");

        var modelTree = new InMemoryScenarioTree();
        modelTree.Add("Vehicles/car.x", carModelText);
        var treeVisual = new BveVehicleConsistVisualRuntime();
        Assert(treeVisual.ConfigureFromScenarioTree(controller, modelTree,
            new[] { "Vehicles/car.x", "Vehicles/car.x", "Vehicles/car.x" },
            out diagnostic),
            "vehicle models were not loaded from Scenarios tree: " + diagnostic);
        Assert(treeVisual.ConfiguredCarCount == 3 &&
            treeVisual.RefreshPoses(out diagnostic),
            "Scenarios-loaded car models did not follow the consist");
        treeVisual.Clear();
        Assert(!treeVisual.ConfigureFromScenarioTree(controller, modelTree,
            new[] { "Vehicles/car.x", "Vehicles/missing.x", "Vehicles/car.x" },
            out diagnostic) && treeVisual.ConfiguredCarCount == 0,
            "missing Scenarios model did not reject the consist atomically");

        string texturedModelText = carModelText.Substring(
            0, carModelText.Length - 1) +
            " MeshMaterialList { 1; 1; 0; " +
            "Material Body { 0.8; 0.8; 0.8; 1; 16; 0;0;0; 0;0;0;; " +
            "TextureFilename { \"body.png\"; } } } }";
        var texturedTree = new InMemoryScenarioTree();
        texturedTree.Add("Vehicles/car.x", texturedModelText);
        texturedTree.Add("Vehicles/body.png", "test-image-bytes");
        BveVehicleConsistModelAssetSet textureAssets;
        List<string> textureDiagnostics;
        Assert(BveVehicleConsistModelAssetLoader.TryLoad(
            texturedTree,
            new[] { "Vehicles/car.x", "Vehicles/car.x", "Vehicles/car.x" },
            out textureAssets, out textureDiagnostics),
            "vehicle model asset loader rejected a valid texture fixture: " +
            string.Join(" | ", textureDiagnostics.ToArray()));
        Assert(textureAssets.Textures.Count == 1 &&
            textureAssets.OwnedTextures.Count == 1 &&
            object.ReferenceEquals(
                textureAssets.Models[0], textureAssets.Models[1]) &&
            object.ReferenceEquals(
                textureAssets.Models[1], textureAssets.Models[2]),
            "repeated cars did not share the parsed model and its single resolved texture");
        List<UnityEngine.Material> texturedMaterials;
        List<string> materialDiagnostics;
        Assert(BveXUnityMaterialBuilder.TryBuild(
            textureAssets.Models[0].Meshes[0], textureAssets.Textures,
            out texturedMaterials, out materialDiagnostics) &&
            texturedMaterials.Count == 1 &&
            texturedMaterials[0].mainTexture != null &&
            texturedMaterials[0].renderQueue != 3000,
            "vehicle texture was not assigned or an image without decoded alpha was forced transparent in the Built-in shader");
        for (int materialIndex = 0; materialIndex < texturedMaterials.Count; materialIndex++)
            UnityEngine.Object.Destroy(texturedMaterials[materialIndex]);

        UnityEngine.Rendering.RenderPipelineAsset previousTexturePipeline =
            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        try
        {
            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline =
                new UnityEngine.Rendering.RenderPipelineAsset();
            List<UnityEngine.Material> urpVehicleMaterials;
            List<string> urpVehicleDiagnostics;
            Assert(BveXUnityMaterialBuilder.TryBuild(
                    textureAssets.Models[0].Meshes[0], textureAssets.Textures,
                    out urpVehicleMaterials, out urpVehicleDiagnostics) &&
                urpVehicleMaterials.Count == 1 &&
                urpVehicleMaterials[0].mainTexture != null &&
                object.ReferenceEquals(
                    urpVehicleMaterials[0].GetTexture("_BaseMap"),
                    textureAssets.Textures[
                        textureAssets.Models[0].Meshes[0].Materials[0]]) &&
                Math.Abs(urpVehicleMaterials[0].GetFloat("_Surface")) < 1e-6,
                "vehicle texture was not bound through URP or an image without decoded alpha was forced transparent");
            for (int materialIndex = 0;
                materialIndex < urpVehicleMaterials.Count; materialIndex++)
                UnityEngine.Object.Destroy(urpVehicleMaterials[materialIndex]);
        }
        finally
        {
            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline =
                previousTexturePipeline;
        }
        BveVehicleConsistModelAssetLoader.DestroyTextures(textureAssets.OwnedTextures);

        // Vehicle model imports must accept the same TGA format as the shared
        // .x texture decoder and preserve measured alpha, not an extension hint.
        string tgaModelText = texturedModelText.Replace("body.png", "body.tga");
        var alphaTgaTree = new InMemoryScenarioTree();
        alphaTgaTree.Add("Vehicles/car.x", tgaModelText);
        alphaTgaTree.AddBytes("Vehicles/body.tga", CreateTgaFixture(
            2, 1, 1, 32, 8, new byte[] { 0, 0, 255, 128 }));
        BveVehicleConsistModelAssetSet alphaTgaAssets;
        List<string> alphaTgaDiagnostics;
        Assert(BveVehicleConsistModelAssetLoader.TryLoad(
                alphaTgaTree, new[] { "Vehicles/car.x" },
                out alphaTgaAssets, out alphaTgaDiagnostics) &&
            alphaTgaAssets.Textures.Count == 1 &&
            alphaTgaAssets.OwnedTextures.Count == 1 &&
            alphaTgaAssets.Models[0].Meshes[0].Materials[0].TextureHasTransparency,
            "vehicle asset loader rejected a valid alpha TGA texture or lost its decoded alpha: " +
            string.Join(" | ", alphaTgaDiagnostics.ToArray()));
        List<UnityEngine.Material> alphaTgaMaterials;
        List<string> alphaTgaMaterialDiagnostics;
        Assert(BveXUnityMaterialBuilder.TryBuild(
                alphaTgaAssets.Models[0].Meshes[0], alphaTgaAssets.Textures,
                out alphaTgaMaterials, out alphaTgaMaterialDiagnostics) &&
            alphaTgaMaterials.Count == 1 &&
            alphaTgaMaterials[0].renderQueue == 3000 &&
            alphaTgaMaterials[0].GetTag("RenderType", false, "") == "Transparent",
            "vehicle alpha TGA material did not use transparent blending");
        for (int i = 0; i < alphaTgaMaterials.Count; i++)
            UnityEngine.Object.Destroy(alphaTgaMaterials[i]);
        BveVehicleConsistModelAssetLoader.DestroyTextures(
            alphaTgaAssets.OwnedTextures);

        var opaqueTgaTree = new InMemoryScenarioTree();
        opaqueTgaTree.Add("Vehicles/car.x", tgaModelText);
        opaqueTgaTree.AddBytes("Vehicles/body.tga", CreateTgaFixture(
            2, 1, 1, 32, 8, new byte[] { 0, 0, 255, 255 }));
        BveVehicleConsistModelAssetSet opaqueTgaAssets;
        List<string> opaqueTgaDiagnostics;
        Assert(BveVehicleConsistModelAssetLoader.TryLoad(
                opaqueTgaTree, new[] { "Vehicles/car.x" },
                out opaqueTgaAssets, out opaqueTgaDiagnostics) &&
            opaqueTgaAssets.Textures.Count == 1 &&
            !opaqueTgaAssets.Models[0].Meshes[0].Materials[0].TextureHasTransparency,
            "opaque vehicle TGA was treated as transparent based only on its extension");
        List<UnityEngine.Material> opaqueTgaMaterials;
        List<string> opaqueTgaMaterialDiagnostics;
        Assert(BveXUnityMaterialBuilder.TryBuild(
                opaqueTgaAssets.Models[0].Meshes[0], opaqueTgaAssets.Textures,
                out opaqueTgaMaterials, out opaqueTgaMaterialDiagnostics) &&
            opaqueTgaMaterials.Count == 1 &&
            opaqueTgaMaterials[0].renderQueue != 3000 &&
            opaqueTgaMaterials[0].GetTag("RenderType", false, "") != "Transparent",
            "opaque vehicle TGA unnecessarily enabled transparent blending");
        for (int i = 0; i < opaqueTgaMaterials.Count; i++)
            UnityEngine.Object.Destroy(opaqueTgaMaterials[i]);
        BveVehicleConsistModelAssetLoader.DestroyTextures(
            opaqueTgaAssets.OwnedTextures);

        var texturedVisual = new BveVehicleConsistVisualRuntime();
        Assert(texturedVisual.ConfigureFromScenarioTree(controller, texturedTree,
            new[] { "Vehicles/car.x", "Vehicles/car.x", "Vehicles/car.x" },
            out diagnostic) &&
            texturedVisual.ConfiguredCarCount == 3 &&
            texturedVisual.RefreshPoses(out diagnostic),
            "textured vehicle models did not bind to the running consist: " + diagnostic);
        texturedVisual.Clear();
        texturedTree.Add("Vehicles/consist.txt",
            "BveTs VehicleModels 1.0\n" +
            "Car = car.x\nCar = car.x\nCar = car.x\n");
        var manifestVisual = new BveVehicleConsistVisualRuntime();
        Assert(manifestVisual.ConfigureFromScenarioManifest(
            controller, texturedTree, "Vehicles/consist.txt", out diagnostic) &&
            manifestVisual.ConfiguredCarCount == 3 &&
            manifestVisual.RefreshPoses(out diagnostic),
            "vehicle model manifest did not configure a textured consist: " + diagnostic);
        manifestVisual.Clear();

        var indexedManifestVisual = new BveVehicleConsistVisualRuntime();
        var sharedVehiclePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Vehicles/consist.txt",
            "Vehicles/car.x",
            "Vehicles/body.png"
        };
        Assert(indexedManifestVisual.ConfigureFromScenarioManifest(
            controller, texturedTree, "Vehicles/consist.txt",
            sharedVehiclePaths, out diagnostic) &&
            indexedManifestVisual.ConfiguredCarCount == 3 &&
            indexedManifestVisual.RefreshPoses(out diagnostic),
            "vehicle manifest did not reuse the supplied Scenarios asset index: " +
            diagnostic);
        indexedManifestVisual.Clear();

        // The explicit consist manifest path and its model texture are resolved
        // one-by-one through the selective tree, without building a full index.
        var lazyVehicleTree = new SelectiveInMemoryScenarioTree();
        lazyVehicleTree.Add("Vehicles/consist.txt",
            "BveTs VehicleModels 1.0\n" +
            "Car = car.x\nCar = car.x\nCar = car.x\n");
        lazyVehicleTree.Add("Vehicles/car.x", texturedModelText);
        lazyVehicleTree.Add("Vehicles/body.png", "test-image-bytes");
        var lazyVehicleVisual = new BveVehicleConsistVisualRuntime();
        Assert(lazyVehicleVisual.ConfigureFromScenarioManifest(
            controller, lazyVehicleTree, "Vehicles/consist.txt", out diagnostic) &&
            lazyVehicleVisual.ConfiguredCarCount == 3 &&
            lazyVehicleVisual.RefreshPoses(out diagnostic) &&
            lazyVehicleTree.RecursiveEnumerationCount == 0 &&
            lazyVehicleTree.ExistenceChecks >= 3,
            "vehicle consist model import enumerated the full Scenarios tree or failed lazy model/texture lookup: " +
            diagnostic);
        lazyVehicleVisual.Clear();

        var missingVehicleResult = new BveScenarioWorldLoadResult
        {
            Plan = new BveScenarioLaunchPlan { RoutePath = "route.map" },
            Route = loadResult.Route,
            WorldRendered = true,
            VehicleMotionConfig = loadResult.VehicleMotionConfig,
            VehiclePerformance = performance
        };
        var rejectedController = new BveVehicleRuntimeController();
        Assert(!rejectedController.InitializeFromScenarioLoadResult(
            new UnityEngine.GameObject("Missing Vehicle"), geometry, 0.0,
            missingVehicleResult, out diagnostic) &&
            diagnostic.Contains("車両ファイル"),
            "scenario runtime accepted a route-only result without a selected vehicle");
    }

    private static BveVehiclePerformanceTable CreateRuntimeTestTable(
        double firstCurve, double secondCurve)
    {
        var table = new BveVehiclePerformanceTable { CurveCount = 2 };
        table.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 0.0,
            Values = new[] { firstCurve, secondCurve }
        });
        table.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 100.0,
            Values = new[] { firstCurve, secondCurve }
        });
        return table;
    }

    private static void TestPassengerMotionRuntime()
    {
        var passenger = new BvePassengerMotionRuntime();
        var torso = new UnityEngine.Transform();
        var head = new UnityEngine.Transform();
        Assert(passenger.RegisterPassenger(torso, head),
            "passenger rig registration failed");
        Assert(passenger.RegisterPassenger(torso, head),
            "duplicate passenger rig registration was not safe");

        Assert(passenger.Step(-8.0, 0.1),
            "passenger braking response step failed");
        Assert(passenger.PitchDegrees > 0.0 &&
            passenger.PitchDegrees <= 38.0,
            "braking did not produce a bounded forward passenger lean");
        Assert(passenger.Step(0.0, 0.1),
            "passenger recovery step failed");
        double pitchAfterRecoveryStart = passenger.PitchDegrees;
        for (int i = 0; i < 80; i++)
            Assert(passenger.Step(0.0, 0.05),
                "passenger recovery simulation failed");
        Assert(Math.Abs(passenger.PitchDegrees) < pitchAfterRecoveryStart,
            "passenger body did not recover toward upright after braking");
        Assert(passenger.Step(0.0, 6.0, 0.1),
            "passenger curve response step failed");
        Assert(passenger.RollDegrees > 0.0 &&
            passenger.RollDegrees <= 38.0 &&
            Math.Abs(passenger.LateralAccelerationMps2 - 6.0) < 1e-9,
            "lateral acceleration did not produce a bounded passenger curve lean");
        Assert(!passenger.Step(double.NaN, 0.1) &&
            !passenger.Step(0.0, double.PositiveInfinity, 0.1) &&
            !passenger.Step(0.0, 0.0),
            "invalid passenger motion inputs were accepted");

        passenger.ClearPassengers();
        Assert(Math.Abs(passenger.PitchDegrees) < 1e-9 &&
            Math.Abs(passenger.RollDegrees) < 1e-9 &&
            Math.Abs(passenger.LateralAccelerationMps2) < 1e-9,
            "clearing passenger rigs did not reset the motion state");
    }

    private static void TestVehicleControllerPassengerCurveSway()
    {
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0, CurveRadius = 100.0 },
            new BveRailState { TrackPosition = 100.0, CurveRadius = 100.0 }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, states, 5.0, out geometry),
            "curved rail for passenger sway was rejected");

        var vehicle = new UnityEngine.GameObject("Curve Sway Vehicle");
        var controller = new BveVehicleRuntimeController();
        var config = new BveVehicleMotionConfig
        {
            MassKg = 30000.0,
            PowerNotchCount = 5,
            BrakeNotchCount = 8
        };
        Assert(controller.Initialize(vehicle, geometry, 10.0, config),
            "vehicle controller failed to initialize on curved rail");
        controller.MotionState.SpeedMps = 10.0;
        var passenger = new BvePassengerMotionRuntime();
        Assert(passenger.RegisterPassenger(
            new UnityEngine.Transform(), new UnityEngine.Transform()) &&
            controller.RegisterPassengerRuntime(passenger),
            "passenger rig could not be connected to curved-rail controller");
        controller.SetController(0, 0, 1);
        string diagnostic;
        Assert(controller.Step(0.1, out diagnostic),
            "vehicle step on curved rail failed: " + diagnostic);
        Assert(passenger.LateralAccelerationMps2 > 0.0 &&
            passenger.RollDegrees > 0.0,
            "rail curvature was not propagated into passenger lateral sway");
    }

    private static void TestVehicleTrackPose()
    {
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 100.0 },
            new BveRailState { TrackPosition = 200.0 }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, states, 10.0, out geometry),
            "vehicle pose reference rail was rejected");

        BveVehiclePose pose;
        string diagnostic;
        Assert(BveVehicleTrackPose.TryEvaluate(
            geometry, 100.0, 25.0, 1, out pose, out diagnostic),
            "forward vehicle pose failed: " + diagnostic);
        Assert(Math.Abs(pose.TrackPosition - 125.0) < 1e-6 &&
            Math.Abs(pose.Position.Z - 125.0) < 1e-6 &&
            pose.Forward.Z > 0.99,
            "forward vehicle pose did not follow route distance");

        // Begin at 150m so reverse travel remains inside the sampled 100-200m rail.
        Assert(BveVehicleTrackPose.TryEvaluate(
            geometry, 150.0, 25.0, -1, out pose, out diagnostic),
            "reverse vehicle pose failed: " + diagnostic);
        Assert(pose.Forward.Z < -0.99 &&
            Math.Abs(pose.TrackPosition - 125.0) < 1e-6 &&
            Math.Abs(pose.Position.Z - 125.0) < 1e-6,
            "reverse direction did not decrease route position and reverse orientation");

        Assert(!BveVehicleTrackPose.TryEvaluate(
            geometry, 100.0, 150.0, 1, out pose, out diagnostic) &&
            !string.IsNullOrEmpty(diagnostic),
            "vehicle pose beyond rail extent was accepted");
        Assert(!BveVehicleTrackPose.TryEvaluate(
            geometry, 100.0, 0.0, 0, out pose, out diagnostic),
            "neutral direction was accepted as a vehicle pose direction");
    }

    private static void TestVehicleFileParser()
    {
        BveVehicleFileDocument parsed = BveVehicleFileParser.Parse(
            "Sample/Vehicle/Vehicle.txt",
            "BveTs Vehicle 2.00:shift_jis\n" +
            "# official vehicle file header\n" +
            "PerformanceCurve = performance/curve.txt\n" +
            "Parameters = ../Parameters.txt\n" +
            "Panel = panel/panel.cfg\n" +
            "Sound = Sound.cfg\n" +
            "Ats64 = Plugins/ats64.dll\n" +
            "Ats = Plugins/ats.dll\n" +
            "Ats32 = Plugins/ats32.dll\n" +
            "MotorNoise = motor/motor.txt\n" +
            "UnknownKey = ignored.dat\n" +
            "Panel = duplicate.cfg\n");
        Assert(parsed.Header == "BveTs Vehicle 2.00" &&
            parsed.EncodingName == "shift_jis",
            "Vehicle.txt header or encoding was not parsed");
        Assert(parsed.References.Count == 8 &&
            parsed.Get("PerformanceCurve") != null &&
            parsed.Get("Parameters") != null &&
            parsed.Get("Sound").OriginalPath == "Sound.cfg" &&
            parsed.Get("Ats64").OriginalPath == "Plugins/ats64.dll" &&
            parsed.Get("Ats").OriginalPath == "Plugins/ats.dll",
            "Vehicle.txt references were not parsed");
        Assert(parsed.Diagnostics.Count >= 2,
            "unknown or duplicate Vehicle.txt entries were not diagnosed");

        BveVehicleFileDocument legacy = BveVehicleFileParser.Parse(
            "Hankyu/Vehicle HK5313F_3061.txt",
            "BveTs Vehicle 1.00\n" +
            "PerformanceCurve = Notch/Notch_5300_8_RCPI.txt\n" +
            "Parameters = Parameters HK5300_RCPI_8.txt\n" +
            "Ats = ATS/5300_8/DetailManager.dll\n" +
            "MotorNoise = MotorNoise/5300/MotorNoise.txt\n");
        Assert(legacy.Header == "BveTs Vehicle 1.00" &&
            legacy.Get("Parameters") != null && legacy.Get("PerformanceCurve") != null &&
            legacy.Get("Ats") != null && legacy.Get("MotorNoise") != null,
            "Legacy Vehicle 1.00 declarations were not parsed");

        BveVehicleFileDocument unsafeFile = BveVehicleFileParser.Parse(
            "Sample/Vehicle/Vehicle.txt",
            "BveTs Vehicle 2.00\n" +
            "PerformanceCurve = ../Performance/curve.txt\n" +
            "Parameters = C:/outside.txt\n");
        Assert(unsafeFile.References.Count == 1 &&
            unsafeFile.Get("PerformanceCurve") != null &&
            unsafeFile.Diagnostics.Count >= 1,
            "Vehicle.txt did not preserve safe parent-relative paths or reject absolute paths");
    }

    private static void TestVehicleFileLoader()
    {
        var tree = new InMemoryScenarioTree();
        tree.Add("Sample/Vehicle/Vehicle.txt",
            "BveTs Vehicle 2.00:utf-8\n" +
            "PerformanceCurve = performance/curve.txt\n" +
            "Parameters = ../Parameters.txt\n" +
            "Panel = panel/panel.cfg\n" +
            "Sound = Sound.cfg\n" +
            "Ats32 = Plugins/ats32.dll\n" +
            "MotorNoise = motor/motor.txt\n");
        tree.Add("Sample/Vehicle/performance/curve.txt", "performance");
        tree.Add("Sample/Parameters.txt", "parameters");
        tree.Add("Sample/Vehicle/panel/panel.cfg", "panel");
        tree.Add("Sample/Vehicle/Sound.cfg", "sound");
        tree.Add("Sample/Vehicle/Plugins/ats32.dll", "plugin reference only");
        tree.Add("Sample/Vehicle/motor/motor.txt", "motor");

        BveVehicleFileDocument loaded =
            BveVehicleFileLoader.Load(tree, "Sample/Vehicle/Vehicle.txt");
        Assert(loaded.Get("PerformanceCurve").Exists &&
            loaded.Get("PerformanceCurve").ResolvedPath ==
                "Sample/Vehicle/performance/curve.txt",
            "Vehicle.txt performance curve path was not resolved");
        Assert(loaded.Get("Parameters").Exists &&
            loaded.Get("Parameters").ResolvedPath == "Sample/Parameters.txt",
            "Vehicle.txt parent-relative path was not safely resolved");
        Assert(loaded.Get("Sound").Exists &&
            loaded.Get("Sound").ResolvedPath == "Sample/Vehicle/Sound.cfg",
            "Vehicle.txt sound config path was not resolved");
        Assert(loaded.Get("Ats32").Exists,
            "ATS plugin path was not recorded as a file reference");
        Assert(loaded.Diagnostics.Count == 1 &&
            loaded.Diagnostics[0].Contains("Android"),
            "ATS DLL compatibility limitation was not reported clearly");

        tree.Add("Legacy/Vehicle.txt",
            "BveTs Vehicle 1.00\n" +
            "PerformanceCurve = performance.txt\n" +
            "Parameters = parameters.txt\n" +
            "Ats = legacy-ats.dll\n");
        tree.Add("Legacy/performance.txt", "performance");
        tree.Add("Legacy/parameters.txt", "parameters");
        tree.Add("Legacy/legacy-ats.dll", "plugin reference only");
        BveVehicleFileDocument legacyLoaded =
            BveVehicleFileLoader.Load(tree, "Legacy/Vehicle.txt");
        Assert(legacyLoaded.Header == "BveTs Vehicle 1.00" &&
            legacyLoaded.Get("Ats") != null && legacyLoaded.Get("Ats").Exists &&
            legacyLoaded.Diagnostics.Exists(d => d.Contains("Android")),
            "Legacy Vehicle 1.00 or its ATS compatibility warning was not handled");

        tree.Add("Sample/Vehicle/Traversal.txt",
            "BveTs Vehicle 2.00:utf-8\n" +
            "PerformanceCurve = ../../../outside.txt\n" +
            "Parameters = Parameters.txt\n");
        BveVehicleFileDocument traversal =
            BveVehicleFileLoader.Load(tree, "Sample/Vehicle/Traversal.txt");
        Assert(traversal.Get("PerformanceCurve") != null &&
            !traversal.Get("PerformanceCurve").Exists &&
            traversal.Get("PerformanceCurve").Diagnostic.Contains("範囲外"),
            "Vehicle.txt reference escaping the Scenarios root was not rejected");

        BveVehicleFileDocument missing =
            BveVehicleFileLoader.Load(tree, "Sample/Vehicle/Missing.txt");
        Assert(missing.Diagnostics.Count > 0,
            "missing Vehicle.txt did not produce a diagnostic");

        var selectiveTree = new SelectiveInMemoryScenarioTree();
        selectiveTree.Add("Vehicle/Vehicle.txt",
            "BveTs Vehicle 2.00:utf-8\nPerformanceCurve = curves/performance.txt\n");
        selectiveTree.Add("Vehicle/curves/performance.txt", "performance");
        BveVehicleFileDocument selectiveLoaded =
            BveVehicleFileLoader.Load(selectiveTree, "Vehicle/Vehicle.txt");
        Assert(selectiveLoaded.Get("PerformanceCurve").Exists &&
            selectiveTree.RecursiveEnumerationCount == 0 &&
            selectiveTree.ExistenceChecks > 0,
            "Vehicle.txt loader recursively enumerated a selective Scenarios tree");

        // Regression: BOM/UTF-16 vehicle files used to return before
        // reference resolution, leaving Panel/Parameters/PerformanceCurve/
        // Sound Exists=false (Panel2.cfg never loaded). Mirrors the real
        // HK7321F_141.txt layout with a parent-relative Panel2 path.
        string bomVehicleText =
            "BveTs Vehicle 2.00:utf-8\n" +
            "PerformanceCurve = performance/curve.txt\n" +
            "Parameters = Parameters.txt\n" +
            "Panel = ..\\Panel\\Staf(Ver3.5)\\Down\\Panel_7321_141.cfg\n" +
            "Sound = Sound.cfg\n";
        byte[] bomBody = Encoding.UTF8.GetBytes(bomVehicleText);
        byte[] bomBytes = new byte[bomBody.Length + 3];
        bomBytes[0] = 0xEF; bomBytes[1] = 0xBB; bomBytes[2] = 0xBF;
        Array.Copy(bomBody, 0, bomBytes, 3, bomBody.Length);
        var bomTree = new InMemoryScenarioTree();
        bomTree.AddBytes("Vehicle/HK7321F_141.txt", bomBytes);
        bomTree.Add("Vehicle/performance/curve.txt", "performance");
        bomTree.Add("Vehicle/Parameters.txt", "parameters");
        bomTree.Add("Panel/Staf(Ver3.5)/Down/Panel_7321_141.cfg", "panel");
        bomTree.Add("Vehicle/Sound.cfg", "sound");
        BveVehicleFileDocument bomLoaded =
            BveVehicleFileLoader.Load(bomTree, "Vehicle/HK7321F_141.txt");
        Assert(bomLoaded.Get("Panel").Exists &&
            bomLoaded.Get("Panel").ResolvedPath ==
                "Panel/Staf(Ver3.5)/Down/Panel_7321_141.cfg" &&
            bomLoaded.Get("Parameters").Exists &&
            bomLoaded.Get("Parameters").ResolvedPath ==
                "Vehicle/Parameters.txt" &&
            bomLoaded.Get("PerformanceCurve").Exists &&
            bomLoaded.Get("PerformanceCurve").ResolvedPath ==
                "Vehicle/performance/curve.txt" &&
            bomLoaded.Get("Sound").Exists &&
            bomLoaded.Get("Sound").ResolvedPath == "Vehicle/Sound.cfg",
            "UTF-8 BOM Vehicle.txt references were not resolved: " +
            string.Join(" | ", bomLoaded.Diagnostics.ToArray()));

        var bomSelectiveTree = new SelectiveInMemoryScenarioTree();
        bomSelectiveTree.AddBytes("Vehicle/HK7321F_141.txt", bomBytes);
        bomSelectiveTree.Add("Vehicle/performance/curve.txt", "performance");
        bomSelectiveTree.Add("Vehicle/Parameters.txt", "parameters");
        bomSelectiveTree.Add(
            "Panel/Staf(Ver3.5)/Down/Panel_7321_141.cfg", "panel");
        bomSelectiveTree.Add("Vehicle/Sound.cfg", "sound");
        BveVehicleFileDocument bomSelectiveLoaded =
            BveVehicleFileLoader.Load(
                bomSelectiveTree, "Vehicle/HK7321F_141.txt");
        Assert(bomSelectiveLoaded.Get("Panel").Exists &&
            bomSelectiveLoaded.Get("Parameters").Exists &&
            bomSelectiveLoaded.Get("PerformanceCurve").Exists &&
            bomSelectiveLoaded.Get("Sound").Exists &&
            bomSelectiveTree.RecursiveEnumerationCount == 0,
            "UTF-8 BOM Vehicle.txt references were not resolved on a selective tree");

        byte[] utf16Body = Encoding.Unicode.GetBytes(bomVehicleText);
        byte[] utf16Bytes = new byte[utf16Body.Length + 2];
        utf16Bytes[0] = 0xFF; utf16Bytes[1] = 0xFE;
        Array.Copy(utf16Body, 0, utf16Bytes, 2, utf16Body.Length);
        bomTree.AddBytes("Vehicle/Utf16Vehicle.txt", utf16Bytes);
        BveVehicleFileDocument utf16Loaded =
            BveVehicleFileLoader.Load(bomTree, "Vehicle/Utf16Vehicle.txt");
        Assert(utf16Loaded.Get("Panel").Exists &&
            utf16Loaded.Get("Panel").ResolvedPath ==
                "Panel/Staf(Ver3.5)/Down/Panel_7321_141.cfg" &&
            utf16Loaded.Get("Sound").Exists,
            "UTF-16 BOM Vehicle.txt references were not resolved");
        bomTree.AddBytes("Vehicle/Utf16NoBomVehicle.txt", utf16Body);
        BveVehicleFileDocument utf16NoBomLoaded = BveVehicleFileLoader.Load(
            bomTree, "Vehicle/Utf16NoBomVehicle.txt");
        Assert(utf16NoBomLoaded.Get("Panel").Exists &&
            utf16NoBomLoaded.Get("PerformanceCurve").Exists,
            "BOM-less UTF-16 Vehicle.txt references were not resolved");
    }

    private static void TestVehicleDependencyResolver()
    {
        var tree = new InMemoryScenarioTree();
        tree.Add("Consist/Vehicle/Vehicle.txt",
            "BveTs Vehicle 2.00:utf-8\n" +
            "PerformanceCurve = curves/performance.txt\n" +
            "Parameters = ../Parameters.txt\n" +
            "Panel = Panel/panel.cfg\n" +
            "Sound = Sound/Sound.cfg\n" +
            "MotorNoise = Motor/Motor.txt\n");
        tree.Add("Consist/Parameters.txt",
            "BveTs Vehicle Parameters 2.01:utf-8\n" +
            "[Cab]\nPowerNotchCount = 5\nBrakeNotchCount = 8\n" +
            "[Ecb]\nMaximumPressure = 440000\n");
        tree.Add("Consist/Vehicle/curves/performance.txt",
            "\uFEFF[Power]\nForce = power-force.csv\nCurrent = power-current.csv\n" +
            "[Brake]\nForce = brake-force.csv\nCurrent = brake-current.csv\n");
        string table = "BveTs Vehicle Performance Table 2.01:utf-8\n0,0\n50,100\n100,200\n";
        tree.Add("Consist/Vehicle/curves/power-force.csv", table);
        tree.Add("Consist/Vehicle/curves/power-current.csv", table);
        tree.Add("Consist/Vehicle/curves/brake-force.csv", table);
        tree.Add("Consist/Vehicle/curves/brake-current.csv", table);
        tree.Add("Consist/Vehicle/Panel/panel.cfg",
            "BveTs Instrument Panel 2.01:utf-8\n[This]\nResolution = 640, 480\n" +
            "DaytimeImage = background.png\n");
        tree.Add("Consist/Vehicle/Panel/background.png", "image placeholder");
        tree.Add("Consist/Vehicle/Sound/Sound.cfg", "[Run]\n0 = run.wav\n");
        tree.Add("Consist/Vehicle/Sound/run.wav", "audio placeholder");
        tree.Add("Consist/Vehicle/Motor/Motor.txt", "motor placeholder");

        BveVehicleDependencyResult loaded =
            BveVehicleDependencyResolver.Load(tree, "Consist/Vehicle/Vehicle.txt");
        Assert(loaded.HasValidVehicleHeader,
            "Vehicle dependency resolver did not parse the Vehicle 2.00 header");
        Assert(loaded.RequiredDependenciesResolved &&
            loaded.Parameters != null && loaded.PerformanceCurve != null,
            "Vehicle dependency resolver did not load required Parameters/PerformanceCurve files");
        Assert(loaded.References["Parameters"].ResolvedPath == "Consist/Parameters.txt" &&
            loaded.References["PerformanceCurve"].ResolvedPath ==
                "Consist/Vehicle/curves/performance.txt",
            "Vehicle references were not resolved relative to Vehicle.txt");
        Assert(loaded.References["Panel"].Exists &&
            loaded.References["Sound"].Exists &&
            loaded.References["MotorNoise"].Exists,
            "Optional Vehicle dependencies were not resolved");
        Assert(loaded.Performance != null &&
            loaded.Performance.Tables.ContainsKey("Power.Force") &&
            loaded.Performance.Tables.ContainsKey("Brake.Current"),
            "Vehicle dependency resolver did not follow performance table references");
        Assert(loaded.Panel2 != null && loaded.Panel2.IsValid,
            "Vehicle dependency resolver did not parse Panel2.cfg");
        Assert(loaded.Sound != null && loaded.Sound.Entries.Count == 1 &&
            loaded.Sound.Entries[0].Exists,
            "Vehicle dependency resolver did not resolve Sound.cfg audio references");

        tree.Add("Broken/Vehicle.txt",
            "BveTs Vehicle 2.00:utf-8\n" +
            "PerformanceCurve = missing/performance.txt\n" +
            "Parameters = missing/Parameters.txt\n");
        BveVehicleDependencyResult broken =
            BveVehicleDependencyResolver.Load(tree, "Broken/Vehicle.txt");
        Assert(broken.HasValidVehicleHeader && !broken.RequiredDependenciesResolved &&
            broken.Diagnostics.Count > 0,
            "Missing required Vehicle dependencies were not diagnosed");

        string bomlessVehicleText = "BveTs Vehicle 2.00:utf-8\n";
        byte[] bomlessVehicleBytes =
            System.Text.Encoding.Unicode.GetBytes(bomlessVehicleText);
        tree.AddBytes("Encoding/Vehicle.txt", bomlessVehicleBytes);
        BveVehicleDependencyResult bomlessVehicle =
            BveVehicleDependencyResolver.Load(tree, "Encoding/Vehicle.txt");
        Assert(bomlessVehicle.HasValidVehicleHeader,
            "BOM-less UTF-16 Vehicle.txt header was not recognized by the catalog resolver");
        BveVehicleFileDocument bomlessVehicleDocument =
            BveVehicleFileLoader.Load(tree, "Encoding/Vehicle.txt");
        Assert(bomlessVehicleDocument.Header == "BveTs Vehicle 2.00",
            "BOM-less UTF-16 Vehicle.txt header was not recognized by the launch loader");
    }

    private static void TestVehicleParametersParser()
    {
        BveVehicleParametersDocument parsed =
            BveVehicleParametersParser.Parse(
                "Vehicle/Parameters.txt",
                "BveTs Vehicle Parameters 2.01:shift_jis\n" +
                "# header comment\n" +
                "FirstCar = M\n" +
                "LoadCompensating = false\n" +
                "[Cab]\n" +
                "PowerNotchCount = 6\n" +
                "BrakeNotchCount = 7\n" +
                "HoldingSpeedNotchCount = 2\n" +
                "[Ecb]\n" +
                "MaximumPressure = 440000\n" +
                "[Dynamics]\n" +
                "MotorcarWeight = 40000\n" +
                "TrailerWeight = 35000\n" +
                "MotorcarCount = 4\n" +
                "TrailerCount = 2\n" +
                "MotorcarInertiaFactor = 0.12\n" +
                "TrailerInertiaFactor = 0.06\n" +
                "CarLength = 19.5\n" +
                "UnimplementedFutureKey = retained\n");
        Assert(parsed.Header == "BveTs Vehicle Parameters 2.01" &&
            parsed.EncodingName == "shift_jis",
            "Parameters header or encoding was not parsed");
        Assert(parsed.FirstCar == "M" && !parsed.LoadCompensating &&
            parsed.CabSection == "Cab" && parsed.BrakeSystemSection == "Ecb",
            "vehicle global/cab/brake parameters were not parsed");
        Assert(parsed.PowerNotchCount == 6 && parsed.BrakeNotchCount == 7 &&
            parsed.HoldingSpeedNotchCount == 2,
            "vehicle controller notch counts were not parsed");
        Assert(Math.Abs(parsed.TotalMassKg - 230000.0) < 1e-6 &&
            Math.Abs(parsed.CarLengthM - 19.5) < 1e-6,
            "vehicle Dynamics values or consist mass were not parsed");
        Assert(parsed.Sections["Dynamics"]["UnimplementedFutureKey"] == "retained",
            "unknown Dynamics value was not preserved");
        BveVehicleMotionConfig config;
        string diagnostic;
        Assert(parsed.TryCreateMotionConfig(out config, out diagnostic) &&
            Math.Abs(config.MassKg - 230000.0) < 1e-6 &&
            config.PowerNotchCount == 6 && config.BrakeNotchCount == 7 &&
            // Performance-table force is per motor car; the count must
            // reach the motion config or acceleration collapses.
            config.MotorcarCount == 4 &&
            diagnostic.Contains("抵抗係数"),
            "motion config adapter did not use parsed mass and notches");

        BveVehicleParametersDocument invalid =
            BveVehicleParametersParser.Parse(
                "Vehicle/InvalidParameters.txt",
                "BveTs Vehicle Parameters 2.01\n" +
                "FirstCar = X\n" +
                "LoadCompensating = maybe\n" +
                "[Cab]\nPowerNotchCount = -1\n" +
                "[OneLeverCab]\nBrakeNotchCount = 999\n" +
                "[Ecb]\n[Smee]\n" +
                "[Dynamics]\nMotorcarWeight = NaN\nMotorcarCount = 1000\n");
        Assert(invalid.Diagnostics.Count >= 6,
            "invalid vehicle parameter values or conflicting sections were not diagnosed");
    }

    private static void TestAirBrakePressureModel()
    {
        BveVehicleParametersDocument parsed =
            BveVehicleParametersParser.Parse(
                "Vehicle/AirBrakeParameters.txt",
                "BveTs Vehicle Parameters 2.01:utf-8\n" +
                "[Cab]\nBrakeNotchCount = 4\nPowerNotchCount = 5\n" +
                "[Smee]\nMaximumPressure = 450000\n" +
                "PressureRates = 0,0.25,0.5,0.75,1\n" +
                "SapBcRatio = 0.9\nSapBcOffset = 20000\n" +
                "BpInitialPressure = 500000\nLeverDelay = 0.3\n" +
                "[Sap]\nApplySpeed = 600\nReleaseSpeed = 700\nVolumeRatio = 15\n" +
                "[Bp]\nApplySpeed = 650\nReleaseSpeed = 750\n" +
                "RapidReleaseSpeed = 1100\nVolumeRatio = 16\n" +
                "[BcServo]\nApplySpeed = 800\nReleaseSpeed = 900\n" +
                "VolumeRatio = 18\nApplyStart = 10000\nApplyStop = 2000\n" +
                "ReleaseStart = 12000\nReleaseStop = 3000\n" +
                "[AirSupplement]\nMaximumPressure = 450000\n" +
                "InitialPressure = 40000\nRegenerationLimit = 5\nShoeFriction = 0.18\n" +
                "[Brake]\nPistonArea = 0.42\nShoeFriction = 0.26,0.01,0.025\n" +
                "[Compressor]\nLowerPressure = 700000\nUpperPressure = 800000\n" +
                "CompressionSpeed = 5000\n");
        Assert(parsed.AirBrakeConfiguration != null &&
            parsed.AirBrakeConfiguration.Type == BveAirBrakeType.Smee &&
            parsed.AirBrakeConfiguration.BrakeNotchCount == 4 &&
            parsed.AirBrakeConfiguration.PressureRates.Length == 5 &&
            Math.Abs(parsed.AirBrakeConfiguration.SapBcRatio - 0.9) < 1e-9 &&
            Math.Abs(parsed.AirBrakeConfiguration.SapApplySpeed - 600.0) < 1e-9 &&
            Math.Abs(parsed.AirBrakeConfiguration.BcVolumeRatio - 18.0) < 1e-9 &&
            parsed.AirBrakeConfiguration.BlendMode == BveAirBrakeBlendMode.AirSupplement &&
            Math.Abs(parsed.AirBrakeConfiguration.BrakePistonAreaM2 - 0.42) < 1e-9,
            "Vehicle Parameters did not produce the typed Smee/Sap/Bc/Compressor brake configuration");

        BveVehicleParametersDocument automatic =
            BveVehicleParametersParser.Parse(
                "Vehicle/ClParameters.txt",
                "BveTs Vehicle Parameters 2.01:utf-8\n" +
                "[Cab]\nBrakeNotchCount = 8\n" +
                "[Cl]\nMaximumPressure = 440000\nBpInitialPressure = 490000\n" +
                "[Er]\nApplySpeed = 500\nReleaseSpeed = 500\n" +
                "RapidReleaseSpeed = 1000\nVolumeRatio = 20\n" +
                "[Bp]\nApplySpeed = 500\nReleaseSpeed = 500\n" +
                "RapidReleaseSpeed = 1000\nVolumeRatio = 20\n" +
                "[Bc]\nApplySpeed = 500\nReleaseSpeed = 500\nVolumeRatio = 20\n" +
                "[Compressor]\nLowerPressure = 700000\nUpperPressure = 800000\n");
        Assert(automatic.AirBrakeConfiguration != null &&
            automatic.AirBrakeConfiguration.Type == BveAirBrakeType.Automatic &&
            automatic.AirBrakeConfiguration.HasBrakePipe &&
            automatic.AirBrakeConfiguration.HasEquilibriumReservoir &&
            !automatic.AirBrakeConfiguration.HasStraightAirPipe,
            "Cl brake parameters did not enable ER/BP and suppress SAP telemetry");

        BveVehicleParametersDocument invalidRates =
            BveVehicleParametersParser.Parse(
                "Vehicle/InvalidAirBrake.txt",
                "BveTs Vehicle Parameters 2.01:utf-8\n" +
                "[Cab]\nBrakeNotchCount = 4\n" +
                "[Ecb]\nPressureRates = 0,0.5,NaN,1\n" +
                "[Dynamics]\nMotorcarCount = 1\nTrailerCount = 0\n");
        Assert(invalidRates.AirBrakeConfiguration == null &&
            invalidRates.Diagnostics.Exists(delegate(string item)
            { return item.Contains("PressureRates"); }),
            "invalid BVE PressureRates were not rejected");

        BveVehicleParametersDocument incompatibleValve =
            BveVehicleParametersParser.Parse(
                "Vehicle/IncompatibleAirBrake.txt",
                "BveTs Vehicle Parameters 2.01:utf-8\n" +
                "[Cab]\nBrakeNotchCount = 8\n" +
                "[Ecb]\n" +
                "[Sap]\nApplySpeed = 500\n" +
                "[Dynamics]\nMotorcarCount = 1\nTrailerCount = 0\n");
        Assert(incompatibleValve.AirBrakeConfiguration == null &&
            incompatibleValve.Diagnostics.Exists(delegate(string item)
            { return item.Contains("[Sap]"); }),
            "an Ecb vehicle accepted the Smee-only SAP pressure valve");
        BveVehicleParametersDocument incompatibleReservoir =
            BveVehicleParametersParser.Parse(
                "Vehicle/IncompatibleReservoir.txt",
                "BveTs Vehicle Parameters 2.01:utf-8\n" +
                "[Cab]\nBrakeNotchCount = 8\n" +
                "[Smee]\n" +
                "[Er]\nApplySpeed = 500\n" +
                "[Dynamics]\nMotorcarCount = 1\nTrailerCount = 0\n");
        Assert(incompatibleReservoir.AirBrakeConfiguration == null &&
            incompatibleReservoir.Diagnostics.Exists(delegate(string item)
            { return item.Contains("[Er]"); }),
            "a Smee vehicle accepted the Cl-only equalizing reservoir valve");
        BveVehicleParametersDocument conflictingBrakeTypes =
            BveVehicleParametersParser.Parse(
                "Vehicle/ConflictingBrakeTypes.txt",
                "BveTs Vehicle Parameters 2.01:utf-8\n" +
                "[Cab]\nBrakeNotchCount = 8\n" +
                "[Ecb]\n[Smee]\n" +
                "[Dynamics]\nMotorcarCount = 1\nTrailerCount = 0\n");
        Assert(conflictingBrakeTypes.AirBrakeConfiguration == null,
            "conflicting Ecb and Smee brake sections produced an active pressure model");

        var ecb = new BveAirBrakeConfiguration
        {
            Type = BveAirBrakeType.Ecb,
            BrakeNotchCount = 4,
            MaximumPressurePa = 400000.0,
            LeverDelaySeconds = 0.0,
            PressureRates = new[] { 0.0, 0.25, 0.5, 0.75, 1.0 },
            BcApplySpeed = 1000.0,
            BcReleaseSpeed = 1000.0,
            BcApplyStartPa = 0.0,
            BcApplyStopPa = 0.0,
            BcReleaseStartPa = 0.0,
            BcReleaseStopPa = 0.0
        };
        Assert(ecb.IsValid(out string diagnostic),
            "valid Ecb pressure model configuration was rejected: " + diagnostic);
        BveAirBrakePressureState state =
            BveAirBrakeModel.CreateInitialState(ecb);
        BveAirBrakeStepResult step = null;
        for (int i = 0; i < 80; i++)
        {
            Assert(BveAirBrakeModel.TryStep(ecb, state, 4, false,
                0.0, 60.0, 10, 0.05,
                out BveAirBrakePressureState next, out step, out diagnostic),
                "Ecb apply step failed: " + diagnostic);
            state = next;
        }
        Assert(Math.Abs(state.BrakeCylinderPressurePa - 400000.0) < 1.0 &&
            state.MainReservoirPressurePa < 800000.0 &&
            step != null && step.PneumaticBrakeForceN > 100000.0,
            "Ecb brake handle did not raise BC pressure, consume MR air and create braking force");
        Assert(BveAirBrakeModel.TryGetPressureKPa(
            ecb, state, "bc", out double bcKPa) &&
            Math.Abs(bcKPa - 400.0) < 0.01 &&
            BveAirBrakeModel.TryGetPressureKPa(
                ecb, state, "mr", out double mrKPa) && mrKPa < 800.0 &&
            !BveAirBrakeModel.TryGetPressureKPa(
                ecb, state, "sap", out double inactiveSap),
            "Panel2 BC/MR pressure binding or inactive SAP detection failed");

        for (int i = 0; i < 80; i++)
        {
            Assert(BveAirBrakeModel.TryStep(ecb, state, 0, false,
                0.0, 60.0, 10, 0.05,
                out BveAirBrakePressureState next, out step, out diagnostic),
                "Ecb release step failed: " + diagnostic);
            state = next;
        }
        Assert(state.BrakeCylinderPressurePa < 1.0,
            "Ecb release command did not exhaust brake-cylinder pressure");

        ecb.BlendMode = BveAirBrakeBlendMode.AirSupplement;
        state = BveAirBrakeModel.CreateInitialState(ecb);
        double fullPneumaticForce = 400000.0 * ecb.BrakePistonAreaM2 *
            BveAirBrakeModel.CalculateShoeFriction(
                60.0, ecb.BrakeShoeFrictionA,
                ecb.BrakeShoeFrictionB, ecb.BrakeShoeFrictionC) * 10.0;
        for (int i = 0; i < 80; i++)
        {
            Assert(BveAirBrakeModel.TryStep(ecb, state, 4, false,
                fullPneumaticForce * 0.5, 60.0, 10, 0.05,
                out BveAirBrakePressureState next, out step, out diagnostic),
                "AirSupplement pressure step failed: " + diagnostic);
            state = next;
        }
        Assert(step.PneumaticBrakeForceN > 0.0 &&
            step.PneumaticBrakeForceN < fullPneumaticForce * 0.6,
            "AirSupplement did not reduce pneumatic force by the electric-brake contribution");

        var lowSpeedBlend = new BveAirBrakeConfiguration
        {
            Type = BveAirBrakeType.Ecb,
            BrakeNotchCount = 4,
            MaximumPressurePa = 400000.0,
            LeverDelaySeconds = 0.0,
            BlendMode = BveAirBrakeBlendMode.AirSupplement,
            BlendInitialPressurePa = 40000.0,
            AirSupplementShoeFriction = 0.18,
            RegenerationLimitKph = 5.0,
            BcApplySpeed = 1000.0,
            BcReleaseSpeed = 1000.0,
            BcApplyStartPa = 0.0,
            BcApplyStopPa = 0.0,
            BcReleaseStartPa = 0.0,
            BcReleaseStopPa = 0.0
        };
        state = BveAirBrakeModel.CreateInitialState(lowSpeedBlend);
        for (int i = 0; i < 80; i++)
        {
            Assert(BveAirBrakeModel.TryStep(lowSpeedBlend, state, 4, false,
                fullPneumaticForce * 0.5, 2.0, 10, 0.05,
                out BveAirBrakePressureState next, out step, out diagnostic),
                "AirSupplement low-speed fallback failed: " + diagnostic);
            state = next;
        }
        Assert(step.PneumaticBrakeForceN > fullPneumaticForce * 0.99,
            "AirSupplement incorrectly used electric blending below RegenerationLimit");

        var lockout = new BveAirBrakeConfiguration
        {
            Type = BveAirBrakeType.Ecb,
            BrakeNotchCount = 4,
            MaximumPressurePa = 400000.0,
            LeverDelaySeconds = 0.0,
            BlendMode = BveAirBrakeBlendMode.LockoutValve,
            BlendMaximumPressurePa = 400000.0,
            BlendInitialPressurePa = 40000.0,
            RegenerationLimitKph = 5.0,
            BcApplySpeed = 1000.0,
            BcReleaseSpeed = 1000.0,
            BcApplyStartPa = 0.0,
            BcApplyStopPa = 0.0,
            BcReleaseStartPa = 0.0,
            BcReleaseStopPa = 0.0
        };
        state = BveAirBrakeModel.CreateInitialState(lockout);
        for (int i = 0; i < 80; i++)
        {
            Assert(BveAirBrakeModel.TryStep(lockout, state, 4, false,
                100000.0, 40.0, 1, 0.05,
                out BveAirBrakePressureState next, out step, out diagnostic),
                "LockoutValve initial fill/blend step failed: " + diagnostic);
            state = next;
        }
        Assert(state.BrakeCylinderPressurePa > 39000.0 &&
            state.BrakeCylinderPressurePa < 50000.0,
            "LockoutValve did not hold initial pressure while electric brake covered demand");
        lockout.MaximumPressurePa = 600000.0;
        lockout.BlendMaximumPressurePa = 100000.0;
        state = BveAirBrakeModel.CreateInitialState(lockout);
        for (int i = 0; i < 80; i++)
        {
            Assert(BveAirBrakeModel.TryStep(lockout, state, 4, false,
                100000.0, 40.0, 1, 0.05,
                out BveAirBrakePressureState next, out step, out diagnostic),
                "LockoutValve excess-pressure step failed: " + diagnostic);
            state = next;
        }
        Assert(state.BrakeCylinderPressurePa > 290000.0,
            "LockoutValve did not add pneumatic pressure above its electric-brake pressure threshold");

        var smee = new BveAirBrakeConfiguration
        {
            Type = BveAirBrakeType.Smee,
            BrakeNotchCount = 4,
            MaximumPressurePa = 400000.0,
            SapBcOffsetPa = 20000.0,
            SapBcRatio = 0.9,
            LeverDelaySeconds = 0.0,
            SapApplySpeed = 1000.0,
            SapReleaseSpeed = 1000.0,
            BcApplySpeed = 1000.0,
            BcReleaseSpeed = 1000.0,
            BcApplyStartPa = 0.0,
            BcApplyStopPa = 0.0,
            BcReleaseStartPa = 0.0,
            BcReleaseStopPa = 0.0
        };
        state = BveAirBrakeModel.CreateInitialState(smee);
        smee.SapApplySpeed = 100.0;
        Assert(BveAirBrakeModel.TryStep(smee, state, 4, false,
            0.0, 20.0, 1, 0.05,
            out BveAirBrakePressureState firstSmeeStep,
            out step, out diagnostic) &&
            firstSmeeStep.StraightAirPipePressurePa > 0.0 &&
            firstSmeeStep.StraightAirPipePressurePa < smee.SapBcOffsetPa &&
            firstSmeeStep.BrakeCylinderPressurePa == 0.0,
            "Smee BC began applying before the measured SAP pressure crossed SapBcOffset");
        state = firstSmeeStep;
        smee.SapApplySpeed = 1000.0;
        for (int i = 0; i < 80; i++)
        {
            Assert(BveAirBrakeModel.TryStep(smee, state, 4, false,
                0.0, 20.0, 1, 0.05,
                out BveAirBrakePressureState next, out step, out diagnostic),
                "Smee pressure step failed: " + diagnostic);
            state = next;
        }
        Assert(state.StraightAirPipePressurePa > 399000.0 &&
            state.BrakeCylinderPressurePa > 340000.0 &&
            BveAirBrakeModel.TryGetPressureKPa(
                smee, state, "sap", out double sapKPa) &&
            sapKPa > 399.0 &&
            BveAirBrakeModel.TryGetPressureKPa(
                smee, state, "bp", out double smeeBpKPa) &&
            Math.Abs(smeeBpKPa - 490.0) < 0.01,
            "Smee did not connect SAP command, BC ratio and Bp initial pressure");

        var automaticConfig = new BveAirBrakeConfiguration
        {
            Type = BveAirBrakeType.Automatic,
            BrakeNotchCount = 4,
            MaximumPressurePa = 400000.0,
            BpInitialPressurePa = 500000.0,
            LeverDelaySeconds = 0.0,
            ErApplySpeed = 1000.0,
            ErReleaseSpeed = 1000.0,
            ErRapidReleaseSpeed = 1500.0,
            BpApplySpeed = 1000.0,
            BpReleaseSpeed = 1000.0,
            BpRapidReleaseSpeed = 1500.0,
            BcApplySpeed = 1000.0,
            BcReleaseSpeed = 1000.0,
            BcApplyStartPa = 0.0,
            BcApplyStopPa = 0.0,
            BcReleaseStartPa = 0.0,
            BcReleaseStopPa = 0.0
        };
        state = BveAirBrakeModel.CreateInitialState(automaticConfig);
        automaticConfig.BpReleaseSpeed = 100.0;
        Assert(BveAirBrakeModel.TryStep(automaticConfig, state, 4, false,
            0.0, 40.0, 1, 0.05,
            out BveAirBrakePressureState firstClStep,
            out step, out diagnostic) &&
            firstClStep.EquilibriumReservoirPressurePa <
                state.EquilibriumReservoirPressurePa &&
            firstClStep.BrakePipePressurePa < state.BrakePipePressurePa &&
            firstClStep.BrakeCylinderPressurePa < 10000.0,
            "Cl BC did not follow the measured BP reduction through the pressure regulator");
        state = firstClStep;
        automaticConfig.BpReleaseSpeed = 1000.0;
        for (int i = 0; i < 100; i++)
        {
            Assert(BveAirBrakeModel.TryStep(automaticConfig, state, 4, false,
                0.0, 40.0, 1, 0.05,
                out BveAirBrakePressureState next, out step, out diagnostic),
                "Cl brake-pipe application failed: " + diagnostic);
            state = next;
        }
        double erKPa = 0.0;
        double bpKPa = 0.0;
        double clBcKPa = 0.0;
        Assert(state.EquilibriumReservoirPressurePa < 110000.0 &&
            state.BrakePipePressurePa < 120000.0 &&
            state.BrakeCylinderPressurePa > 380000.0 &&
            BveAirBrakeModel.TryGetPressureKPa(
                automaticConfig, state, "er", out erKPa) &&
            BveAirBrakeModel.TryGetPressureKPa(
                automaticConfig, state, "bp", out bpKPa) &&
            BveAirBrakeModel.TryGetPressureKPa(
                automaticConfig, state, "bc", out clBcKPa),
            "Cl service command did not reduce ER/BP and apply BC pressure");
        for (int i = 0; i < 100; i++)
        {
            Assert(BveAirBrakeModel.TryStep(automaticConfig, state, 0, false,
                0.0, 40.0, 1, 0.05,
                out BveAirBrakePressureState next, out step, out diagnostic),
                "Cl brake-pipe release failed: " + diagnostic);
            state = next;
        }
        Assert(state.EquilibriumReservoirPressurePa > 490000.0 &&
            state.BrakePipePressurePa > 490000.0 &&
            state.BrakeCylinderPressurePa < 10000.0 &&
            Math.Abs(erKPa - 100.0) < 20.0 &&
            Math.Abs(bpKPa - 100.0) < 30.0 &&
            Math.Abs(clBcKPa - 400.0) < 30.0,
            "Cl release did not restore ER/BP and exhaust BC pressure");

        var delayed = new BveAirBrakeConfiguration
        {
            Type = BveAirBrakeType.Ecb,
            BrakeNotchCount = 4,
            MaximumPressurePa = 400000.0,
            LeverDelaySeconds = 0.2
        };
        state = BveAirBrakeModel.CreateInitialState(delayed);
        for (int i = 0; i < 3; i++)
        {
            Assert(BveAirBrakeModel.TryStep(delayed, state, 4, false,
                0.0, 0.0, 1, 0.05,
                out BveAirBrakePressureState next, out step, out diagnostic),
                "delayed brake command failed: " + diagnostic);
            state = next;
        }
        Assert(state.AppliedBrakeNotch == 0,
            "pneumatic brake lever delay applied before its configured time");
        Assert(BveAirBrakeModel.TryStep(delayed, state, 4, false,
            0.0, 0.0, 1, 0.05,
            out BveAirBrakePressureState delayedNext, out step, out diagnostic) &&
            delayedNext.AppliedBrakeNotch == 4,
            "pneumatic brake lever delay did not apply at its configured time");

        Assert(BveAirBrakeModel.CalculateShoeFriction(
            60.0, 0.26, 0.01, 0.025) > 0.0 &&
            Math.Abs(BveAirBrakeModel.CalculateShoeFriction(
                60.0, 0.26, 0.01, 0.025) - 0.1664) < 1e-9,
            "Vehicle Parameters shoe-friction curve was not evaluated correctly");
    }

    private static void TestAirBrakeConsistPressurePropagation()
    {
        var config = new BveAirBrakeConfiguration
        {
            Type = BveAirBrakeType.Smee,
            BrakeNotchCount = 4,
            MaximumPressurePa = 400000.0,
            SapBcOffsetPa = 10000.0,
            SapBcRatio = 1.0,
            LeverDelaySeconds = 0.0,
            SapApplySpeed = 1000.0,
            SapReleaseSpeed = 1000.0,
            BcApplySpeed = 1000.0,
            BcReleaseSpeed = 1000.0,
            BcApplyStartPa = 0.0,
            BcApplyStopPa = 0.0,
            BcReleaseStartPa = 0.0,
            BcReleaseStopPa = 0.0
        };
        BveAirBrakeConsistPressureState state =
            BveAirBrakeConsistModel.CreateInitialState(config, 4, 20.0, 100.0);
        Assert(state != null && state.Cars.Length == 4,
            "independent per-car pneumatic states were not created");

        BveAirBrakeConsistStepResult result = null;
        string diagnostic;
        for (int i = 0; i < 5; i++)
        {
            Assert(BveAirBrakeConsistModel.TryStep(
                config, state, 4, false, 0.0, 30.0, 0.05,
                out BveAirBrakeConsistPressureState next,
                out result, out diagnostic),
                "front-to-rear pressure command propagation failed: " + diagnostic);
            state = next;
        }

        Assert(state.Cars[0].StraightAirPipePressurePa > 0.0 &&
            state.Cars[3].StraightAirPipePressurePa == 0.0 &&
            result.MaximumCommandPropagationDelaySeconds > 0.59 &&
            result.MaximumCommandPropagationDelaySeconds < 0.61,
            "the rear car received a pneumatic brake command before its propagation delay");

        for (int i = 0; i < 20; i++)
        {
            Assert(BveAirBrakeConsistModel.TryStep(
                config, state, 4, false, 0.0, 30.0, 0.05,
                out BveAirBrakeConsistPressureState next,
                out result, out diagnostic),
                "rear-car pressure update failed: " + diagnostic);
            state = next;
        }
        Assert(state.Cars[3].StraightAirPipePressurePa > 0.0 &&
            state.Cars[0].BrakeCylinderPressurePa > 0.0 &&
            state.Cars[3].BrakeCylinderPressurePa > 0.0 &&
            result.TotalPneumaticBrakeForceN > 0.0 &&
            result.ActiveCarCount == 4,
            "independent car pressures did not produce summed consist braking force");

        Assert(BveAirBrakeConsistModel.TryGetCarPressureKPa(
            config, state, 3, "sap", out double tailSapKPa) &&
            tailSapKPa > 0.0 &&
            !BveAirBrakeConsistModel.TryGetCarPressureKPa(
                config, state, 4, "sap", out double invalidKPa),
            "per-car Panel2 pressure telemetry accepted an invalid car index");

        // An Ecb's electrical brake command is delivered to every car in the
        // same simulation tick rather than using the pneumatic line delay.
        var ecb = new BveAirBrakeConfiguration
        {
            Type = BveAirBrakeType.Ecb,
            BrakeNotchCount = 4,
            MaximumPressurePa = 400000.0,
            LeverDelaySeconds = 0.0,
            BcApplySpeed = 1000.0,
            BcApplyStartPa = 0.0,
            BcApplyStopPa = 0.0
        };
        state = BveAirBrakeConsistModel.CreateInitialState(ecb, 3, 20.0, 100.0);
        Assert(BveAirBrakeConsistModel.TryStep(
            ecb, state, 4, false, 0.0, 30.0, 0.05,
            out BveAirBrakeConsistPressureState ecbNext,
            out BveAirBrakeConsistStepResult ecbResult, out diagnostic) &&
            ecbNext.Cars[0].BrakeCylinderPressurePa > 0.0 &&
            ecbNext.Cars[2].BrakeCylinderPressurePa > 0.0 &&
            ecbResult.MaximumCommandPropagationDelaySeconds == 0.0,
            "Ecb electric brake command was incorrectly delayed along the pneumatic consist");
    }

    private static void TestAirBrakePerCarDistributorAndReservoirs()
    {
        var config = new BveAirBrakeConfiguration
        {
            Type = BveAirBrakeType.Automatic,
            BrakeNotchCount = 4,
            MaximumPressurePa = 400000.0,
            BpInitialPressurePa = 500000.0,
            LeverDelaySeconds = 0.0,
            ErApplySpeed = 1000.0,
            ErReleaseSpeed = 500.0,
            ErRapidReleaseSpeed = 1500.0,
            BpApplySpeed = 1000.0,
            BpReleaseSpeed = 1000.0,
            BpRapidReleaseSpeed = 1500.0,
            BcApplySpeed = 1000.0,
            BcReleaseSpeed = 1000.0,
            BcApplyStartPa = 0.0,
            BcApplyStopPa = 0.0,
            BcReleaseStartPa = 0.0,
            BcReleaseStopPa = 0.0
        };
        BveAirBrakeConsistPressureState state =
            BveAirBrakeConsistModel.CreateInitialState(
                config, 3, 20.0, 100.0);
        Assert(state != null &&
            Math.Abs(state.Cars[0].AuxiliaryReservoirPressurePa - 500000.0) < 1e-6 &&
            Math.Abs(state.Cars[1].EmergencyReservoirPressurePa - 500000.0) < 1e-6,
            "automatic brake did not initialize independent per-car reservoirs");

        BveAirBrakeConsistStepResult result = null;
        string diagnostic;
        for (int i = 0; i < 3; i++)
        {
            Assert(BveAirBrakeConsistModel.TryStep(
                config, state, 4, false, 0.0, 35.0, 0.05,
                out BveAirBrakeConsistPressureState next,
                out result, out diagnostic),
                "per-car distributor service application failed: " + diagnostic);
            state = next;
        }

        Assert(state.Cars[0].BrakePipePressurePa < 500000.0 &&
            state.Cars[0].DistributorBrakeDemandPressurePa > 0.0 &&
            state.Cars[0].BrakeCylinderPressurePa > 0.0 &&
            state.Cars[0].AuxiliaryReservoirPressurePa < 500000.0 &&
            Math.Abs(state.Cars[0].EmergencyReservoirPressurePa - 500000.0) < 1e-6,
            "service distributor did not draw air from the auxiliary reservoir");
        Assert(Math.Abs(state.Cars[2].BrakeCylinderPressurePa) < 1e-6 &&
            Math.Abs(state.Cars[2].AuxiliaryReservoirPressurePa - 500000.0) < 1e-6,
            "rear car distributor or auxiliary reservoir changed before BP command arrival");

        for (int i = 0; i < 12; i++)
        {
            Assert(BveAirBrakeConsistModel.TryStep(
                config, state, 4, false, 0.0, 35.0, 0.05,
                out BveAirBrakeConsistPressureState next,
                out result, out diagnostic),
                "per-car distributor propagation continuation failed: " + diagnostic);
            state = next;
        }
        Assert(state.Cars[2].BrakePipePressurePa < 500000.0 &&
            state.Cars[2].BrakeCylinderPressurePa > 0.0 &&
            state.Cars[2].AuxiliaryReservoirPressurePa < 500000.0,
            "tail car did not operate its own distributor and auxiliary reservoir");

        // Releasing the handle restores BP; the distributor vents BC and
        // replenishes each auxiliary reservoir independently.
        for (int i = 0; i < 80; i++)
        {
            Assert(BveAirBrakeConsistModel.TryStep(
                config, state, 0, false, 0.0, 20.0, 0.05,
                out BveAirBrakeConsistPressureState next,
                out result, out diagnostic),
                "per-car distributor release/recharge failed: " + diagnostic);
            state = next;
        }
        Assert(state.Cars[0].BrakeCylinderPressurePa < 10000.0 &&
            state.Cars[2].BrakeCylinderPressurePa < 10000.0 &&
            state.Cars[0].AuxiliaryReservoirPressurePa >
                state.Cars[0].BrakeCylinderPressurePa,
            "distributor did not release BC or begin auxiliary reservoir recharge");

        // A fresh emergency command uses the separate emergency reservoir.
        state = BveAirBrakeConsistModel.CreateInitialState(
            config, 2, 20.0, 100.0);
        double initialEmergencyReservoir =
            state.Cars[0].EmergencyReservoirPressurePa;
        for (int i = 0; i < 60; i++)
        {
            Assert(BveAirBrakeConsistModel.TryStep(
                config, state, 4, true, 0.0, 50.0, 0.05,
                out BveAirBrakeConsistPressureState next,
                out result, out diagnostic),
                "emergency distributor application failed: " + diagnostic);
            state = next;
        }
        Assert(state.Cars[0].DistributorEmergencyActive &&
            state.Cars[0].EmergencyReservoirPressurePa <
                initialEmergencyReservoir &&
            state.Cars[0].BrakeCylinderPressurePa > 300000.0,
            "emergency brake did not use the car's separate emergency reservoir");

        // The consist model copies every car state before advancing the next
        // tick. An emergency-valve latch and its reset timer must survive that
        // copy; otherwise the safety valve can silently unlatch between ticks.
        config.EmergencyValveResetDelaySeconds = 2.0;
        state = BveAirBrakeConsistModel.CreateInitialState(
            config, 2, 20.0, 100.0);
        state.Cars[0].EmergencyValveLatched = true;
        state.Cars[0].EmergencyValveResetElapsedSeconds = 0.4;
        state.Cars[0].BrakePipePressurePa =
            config.BpInitialPressurePa *
            config.EmergencyValveResetPressureRatio;
        state.Cars[1].EmergencyValveLatched = false;
        Assert(BveAirBrakeConsistModel.TryStep(
            config, state, 0, false, 0.0, 0.0, 0.05,
            out BveAirBrakeConsistPressureState copiedNext,
            out result, out diagnostic),
            "emergency-valve state-copy regression step failed: " + diagnostic);
        Assert(copiedNext.Cars[0].EmergencyValveLatched &&
            Math.Abs(copiedNext.Cars[0].EmergencyValveResetElapsedSeconds -
                0.45) < 1e-6 &&
            !copiedNext.Cars[1].EmergencyValveLatched,
            "per-car emergency-valve latch or reset timer was lost during state copy");
    }

    private static void TestAirBrakePerCarForceAndMassCoupling()
    {
        const string parametersText =
            "BveTs Vehicle Parameters 2.01:utf-8\n" +
            "FirstCar = M\n" +
            "[Cab]\nPowerNotchCount = 5\nBrakeNotchCount = 2\n" +
            "[Ecb]\nMaximumPressure = 400000\nLeverDelay = 0\n" +
            "[Brake]\nPistonArea = 0.4\n" +
            "ShoeFriction = 0.26,0.01,0.025\n" +
            "[Dynamics]\nMotorcarWeight = 40000\nTrailerWeight = 20000\n" +
            "MotorcarCount = 1\nTrailerCount = 1\n" +
            "MotorcarInertiaFactor = 0.1\nTrailerInertiaFactor = 0.05\n" +
            "CarLength = 20\n";
        BveVehicleParametersDocument parameters =
            BveVehicleParametersParser.Parse(
                "Vehicle/PerCarBrakeParameters.txt", parametersText);
        BveVehicleConsistLayout layout;
        string diagnostic;
        Assert(BveVehicleConsistLayout.TryCreate(
            parameters, out layout, out diagnostic),
            "per-car brake test could not build an M/T consist: " + diagnostic);
        Assert(layout.Cars.Count == 2 &&
            Math.Abs(layout.Cars[0].EffectiveInertialMassKg - 44000.0) < 1e-6 &&
            Math.Abs(layout.Cars[1].EffectiveInertialMassKg - 21000.0) < 1e-6 &&
            Math.Abs(layout.EffectiveInertialMassKg - 65000.0) < 1e-6,
            "M/T brake mass did not include each car's inertia factor");

        Assert(parameters.TryCreateMotionConfig(
            out BveVehicleMotionConfig parsedMotionConfig, out diagnostic) &&
            Math.Abs(parsedMotionConfig.MassKg - 60000.0) < 1e-6,
            "Parameters motion config did not preserve the documented physical consist mass");

        var ecb = new BveAirBrakeConfiguration
        {
            Type = BveAirBrakeType.Ecb,
            BrakeNotchCount = 2,
            MaximumPressurePa = 400000.0,
            LeverDelaySeconds = 0.0,
            BrakePistonAreaM2 = 0.4,
            BrakeShoeFrictionA = 0.26,
            BrakeShoeFrictionB = 0.01,
            BrakeShoeFrictionC = 0.025,
            BcApplySpeed = 1000.0,
            BcReleaseSpeed = 1000.0,
            BcApplyStartPa = 1000000.0,
            BcApplyStopPa = 0.0,
            BcReleaseStartPa = 1000000.0,
            BcReleaseStopPa = 0.0
        };
        BveAirBrakeConsistPressureState state =
            BveAirBrakeConsistModel.CreateInitialState(
                ecb, layout.Cars.Count, layout.CarLengthM, 180.0);
        Assert(state != null, "per-car Ecb pressure states could not be initialized");
        state.Cars[0].BrakeCylinderPressurePa = 100000.0;
        state.Cars[1].BrakeCylinderPressurePa = 200000.0;

        Assert(BveAirBrakeConsistModel.TryStep(
            ecb, state, 0, false, 0.0, 60.0, 0.05, layout,
            out BveAirBrakeConsistPressureState next,
            out BveAirBrakeConsistStepResult result, out diagnostic),
            "per-car Ecb force calculation failed: " + diagnostic);

        double friction = BveAirBrakeModel.CalculateShoeFriction(
            60.0, 0.26, 0.01, 0.025);
        double expectedMotorForce = 100000.0 * 0.4 * friction;
        double expectedTrailerForce = 200000.0 * 0.4 * friction;
        Assert(Math.Abs(result.Cars[0].BrakeCylinderPressurePa - 100000.0) < 1e-6 &&
            Math.Abs(result.Cars[1].BrakeCylinderPressurePa - 200000.0) < 1e-6 &&
            Math.Abs(result.Cars[0].PneumaticBrakeForceN - expectedMotorForce) < 1e-6 &&
            Math.Abs(result.Cars[1].PneumaticBrakeForceN - expectedTrailerForce) < 1e-6,
            "per-car brake force was not calculated from each car's measured BC pressure");
        Assert(Math.Abs(result.Cars[0].BrakeDecelerationMps2 -
                expectedMotorForce / 44000.0) < 1e-9 &&
            Math.Abs(result.Cars[1].BrakeDecelerationMps2 -
                expectedTrailerForce / 21000.0) < 1e-9 &&
            result.Cars[1].BrakeDecelerationMps2 >
                result.Cars[0].BrakeDecelerationMps2,
            "per-car brake deceleration did not reflect the actual car mass");
        Assert(Math.Abs(result.TotalPneumaticBrakeForceN -
                expectedMotorForce - expectedTrailerForce) < 1e-6 &&
            Math.Abs(result.TotalEffectiveInertialMassKg - 65000.0) < 1e-6 &&
            Math.Abs(result.EquivalentBrakeDecelerationMps2 -
                (expectedMotorForce + expectedTrailerForce) / 65000.0) < 1e-9,
            "aggregate brake force or equivalent deceleration did not match the per-car sum");

        var smee = new BveAirBrakeConfiguration
        {
            Type = BveAirBrakeType.Smee,
            BrakeNotchCount = 2,
            MaximumPressurePa = 200000.0,
            SapBcRatio = 1.0,
            SapBcOffsetPa = 0.0,
            LeverDelaySeconds = 0.0,
            SapApplySpeed = 1000.0,
            SapReleaseSpeed = 1000.0,
            BcApplySpeed = 1000.0,
            BcReleaseSpeed = 1000.0,
            BcApplyStartPa = 0.0,
            BcApplyStopPa = 0.0,
            BcReleaseStartPa = 0.0,
            BcReleaseStopPa = 0.0,
            BlendMode = BveAirBrakeBlendMode.AirSupplement,
            BlendMaximumPressurePa = 200000.0,
            BlendInitialPressurePa = 0.0,
            RegenerationLimitKph = 5.0,
            AirSupplementShoeFriction = 0.18,
            BrakePistonAreaM2 = 0.4
        };
        state = BveAirBrakeConsistModel.CreateInitialState(
            smee, layout.Cars.Count, layout.CarLengthM, 180.0);
        Assert(state != null, "per-car Smee pressure states could not be initialized");
        for (int i = 0; i < 30; i++)
        {
            Assert(BveAirBrakeConsistModel.TryStep(
                smee, state, 2, false, 1000.0, 60.0, 0.05, layout,
                out BveAirBrakeConsistPressureState smeeNext,
                out result, out diagnostic),
                "M-car-only electric brake blending failed: " + diagnostic);
            state = smeeNext;
        }
        // Blending is a consist-wide BC command: the trailer receives
        // the same reduced BC target as the motor car (previously it
        // stayed at full pressure on top of the electric brake), while
        // the electric force itself is still assigned to motor cars.
        Assert(result.Cars[0].ElectricBrakeForceN > 999.0 &&
            result.Cars[1].ElectricBrakeForceN < 1e-9 &&
            Math.Abs(state.Cars[0].BrakeCylinderPressurePa -
                state.Cars[1].BrakeCylinderPressurePa) < 1.0 &&
            state.Cars[1].BrakeCylinderPressurePa < 200000.0 &&
            Math.Abs(result.Cars[0].BrakePistonAreaM2 - 0.4) < 1e-9 &&
            result.Cars[0].ShoeFrictionCoefficient > 0.0,
            "electric-brake blending was not applied consist-wide or did not reduce the BC target");
        double expectedCombinedBrakeForce =
            result.TotalPneumaticBrakeForceN +
            result.TotalElectricBrakeForceN;
        Assert(Math.Abs(result.TotalElectricBrakeForceN - 1000.0) < 1e-6 &&
            Math.Abs(result.TotalBrakeForceN - expectedCombinedBrakeForce) < 1e-6 &&
            Math.Abs(result.Cars[0].ElectricBrakeForceN +
                result.Cars[1].ElectricBrakeForceN -
                result.TotalElectricBrakeForceN) < 1e-6 &&
            Math.Abs(result.EquivalentTotalBrakeDecelerationMps2 -
                expectedCombinedBrakeForce / 65000.0) < 1e-9 &&
            Math.Abs(result.Cars[0].TotalBrakeDecelerationMps2 -
                (result.Cars[0].PerCarPneumaticBrakeForceN + 1000.0) /
                    44000.0) < 1e-9 &&
            Math.Abs(result.Cars[1].TotalBrakeDecelerationMps2 -
                result.Cars[1].PerCarPneumaticBrakeForceN / 21000.0) < 1e-9,
            "combined electric/pneumatic brake force telemetry did not match the per-car force sum");

        var vehicleController = new BveVehicleRuntimeController();
        var railStates = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 100.0 }
        };
        BveTrackRailGeometry rail;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, railStates, 10.0, out rail),
            "per-car brake controller reference rail could not be built");
        Assert(vehicleController.Initialize(
            new UnityEngine.GameObject("Per-car brake mass test"),
            rail, 0.0, new BveVehicleMotionConfig()),
            "per-car brake controller initialization failed");
        vehicleController.SetConsistLayout(layout);
        Assert(Math.Abs(vehicleController.MotionConfig.MassKg - 65000.0) < 1e-6,
            "vehicle motion model was not synchronized with consist effective inertial mass");
    }

    private static void TestAirBrakeShoeFrictionNumericalStability()
    {
        const double a = 0.26;
        const double b = 0.01;
        const double c = 0.025;
        double atZero = BveAirBrakeModel.CalculateShoeFriction(0.0, a, b, c);
        double atOne = BveAirBrakeModel.CalculateShoeFriction(1.0, a, b, c);
        double atSixty = BveAirBrakeModel.CalculateShoeFriction(60.0, a, b, c);
        double expectedSixty = a * (1.0 + b * 60.0) / (1.0 + c * 60.0);
        double atExtremeFiniteSpeed = BveAirBrakeModel.CalculateShoeFriction(
            1.0e308, a, b, c);

        Assert(Math.Abs(atZero - a) < 1e-12,
            "shoe friction at standstill did not equal coefficient A");
        Assert(Math.Abs(atOne - a * (1.0 + b) / (1.0 + c)) < 1e-12,
            "shoe friction changed at the direct/scaled calculation boundary");
        Assert(Math.Abs(atSixty - expectedSixty) < 1e-12,
            "shoe friction did not follow the BVE speed-dependent coefficient curve");
        Assert(!double.IsNaN(atExtremeFiniteSpeed) &&
            !double.IsInfinity(atExtremeFiniteSpeed) &&
            Math.Abs(atExtremeFiniteSpeed - (a * b / c)) < 1e-12,
            "shoe friction overflowed for an extreme but finite speed input");
        Assert(BveAirBrakeModel.CalculateShoeFriction(
                double.NaN, a, b, c) == 0.0 &&
            BveAirBrakeModel.CalculateShoeFriction(
                double.PositiveInfinity, a, b, c) == 0.0,
            "shoe friction accepted non-finite speed input");
    }

    private static void TestAirBrakePressureWaveLeakAndEmergencyValve()
    {
        var config = new BveAirBrakeConfiguration
        {
            Type = BveAirBrakeType.Automatic,
            BrakeNotchCount = 4,
            MaximumPressurePa = 400000.0,
            BpInitialPressurePa = 500000.0,
            LeverDelaySeconds = 0.0,
            ErApplySpeed = 1000.0,
            ErReleaseSpeed = 500.0,
            ErRapidReleaseSpeed = 1500.0,
            BpApplySpeed = 1500.0,
            BpReleaseSpeed = 500.0,
            BpRapidReleaseSpeed = 2000.0,
            BcApplySpeed = 1000.0,
            BcReleaseSpeed = 1000.0,
            BcApplyStartPa = 0.0,
            BcApplyStopPa = 0.0,
            BcReleaseStartPa = 0.0,
            BcReleaseStopPa = 0.0
        };
        BveAirBrakeConsistPressureState state =
            BveAirBrakeConsistModel.CreateInitialState(
                config, 3, 20.0, 100.0);
        Assert(state != null && state.BrakePipePressureWaves.Count == 1,
            "the brake pipe did not create an initial charged-pressure wave");

        BveAirBrakeConsistStepResult result = null;
        string diagnostic;
        for (int i = 0; i < 3; i++)
        {
            Assert(BveAirBrakeConsistModel.TryStep(
                config, state, 4, false, 0.0, 40.0, 0.05,
                out BveAirBrakeConsistPressureState next,
                out result, out diagnostic),
                "leading brake-pipe wave generation failed: " + diagnostic);
            state = next;
        }
        Assert(state.Cars[0].BrakePipePressurePa < config.BpInitialPressurePa &&
            state.Cars[2].BrakePipePressurePa == config.BpInitialPressurePa &&
            !state.Cars[0].EmergencyValveLatched,
            "service brake-pipe pressure wave reached the tail too early or falsely triggered emergency");

        for (int i = 0; i < 15; i++)
        {
            Assert(BveAirBrakeConsistModel.TryStep(
                config, state, 4, false, 0.0, 40.0, 0.05,
                out BveAirBrakeConsistPressureState next,
                out result, out diagnostic),
                "brake-pipe wave propagation failed: " + diagnostic);
            state = next;
        }
        Assert(state.Cars[2].BrakePipePressurePa < config.BpInitialPressurePa &&
            state.Cars[2].BrakeCylinderPressurePa > 0.0 &&
            result.TotalPneumaticBrakeForceN > 0.0,
            "tail car did not react after the brake-pipe pressure wave arrived");

        // A small leak is modeled as a continuous pressure loss and is
        // deliberately below the emergency-valve threshold.
        var leakConfig = new BveAirBrakeConfiguration
        {
            Type = BveAirBrakeType.Automatic,
            BrakeNotchCount = 4,
            BpInitialPressurePa = 500000.0,
            BrakePipeLeakRatePaPerSecond = 10000.0,
            EmergencyValveTriggerRatePaPerSecond = 1000000.0,
            EmergencyValveMinimumDropPa = 45000.0
        };
        state = BveAirBrakeConsistModel.CreateInitialState(
            leakConfig, 1, 20.0, 100.0);
        Assert(BveAirBrakeConsistModel.TryStep(
            leakConfig, state, 0, false, 0.0, 0.0, 0.05,
            out BveAirBrakeConsistPressureState leakNext,
            out result, out diagnostic),
            "brake-pipe leak step failed: " + diagnostic);
        Assert(leakNext.Cars[0].BrakePipePressurePa <
            leakConfig.BpInitialPressurePa &&
            !leakNext.Cars[0].EmergencyValveLatched,
            "small brake-pipe leak did not lower pressure without emergency activation");

        // A sufficiently rapid BP reduction automatically opens the local
        // emergency valve. The rear car only opens after the wave reaches it.
        state = BveAirBrakeConsistModel.CreateInitialState(
            config, 3, 20.0, 100.0);
        for (int i = 0; i < 4; i++)
        {
            Assert(BveAirBrakeConsistModel.TryStep(
                config, state, 4, true, 0.0, 50.0, 0.05,
                out BveAirBrakeConsistPressureState next,
                out result, out diagnostic),
                "emergency BP wave generation failed: " + diagnostic);
            state = next;
        }
        Assert(state.Cars[0].EmergencyValveLatched &&
            state.Cars[0].DistributorEmergencyActive &&
            !state.Cars[2].EmergencyValveLatched,
            "emergency valve did not trigger locally at the train head before the tail");

        for (int i = 0; i < 12; i++)
        {
            Assert(BveAirBrakeConsistModel.TryStep(
                config, state, 4, true, 0.0, 50.0, 0.05,
                out BveAirBrakeConsistPressureState next,
                out result, out diagnostic),
                "emergency pressure wave delivery failed: " + diagnostic);
            state = next;
        }
        Assert(state.Cars[2].EmergencyValveLatched &&
            state.Cars[2].EmergencyReservoirPressurePa <
                config.BpInitialPressurePa &&
            state.Cars[2].BrakeCylinderPressurePa > 0.0,
            "tail car did not open its emergency valve and use its emergency reservoir");

        // Invalid pressure-wave history is rejected instead of crashing
        // during binary-search lookup.
        state.BrakePipePressureWaves[0].BrakePipePressurePa = double.NaN;
        Assert(!BveAirBrakeConsistModel.TryStep(
            config, state, 4, true, 0.0, 50.0, 0.05,
            out BveAirBrakeConsistPressureState invalidNext,
            out result, out diagnostic) && !string.IsNullOrEmpty(diagnostic),
            "invalid pressure-wave history was accepted");
    }

    private static void TestVehicleControllerPneumaticIntegration()
    {
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 100.0 },
            new BveRailState { TrackPosition = 200.0 }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, states, 10.0, out geometry),
            "air-brake controller reference rail was rejected");

        var vehicleObject = new UnityEngine.GameObject("Air Brake Vehicle");
        var controller = new BveVehicleRuntimeController();
        var motionConfig = new BveVehicleMotionConfig
        {
            MassKg = 30000.0,
            PowerNotchCount = 5,
            BrakeNotchCount = 8
        };
        Assert(controller.Initialize(vehicleObject, geometry, 100.0, motionConfig),
            "air-brake vehicle controller initialization failed");

        var airBrake = new BveAirBrakeConfiguration
        {
            Type = BveAirBrakeType.Ecb,
            BrakeNotchCount = 8,
            MaximumPressurePa = 440000.0,
            LeverDelaySeconds = 0.0,
            BcApplySpeed = 1000.0,
            BcReleaseSpeed = 1000.0,
            BcApplyStartPa = 0.0,
            BcApplyStopPa = 0.0,
            BcReleaseStartPa = 0.0,
            BcReleaseStopPa = 0.0
        };
        string diagnostic;
        var performance = new BveVehiclePerformanceLoader.Result();
        performance.Tables.Add("Power.Force",
            CreateRuntimeTestTable(60000.0, 60000.0));
        performance.Tables.Add("Power.Current",
            CreateRuntimeTestTable(300.0, 300.0));
        performance.Tables.Add("Brake.Force",
            CreateRuntimeTestTable(0.0, 0.0));
        performance.Tables.Add("Brake.Current",
            CreateRuntimeTestTable(0.0, 0.0));
        Assert(controller.ConfigurePerformance(performance,
                out diagnostic),
            "air-brake test performance rejected: " + diagnostic);
        Assert(controller.ConfigureAirBrakeSystem(
            airBrake, 1, out diagnostic),
            "vehicle controller rejected a valid pneumatic brake system: " + diagnostic);
        controller.SetController(5, 0, 1);
        for (int i = 0; i < 20; i++)
            Assert(controller.Step(0.05, out diagnostic),
                "air-brake integration acceleration step failed: " + diagnostic);
        double speedBeforeBrake = controller.MotionState.SpeedMps;
        Assert(speedBeforeBrake > 0.5,
            "vehicle did not accelerate before the pneumatic braking test");

        controller.SetController(0, 8, 1);
        for (int i = 0; i < 60; i++)
            Assert(controller.Step(0.05, out diagnostic),
                "pneumatic braking motion step failed: " + diagnostic);
        Assert(controller.MotionState.SpeedMps < speedBeforeBrake &&
            controller.PneumaticBrakeForceN > 1000.0 &&
            controller.TryGetAirBrakePressureKPa("bc", out double cylinderKPa) &&
            cylinderKPa > 0.0 &&
            controller.TryGetAirBrakePressureKPa("mr", out double reservoirKPa) &&
            reservoirKPa < 800.0,
            "pneumatic BC pressure did not feed braking force and the vehicle's motion step");
        Assert(!controller.TryGetAirBrakePressureKPa("sap", out double inactiveSap),
            "Ecb exposed an inactive straight-air pipe as live telemetry");
    }

    private static void TestVehicleConsistLayout()
    {
        BveVehicleParametersDocument parameters =
            BveVehicleParametersParser.Parse(
                "Vehicle/Parameters.txt",
                "BveTs Vehicle Parameters 2.01:utf-8\n" +
                "FirstCar = M\n" +
                "[Cab]\nPowerNotchCount = 5\nBrakeNotchCount = 8\n" +
                "[Ecb]\n" +
                "[Dynamics]\n" +
                "MotorcarWeight = 40000\nTrailerWeight = 35000\n" +
                "MotorcarCount = 4\nTrailerCount = 2\n" +
                "MotorcarInertiaFactor = 0.12\nTrailerInertiaFactor = 0.06\n" +
                "CarLength = 19.5\n");
        BveVehicleConsistLayout layout;
        string diagnostic;
        Assert(BveVehicleConsistLayout.TryCreate(
            parameters, out layout, out diagnostic),
            "valid Dynamics parameters could not create a consist layout: " + diagnostic);
        Assert(layout.Cars.Count == 6 &&
            layout.Cars[0].IsMotorcar &&
            layout.Cars.FindAll(car => car.IsMotorcar).Count == 4 &&
            layout.Cars.FindAll(car => !car.IsMotorcar).Count == 2,
            "consist layout did not preserve FirstCar and M/T counts");
        Assert(Math.Abs(layout.TotalMassKg - 230000.0) < 1e-6 &&
            Math.Abs(layout.EffectiveInertialMassKg -
                (4.0 * 40000.0 * 1.12 + 2.0 * 35000.0 * 1.06)) < 1e-6,
            "per-car mass or inertia summary was incorrect");
        Assert(Math.Abs(layout.Cars[0].CenterOffsetFromConsistCenterM -
                48.75) < 1e-6 &&
            Math.Abs(layout.Cars[5].CenterOffsetFromConsistCenterM +
                48.75) < 1e-6 &&
            Math.Abs(layout.Cars[0].RearCouplerOffsetM -
                layout.Cars[1].FrontCouplerOffsetM) < 1e-6,
            "car centers or adjacent coupler positions were incorrect");
        Assert(layout.IsCarOrderEstimated &&
            layout.CarOrderDescription.Contains("仮配置"),
            "estimated formation order was not disclosed");

        parameters.FirstCar = "T";
        Assert(BveVehicleConsistLayout.TryCreate(
            parameters, out layout, out diagnostic) &&
            !layout.Cars[0].IsMotorcar,
            "trailer-first consist was not preserved");

        parameters.FirstCar = "M";
        parameters.MotorcarCount = 0;
        Assert(!BveVehicleConsistLayout.TryCreate(
            parameters, out layout, out diagnostic) && layout == null,
            "inconsistent FirstCar/MotorcarCount was accepted");
    }

    private static void TestVehicleParametersLoader()
    {
        var tree = new InMemoryScenarioTree();
        tree.Add("Sample/Vehicle/Parameters.txt",
            "BveTs Vehicle Parameters 2.01:utf-8\n" +
            "FirstCar = T\n" +
            "[OneLeverCab]\nPowerNotchCount = 5\nBrakeNotchCount = 8\n" +
            "[Cl]\n" +
            "[Dynamics]\nMotorcarWeight = 30000\nTrailerWeight = 32000\n" +
            "MotorcarCount = 2\nTrailerCount = 3\n");
        BveVehicleParametersDocument loaded =
            BveVehicleParametersLoader.Load(tree, "Sample/Vehicle/Parameters.txt");
        Assert(loaded.CabSection == "OneLeverCab" &&
            loaded.BrakeSystemSection == "Cl" &&
            Math.Abs(loaded.TotalMassKg - 156000.0) < 1e-6,
            "Parameters loader did not parse the attached Scenarios file");

        tree.Add("Sample/Vehicle/InvalidHeader.txt",
            "BveTs Vehicle Parameters 9.99:utf-8\n");
        BveVehicleParametersDocument invalid =
            BveVehicleParametersLoader.Load(tree, "Sample/Vehicle/InvalidHeader.txt");
        Assert(invalid.Diagnostics.Count > 0 && invalid.Header == null,
            "unsupported Parameters header was accepted");
    }

    private static void TestVehiclePerformanceFileParser()
    {
        BveVehiclePerformanceFile parsed =
            BveVehiclePerformanceFileParser.Parse(
                "Vehicle/Performance/curve.txt",
                "# BVE vehicle performance file\n" +
                "[Power]\nForce = power/force.csv\n" +
                "Current = power/current.csv\n" +
                "MaxForce = power/max-force.csv\n" +
                "[Brake]\nForce = brake/force.csv\n" +
                "Current = brake/current.csv\n" +
                "Params = brake/params.csv\n");
        Assert(parsed.GetPath("Power", "Force") == "power/force.csv" &&
            parsed.GetPath("Power", "MaxForce") == "power/max-force.csv" &&
            parsed.GetPath("Brake", "Params") == "brake/params.csv",
            "performance file section references were not parsed");
        Assert(parsed.Diagnostics.Count == 0,
            "valid performance file produced diagnostics");

        BveVehiclePerformanceFile invalid =
            BveVehiclePerformanceFileParser.Parse(
                "Vehicle/Performance/invalid.txt",
                "[Power]\nForce = force.csv\nForce = duplicate.csv\n" +
                "[Unknown]\nFuture = keep.txt\n[Brake]\nCurrent = current.csv\n");
        Assert(invalid.Diagnostics.Count >= 3 &&
            invalid.GetPath("Unknown", "Future") == "keep.txt",
            "duplicate or unknown performance entries were not handled safely");
    }

    private static void TestVehiclePerformanceTableParser()
    {
        BveVehiclePerformanceTable table =
            BveVehiclePerformanceTableParser.Parse(
                "Vehicle/force.csv",
                "BveTs Vehicle Performance Table 2.01:utf-8\n" +
                "# speed, curve 1, curve 2\n" +
                "0,100000,80000\n" +
                "50,75000,60000\n" +
                "100,50000,40000\n");
        Assert(table.Rows.Count == 3 && table.CurveCount == 2,
            "performance table rows or curve columns were not parsed");
        double value;
        string diagnostic;
        Assert(table.TrySample(25.0, 0, out value, out diagnostic) &&
            Math.Abs(value - 87500.0) < 1e-6,
            "performance table linear interpolation failed");
        Assert(table.TrySample(50.0, 1, out value, out diagnostic) &&
            Math.Abs(value - 60000.0) < 1e-6,
            "performance table curve selection failed");
        Assert(table.TrySample(100.0, 0, out value, out diagnostic) &&
            Math.Abs(value - 50000.0) < 1e-6,
            "performance table final-row sample failed");
        // Beyond the final row a multi-row table contributes zero
        // (unified rule; no estimated taper).
        Assert(table.TrySample(103.0, 0, out value, out diagnostic) &&
            value == 0.0,
            "performance table did not zero above its maximum speed");
        Assert(table.TrySample(106.0, 0, out value, out diagnostic) &&
            Math.Abs(value) < 1e-6,
            "performance table taper did not reach zero 6 km/h above its maximum speed");
        Assert(table.TrySample(150.0, 0, out value, out diagnostic) &&
            Math.Abs(value) < 1e-6,
            "performance table held its final row far above maximum speed");

        BveVehiclePerformanceTable invalid =
            BveVehiclePerformanceTableParser.Parse(
                "Vehicle/invalid.csv",
                "BveTs Vehicle Performance Table 2.01\n" +
                "0,100\n50,90\n40,80\n100,NaN\n");
        Assert(invalid.Diagnostics.Count >= 2,
            "descending speeds or non-finite table values were not rejected");

        // Measured in the Osaka Monorail pack: 1.00 tables with CSV padding
        // commas after the encoding declaration.
        BveVehiclePerformanceTable legacy =
            BveVehiclePerformanceTableParser.Parse(
                "Vehicle/legacy.csv",
                "BveTs Vehicle Performance Table 1.00:Shift_JIS,,,,,,,,\n" +
                "0,100\n50,90\n100,80\n");
        Assert(legacy.Rows.Count == 3 && legacy.Diagnostics.Count == 0 &&
            legacy.EncodingName == "Shift_JIS",
            "legacy 1.00 performance table was rejected: " +
            string.Join(" | ", legacy.Diagnostics.ToArray()));
        BveVehiclePerformanceTable unknown =
            BveVehiclePerformanceTableParser.Parse(
                "Vehicle/unknown.csv",
                "BveTs Vehicle Performance Table 9.99:utf-8\n0,100\n");
        Assert(unknown.Rows.Count == 0 && unknown.Diagnostics.Count == 1 &&
            unknown.Diagnostics[0].Contains("9.99"),
            "unknown performance table header was not reported verbatim");
        Assert(BveVehicleParametersParser.IsSupportedHeader(
                "BveTs Vehicle Parameters 2.00") &&
            BveVehicleParametersParser.IsSupportedHeader(
                "BveTs Vehicle Parameters 2.01") &&
            !BveVehicleParametersParser.IsSupportedHeader(
                "BveTs Vehicle Parameters 9.99"),
            "vehicle parameters header set is wrong");
    }

    private static void TestVehicleStepParameterTableParser()
    {
        BveVehicleStepParameterTable parsed =
            BveVehicleStepParameterTableParser.Parse(
                "Vehicle/params.csv",
                "BveTs Vehicle Performance Table 2.01:utf-8\n" +
                "# step control parameters\n" +
                "BreakerDelay_On,0.1,0.2\n" +
                "CurrentReducingTime,0,0.5\n" +
                "RequiredNotch_Up,1,3\n" +
                "StepDelay_Down,0.2,0.3\n");
        Assert(parsed.Rows.Count == 4 && parsed.CurveCount == 2 &&
            Math.Abs(parsed.Rows["CurrentReducingTime"].Values[1] - 0.5) < 1e-6,
            "step parameter table values or curve columns were not parsed");

        BveVehicleStepParameterTable invalid =
            BveVehicleStepParameterTableParser.Parse(
                "Vehicle/invalid-params.csv",
                "BveTs Vehicle Performance Table 2.01\n" +
                "BreakerDelay_On,0.1\n" +
                "BreakerDelay_On,0.2\n" +
                "StepDelay_Up,NaN\n" +
                "FutureParameter,3\n");
        Assert(invalid.Diagnostics.Count >= 2 &&
            invalid.Rows.ContainsKey("FutureParameter"),
            "duplicate, invalid or future step parameters were not handled");
    }

    private static void TestVehiclePerformanceLoader()
    {
        var tree = new InMemoryScenarioTree();
        tree.Add("Vehicle/performance/curve.txt",
            "[Power]\nForce = power/force.csv\nCurrent = power/current.csv\nParams = power/params.csv\n" +
            "[Brake]\nForce = brake/force.csv\nCurrent = brake/current.csv\nParams = brake/params.csv\n");
        tree.Add("Vehicle/performance/power/force.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n0,90000\n100,30000\n");
        tree.Add("Vehicle/performance/power/current.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n0,900\n100,300\n");
        tree.Add("Vehicle/performance/brake/force.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n0,80000\n100,20000\n");
        tree.Add("Vehicle/performance/brake/current.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n0,700\n100,100\n");
        tree.Add("Vehicle/performance/power/params.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\nBreakerDelay_On,0.1\nStepDelay_Up,0.2\n");
        tree.Add("Vehicle/performance/brake/params.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\nBreakerDelay_On,0.2\n");
        BveVehiclePerformanceLoader.Result loaded =
            BveVehiclePerformanceLoader.Load(tree, "Vehicle/performance/curve.txt");
        Assert(loaded.Tables.Count == 4 && loaded.StepParameters.Count == 2 &&
            loaded.StepParameters["Power.Params"].Rows.ContainsKey("StepDelay_Up") &&
            loaded.ResolvedReferences["Power.Force"] ==
                "Vehicle/performance/power/force.csv",
            "performance loader did not resolve and load all four supported tables");
        Assert(loaded.Diagnostics.Count == 0,
            "valid performance curve files produced diagnostics");
        BveVehiclePerformanceSample powerSample;
        string evaluationDiagnostic;
        Assert(BveVehiclePerformanceEvaluator.TryEvaluate(
            loaded, "Power", 50.0, 0, out powerSample, out evaluationDiagnostic),
            "power performance evaluator failed: " + evaluationDiagnostic);
        Assert(Math.Abs(powerSample.TractiveOrBrakeForceN - 60000.0) < 1e-6 &&
            Math.Abs(powerSample.MotorCurrentA - 600.0) < 1e-6,
            "power evaluator did not interpolate force and current");
        double stepDelay;
        Assert(powerSample.TryGetStepParameter("StepDelay_Up", out stepDelay) &&
            Math.Abs(stepDelay - 0.2) < 1e-6,
            "power evaluator did not expose the selected curve step parameter");

        BveVehiclePerformanceSample brakeSample;
        Assert(BveVehiclePerformanceEvaluator.TryEvaluate(
            loaded, "Brake", 50.0, 0, out brakeSample, out evaluationDiagnostic) &&
            Math.Abs(brakeSample.TractiveOrBrakeForceN - 50000.0) < 1e-6,
            "electric brake performance evaluator did not interpolate force");
        Assert(!BveVehiclePerformanceEvaluator.TryEvaluate(
            loaded, "Power", 50.0, 5, out powerSample, out evaluationDiagnostic),
            "performance evaluator accepted an invalid curve index");

        tree.Add("Vehicle/performance/outside.txt", "not used");
        tree.Add("Vehicle/performance/invalid.txt",
            "[Power]\nForce = ../../../outside.csv\nCurrent = power/current.csv\n" +
            "[Brake]\nForce = brake/force.csv\nCurrent = brake/current.csv\n");
        BveVehiclePerformanceLoader.Result invalid =
            BveVehiclePerformanceLoader.Load(tree, "Vehicle/performance/invalid.txt");
        Assert(invalid.Diagnostics.Count > 0 &&
            !invalid.ResolvedReferences.ContainsKey("Power.Force"),
            "performance loader accepted a reference outside the Scenarios root");

        var selectiveTree = new SelectiveInMemoryScenarioTree();
        selectiveTree.Add("Vehicle/performance/curve.txt",
            "[Power]\nForce = power/force.csv\nCurrent = power/current.csv\n" +
            "[Brake]\nForce = brake/force.csv\nCurrent = brake/current.csv\n");
        selectiveTree.Add("Vehicle/performance/power/force.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n0,90000\n");
        selectiveTree.Add("Vehicle/performance/power/current.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n0,900\n");
        selectiveTree.Add("Vehicle/performance/brake/force.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n0,80000\n");
        selectiveTree.Add("Vehicle/performance/brake/current.csv",
            "BveTs Vehicle Performance Table 2.01:utf-8\n0,700\n");
        BveVehiclePerformanceLoader.Result selectiveLoaded =
            BveVehiclePerformanceLoader.Load(
                selectiveTree, "Vehicle/performance/curve.txt");
        Assert(selectiveLoaded.Tables.Count == 4 &&
            selectiveTree.RecursiveEnumerationCount == 0 &&
            selectiveTree.ExistenceChecks >= 4,
            "performance loader recursively enumerated a selective Scenarios tree");
    }

    private static void TestVehicleSoundConfigParser()
    {
        BveVehicleSoundConfigParser.Result parsed =
            BveVehicleSoundConfigParser.Parse(
                "; vehicle sound config\n" +
                "[Horn]\nBegin = sound/horn_begin.wav\nEnd = sound/horn_end.wav\n" +
                "[Motor]\n0 = motor/0.ogg\n5 = motor/5.ogg\n" +
                "[Run]\n0 = run.wav\n",
                "Vehicle/Sound.cfg");
        Assert(parsed.Entries.Count == 5,
            "vehicle sound config parser did not retain all valid entries");
        Assert(parsed.Entries[0].Section == "Horn" &&
            parsed.Entries[0].Key == "Begin" &&
            parsed.Entries[0].OriginalPath == "sound/horn_begin.wav",
            "horn sound entry was not preserved");
        Assert(parsed.Entries[4].Section == "Run" &&
            parsed.Entries[4].OriginalPath == "run.wav",
            "running sound entry was not preserved");

        BveVehicleSoundConfigParser.Result invalid =
            BveVehicleSoundConfigParser.Parse(
                "[Motor]\n1 = valid.wav\n1 = duplicate.wav\n" +
                "2 = ../outside.wav\n3 = /absolute.wav\n4 = other.wav\n",
                "Vehicle/Sound.cfg");
        // ".." is legitimate (shared sound folders); only absolute paths
        // and duplicates are rejected here. Escaping the Scenarios root
        // is rejected by the loader's reference resolution below.
        Assert(invalid.Entries.Count == 3 &&
            invalid.Entries[0].OriginalPath == "valid.wav" &&
            invalid.Entries[1].OriginalPath == "../outside.wav" &&
            invalid.Entries[2].OriginalPath == "other.wav" &&
            invalid.Diagnostics.Count >= 2,
            "absolute paths or duplicate sound keys were accepted");

        BveVehicleSoundConfigParser.Result primary =
            BveVehicleSoundConfigParser.Parse(
                "[Horn]\nPrimary = ..\\..\\Common\\Sound\\Klaxon.wav\n" +
                "PrimaryRelease = ..\\..\\Common\\Sound\\Klaxon0.wav\n" +
                "[Run]\n0 = ..\\..\\Common\\Sound\\Run0.wav\n" +
                "2 = ..\\..\\Common\\Sound\\Run2.wav\n",
                "Vehicle/Sound.cfg");
        Assert(primary.Entries.Count == 4 &&
            primary.Entries[0].Key == "Primary" &&
            primary.Entries[0].OriginalPath ==
                "../../Common/Sound/Klaxon.wav",
            "Primary horn / shared-folder sound paths were not preserved");
        Assert(BVE.Unity.BveVehicleAudioRuntime.SelectRunKey(
                new List<BVE.Unity.Import.BveVehicleSoundEntry>
                {
                    new BVE.Unity.Import.BveVehicleSoundEntry
                        { Section = "Run", Key = "2", Exists = true },
                    new BVE.Unity.Import.BveVehicleSoundEntry
                        { Section = "Run", Key = "0", Exists = true },
                    new BVE.Unity.Import.BveVehicleSoundEntry
                        { Section = "Horn", Key = "Primary", Exists = true }
                }) == "0",
            "lowest rolling-noise band was not selected");

        // Inline comments must not disable a section or corrupt a path.
        BveVehicleSoundConfigParser.Result commented =
            BveVehicleSoundConfigParser.Parse(
                "[Run] ; rolling noise\n0 = run.wav # note\n" +
                "[Brake]\nBcRelease = air.wav ; release\n",
                "Vehicle/Sound.cfg");
        Assert(commented.Entries.Count == 2 &&
            commented.Entries[0].OriginalPath == "run.wav" &&
            commented.Entries[1].Section == "Brake" &&
            commented.Entries[1].OriginalPath == "air.wav",
            "inline comments broke vehicle sound parsing");

        // WAV decoding: 16-bit stereo PCM and 8-bit mono.
        byte[] wav = BuildTestWav(2, 44100, 16,
            new byte[] { 0, 0, 0, 64, 0, 128, 0, 192 });
        BVE.Unity.Import.BveWavDecoder.Result decoded;
        string wavDiagnostic;
        Assert(BVE.Unity.Import.BveWavDecoder.TryDecode(
                wav, out decoded, out wavDiagnostic) &&
            decoded.Channels == 2 && decoded.SampleRate == 44100 &&
            decoded.Frames == 2 &&
            Math.Abs(decoded.Samples[1] - 0.5f) < 0.001f &&
            Math.Abs(decoded.Samples[2] + 1f) < 0.001f,
            "16-bit WAV decoding failed: " + wavDiagnostic);
        byte[] wav8 = BuildTestWav(1, 22050, 8, new byte[] { 128, 255, 0 });
        Assert(BVE.Unity.Import.BveWavDecoder.TryDecode(
                wav8, out decoded, out wavDiagnostic) &&
            decoded.Frames == 3 && Math.Abs(decoded.Samples[0]) < 0.01f &&
            decoded.Samples[1] > 0.98f,
            "8-bit WAV decoding failed: " + wavDiagnostic);
        Assert(!BVE.Unity.Import.BveWavDecoder.TryDecode(
                new byte[] { 1, 2, 3 }, out decoded, out wavDiagnostic),
            "invalid WAV bytes were accepted");
    }

    private static byte[] BuildTestWav(int channels, int sampleRate,
        int bitsPerSample, byte[] data)
    {
        var bytes = new List<byte>();
        Action<string> tag = delegate(string t)
        { foreach (char c in t) bytes.Add((byte)c); };
        Action<int> u32 = delegate(int v)
        { bytes.AddRange(BitConverter.GetBytes(v)); };
        Action<int> u16 = delegate(int v)
        { bytes.AddRange(BitConverter.GetBytes((short)v)); };
        tag("RIFF"); u32(36 + data.Length); tag("WAVE");
        tag("fmt "); u32(16); u16(1); u16(channels); u32(sampleRate);
        u32(sampleRate * channels * bitsPerSample / 8);
        u16(channels * bitsPerSample / 8); u16(bitsPerSample);
        tag("data"); u32(data.Length); bytes.AddRange(data);
        return bytes.ToArray();
    }

    private static void TestVehicleSoundConfigLoader()
    {
        var tree = new InMemoryScenarioTree();
        tree.Add("Sample/Vehicle/Sound.cfg",
            "[Horn]\nBegin = Sound/horn_start.wav\nEnd = Sound/horn_end.wav\n" +
            "[Motor]\n0 = Sound/motor0.ogg\n[Run]\n0 = Sound/run.wav\n");
        tree.Add("Sample/Vehicle/Sound/horn_start.wav", "test");
        tree.Add("Sample/Vehicle/Sound/horn_end.wav", "test");
        tree.Add("Sample/Vehicle/Sound/motor0.ogg", "test");
        tree.Add("Sample/Vehicle/Sound/run.wav", "test");

        BveVehicleSoundConfigLoader.Result loaded =
            BveVehicleSoundConfigLoader.Load(tree, "Sample/Vehicle/Sound.cfg");
        Assert(loaded.Success && loaded.Entries.Count == 4,
            "vehicle sound config loader did not load entries");
        Assert(loaded.Entries[0].Exists &&
            loaded.Entries[0].ResolvedPath ==
                "Sample/Vehicle/Sound/horn_start.wav",
            "vehicle sound path was not resolved relative to Sound.cfg");
        Assert(loaded.Entries[3].Exists &&
            loaded.Entries[3].ResolvedPath ==
                "Sample/Vehicle/Sound/run.wav",
            "running sound path was not resolved");

        // MotorMaster: motor noise defined in the ATS plugin folder's
        // MParameter.txt (Hankyu 6000F style), not in Sound.cfg.
        var motorTree = new SelectiveInMemoryScenarioTree();
        motorTree.Add("Vehicle/Ats/6000F/MParameter.txt",
            "Bvets MotorMasterPlugin Ver 1.1.0\n\n[Power]\n" +
            "Volume = ..\\..\\MotorNoise\\powervol.csv\n\n[Motor]\n" +
            "0 = ..\\..\\..\\Common\\Sound\\Motor0.wav\n" +
            "1 = ..\\..\\..\\Common\\Sound\\Motor1.wav\n" +
            "[WN]\nWavPath = ..\\..\\..\\Common\\Sound\\WN.wav\n");
        motorTree.Add("Common/Sound/Motor0.wav", "test");
        motorTree.Add("Common/Sound/Motor1.wav", "test");
        BveVehicleSoundConfigLoader.Result motorLoaded =
            BveVehicleSoundConfigLoader.LoadMotorMaster(
                motorTree, "Vehicle/Ats/6000F/DetailManager.dll");
        Assert(motorLoaded.Entries.Count == 2 &&
            motorLoaded.Entries[0].Section == "Motor" &&
            motorLoaded.Entries[0].Exists &&
            motorLoaded.Entries[0].ResolvedPath == "Common/Sound/Motor0.wav" &&
            motorLoaded.Entries[1].Exists,
            "MotorMaster MParameter motor entries were not loaded");
        Assert(BveVehicleSoundConfigLoader.LoadMotorMaster(
                motorTree, "Vehicle/Ats/None/DetailManager.dll")
                .Entries.Count == 0,
            "missing MParameter.txt should yield no motor entries");

        BveVehicleSoundConfigLoader.Result missing =
            BveVehicleSoundConfigLoader.Load(tree, "Sample/Vehicle/Missing.cfg");
        Assert(!missing.Success && missing.Diagnostics.Count > 0,
            "missing Sound.cfg did not produce a diagnostic");

        // Selective SAF tree: shared-folder ".." paths resolve through
        // FileExists only, without recursive enumeration, and a path
        // escaping the root is rejected.
        var selectiveTree = new SelectiveInMemoryScenarioTree();
        selectiveTree.Add("Vehicle/Sound/sound.cfg",
            "[Horn]\nPrimary = ..\\..\\Common\\Sound\\Klaxon.wav\n" +
            "[Run]\n0 = ..\\..\\Common\\Sound\\Run0.wav\n" +
            "[Others]\nNoise = ..\\..\\..\\escape.wav\n");
        selectiveTree.Add("Common/Sound/Klaxon.wav", "test");
        selectiveTree.Add("Common/Sound/Run0.wav", "test");
        BveVehicleSoundConfigLoader.Result selectiveLoaded =
            BveVehicleSoundConfigLoader.Load(
                selectiveTree, "Vehicle/Sound/sound.cfg");
        Assert(selectiveLoaded.Entries.Count == 3 &&
            selectiveLoaded.Entries[0].Exists &&
            selectiveLoaded.Entries[0].ResolvedPath ==
                "Common/Sound/Klaxon.wav" &&
            selectiveLoaded.Entries[1].Exists &&
            !selectiveLoaded.Entries[2].Exists &&
            selectiveTree.RecursiveEnumerationCount == 0,
            "selective sound loader did not resolve shared-folder paths lazily");

        string cacheDirectory = Path.Combine(Path.GetTempPath(),
            "BveSoundCacheTest-" + Guid.NewGuid().ToString("N"));
        try
        {
            var cacheDiagnostics = new List<string>();
            BveVehicleSoundAssetCache.CacheEntries(
                tree, loaded.Entries, cacheDirectory, cacheDiagnostics);
            for (int i = 0; i < loaded.Entries.Count; i++)
            {
                Assert(loaded.Entries[i].Exists &&
                    Path.IsPathRooted(loaded.Entries[i].ResolvedPath) &&
                    File.Exists(loaded.Entries[i].ResolvedPath),
                    "SAF sound entry was not copied to the private cache");
                Assert(File.ReadAllText(loaded.Entries[i].ResolvedPath) == "test",
                    "cached sound bytes did not match the source document");
            }

            var unsupported = new BVE.Unity.Import.BveVehicleSoundEntry
            {
                Section = "Horn", Key = "Begin", OriginalPath = "bad.xyz",
                ResolvedPath = "Sample/Vehicle/Sound/bad.xyz", Exists = true
            };
            BveVehicleSoundAssetCache.CacheEntries(
                tree, new List<BVE.Unity.Import.BveVehicleSoundEntry> { unsupported },
                cacheDirectory, cacheDiagnostics);
            Assert(!unsupported.Exists && unsupported.Diagnostic.Contains("未対応"),
                "unsupported sound extension was not rejected");
        }
        finally
        {
            if (Directory.Exists(cacheDirectory))
                Directory.Delete(cacheDirectory, true);
        }
    }

    private static void TestVehicleStepController()
    {
        var parameters = new BveVehicleStepParameterTable { CurveCount = 3 };
        parameters.Rows.Add("RequiredNotch_Up", new BveVehicleStepParameterRow
        {
            Name = "RequiredNotch_Up", Values = new[] { 2.0, 3.0, 4.0 }
        });
        parameters.Rows.Add("RequiredNotch_Down", new BveVehicleStepParameterRow
        {
            Name = "RequiredNotch_Down", Values = new[] { 0.0, 1.0, -1.0 }
        });
        parameters.Rows.Add("StepDelay_Up", new BveVehicleStepParameterRow
        {
            Name = "StepDelay_Up", Values = new[] { 0.2, 0.2, 0.2 }
        });
        parameters.Rows.Add("StepDelay_Down", new BveVehicleStepParameterRow
        {
            Name = "StepDelay_Down", Values = new[] { 0.1, 0.1, 0.1 }
        });

        var state = new BveVehicleStepControlState { CurveIndex = 0 };
        BveVehicleStepControlState next;
        string diagnostic;
        Assert(BveVehicleStepController.TryAdvance(
            parameters, state, 2, 0.1, out next, out diagnostic) &&
            next.CurveIndex == 0 && next.PendingDirection == 1 &&
            Math.Abs(next.PendingTimeSeconds - 0.1) < 1e-9,
            "curve-up delay did not begin when the required handle notch was reached");

        Assert(BveVehicleStepController.TryAdvance(
            parameters, next, 2, 0.1, out state, out diagnostic) &&
            state.CurveIndex == 1 && state.PendingDirection == 0,
            "curve-up did not advance after StepDelay_Up elapsed");

        Assert(BveVehicleStepController.TryAdvance(
            parameters, state, 1, 0.1, out next, out diagnostic) &&
            next.CurveIndex == 0,
            "curve-down did not return after RequiredNotch_Down and StepDelay_Down");

        state = new BveVehicleStepControlState { CurveIndex = 2 };
        Assert(BveVehicleStepController.TryAdvance(
            parameters, state, 0, 0.5, out next, out diagnostic) &&
            next.CurveIndex == 2,
            "RequiredNotch_Down=-1 did not preserve the current curve while coasting");

        Assert(!BveVehicleStepController.TryAdvance(
            parameters, state, 0, 1.5, out next, out diagnostic) &&
            !string.IsNullOrEmpty(diagnostic),
            "oversized step-control time interval was accepted");

        TestVvvfRawNotchStepSelection();
        TestManyStepCurrentLimitGating();
        TestCurrentRegulatorJerkAndLimit();
    }

    private static BveVehicleStepParameterTable MakeStepParameters(
        double[] requiredUp, double[] requiredDown)
    {
        var table = new BveVehicleStepParameterTable
        {
            CurveCount = requiredUp.Length
        };
        var zeros = new double[requiredUp.Length];
        table.Rows.Add("RequiredNotch_Up", new BveVehicleStepParameterRow
        {
            Name = "RequiredNotch_Up", Values = requiredUp
        });
        table.Rows.Add("RequiredNotch_Down", new BveVehicleStepParameterRow
        {
            Name = "RequiredNotch_Down", Values = requiredDown
        });
        table.Rows.Add("StepDelay_Up", new BveVehicleStepParameterRow
        {
            Name = "StepDelay_Up", Values = zeros
        });
        table.Rows.Add("StepDelay_Down", new BveVehicleStepParameterRow
        {
            Name = "StepDelay_Down", Values = zeros
        });
        return table;
    }

    private static void TestVvvfRawNotchStepSelection()
    {
        // 1000-series shape: 5 curves, RequiredNotch_Up 2,3,4,6,7 with a
        // 5-notch handle. The handle notch is raw, so P5 stops at curve 3
        // (the 2.6 km/h/s curve) and never reaches the plugin-only turbo
        // curve 4; P3 stops at curve 2.
        var parameters = MakeStepParameters(
            new[] { 2.0, 3.0, 4.0, 6.0, 7.0 },
            new[] { 0.0, 0.0, 0.0, 3.0, 5.0 });
        string diagnostic;
        var state = new BveVehicleStepControlState();
        for (int i = 0; i < 20; i++)
        {
            BveVehicleStepControlState next;
            Assert(BveVehicleStepController.TryAdvance(
                    parameters, state, 5, 0.1, out next, out diagnostic),
                "VVVF P5 step failed: " + diagnostic);
            state = next;
        }
        Assert(state.CurveIndex == 3,
            "VVVF P5 did not stop at the raw-notch curve: " +
            state.CurveIndex);
        state = new BveVehicleStepControlState();
        for (int i = 0; i < 20; i++)
        {
            BveVehicleStepControlState next;
            Assert(BveVehicleStepController.TryAdvance(
                    parameters, state, 3, 0.1, out next, out diagnostic),
                "VVVF P3 step failed: " + diagnostic);
            state = next;
        }
        Assert(state.CurveIndex == 2,
            "VVVF P3 did not stop at the raw-notch curve: " +
            state.CurveIndex);
    }

    private static void TestManyStepCurrentLimitGating()
    {
        // 7300-series shape with FWCH internal-notch ceiling: handle
        // P5 maps through FWCHParam Step.FW_P5=18, step delay from
        // TimeConstant.StepUp, current limit from FWCHParam.
        var requiredUp = new double[31];
        var requiredDown = new double[31];
        for (int i = 0; i < 31; i++)
        {
            requiredUp[i] = i < 6 ? 2.0 : i - 3.0;
            requiredDown[i] = i == 6 ? -1.0 : Math.Max(0.0, i - 5.0);
        }
        var parameters = MakeStepParameters(requiredUp, requiredDown);
        string diagnostic;
        BveVehicleStepControlState next;

        var overLimit = new BveVehicleStepAdvanceContext
        {
            CurrentA = 600.0, HasCurrent = true, CurrentLimitA = 390.0,
            InternalNotchCeiling = 18, StepDelayOverrideSeconds = 0.33
        };
        Assert(BveVehicleStepController.TryAdvance(parameters,
                new BveVehicleStepControlState { CurveIndex = 10 },
                5, 0.5, overLimit, out next, out diagnostic) &&
            next.CurveIndex == 10,
            "step advance ignored the authored current limit");

        // Under the limit, paced by the authored FWCH step delay.
        var underLimit = new BveVehicleStepAdvanceContext
        {
            CurrentA = 300.0, HasCurrent = true, CurrentLimitA = 390.0,
            InternalNotchCeiling = 18, StepDelayOverrideSeconds = 0.33
        };
        Assert(BveVehicleStepController.TryAdvance(parameters,
                new BveVehicleStepControlState { CurveIndex = 10 },
                5, 0.1, underLimit, out next, out diagnostic) &&
            next.CurveIndex == 10 && next.PendingDirection == 1,
            "step advance was not paced by the authored step delay");
        Assert(BveVehicleStepController.TryAdvance(parameters,
                next, 5, 0.3, underLimit, out next, out diagnostic) &&
            next.CurveIndex == 11,
            "step advance did not proceed under the current limit");

        // Without plugin configuration the handle notch is compared
        // exactly as authored: P5 cannot pass RequiredNotch_Up > 5.
        Assert(BveVehicleStepController.TryAdvance(parameters,
                new BveVehicleStepControlState { CurveIndex = 9 },
                5, 0.5, null, out next, out diagnostic) &&
            next.CurveIndex == 9,
            "handle notch was proportionally mapped without plugin data");

        // Authored limits interpolate by load; unauthored is 0.
        Assert(BveVehicleStepController.ResolveCurrentLimitA(
                parameters, 10, 0.5) == 0.0,
            "unauthored current limit was estimated");
        parameters.Rows.Add("CurrentLimitingValue_Empty",
            new BveVehicleStepParameterRow
            {
                Name = "CurrentLimitingValue_Empty",
                Values = FilledValues(31, 340.0)
            });
        parameters.Rows.Add("CurrentLimitingValue_Full",
            new BveVehicleStepParameterRow
            {
                Name = "CurrentLimitingValue_Full",
                Values = FilledValues(31, 470.0)
            });
        double limit = BveVehicleStepController.ResolveCurrentLimitA(
            parameters, 10, 0.5);
        Assert(Math.Abs(limit - 405.0) < 1e-9,
            "authored current limit was not interpolated: " + limit);
    }

    private static double[] FilledValues(int count, double value)
    {
        var values = new double[count];
        for (int i = 0; i < count; i++) values[i] = value;
        return values;
    }

    private static void TestCurrentRegulatorJerkAndLimit()
    {
        // VVVF jerk: current ramps 150 -> 550 A at 159 A/s, force is
        // proportional to (current - no-load).
        var stepParameters = new BveVehicleStepParameterTable
        {
            CurveCount = 1
        };
        stepParameters.Rows.Add("JerkRegulation_Up",
            new BveVehicleStepParameterRow
            {
                Name = "JerkRegulation_Up", Values = new[] { 159.0 }
            });
        stepParameters.Rows.Add("JerkRegulation_Down",
            new BveVehicleStepParameterRow
            {
                Name = "JerkRegulation_Down", Values = new[] { 230.0 }
            });
        var sample = new BveVehiclePerformanceSample
        {
            CurveIndex = 0,
            AppliedForceN = 49840.0,
            AppliedCurrentA = 550.0,
            HasNoLoadCurrent = true,
            NoLoadCurrentA = 150.0,
            StepParameters = stepParameters
        };
        var state = new BveVehicleStepControlState();
        double force = BveVehicleCurrentRegulator.RegulateForceN(
            sample, state, 0.0, 0.0, 1.0);
        // After 1 s current is 309 A: ratio (309-150)/(550-150).
        Assert(Math.Abs(state.AppliedCurrentA - 309.0) < 1e-9 &&
            Math.Abs(force - 49840.0 * 159.0 / 400.0) < 1e-6,
            "jerk regulation did not ramp force with current: " + force);
        force = BveVehicleCurrentRegulator.RegulateForceN(
            sample, state, 0.0, 0.0, 10.0);
        Assert(Math.Abs(force - 49840.0) < 1e-9,
            "jerk regulation did not reach full force: " + force);

        // The 1,000,000 N sentinel is replaced by the table force at
        // the authored limit, never applied as a force itself.
        var limitedSample = new BveVehiclePerformanceSample
        {
            CurveIndex = 0,
            AppliedForceN = 1000000.0,
            AppliedCurrentA = 900.0,
            HasNoLoadCurrent = true,
            NoLoadCurrentA = 100.0
        };
        var limitedState = new BveVehicleStepControlState();
        force = BveVehicleCurrentRegulator.RegulateForceN(
            limitedSample, limitedState, 500.0, 40000.0, 0.1);
        Assert(Math.Abs(force - 40000.0) < 1e-9,
            "sentinel force was not replaced by force at limit: " + force);
        force = BveVehicleCurrentRegulator.RegulateForceN(
            limitedSample, new BveVehicleStepControlState(),
            0.0, 0.0, 0.1);
        Assert(force == 0.0,
            "sentinel without authored limit produced force: " + force);
    }

    private static void TestVehicleMotionModel()
    {
        var config = new BveVehicleMotionConfig
        {
            MassKg = 30000.0,
            PowerNotchCount = 5,
            BrakeNotchCount = 8
        };
        var stopped = new BveVehicleMotionState
        {
            SpeedMps = 0.0,
            TrackDistanceM = 0.0
        };
        BveVehicleMotionState moving;
        string diagnostic;
        Assert(BveVehicleMotionModel.TryStep(
            config, stopped, 5, 0, 1, 1.0,
            out moving, out diagnostic),
            "vehicle acceleration step failed: " + diagnostic);
        Assert(moving.SpeedMps == 0.0 && moving.TrackDistanceM == 0.0,
            "notch-only model synthesized tractive force");

        BveVehicleMotionState forceDriven;
        Assert(BveVehicleMotionModel.TryStepWithForces(
            config, stopped, 15000.0, 0.0, 1, 1.0,
            out forceDriven, out diagnostic),
            "BVE force-driven acceleration step failed: " + diagnostic);
        Assert(Math.Abs(forceDriven.SpeedMps - 0.5) < 1e-9,
            "BVE tractive force was not converted to acceleration using vehicle mass");
        BveVehicleMotionState forceBraked;
        Assert(BveVehicleMotionModel.TryStepWithForces(
            config, forceDriven, 15000.0, 15000.0, 1, 0.5,
            out forceBraked, out diagnostic),
            "BVE force-driven braking step failed: " + diagnostic);
        Assert(Math.Abs(forceBraked.SpeedMps - 0.5) < 1e-9,
            "BVE brake force was not converted to deceleration using vehicle mass");
        Assert(!BveVehicleMotionModel.TryStepWithForces(
            config, stopped, -1.0, 0.0, 1, 0.1,
            out forceDriven, out diagnostic),
            "negative BVE tractive force was accepted");

        BveVehicleMotionState braking;
        Assert(BveVehicleMotionModel.TryStep(
            config, forceBraked, 0, 8, 1, 1.0,
            out braking, out diagnostic),
            "vehicle braking step failed: " + diagnostic);
        Assert(braking.SpeedMps == forceBraked.SpeedMps,
            "notch-only model synthesized brake force");

        BveVehicleMotionState coasting;
        Assert(BveVehicleMotionModel.TryStep(
            config, stopped, 0, 0, 0, 0.5,
            out coasting, out diagnostic) &&
            coasting.SpeedMps == 0.0 && coasting.TrackDistanceM == 0.0,
            "neutral stopped vehicle unexpectedly moved");

        Assert(!BveVehicleMotionModel.TryStep(
            config, stopped, 5, 0, 1, 2.0,
            out moving, out diagnostic) &&
            !string.IsNullOrEmpty(diagnostic),
            "oversized simulation time step was accepted");
        Assert(!BveVehicleMotionModel.TryStep(
            config, stopped, 5, 0, 2, 0.1,
            out moving, out diagnostic),
            "invalid direction value was accepted");

        // No performance table: no synthesized force, train stays put.
        var fallbackConfig = new BveVehicleMotionConfig
        {
            MassKg = 250000.0, PowerNotchCount = 5, BrakeNotchCount = 6
        };
        var fallbackState = new BveVehicleMotionState();
        for (int i = 0; i < 100; i++)
        {
            BveVehicleMotionState fallbackNext;
            Assert(BveVehicleMotionModel.TryStep(
                fallbackConfig, fallbackState, 5, 0, 1, 0.1,
                out fallbackNext, out diagnostic),
                "no-table simulation step failed: " + diagnostic);
            fallbackState = fallbackNext;
        }
        Assert(fallbackState.SpeedMps == 0.0,
            "no-table model synthesized force");
    }

    private sealed class FixedSampleRandom : Random
    {
        private readonly double sample;
        public FixedSampleRandom(double value) { sample = value; }
        public override double NextDouble() { return sample; }
    }


    private static void TestOpaqueTransparentShaderSplit()
    {
        UnityEngine.Rendering.RenderPipelineAsset previousPipeline =
            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        var transparentShader = new UnityEngine.Shader
        {
            name = "BVE/VertexColorStandardTransparent"
        };
        try
        {
            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline = null;
            UnityEngine.Resources.SetForValidation(
                "BVE/BveVertexColorStandardTransparent", transparentShader);
            string diagnostic;
            UnityEngine.Shader found =
                BveRuntimeMaterialUtility.FindCompatibleTransparentShader(
                    out diagnostic);
            Assert(object.ReferenceEquals(found, transparentShader),
                "transparent BVE shader was not loaded from Resources");

            var opaqueMaterial = new UnityEngine.Material(
                new UnityEngine.Shader { name = "BVE/VertexColorStandard" });
            BveXUnityMaterialBuilder.ConfigureOpaqueMaterial(opaqueMaterial);
            Assert(opaqueMaterial.GetFloat("_ZWrite") == 1f &&
                opaqueMaterial.GetFloat("_SrcBlend") == 1f &&
                opaqueMaterial.GetFloat("_DstBlend") == 0f &&
                opaqueMaterial.renderQueue != 3000 &&
                !opaqueMaterial.IsKeywordEnabled("_ALPHABLEND_ON"),
                "opaque material was not pinned to depth-writing rendering");

            var diagnostics = new List<string>();
            Assert(BveXUnityMaterialBuilder.ConfigureTransparentMaterial(
                    opaqueMaterial, 0, diagnostics) &&
                opaqueMaterial.shader != null &&
                opaqueMaterial.shader.name ==
                    "BVE/VertexColorStandardTransparent" &&
                opaqueMaterial.renderQueue == 3000 &&
                opaqueMaterial.GetFloat("_ZWrite") == 0f,
                "transparent material was not switched to the transparent shader");
            // Re-configuring (texture resolved later) stays transparent.
            Assert(BveXUnityMaterialBuilder.ConfigureTransparentMaterial(
                    opaqueMaterial, 0, diagnostics) &&
                opaqueMaterial.shader.name ==
                    "BVE/VertexColorStandardTransparent",
                "transparent material lost its shader on reconfiguration");

            // Panel2 colour keying needs CPU-readable pixels.
            byte[] tga = CreateTgaFixture(
                2, 2, 1, 24, 0, new byte[] { 0, 0, 255, 0, 255, 0 });
            UnityEngine.Texture2D readableTexture;
            Assert(BveXUnityTextureLoader.TryLoadReadable(
                    "Panel/background.tga", tga,
                    out readableTexture, out diagnostic) &&
                readableTexture.isReadable &&
                readableTexture.GetPixels().Length == 2,
                "readable panel texture load did not keep pixels readable");
            UnityEngine.Texture2D uploadedTexture;
            Assert(BveXUnityTextureLoader.TryLoad(
                    "Panel/background.tga", tga,
                    out uploadedTexture, out diagnostic) &&
                !uploadedTexture.isReadable,
                "default texture load no longer releases the CPU copy");
        }
        finally
        {
            UnityEngine.Resources.SetForValidation(
                "BVE/BveVertexColorStandardTransparent", null);
            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline =
                previousPipeline;
        }
    }

    private static void TestBackgroundMaterialIsolationAndFollow()
    {
        var catalog = new BveBackgroundChangeCatalog();
        catalog.Changes.Add(new BveBackgroundChange
        {
            StructureKey = "haikei",
            TrackPosition = 0.0,
            SourcePath = "route.map",
            LineNumber = 1,
            SourceOrder = 0
        });
        var template = new UnityEngine.GameObject("haikei template");
        template.AddComponent<UnityEngine.MeshFilter>().sharedMesh =
            new UnityEngine.Mesh();
        var templateMaterial = new UnityEngine.Material(
            new UnityEngine.Shader { name = "BVE/VertexColorStandard" });
        templateMaterial.name = "taka_finebm2";
        templateMaterial.mainTexture =
            new UnityEngine.Texture2D(2, 2, UnityEngine.TextureFormat.RGBA32, true)
            {
                name = "taka_finebm2"
            };
        templateMaterial.SetFloat("_ZWrite", 1f);
        templateMaterial.SetColor("_EmissionColor",
            new UnityEngine.Color(1f, 1f, 1f, 1f));
        UnityEngine.MeshRenderer templateRenderer =
            template.AddComponent<UnityEngine.MeshRenderer>();
        templateRenderer.sharedMaterials = new[] { templateMaterial };

        var sourceModels = new BveStructureModelLoadResult { IsValid = true };
        sourceModels.StructureKeyToIndex.Add("haikei", 0);
        sourceModels.Templates.Add(0,
            new List<UnityEngine.GameObject> { template });

        var cameraObject = new UnityEngine.GameObject("Background Camera");
        cameraObject.transform.position =
            new UnityEngine.Vector3(10f, 20f, 30f);
        cameraObject.transform.rotation =
            new UnityEngine.Quaternion(0f, 1f, 0f, 0f);
        var diagnostics = new List<string>();
        BveBackgroundSceneController controller =
            BveBackgroundSceneController.Build(catalog, sourceModels,
                cameraObject.transform, 0.0, diagnostics);
        Assert(controller != null && controller.HasActiveBackground,
            "background controller did not activate the dome");
        Assert(controller.Root.transform.parent == null &&
            Math.Abs(controller.Root.transform.position.x - 10f) < 1e-6 &&
            Math.Abs(controller.Root.transform.position.y - 20f) < 1e-6 &&
            Math.Abs(controller.Root.transform.position.z - 30f) < 1e-6 &&
            Math.Abs(controller.Root.transform.rotation.w - 1f) < 1e-6,
            "background root inherited camera rotation or missed its position");

        UnityEngine.MeshRenderer[] renderers = controller.Root
            .GetComponentsInChildren<UnityEngine.MeshRenderer>(true);
        Assert(renderers.Length == 1 &&
            renderers[0].sharedMaterials.Length == 1,
            "background instance renderer was not created");
        UnityEngine.Material instanceMaterial =
            renderers[0].sharedMaterials[0];
        Assert(!object.ReferenceEquals(instanceMaterial, templateMaterial) &&
            instanceMaterial.renderQueue == 1000 &&
            instanceMaterial.GetFloat("_ZWrite") == 0f &&
            instanceMaterial.GetColor("_EmissionColor").r == 0f &&
            instanceMaterial.mainTexture != null &&
            instanceMaterial.mainTexture.name == "taka_finebm2",
            "background instance material was not isolated to queue 1000 / no depth write");
        Assert(templateMaterial.renderQueue == -1 &&
            templateMaterial.GetFloat("_ZWrite") == 1f &&
            templateMaterial.GetColor("_EmissionColor").r == 1f,
            "background configuration mutated the shared template material");
        string summary = controller.BuildMaterialDiagnosticsSummary();
        Assert(summary.Contains("taka_finebm2") &&
            summary.Contains("queue=1000"),
            "background material diagnostics missing texture/queue: " + summary);

        cameraObject.transform.position =
            new UnityEngine.Vector3(40f, 25f, 60f);
        controller.SyncToFollowTarget();
        Assert(Math.Abs(controller.Root.transform.position.x - 40f) < 1e-6 &&
            Math.Abs(controller.Root.transform.rotation.w - 1f) < 1e-6,
            "background did not follow camera position only");

        // Track-heading yaw: the panorama follows the direction of
        // travel (Hankyu 普通1130 has turned ~72 degrees by the
        // umedaback switch), never the camera look rotation. The
        // stub Quaternion.Euler returns identity, so assert the
        // heading state and its HUD summary instead of the rotation.
        controller.SetTrackHeading(72.0 * Math.PI / 180.0);
        Assert(Math.Abs(controller.TrackHeadingDegrees - 72.0) < 1e-9 &&
            controller.BuildMaterialDiagnosticsSummary()
                .Contains("方位72度"),
            "background did not adopt the track heading yaw");
        controller.SetTrackHeading(double.NaN);
        Assert(Math.Abs(controller.TrackHeadingDegrees - 72.0) < 1e-9,
            "invalid track heading moved the background");
        UnityEngine.Object.Destroy(controller.Root);
        UnityEngine.Object.Destroy(template);
        UnityEngine.Object.Destroy(cameraObject);
    }

    private static void TestRenderDiagnosticsMaterialSummary()
    {
        var worldObject = new UnityEngine.GameObject("Diagnostics World");
        BveWorldRuntime world = worldObject.AddComponent<BveWorldRuntime>();
        var child = new UnityEngine.GameObject("Diagnostics Scenery");
        child.transform.SetParent(worldObject.transform, false);
        var textured = new UnityEngine.Material(
            new UnityEngine.Shader { name = "BVE/VertexColorStandard" });
        textured.mainTexture = new UnityEngine.Texture2D(
            2, 2, UnityEngine.TextureFormat.RGBA32, true) { name = "wall" };
        var untextured = new UnityEngine.Material(
            new UnityEngine.Shader { name = "BVE/VertexColorStandard" });
        child.AddComponent<UnityEngine.MeshRenderer>().sharedMaterials =
            new[] { textured, untextured, textured };
        string summary = world.BuildRenderDiagnosticsSummary();
        Assert(summary.Contains("背景材質: なし") &&
            summary.Contains("mainTextureなし材質 1/2"),
            "render diagnostics did not report background/null-texture materials: " +
            summary);
        // One screenshot must distinguish bound-but-white from
        // never-bound: attachment count, a sample textured material
        // (texture name/size, shader, queue, colours) and the light
        // tint / graphics API / colour space each get a short line.
        Assert(summary.Contains("tex付着 1/2") &&
            summary.Contains("材質例: tex=wall 2x2") &&
            summary.Contains("shader=BVE/VertexColorStandard") &&
            summary.Contains("光tint ") &&
            summary.Contains("API=") &&
            summary.Contains("色空間="),
            "render diagnostics missing attachment/sample/light lines: " +
            summary);
        foreach (string line in summary.Split('\n'))
            Assert(line.Length <= 72,
                "render diagnostic line can be clipped on device: " + line);
        UnityEngine.Object.Destroy(child);
        UnityEngine.Object.Destroy(worldObject);
    }

    private static void TestPerformanceHeaderCommaVariants()
    {
        // Direct decoder behaviour for CSV-padded charset fields.
        Assert(BveTextEncodingDecoder.Decode(
                Encoding.UTF8.GetBytes("abc"), "Shift_JIS,,,,") == "abc" &&
            BveTextEncodingDecoder.Decode(
                Encoding.UTF8.GetBytes("abc"), ",,,,") == "abc" &&
            BveTextEncodingDecoder.Decode(
                Encoding.UTF8.GetBytes("abc"), "") == "abc",
            "decoder did not reduce CSV-padded encoding names to one token");

        string[] headers =
        {
            "BveTs Vehicle Performance Table 1.00:Shift_JIS,,,,",
            "BveTs Vehicle Performance Table 2.00:shift_jis,,,,",
            "BveTs Vehicle Performance Table 2.01 ,,,,",
            "BveTs Vehicle Performance Table 2.00:,,,,"
        };
        for (int h = 0; h < headers.Length; h++)
        {
            var tree = new InMemoryScenarioTree();
            tree.Add("Vehicle/performance/curve.txt",
                "[Power]\nForce = power/force.csv\nCurrent = power/current.csv\n" +
                "Params = power/params.csv\n" +
                "[Brake]\nForce = brake/force.csv\nCurrent = brake/current.csv\n" +
                "Params = brake/params.csv\n");
            string table = headers[h] + "\n0,90000\n100,30000\n";
            string paramsTable = headers[h] +
                "\nRequiredNotch_Up,1\nRequiredNotch_Down,-1\n" +
                "StepDelay_Up,0\nStepDelay_Down,0\n";
            tree.Add("Vehicle/performance/power/force.csv", table);
            tree.Add("Vehicle/performance/power/current.csv", table);
            tree.Add("Vehicle/performance/power/params.csv", paramsTable);
            tree.Add("Vehicle/performance/brake/force.csv", table);
            tree.Add("Vehicle/performance/brake/current.csv", table);
            tree.Add("Vehicle/performance/brake/params.csv", paramsTable);
            BveVehiclePerformanceLoader.Result loaded =
                BveVehiclePerformanceLoader.Load(
                    tree, "Vehicle/performance/curve.txt");
            Assert(loaded.Tables.Count == 4 &&
                loaded.StepParameters.Count == 2 &&
                loaded.Diagnostics.Count == 0,
                "comma-padded performance header was not loaded: " +
                headers[h] + " -> " +
                string.Join(" | ", loaded.Diagnostics.ToArray()));
            var controller = new BveVehicleRuntimeController();
            string diagnostic;
            Assert(controller.ConfigurePerformance(loaded, out diagnostic),
                "ConfigurePerformance rejected comma-header tables: " +
                headers[h] + " " + diagnostic);
        }
    }

    private static void TestPerformanceTableUtf16Variants()
    {
        // 9300-series power tables ship as UTF-16LE with BOM and no
        // charset declaration in the header. They must load instead of
        // silently dropping to the simplified motion model. Also cover
        // UTF-16BE with BOM, BOM-less UTF-16LE, and a declared utf-16le.
        var variants = new List<KeyValuePair<string, byte[]>>();
        string tableText =
            "BveTs Vehicle Performance Table 1.00,,,,\n" +
            "#,,1N,2N\n0,0,47580,61683\n60,0,22997,55063\n" +
            "120,0,8000,20000\n";
        string paramsText =
            "BveTs Vehicle Performance Table 1.00,,,,\n" +
            "RequiredNotch_Up,1,2,3\nRequiredNotch_Down,0,0,0\n" +
            "StepDelay_Up,0,0,0\nStepDelay_Down,0,0,0\n" +
            "JerkRegulation_Up,0,200,200\nJerkRegulation_Down,0,430,430\n";
        Func<Encoding, string, byte[]> withPreamble = (encoding, text) =>
        {
            byte[] preamble = encoding.GetPreamble();
            byte[] body = encoding.GetBytes(text);
            var bytes = new byte[preamble.Length + body.Length];
            Array.Copy(preamble, bytes, preamble.Length);
            Array.Copy(body, 0, bytes, preamble.Length, body.Length);
            return bytes;
        };
        variants.Add(new KeyValuePair<string, byte[]>("utf16le-bom",
            withPreamble(Encoding.Unicode, tableText)));
        variants.Add(new KeyValuePair<string, byte[]>("utf16be-bom",
            withPreamble(Encoding.BigEndianUnicode, tableText)));
        variants.Add(new KeyValuePair<string, byte[]>("utf16le-nobom",
            Encoding.Unicode.GetBytes(tableText)));
        variants.Add(new KeyValuePair<string, byte[]>("utf16le-declared",
            Encoding.Unicode.GetBytes(tableText.Replace(
                "Table 1.00", "Table 1.00:utf-16le"))));

        for (int v = 0; v < variants.Count; v++)
        {
            var tree = new InMemoryScenarioTree();
            tree.Add("Vehicle/performance/curve.txt",
                "[Power]\nForce = power/force.csv\nCurrent = power/current.csv\n" +
                "Params = power/params.csv\n" +
                "[Brake]\nForce = brake/force.csv\nCurrent = brake/current.csv\n" +
                "Params = brake/params.csv\n");
            byte[] tableBytes = variants[v].Value;
            tree.AddBytes("Vehicle/performance/power/force.csv", tableBytes);
            tree.AddBytes("Vehicle/performance/power/current.csv", tableBytes);
            tree.AddBytes("Vehicle/performance/power/params.csv",
                withPreamble(Encoding.Unicode, paramsText));
            string brakeTable =
                "BveTs Vehicle Performance Table 1.00,\n0,30000\n120,10000\n";
            tree.Add("Vehicle/performance/brake/force.csv", brakeTable);
            tree.Add("Vehicle/performance/brake/current.csv", brakeTable);
            tree.Add("Vehicle/performance/brake/params.csv",
                "BveTs Vehicle Performance Table 1.00,\n" +
                "RequiredNotch_Up,0\nRequiredNotch_Down,0\n" +
                "StepDelay_Up,0\nStepDelay_Down,0\n");
            BveVehiclePerformanceLoader.Result loaded =
                BveVehiclePerformanceLoader.Load(
                    tree, "Vehicle/performance/curve.txt");
            BveVehiclePerformanceTable powerForce;
            double sampled;
            string sampleDiagnostic;
            Assert(loaded.Tables.TryGetValue("Power.Force", out powerForce) &&
                powerForce.CurveCount == 3 &&
                powerForce.TrySample(0.0, 2, out sampled,
                    out sampleDiagnostic) &&
                Math.Abs(sampled - 61683.0) < 1e-9 &&
                loaded.StepParameters.ContainsKey("Power.Params"),
                "UTF-16 performance table was not loaded (" +
                variants[v].Key + "): " +
                string.Join(" | ", loaded.Diagnostics.ToArray()));
            var controller = new BveVehicleRuntimeController();
            string diagnostic;
            Assert(controller.ConfigurePerformance(loaded, out diagnostic),
                "ConfigurePerformance rejected UTF-16 tables (" +
                variants[v].Key + "): " + diagnostic);
        }
    }

    private static void TestPluginOrientedStepMappingSimulation()
    {
        // ATS-plugin-oriented data: 37 curves, RequiredNotch_Up 2..36,
        // StepDelay 0, but the driving handle only has 5 notches.
        const int curveCount = 37;
        var powerForce = new BveVehiclePerformanceTable
        {
            CurveCount = curveCount
        };
        var powerCurrent = new BveVehiclePerformanceTable
        {
            CurveCount = curveCount
        };
        for (int speed = 0; speed <= 120; speed += 20)
        {
            var forceValues = new double[curveCount];
            var currentValues = new double[curveCount];
            for (int curve = 0; curve < curveCount; curve++)
            {
                forceValues[curve] = 90000.0 * curve / (curveCount - 1) *
                    (1.0 - 0.65 * speed / 120.0);
                currentValues[curve] = forceValues[curve] / 100.0;
            }
            powerForce.Rows.Add(new BveVehiclePerformanceRow
            {
                SpeedKph = speed, Values = forceValues
            });
            powerCurrent.Rows.Add(new BveVehiclePerformanceRow
            {
                SpeedKph = speed, Values = currentValues
            });
        }
        var brakeForce = new BveVehiclePerformanceTable { CurveCount = 1 };
        brakeForce.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 0.0, Values = new[] { 60000.0 }
        });
        brakeForce.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 120.0, Values = new[] { 60000.0 }
        });
        var brakeCurrent = new BveVehiclePerformanceTable { CurveCount = 1 };
        brakeCurrent.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 0.0, Values = new[] { 0.0 }
        });
        brakeCurrent.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 120.0, Values = new[] { 0.0 }
        });

        var requiredUp = new double[curveCount];
        var requiredDown = new double[curveCount];
        var stepDelay = new double[curveCount];
        for (int curve = 0; curve < curveCount; curve++)
        {
            requiredUp[curve] = Math.Min(36.0, 2.0 + curve);
            requiredDown[curve] = -1.0;
            stepDelay[curve] = 0.0;
        }
        var powerParameters = new BveVehicleStepParameterTable
        {
            CurveCount = curveCount
        };
        powerParameters.Rows.Add("RequiredNotch_Up",
            new BveVehicleStepParameterRow
            {
                Name = "RequiredNotch_Up", Values = requiredUp
            });
        powerParameters.Rows.Add("RequiredNotch_Down",
            new BveVehicleStepParameterRow
            {
                Name = "RequiredNotch_Down", Values = requiredDown
            });
        powerParameters.Rows.Add("StepDelay_Up",
            new BveVehicleStepParameterRow
            {
                Name = "StepDelay_Up", Values = stepDelay
            });
        powerParameters.Rows.Add("StepDelay_Down",
            new BveVehicleStepParameterRow
            {
                Name = "StepDelay_Down", Values = stepDelay
            });

        // Without plugin configuration P5 cannot pass a curve
        // requiring notch 12 (no proportional mapping estimate).
        // With FWCHParam ceilings it can; P1 (SeriesLast=16) stops
        // at curve 15.
        string diagnostic;
        BveVehicleStepControlState nextStep;
        Assert(BveVehicleStepController.TryAdvance(powerParameters,
                new BveVehicleStepControlState { CurveIndex = 10 },
                5, 0.5, out nextStep, out diagnostic) &&
            nextStep.CurveIndex == 10,
            "unconfigured P5 unexpectedly passed a notch-12 step");
        var fwContext = new BveVehicleStepAdvanceContext
        {
            InternalNotchCeiling = 36
        };
        Assert(BveVehicleStepController.TryAdvance(powerParameters,
                new BveVehicleStepControlState { CurveIndex = 10 },
                5, 0.5, fwContext, out nextStep, out diagnostic) &&
            nextStep.CurveIndex == 11,
            "FWCH-ceiling P5 did not advance past a notch-12 step");
        var p1Context = new BveVehicleStepAdvanceContext
        {
            InternalNotchCeiling = 16
        };
        var p1State = new BveVehicleStepControlState();
        for (int i = 0; i < 100; i++)
        {
            Assert(BveVehicleStepController.TryAdvance(powerParameters,
                    p1State, 1, 0.1, p1Context,
                    out nextStep, out diagnostic),
                "FWCH P1 step failed: " + diagnostic);
            p1State = nextStep;
        }
        Assert(p1State.CurveIndex == 15,
            "FWCH P1 did not stop at the SeriesLast curve: " +
            p1State.CurveIndex);

        var performance = new BveVehiclePerformanceLoader.Result();
        performance.Tables.Add("Power.Force", powerForce);
        performance.Tables.Add("Power.Current", powerCurrent);
        performance.Tables.Add("Brake.Force", brakeForce);
        performance.Tables.Add("Brake.Current", brakeCurrent);
        performance.StepParameters.Add("Power.Params", powerParameters);
        var plugin = new BvePluginPerformanceConfig
        {
            SourceDescription = "FWCHParam.txt",
            HasFwCh = true,
            FwStepDelaySeconds = 0.33,
            FwSeriesLastInternalNotch = 16,
            FwParaLastInternalNotch = 16,
            FwLowCurrentLimitA = 390.0,
            FwMidCurrentLimitA = 465.0,
            FwHighCurrentLimitA = 470.0
        };
        plugin.FwInternalNotchCeilingByHandle[1] = 16;
        plugin.FwInternalNotchCeilingByHandle[2] = 16;
        plugin.FwInternalNotchCeilingByHandle[3] = 16;
        plugin.FwInternalNotchCeilingByHandle[4] = 17;
        plugin.FwInternalNotchCeilingByHandle[5] = 36;
        performance.PluginConfig = plugin;

        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 200000.0 }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, states, 100.0, out geometry),
            "plugin-mapping simulation rail was rejected");
        var vehicleObject = new UnityEngine.GameObject("Plugin Vehicle");
        var controller = new BveVehicleRuntimeController();
        Assert(controller.Initialize(vehicleObject, geometry, 0.0,
            new BveVehicleMotionConfig
            {
                MassKg = 250000.0,
                PowerNotchCount = 5,
                BrakeNotchCount = 6,
                MotorcarCount = 4,
                TotalCarCount = 7
            }),
            "plugin-config controller initialization failed");
        Assert(controller.ConfigurePerformance(performance, out diagnostic),
            "plugin-mapping ConfigurePerformance failed: " + diagnostic);
        controller.SetController(5, 0, 1);
        double maxKph = 0.0;
        double timeTo100Kph = -1.0;
        for (int i = 0; i < 3600; i++)
        {
            Assert(controller.Step(0.05, out diagnostic),
                "plugin-mapping simulation step failed: " + diagnostic);
            double kph = controller.MotionState.SpeedMps * 3.6;
            maxKph = Math.Max(maxKph, kph);
            if (timeTo100Kph < 0.0 && kph >= 100.0)
                timeTo100Kph = (i + 1) * 0.05;
        }
        double finalKph = controller.MotionState.SpeedMps * 3.6;
        Console.WriteLine("Plugin-oriented P5 simulation: curve=" +
            controller.PowerStepState.CurveIndex +
            ", 100 km/h at " + timeTo100Kph.ToString("0.0") +
            " s, final=" + finalKph.ToString("0.0") +
            " km/h, max=" + maxKph.ToString("0.0") + " km/h (180 s)");
        Assert(controller.PowerStepState.CurveIndex == curveCount - 1 &&
            timeTo100Kph > 0.0 && finalKph > 100.0 && maxKph <= 140.0,
            "FWCH-configured P5 did not reach practical speed");
    }

    private static void TestRuntimeUiToolkitThemeFallback()
    {
        // Fresh CI checkouts have no generated RuntimePanelSettings asset.
        // The runtime must still assign the bundled theme (otherwise UI
        // Toolkit renders no text) and a Japanese OS font.
        var theme = new UnityEngine.UIElements.ThemeStyleSheet
        {
            name = "UnityDefaultTheme"
        };
        try
        {
            UnityEngine.Resources.SetForValidation(
                "BVE/RuntimePanelSettings", null);
            UnityEngine.Resources.SetForValidation(
                "BVE/UnityDefaultTheme", theme);
            var parent = new UnityEngine.GameObject("UI Parent");
            UnityEngine.UIElements.PanelSettings panelSettings;
            UnityEngine.UIElements.UIDocument document =
                BveRuntimeUiToolkit.CreateDocument(
                    parent.transform, "Test UI", 10, out panelSettings);
            Assert(document != null && panelSettings != null,
                "runtime UI document was not created without the asset");
            Assert(object.ReferenceEquals(
                    panelSettings.themeStyleSheet, theme),
                "bundled theme was not assigned when the " +
                "PanelSettings asset was missing");
            Assert(BveRuntimeUiToolkit.JapaneseFont != null,
                "Japanese OS font was not resolved");
            // Overlay layering: cab panel/black bars at the back, then the
            // driving HUD, then settings, with the scenario menu frontmost.
            Assert(BveRuntimeUiToolkit.CabPanelSortingOrder <
                    BveRuntimeUiToolkit.DrivingHudSortingOrder &&
                BveRuntimeUiToolkit.DrivingHudSortingOrder <
                    BveRuntimeUiToolkit.GraphicsSettingsSortingOrder &&
                BveRuntimeUiToolkit.GraphicsSettingsSortingOrder <
                    BveRuntimeUiToolkit.ScenarioMenuSortingOrder,
                "overlay sorting orders are not back-to-front");
            Assert(document.sortingOrder == 10 &&
                    panelSettings.sortingOrder == 10,
                "sorting order was not applied to both document and panel");
            Assert(!string.IsNullOrEmpty(BveRuntimeUiToolkit.BuildId),
                "build identifier shown on menu/HUD is empty");
            UnityEngine.UIElements.Label label =
                BveRuntimeUiToolkit.CreateLabel("シナリオ一覧", 18, true);
            Assert(label.style.unityFontDefinition != null,
                "Japanese font was not applied to labels");
        }
        finally
        {
            UnityEngine.Resources.SetForValidation(
                "BVE/UnityDefaultTheme", null);
        }
    }

    // 2026-12-27 device report: brake far too strong, doors never
    // operated. Reproduces the Hankyu 5300-series chopper brake table
    // (14 step curves, RequiredNotch_Up = 2 on every curve, 305 A
    // authored limit) and a 9300-series single-curve table, and checks
    // the applied deceleration stages by notch within nominal rates.
    private static void TestBrakeCalibrationAndDoors()
    {
        string diagnostic;
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 200000.0 }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, states, 100.0, out geometry),
            "brake calibration rail was rejected");

        // 5300-series brake force/current per motor car at 60 km/h.
        double[] chopperForce =
        {
            0, 0, 0, 0, 13137, 21110, 31620, 43760, 58981, 80635,
            104825, 104825, 104825, 104825
        };
        double[] chopperCurrent =
        {
            0, 0, 0, 0, 143, 214, 288, 366, 454, 570, 700, 700, 700, 700
        };
        var decelByNotch = new double[8];
        for (int notch = 1; notch <= 7; notch++)
        {
            BveVehicleRuntimeController controller =
                BuildBrakeTestController(geometry, chopperForce,
                    chopperCurrent, 305.0, 7,
                    "MotorcarWeight = 36700\nTrailerWeight = 24600\n" +
                    "MotorcarCount = 6\nTrailerCount = 2\n" +
                    "MotorcarInertiaFactor = 0.12\n" +
                    "TrailerInertiaFactor = 0.5\n",
                    new BveAirBrakeConfiguration
                    {
                        Type = BveAirBrakeType.Ecb,
                        BrakeNotchCount = 7,
                        MaximumPressurePa = 350000.0,
                        PressureRates = new[]
                        {
                            0.0, 0.142857, 0.285714, 0.428571, 0.571429,
                            0.714286, 0.857143, 1.0, 1.115
                        },
                        LeverDelaySeconds = 0.0,
                        BlendMode = BveAirBrakeBlendMode.LockoutValve,
                        BlendMaximumPressurePa = 350000.0,
                        BlendInitialPressurePa = 0.0,
                        RegenerationLimitKph = 15.0,
                        BrakePistonAreaM2 = 0.7,
                        BcApplySpeed = 700.0,
                        BcReleaseSpeed = 350.0,
                        BcApplyStartPa = 20000.0,
                        BcReleaseStartPa = 20000.0
                    }, 8, out diagnostic);
            Assert(controller != null,
                "5300 brake test controller failed: " + diagnostic);
            controller.MotionState.SpeedMps = 60.0 / 3.6;
            controller.SetController(0, notch, 1);
            for (int i = 0; i < 180; i++)
                Assert(controller.Step(1.0 / 60.0, out diagnostic),
                    "5300 brake step failed: " + diagnostic);
            decelByNotch[notch] =
                controller.LastBrakeDecelerationKmhPerSecond;
        }
        Console.WriteLine("5300 brake decel by notch km/h/s: B1=" +
            decelByNotch[1].ToString("0.00") + " B2=" +
            decelByNotch[2].ToString("0.00") + " B3=" +
            decelByNotch[3].ToString("0.00") + " B4=" +
            decelByNotch[4].ToString("0.00") + " B5=" +
            decelByNotch[5].ToString("0.00") + " B6=" +
            decelByNotch[6].ToString("0.00") + " B7=" +
            decelByNotch[7].ToString("0.00"));
        for (int notch = 2; notch <= 7; notch++)
            Assert(decelByNotch[notch] >= decelByNotch[notch - 1] - 0.05,
                "5300 brake deceleration did not stage monotonically at B" +
                notch);
        Assert(decelByNotch[1] < 1.0 && decelByNotch[2] < 1.3,
            "5300 low brake notches are still too strong");
        // No 3.7 km/h/s cap: authored data gives about 3.78.
        Assert(decelByNotch[7] > 3.7 && decelByNotch[7] < 4.0,
            "5300 full service brake not at authored value: " +
            decelByNotch[7]);

        // 9300-series single-curve brake (61.5 kN / 523 A per motor
        // car, 453 A authored limit, air supplement).
        var singleDecel = new double[7];
        for (int notch = 1; notch <= 6; notch++)
        {
            BveVehicleRuntimeController controller =
                BuildBrakeTestController(geometry,
                    new[] { 61506.0 }, new[] { 523.0 }, 453.0, 6,
                    "MotorcarWeight = 34500\nTrailerWeight = 26060\n" +
                    "MotorcarCount = 3\nTrailerCount = 5\n" +
                    "MotorcarInertiaFactor = 0.1\n" +
                    "TrailerInertiaFactor = 0.05\n",
                    new BveAirBrakeConfiguration
                    {
                        Type = BveAirBrakeType.Ecb,
                        BrakeNotchCount = 6,
                        MaximumPressurePa = 270000.0,
                        PressureRates = new[]
                        {
                            0.0, 0.245, 0.39, 0.536, 0.681, 0.855, 1.0,
                            1.135
                        },
                        LeverDelaySeconds = 0.0,
                        BlendMode = BveAirBrakeBlendMode.AirSupplement,
                        BlendMaximumPressurePa = 310000.0,
                        BlendInitialPressurePa = 40000.0,
                        RegenerationLimitKph = 1.2,
                        AirSupplementShoeFriction = 0.28,
                        BrakePistonAreaM2 = 0.52,
                        BrakeShoeFrictionA = 0.415,
                        BrakeShoeFrictionB = 0.009,
                        BrakeShoeFrictionC = 0.022,
                        BcApplySpeed = 600.0,
                        BcReleaseSpeed = 300.0
                    }, 8, out diagnostic);
            Assert(controller != null,
                "9300 brake test controller failed: " + diagnostic);
            controller.MotionState.SpeedMps = 60.0 / 3.6;
            controller.SetController(0, notch, 1);
            for (int i = 0; i < 300; i++)
                Assert(controller.Step(1.0 / 60.0, out diagnostic),
                    "9300 brake step failed: " + diagnostic);
            singleDecel[notch] =
                controller.LastBrakeDecelerationKmhPerSecond;
        }
        Console.WriteLine("9300 brake decel by notch km/h/s: B1=" +
            singleDecel[1].ToString("0.00") + " B3=" +
            singleDecel[3].ToString("0.00") + " B6=" +
            singleDecel[6].ToString("0.00"));
        // Staged by the authored pressure-command equivalent; full
        // service exceeds the old 3.7 cap (about 4.7 in this
        // unpinned-speed harness) because no cap is applied.
        Assert(singleDecel[1] < 2.0 &&
            singleDecel[1] < singleDecel[3] &&
            singleDecel[3] < singleDecel[6] &&
            singleDecel[6] > 4.0,
            "9300 single-curve brake did not stage by authored command");

        // Door operation at a booked stop.
        var doors = new BveDoorRuntime();
        doors.Configure(3.0);
        var stop = new BveRouteTimetableStop
        {
            StationName = "京都河原町",
            DoorDirection = -1,
            HasStoppageTime = true,
            StoppageTimeSeconds = 30.0
        };
        doors.Update(0.05, 0.0, stop, true, 30.0, 1);
        // No authored opening time: doors open instantly.
        Assert(doors.State == BveDoorState.Open &&
            doors.OpenSide == -1 && doors.IsNotFullyClosed,
            "doors did not open on arrival at the stop");
        bool opening;
        int side;
        Assert(doors.TryConsumeSoundRequest(out opening, out side) &&
            opening && side == -1,
            "door open sound was not requested for the left side");
        for (int i = 0; i < 70; i++)
            doors.Update(0.05, 0.0, stop, true, 26.0, 1);
        Assert(doors.State == BveDoorState.Open,
            "doors did not reach the open state");
        // No auto-close margin: still open at 3.5 s remaining,
        // closing starts at exactly CloseTime (3.0 s) remaining.
        doors.Update(0.05, 0.0, stop, true, 3.5, 1);
        Assert(doors.State == BveDoorState.Open,
            "doors started closing with an estimated margin");
        doors.Update(0.05, 0.0, stop, true, 3.0, 1);
        Assert(doors.State == BveDoorState.Closing,
            "doors did not start closing at CloseTime before departure");
        Assert(doors.TryConsumeSoundRequest(out opening, out side) &&
            !opening,
            "door close sound was not requested");
        for (int i = 0; i < 70; i++)
            doors.Update(0.05, 0.0, stop, true, 0.0, 1);
        Assert(doors.State == BveDoorState.Closed &&
            !doors.IsNotFullyClosed,
            "doors did not close fully");
        doors.Update(0.05, 0.0, stop, true, 0.0, 1);
        Assert(doors.State == BveDoorState.Closed,
            "doors reopened automatically at the served stop");
        doors.RequestToggle();
        doors.Update(0.05, 0.0, stop, true, 0.0, 1);
        Assert(doors.State == BveDoorState.Open,
            "manual door button did not reopen the doors");
    }

    private static BveVehicleRuntimeController BuildBrakeTestController(
        BveTrackRailGeometry geometry,
        double[] brakeForce, double[] brakeCurrent,
        double currentLimitA, int brakeNotchCount,
        string dynamics, BveAirBrakeConfiguration airBrake,
        int carCount, out string diagnostic,
        double[] requiredNotchUp = null)
    {
        diagnostic = string.Empty;
        int curves = brakeForce.Length;
        var performance = new BveVehiclePerformanceLoader.Result();
        var powerForce = new BveVehiclePerformanceTable { CurveCount = 1 };
        powerForce.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 0.0, Values = new[] { 0.0 }
        });
        powerForce.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 120.0, Values = new[] { 0.0 }
        });
        var powerCurrent = new BveVehiclePerformanceTable { CurveCount = 1 };
        powerCurrent.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 0.0, Values = new[] { 0.0 }
        });
        powerCurrent.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 120.0, Values = new[] { 0.0 }
        });
        var brakeForceTable =
            new BveVehiclePerformanceTable { CurveCount = curves };
        brakeForceTable.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 0.0, Values = brakeForce
        });
        brakeForceTable.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 120.0, Values = brakeForce
        });
        var brakeCurrentTable =
            new BveVehiclePerformanceTable { CurveCount = curves };
        brakeCurrentTable.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 0.0, Values = brakeCurrent
        });
        brakeCurrentTable.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 120.0, Values = brakeCurrent
        });
        performance.Tables.Add("Power.Force", powerForce);
        performance.Tables.Add("Power.Current", powerCurrent);
        performance.Tables.Add("Brake.Force", brakeForceTable);
        performance.Tables.Add("Brake.Current", brakeCurrentTable);
        var parameters = new BveVehicleStepParameterTable
        {
            CurveCount = curves
        };
        var requiredUp = new double[curves];
        var requiredDown = new double[curves];
        var stepUp = new double[curves];
        var stepDown = new double[curves];
        var limitEmpty = new double[curves];
        var limitFull = new double[curves];
        for (int i = 0; i < curves; i++)
        {
            requiredUp[i] = requiredNotchUp != null &&
                i < requiredNotchUp.Length ? requiredNotchUp[i] : 2.0;
            stepUp[i] = requiredNotchUp != null ? 0.0 : 0.33;
            limitEmpty[i] = currentLimitA;
            limitFull[i] = currentLimitA * 1.3;
        }
        parameters.Rows.Add("RequiredNotch_Up",
            new BveVehicleStepParameterRow
            { Name = "RequiredNotch_Up", Values = requiredUp });
        parameters.Rows.Add("RequiredNotch_Down",
            new BveVehicleStepParameterRow
            { Name = "RequiredNotch_Down", Values = requiredDown });
        parameters.Rows.Add("StepDelay_Up",
            new BveVehicleStepParameterRow
            { Name = "StepDelay_Up", Values = stepUp });
        parameters.Rows.Add("StepDelay_Down",
            new BveVehicleStepParameterRow
            { Name = "StepDelay_Down", Values = stepDown });
        parameters.Rows.Add("CurrentLimitingValue_Empty",
            new BveVehicleStepParameterRow
            { Name = "CurrentLimitingValue_Empty", Values = limitEmpty });
        parameters.Rows.Add("CurrentLimitingValue_Full",
            new BveVehicleStepParameterRow
            { Name = "CurrentLimitingValue_Full", Values = limitFull });
        performance.StepParameters.Add("Brake.Params", parameters);

        BveVehicleParametersDocument document =
            BveVehicleParametersParser.Parse("BrakeTest.txt",
                "BveTs Vehicle Parameters 2.01:utf-8\nFirstCar = M\n" +
                "[Cab]\nPowerNotchCount = 5\nBrakeNotchCount = " +
                brakeNotchCount + "\n[Ecb]\nMaximumPressure = 350000\n" +
                "[Dynamics]\n" + dynamics + "CarLength = 18.9\n");
        BveVehicleConsistLayout layout;
        if (!BveVehicleConsistLayout.TryCreate(
                document, out layout, out diagnostic))
            return null;
        var controller = new BveVehicleRuntimeController();
        var config = new BveVehicleMotionConfig
        {
            MassKg = layout.EffectiveInertialMassKg,
            PowerNotchCount = 5,
            BrakeNotchCount = brakeNotchCount,
            MotorcarCount = document.MotorcarCount,
            TotalCarCount = carCount
        };
        if (!controller.Initialize(
                new UnityEngine.GameObject("Brake Test"), geometry, 0.0,
                config))
        {
            diagnostic = "Initialize failed";
            return null;
        }
        controller.SetConsistLayout(layout);
        if (!controller.ConfigurePerformance(performance, out diagnostic))
            return null;
        if (!controller.ConfigureAirBrakeSystem(
                airBrake, carCount, out diagnostic))
            return null;
        return controller;
    }


    // 2026-12-28 report (build 28a residuals): 9300-series B3 braked
    // weaker than B2, 9000-series B4-B6 were identical, 7300-series
    // full service reached only 2.20 km/h/s, and one swipe ran to
    // full notch. Reproduces the 9000-series five-curve supplement
    // table and the 7300-series single-curve lockout table with the
    // authored PressureRates shape (service rates plus a trailing
    // emergency rate) at a pinned 60 km/h, and checks strictly
    // increasing deceleration capped at the 3.7 km/h/s nominal rate.
    private static void TestBrakeStagingAndSwipe28b()
    {
        string diagnostic;
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 200000.0 }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, states, 100.0, out geometry),
            "brake staging rail was rejected");

        // PressureRates indexing: 8 authored values for 6 notches
        // (neutral, B1-B6, emergency) must index directly, not
        // interpolate toward the emergency rate.
        var ratesConfig = new BveAirBrakeConfiguration
        {
            BrakeNotchCount = 6,
            PressureRates = new[]
            {
                0.0, 0.245, 0.39, 0.536, 0.681, 0.855, 1.0, 1.135
            }
        };
        Assert(Math.Abs(BveAirBrakeModel.BrakeCommandRatio(
                ratesConfig, 1) - 0.245) < 1e-9 &&
            Math.Abs(BveAirBrakeModel.BrakeCommandRatio(
                ratesConfig, 6) - 1.0) < 1e-9,
            "PressureRates with trailing emergency rate mis-indexed");

        // 9000 series: five brake curves at 0.25/0.5/0.75/1/1 of
        // 61.9 kN per motor car, RequiredNotch_Up 2..6, air
        // supplement. B4-B6 electric force is identical, so staging
        // must come from the pneumatic supplement and command ratio.
        var decel9000 = new double[7];
        for (int notch = 1; notch <= 6; notch++)
        {
            BveVehicleRuntimeController controller =
                BuildBrakeTestController(geometry,
                    new[] { 15482.0, 30964.0, 46446.0, 61928.0, 61928.0 },
                    new[] { 164.6, 283.1, 401.7, 520.3, 520.3 },
                    0.0, 6,
                    "MotorcarWeight = 34500\nTrailerWeight = 26620\n" +
                    "MotorcarCount = 3\nTrailerCount = 5\n" +
                    "MotorcarInertiaFactor = 0.1\n" +
                    "TrailerInertiaFactor = 0.05\n",
                    new BveAirBrakeConfiguration
                    {
                        Type = BveAirBrakeType.Ecb,
                        BrakeNotchCount = 6,
                        MaximumPressurePa = 270000.0,
                        PressureRates = new[]
                        {
                            0.0, 0.245, 0.39, 0.536, 0.681, 0.855, 1.0,
                            1.135
                        },
                        LeverDelaySeconds = 0.07,
                        BlendMode = BveAirBrakeBlendMode.AirSupplement,
                        BlendMaximumPressurePa = 310000.0,
                        BlendInitialPressurePa = 20000.0,
                        RegenerationLimitKph = 0.0,
                        AirSupplementShoeFriction = 0.28,
                        BrakePistonAreaM2 = 0.505,
                        BrakeShoeFrictionA = 0.415,
                        BrakeShoeFrictionB = 0.011,
                        BrakeShoeFrictionC = 0.022,
                        BcApplySpeed = 500.0,
                        BcReleaseSpeed = 300.0
                    }, 8, out diagnostic,
                    new[] { 2.0, 3.0, 4.0, 5.0, 6.0 });
            Assert(controller != null,
                "9000 brake test controller failed: " + diagnostic);
            controller.SetController(0, notch, 1);
            for (int i = 0; i < 600; i++)
            {
                controller.MotionState.SpeedMps = 60.0 / 3.6;
                Assert(controller.Step(1.0 / 60.0, out diagnostic),
                    "9000 brake step failed: " + diagnostic);
            }
            decel9000[notch] =
                controller.LastBrakeDecelerationKmhPerSecond;
        }
        Console.WriteLine("9000 brake decel by notch km/h/s: B1=" +
            decel9000[1].ToString("0.00") + " B4=" +
            decel9000[4].ToString("0.00") + " B5=" +
            decel9000[5].ToString("0.00") + " B6=" +
            decel9000[6].ToString("0.00"));
        for (int notch = 2; notch <= 6; notch++)
            Assert(decel9000[notch] > decel9000[notch - 1] + 0.05,
                "9000 brake deceleration not strictly increasing at B" +
                notch + ": " + decel9000[notch - 1] + " -> " +
                decel9000[notch]);
        // No 3.7 cap: authored staging gives about 4.44 at B6.
        Assert(decel9000[6] > 4.0 && decel9000[6] < 4.8,
            "9000 full service brake not at authored value: " +
            decel9000[6]);

        // 7300 series 4M4T: single brake curve 41.8 kN per motor car,
        // no authored current limit, lockout valve. The pneumatic
        // delayed fill must cover the electric shortfall so full
        // service approaches the nominal rate instead of 2.20.
        var decel7300 = new double[7];
        for (int notch = 1; notch <= 6; notch++)
        {
            BveVehicleRuntimeController controller =
                BuildBrakeTestController(geometry,
                    new[] { 41753.0 }, new[] { 423.8 }, 0.0, 6,
                    "MotorcarWeight = 36650\nTrailerWeight = 26600\n" +
                    "MotorcarCount = 4\nTrailerCount = 4\n" +
                    "MotorcarInertiaFactor = 0.1\n" +
                    "TrailerInertiaFactor = 0.05\n",
                    new BveAirBrakeConfiguration
                    {
                        Type = BveAirBrakeType.Ecb,
                        BrakeNotchCount = 6,
                        MaximumPressurePa = 300000.0,
                        PressureRates = new[]
                        {
                            0.0, 0.285714, 0.428571, 0.571429, 0.714286,
                            0.857143, 1.0, 1.133
                        },
                        LeverDelaySeconds = 0.0,
                        BlendMode = BveAirBrakeBlendMode.LockoutValve,
                        BlendMaximumPressurePa = 340000.0,
                        BlendInitialPressurePa = 0.0,
                        RegenerationLimitKph = 24.0,
                        BrakePistonAreaM2 = 0.7,
                        BcApplySpeed = 700.0,
                        BcReleaseSpeed = 350.0,
                        BcApplyStartPa = 20000.0,
                        BcReleaseStartPa = 20000.0
                    }, 8, out diagnostic, new[] { 0.0 });
            Assert(controller != null,
                "7300 brake test controller failed: " + diagnostic);
            controller.SetController(0, notch, 1);
            for (int i = 0; i < 600; i++)
            {
                controller.MotionState.SpeedMps = 60.0 / 3.6;
                Assert(controller.Step(1.0 / 60.0, out diagnostic),
                    "7300 brake step failed: " + diagnostic);
            }
            decel7300[notch] =
                controller.LastBrakeDecelerationKmhPerSecond;
        }
        Console.WriteLine("7300 brake decel by notch km/h/s: B1=" +
            decel7300[1].ToString("0.00") + " B3=" +
            decel7300[3].ToString("0.00") + " B6=" +
            decel7300[6].ToString("0.00"));
        for (int notch = 2; notch <= 6; notch++)
            Assert(decel7300[notch] > decel7300[notch - 1] + 0.05,
                "7300 brake deceleration not strictly increasing at B" +
                notch + ": " + decel7300[notch - 1] + " -> " +
                decel7300[notch]);
        Assert(decel7300[6] > 3.3,
            "7300 full service brake still weak: " +
            decel7300[6]);

        // Swipe sensitivity: default 12% of screen height per notch,
        // so a third-of-screen swipe moves about 3 notches, not full.
        Assert(Math.Abs(BveDrivingInputRuntime
                .ComputeSwipeNotchDragDistance(1000f,
                    BveCabDisplaySettingsRuntime
                        .DefaultSwipeNotchDistancePercent) - 120f) < 0.01f,
            "default swipe notch distance is not 12% of screen height");
        Assert(Math.Abs(BveDrivingInputRuntime
                .ComputeSwipeNotchDragDistance(1000f, 6) - 60f) < 0.01f &&
            Math.Abs(BveDrivingInputRuntime
                .ComputeSwipeNotchDragDistance(1000f, 99) - 200f) < 0.01f,
            "swipe notch distance setting range/clamp wrong");
    }

    // 2026-12-28 instruction: every performance value from the
    // scenario source files, no estimation. Plugin configuration
    // files (RC_*.csv/ini, FWCHParam.txt) are read; dummy power
    // tables give zero traction while the real brake table works.
    private static void TestPerformanceSource28bRework()
    {
        // RC plugin table + AdjustCurrentLimiting via detailmodules.
        var rcTree = new SelectiveInMemoryScenarioTree();
        rcTree.Add("Vehicle/ATS/5300_8/detailmodules.txt",
            "MotorMaster.dll\nResistanceControllerPlugIn\\RC_8.dll\n");
        rcTree.Add(
            "Vehicle/ATS/5300_8/ResistanceControllerPlugIn/RC_8.csv",
            "Resistance Controller Plugin Performance Table 1.00,,,,\n" +
            "#,S1,S2,S3\n" +
            "RequiredNotch_Up,1,2,5\n" +
            "RequiredNotch_Down,0,-1,0\n" +
            "Stepdelay_Up_On,0,0.33,0.99\n" +
            "CurrentLimitingValue_Empty,1000,390,390\n" +
            "CurrentLimitingValue_Full,1000,470,470\n");
        rcTree.Add(
            "Vehicle/ATS/5300_8/ResistanceControllerPlugIn/RC_8.ini",
            "[AdjustCurrentLimiting]\nMaxNotch = 3\nRate = 0.8\n");
        BvePluginPerformanceConfig rc =
            BvePluginPerformanceConfigLoader.Load(rcTree,
                "Vehicle/Vehicle.txt", "ATS\\5300_8\\DetailManager.dll");
        Assert(rc != null && rc.PowerStepParameters != null &&
            rc.PowerStepParameters.CurveCount == 3 &&
            rc.HasAdjustCurrentLimiting &&
            rc.AdjustCurrentLimitingMaxNotch == 3 &&
            Math.Abs(rc.AdjustCurrentLimitingRate - 0.8) < 1e-9,
            "RC plugin configuration was not loaded");
        Assert(Math.Abs(BveVehicleStepController.ResolveCurrentLimitA(
                rc.PowerStepParameters, 1, 0.0) - 390.0) < 1e-9 &&
            Math.Abs(BveVehicleStepController.ResolveCurrentLimitA(
                rc.PowerStepParameters, 1, 1.0) - 470.0) < 1e-9,
            "RC current limits 390/470 A were not read");
        double stepDelay;
        Assert(BveVehicleStepController.TryGetStepParameterValue(
                rc.PowerStepParameters, "StepDelay_Up", 2,
                out stepDelay) && Math.Abs(stepDelay - 0.99) < 1e-9,
            "RC Stepdelay_Up_On was not mapped to StepDelay_Up");
        Assert(Math.Abs(rc.AdjustCurrentLimitFactor(1) - 0.8666667) < 1e-6 &&
            Math.Abs(rc.AdjustCurrentLimitFactor(2) - 0.9333333) < 1e-6 &&
            rc.AdjustCurrentLimitFactor(3) == 1.0,
            "AdjustCurrentLimiting factor interpretation changed");

        // FWCHParam via detailmodules (7300-series 1C4M values).
        var fwTree = new SelectiveInMemoryScenarioTree();
        fwTree.Add("Vehicle/ATS/1C4M/detailmodules.txt",
            ";commented.dll\n..\\..\\Common\\FWCH.dll\n");
        fwTree.Add("Vehicle/ATS/1C4M/FWCHParam.txt",
            "TimeConstant.StepUp = 330;\n" +
            "Step.SeriesLast = 16;\nStep.ParaLast = 16;\n" +
            "Step.FW_P3 = 16;\nStep.FW_P4 = 17;\nStep.FW_P5 = 18;\n" +
            "LowCurrentLimit = 390.0;\nMidCurrentLimit = 465.0;\n" +
            "HighCurrentLimit = 470.0;\n");
        BvePluginPerformanceConfig fw =
            BvePluginPerformanceConfigLoader.Load(fwTree,
                "Vehicle/Vehicle.txt", "ATS\\1C4M\\DetailManager.dll");
        Assert(fw != null && fw.HasFwCh &&
            Math.Abs(fw.FwStepDelaySeconds - 0.33) < 1e-9 &&
            fw.FwInternalNotchCeilingByHandle[1] == 16 &&
            fw.FwInternalNotchCeilingByHandle[5] == 18 &&
            fw.FwCurrentLimitForInternalNotch(16) == 390.0 &&
            fw.FwCurrentLimitForInternalNotch(18) == 470.0,
            "FWCHParam configuration was not loaded");

        // No plugin configuration: loader returns null, no estimate.
        var emptyTree = new SelectiveInMemoryScenarioTree();
        Assert(BvePluginPerformanceConfigLoader.Load(emptyTree,
                "Vehicle/Vehicle.txt", "ATS\\DetailManager.dll") == null,
            "missing plugin configuration was invented");

        // Dummy power table: zero traction, real brake table used.
        var states = new List<BveRailState>
        {
            new BveRailState { TrackPosition = 0.0 },
            new BveRailState { TrackPosition = 200000.0 }
        };
        BveTrackRailGeometry geometry;
        Assert(BveTrackGeometryBuilder.TryBuildRail(
            0, states, 100.0, out geometry),
            "dummy-power rail was rejected");
        var performance = new BveVehiclePerformanceLoader.Result
        {
            HasDummyPowerTable = true
        };
        var brakeForce = new BveVehiclePerformanceTable { CurveCount = 1 };
        brakeForce.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 0.0, Values = new[] { 60000.0 }
        });
        brakeForce.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 120.0, Values = new[] { 60000.0 }
        });
        var brakeCurrent = new BveVehiclePerformanceTable { CurveCount = 1 };
        brakeCurrent.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 0.0, Values = new[] { 500.0 }
        });
        brakeCurrent.Rows.Add(new BveVehiclePerformanceRow
        {
            SpeedKph = 120.0, Values = new[] { 500.0 }
        });
        performance.Tables.Add("Brake.Force", brakeForce);
        performance.Tables.Add("Brake.Current", brakeCurrent);
        var controller = new BveVehicleRuntimeController();
        Assert(controller.Initialize(
                new UnityEngine.GameObject("Dummy Power"), geometry, 0.0,
                new BveVehicleMotionConfig
                {
                    MassKg = 250000.0, PowerNotchCount = 5,
                    BrakeNotchCount = 6, MotorcarCount = 4,
                    TotalCarCount = 8
                }),
            "dummy-power controller initialization failed");
        string diagnostic;
        Assert(controller.ConfigurePerformance(performance,
                out diagnostic) &&
            diagnostic.Contains("力行表なし（DLL内のみ）") &&
            controller.PerformanceSourceDiagnosticText()
                .Contains("公称フォールバックなし"),
            "dummy power table was not accepted with provenance: " +
            diagnostic);
        controller.SetController(5, 0, 1);
        for (int i = 0; i < 60; i++)
            Assert(controller.Step(1.0 / 60.0, out diagnostic),
                "dummy-power step failed: " + diagnostic);
        Assert(controller.MotionState.SpeedMps == 0.0,
            "dummy power table produced estimated traction");
        controller.MotionState.SpeedMps = 60.0 / 3.6;
        controller.SetController(0, 6, 1);
        Assert(controller.Step(1.0 / 60.0, out diagnostic) &&
            controller.LastBrakeDecelerationKmhPerSecond > 0.0,
            "real brake table was not used with dummy power");

        // Authored resistance factors parse from Parameters.
        BveVehicleParametersDocument parameters =
            BveVehicleParametersParser.Parse("Parameters.txt",
                "BveTs Vehicle Parameters 2.01:utf-8\nFirstCar = M\n" +
                "[OneLeverCab]\nPowerNotchCount = 5\n" +
                "BrakeNotchCount = 6\n[Ecb]\nMaximumPressure = 280000\n" +
                "[Dynamics]\nMotorcarWeight = 35000\n" +
                "TrailerWeight = 27850\nMotorcarCount = 4\n" +
                "TrailerCount = 4\n" +
                "RunningResistanceFactor = 0.86, 40, 2950\n" +
                "[ViewPoint]\nX = -0.87\nY = 2.41\nZ = -1.058\n");
        Assert(parameters.RunningResistanceFactors != null &&
            parameters.RunningResistanceFactors.Length == 3 &&
            Math.Abs(parameters.RunningResistanceFactors[0] - 0.86) < 1e-9 &&
            parameters.HasViewPoint &&
            Math.Abs(parameters.ViewPointX + 0.87) < 1e-9,
            "RunningResistanceFactor/ViewPoint were not parsed");

        // Remaining dwell measured to the authored departure time.
        var stopRuntime = new BveStationStopRuntime();
        var stop = new BveRouteTimetableStop
        {
            StationName = "Test",
            TrackPosition = 1000.0,
            RearStopMarginM = -10.0,
            ForwardStopMarginM = 10.0,
            HasDepartureTime = true,
            DepartureTimeHours = 12.0f + 1.0f / 60.0f,
            HasStoppageTime = true,
            StoppageTimeSeconds = 30.0
        };
        stopRuntime.Configure(new[] { stop });
        stopRuntime.Update(1000.0, 1, 0.0, 0.1, 12.0 * 3600.0 + 30.0);
        Assert(stopRuntime.IsStoppedAtStop &&
            Math.Abs(stopRuntime.RemainingDwellSeconds - 30.0) < 1.0,
            "remaining dwell not measured to departure: " +
            stopRuntime.RemainingDwellSeconds);
        stopRuntime.Update(1000.0, 1, 0.0, 0.1, 12.0 * 3600.0 + 120.0);
        Assert(stopRuntime.RemainingDwellSeconds == 0.0 &&
            stopRuntime.CanDepart,
            "late arrival could not depart after departure time");
    }

    private static void TestAccelLoadingAts28a()
    {
        // No nominal fallback force exists any more.
        var config = new BveVehicleMotionConfig
        {
            MassKg = 300000.0,
            PowerNotchCount = 5,
            BrakeNotchCount = 7
        };
        BveVehicleMotionState notchNext;
        string notchDiagnostic;
        Assert(BveVehicleMotionModel.TryStep(config,
                new BveVehicleMotionState(), 5, 0, 1, 1.0,
                out notchNext, out notchDiagnostic) &&
            notchNext.SpeedMps == 0.0,
            "notch-only model synthesized fallback force");
        Assert(BveDistanceLodController.CappedBoundsRadius(450f) <= 100f,
            "LOD bounds contribution cap was not lowered");

        // Structure list: null blank rows and ';' comments are authored.
        BveStructureListDocument list = BveStructureListParser.Parse(
            "Scenarios/test/list.csv",
            "BveTs Structure List 2.00\n" +
            "null,\n" +
            "wall,Structures\\wall.x ;comment\n" +
            "roof,Structures\\roof.x,extra\n");
        Assert(list.Entries.Count == 2 && list.Entries.ContainsKey("wall") &&
            list.Entries.ContainsKey("roof"),
            "structure list null/comment/extra-field rows were dropped");

        // ATS: route speed limit, type17 check, confirm, panel values.
        var ats = new BveAtsRuntime();
        Assert(ats.Mode != BveAtsMode.Disabled,
            "ATS must default to enabled");
        Assert(ats.SetRouteSpeedLimit(45.0), "route speed limit rejected");
        ats.Update(20.0); // 72 km/h
        Assert(ats.IsOverspeedWarning, "overspeed warning did not trigger");
        Assert(ats.NotifyRouteBeacon(17, 1, 3), "type17 beacon rejected");
        Assert(ats.CheckSpeedKph == 50.0 && ats.IsConfirmRequired &&
            ats.IsBrakeInterventionActive,
            "type17 50km/h check did not require confirmation");
        double panel;
        Assert(ats.TryGetPanelValue(35, out panel) && panel == 1.0,
            "ats35 confirmation lamp value wrong");
        Assert(!ats.TryGetPanelValue(0, out panel) &&
            !ats.TryGetPanelValue(71, out panel),
            "undetermined ats values must not be guessed");
        Assert(ats.Confirm() && !ats.IsConfirmRequired,
            "ATS confirmation did not clear the request");
        ats.SetSignalAspect(BveAtsSignalAspect.Stop);
        Assert(ats.NotifyRouteBeacon(11, 1, 1) &&
            ats.IsEmergencyBrakeLatched,
            "S marker at stop aspect did not latch emergency braking");
        Assert(ats.TryReset(0.0) && !ats.IsEmergencyBrakeLatched,
            "ATS reset at standstill failed");

        // SpeedLimit.Begin/End parse + dispatch.
        BveRouteDocument doc = BveRouteTextParser.Parse("route.map",
            "BveTs Map 2.02:utf-8\n" +
            "0; SpeedLimit.Begin(45)\n" +
            "100; SpeedLimit.End()\n" +
            "200; Section.Begin(0,2,4,10,255); " +
            "Section.SetSpeedLimit(0" +
            new string(',', 255) + ")\n");
        BveRouteSafetyEventCatalog catalog =
            BveRouteSafetyEventParser.Parse(
                BveRouteTimelineBuilder.Build(doc));
        var ats2 = new BveAtsRuntime();
        var dispatcher = new BveRouteSafetyEventDispatcher(catalog);
        dispatcher.AdvanceTo(0.0, ats2);
        Assert(ats2.HasRouteSpeedLimit && ats2.RouteSpeedLimitKph == 45.0,
            "SpeedLimit.Begin was not dispatched");
        dispatcher.AdvanceTo(150.0, ats2);
        Assert(!ats2.HasRouteSpeedLimit,
            "SpeedLimit.End was not dispatched");
        // 256-argument SetSpeedLimit / index 255 sections must survive.
        var signalRuntime = new BveRouteSignalRuntime(catalog, null);
        signalRuntime.Update(250.0);
        Assert(signalRuntime.States.Count == 1 &&
            signalRuntime.States[0].AspectIndex == 0 &&
            signalRuntime.States[0].SpeedLimitKph == 0.0,
            "256-arg SetSpeedLimit section was discarded");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
