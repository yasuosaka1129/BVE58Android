using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// One key/path row of a BVE Sound List (Sound.Load / Sound3D.Load target).
/// </summary>
[Serializable]
public sealed class BveMapSoundEntry
{
    public string Key;
    public string OriginalPath;
    public string ResolvedPath;
    public bool Exists;
    public string Diagnostic;
    // Third column of a Sound3D list row: the radius [m] inside which
    // the ground sound plays at (near) full volume. 0 when the row
    // omits it (Hankyu's crossing entry does); the runtime then uses
    // BveSound3DGain.DefaultRadiusMeters.
    public double Radius;
}

/// <summary>One Sound['key'].Play() command at an absolute route distance.</summary>
[Serializable]
public sealed class BveMapSoundPlayEvent
{
    public string Key;
    public double TrackPosition;
    public string SourcePath;
    public int LineNumber;
    public int SourceOrder;
}

/// <summary>
/// One Sound3D['key'].Put(x, y) placement: a ground-fixed, continuously
/// looping sound source at an absolute route distance, offset x [m]
/// laterally and y [m] vertically from the own track.
/// </summary>
[Serializable]
public sealed class BveSound3DPlacement
{
    public string Key;
    public double TrackPosition;
    public double X;
    public double Y;
    public string SourcePath;
    public int LineNumber;
    public int SourceOrder;
}

/// <summary>Which vehicle-sound section a map track-noise command drives.</summary>
public enum BveTrackNoiseKind
{
    // RollingNoise.Change(index): selects the [Run] band loop.
    Rolling,
    // JointNoise.Play(index): plays one [Joint] (older packs: [Switch])
    // one-shot when the train passes the command distance.
    Joint,
    // FlangeNoise.Change(index): selects the [Flange] squeal loop;
    // its volume/pitch follow curve curvature and speed at runtime
    // (silent on straight track), like Rolling it is state.
    Flange
}

/// <summary>
/// One RollingNoise.Change / JointNoise.Play / FlangeNoise.Change
/// command at an absolute
/// route distance. Index is the evaluated integer argument: Hankyu
/// 普通1130 uses literals (Change(7), Play(0)) and
/// Play(floor(rand(6)+20)) for random joint sounds, which the loader
/// evaluates once with the route variable processor (fixed-seed rand,
/// the same policy as scenery placement).
/// </summary>
[Serializable]
public sealed class BveTrackNoiseEvent
{
    public BveTrackNoiseKind Kind;
    public int Index;
    public double TrackPosition;
    public string SourcePath;
    public int LineNumber;
    public int SourceOrder;
}

/// <summary>
/// Distance attenuation for Sound3D ground sounds. The list radius is
/// the full-volume radius; beyond it the gain falls off smoothly
/// (r^2 / (r^2 + d^2): 0.5 at d = r, ~0.06 at d = 4r) so a station
/// chime (Hankyu radius 30) is clear at the platform, faint 100 m out
/// and gone by ~150 m instead of looping audibly for a kilometre.
/// This approximates BVE's positional falloff; the exact curve can
/// only be judged on a real device.
/// </summary>
public static class BveSound3DGain
{
    // Used when a Sound3D list row omits the radius column (Hankyu's
    // crossing bell does): audible approaching the crossing, gone
    // shortly after passing it.
    public const double DefaultRadiusMeters = 25.0;
    // Below this gain a placement is treated as silent and its audio
    // source is released.
    public const double AudibleGainThreshold = 0.04;

    public static double EffectiveRadius(double radius)
    {
        return radius > 0.0 && !double.IsNaN(radius) &&
            !double.IsInfinity(radius)
            ? radius : DefaultRadiusMeters;
    }

    public static double Compute(double radius, double distance)
    {
        if (double.IsNaN(distance) || double.IsInfinity(distance))
            return 0.0;
        double r = EffectiveRadius(radius);
        double d = Math.Abs(distance);
        return r * r / (r * r + d * d);
    }

    /// <summary>Distance at which the gain drops to the threshold.</summary>
    public static double AudibleRange(double radius)
    {
        double r = EffectiveRadius(radius);
        return r * Math.Sqrt(1.0 / AudibleGainThreshold - 1.0);
    }
}

/// <summary>
/// Flange squeal gain/pitch model. BVE plays the [Flange] loop at a
/// pitch proportional to speed (the recording corresponds to
/// 45 km/h) and a volume that grows as the curve tightens and is
/// silent on straight track; openBVE documents a 75% volume cap.
/// The exact BVE curve is not published, so this is a documented
/// approximation: full curvature factor at R200 or tighter, fading
/// to silence at R1200 (Hankyu 普通1130 radii run R160-R5000, with
/// about 3.1 km of R&lt;500 in its 18.5 km), and a speed factor that
/// reaches full at 45 km/h. Judging the balance needs a real device.
/// </summary>
public static class BveFlangeNoiseGain
{
    public const double MaximumVolume = 0.75;
    // Curvature [1/m] at/below which the squeal is silent (R1200).
    public const double SilentCurvature = 1.0 / 1200.0;
    // Curvature [1/m] at/above which the curvature factor is full.
    public const double FullCurvature = 1.0 / 200.0;
    // Speed [km/h] the [Flange] recording corresponds to.
    public const double ReferenceSpeedKmh = 45.0;

    public static double ComputeVolume(
        double curvaturePerMeter, double speedMps)
    {
        if (double.IsNaN(curvaturePerMeter) ||
            double.IsInfinity(curvaturePerMeter) ||
            double.IsNaN(speedMps) || double.IsInfinity(speedMps))
            return 0.0;
        double curvature = Math.Abs(curvaturePerMeter);
        if (curvature <= SilentCurvature || speedMps <= 0.0)
            return 0.0;
        double curvatureFactor = Math.Min(1.0,
            (curvature - SilentCurvature) /
            (FullCurvature - SilentCurvature));
        double speedKmh = Math.Abs(speedMps) * 3.6;
        // Audible from a crawl on tight curves, full by the
        // reference speed; below ~3 km/h it fades out entirely.
        double speedFactor = Math.Max(0.0, Math.Min(1.0,
            (speedKmh - 3.0) / (ReferenceSpeedKmh - 3.0)));
        return MaximumVolume * curvatureFactor * speedFactor;
    }

    public static double ComputePitch(double speedMps)
    {
        if (double.IsNaN(speedMps) || double.IsInfinity(speedMps))
            return 1.0;
        double pitch = Math.Abs(speedMps) * 3.6 / ReferenceSpeedKmh;
        return Math.Max(0.5, Math.Min(2.0, pitch));
    }
}

[Serializable]
public sealed class BveMapSoundCatalog
{
    public readonly List<BveMapSoundEntry> Entries =
        new List<BveMapSoundEntry>();
    public readonly Dictionary<string, BveMapSoundEntry> ByKey =
        new Dictionary<string, BveMapSoundEntry>(
            StringComparer.OrdinalIgnoreCase);
    public readonly List<BveMapSoundPlayEvent> PlayEvents =
        new List<BveMapSoundPlayEvent>();
    // Sound and Sound3D lists are separate namespaces in BVE, so the
    // ground-sound entries/placements live beside, not inside, the
    // announcement ones above.
    public readonly List<BveMapSoundEntry> Sound3DEntries =
        new List<BveMapSoundEntry>();
    public readonly Dictionary<string, BveMapSoundEntry> Sound3DByKey =
        new Dictionary<string, BveMapSoundEntry>(
            StringComparer.OrdinalIgnoreCase);
    public readonly List<BveSound3DPlacement> Sound3DPlacements =
        new List<BveSound3DPlacement>();
    // RollingNoise.Change / JointNoise.Play / FlangeNoise.Change
    // commands, sorted by distance. These select vehicle [Run]
    // bands, fire vehicle [Joint] one-shots and select the vehicle
    // [Flange] loop, so the vehicle audio runtime consumes them.
    public readonly List<BveTrackNoiseEvent> TrackNoiseEvents =
        new List<BveTrackNoiseEvent>();
    public readonly List<string> Diagnostics = new List<string>();

    public int RollingNoiseChangeCount
    {
        get { return CountTrackNoise(BveTrackNoiseKind.Rolling); }
    }

    public int JointNoisePlayCount
    {
        get { return CountTrackNoise(BveTrackNoiseKind.Joint); }
    }

    public int FlangeNoiseChangeCount
    {
        get { return CountTrackNoise(BveTrackNoiseKind.Flange); }
    }

    private int CountTrackNoise(BveTrackNoiseKind kind)
    {
        int count = 0;
        for (int i = 0; i < TrackNoiseEvents.Count; i++)
            if (TrackNoiseEvents[i] != null &&
                TrackNoiseEvents[i].Kind == kind)
                count++;
        return count;
    }

    public int PlayableEventCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < PlayEvents.Count; i++)
            {
                BveMapSoundEntry entry;
                if (PlayEvents[i] != null &&
                    ByKey.TryGetValue(PlayEvents[i].Key ?? string.Empty,
                        out entry) &&
                    entry != null && entry.Exists)
                    count++;
            }
            return count;
        }
    }

    public int PlayableSound3DPlacementCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < Sound3DPlacements.Count; i++)
            {
                BveMapSoundEntry entry;
                if (Sound3DPlacements[i] != null &&
                    Sound3DByKey.TryGetValue(
                        Sound3DPlacements[i].Key ?? string.Empty,
                        out entry) &&
                    entry != null && entry.Exists)
                    count++;
            }
            return count;
        }
    }
}

/// <summary>
/// Parses the map sound commands of BVE 5.8: Sound.Load('sounds.csv')
/// declares a Sound List and Sound['key'].Play() plays one entry when
/// the train passes the command distance (in-cab announcements in the
/// Hankyu pack: 36 Play commands in 普通1130). Sound3D.Load declares a
/// second list (rows may carry a third radius column) and
/// Sound3D['key'].Put(x, y) places a ground-fixed looping source
/// (crossing bells, station chimes: 43 placements in 普通1130).
/// </summary>
public static class BveMapSoundListParser
{
    public static BveMapSoundCatalog ParseList(string listPath, string text)
    {
        var result = new BveMapSoundCatalog();
        if (string.IsNullOrEmpty(text))
        {
            result.Diagnostics.Add("Sound List が空です: " +
                (listPath ?? string.Empty));
            return result;
        }

        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n');
        bool headerFound = false;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim().TrimStart('\uFEFF');
            if (line.Length == 0 || line.StartsWith("#") ||
                line.StartsWith(";"))
                continue;
            if (!headerFound)
            {
                if (line.StartsWith("BveTs Sound List",
                        StringComparison.OrdinalIgnoreCase))
                {
                    headerFound = true;
                    continue;
                }
                result.Diagnostics.Add(
                    "BveTs Sound List 形式のヘッダーが見つかりません: " +
                    (listPath ?? string.Empty));
                return result;
            }

            int comma = line.IndexOf(',');
            string key = (comma < 0 ? line : line.Substring(0, comma))
                .Trim();
            if (key.Length == 0) continue;
            string path = string.Empty;
            double radius = 0.0;
            if (comma >= 0)
            {
                string rest = line.Substring(comma + 1);
                int nextComma = rest.IndexOf(',');
                // A third column (used by Sound3D lists for radius) is
                // not part of the path.
                path = (nextComma < 0 ? rest : rest.Substring(0, nextComma))
                    .Trim();
                if (nextComma >= 0)
                {
                    string radiusText = rest.Substring(nextComma + 1);
                    int radiusComma = radiusText.IndexOf(',');
                    if (radiusComma >= 0)
                        radiusText = radiusText.Substring(0, radiusComma);
                    double parsed;
                    if (double.TryParse(radiusText.Trim(),
                            NumberStyles.Float,
                            CultureInfo.InvariantCulture, out parsed) &&
                        parsed > 0.0 && !double.IsNaN(parsed) &&
                        !double.IsInfinity(parsed))
                        radius = parsed;
                }
            }

            var entry = new BveMapSoundEntry
            {
                Key = key,
                OriginalPath = path,
                ResolvedPath = string.Empty,
                Exists = false,
                Diagnostic = string.Empty,
                Radius = radius
            };
            if (result.ByKey.ContainsKey(key))
            {
                result.Diagnostics.Add("Sound List のキーが重複しています: " +
                    key + "（後の定義を無視します）");
                continue;
            }
            result.Entries.Add(entry);
            result.ByKey[key] = entry;
        }

        if (!headerFound)
            result.Diagnostics.Add(
                "BveTs Sound List 形式のヘッダーが見つかりません: " +
                (listPath ?? string.Empty));
        return result;
    }
}

/// <summary>
/// Finds Sound.Load / Sound3D.Load declarations in a route document,
/// loads their Sound Lists from the selected Scenarios tree, resolves
/// each declared WAV relative to its list file, and collects
/// Sound['key'].Play() events plus Sound3D['key'].Put(x, y)
/// placements. Resolution mirrors the vehicle-sound loader: selective
/// (Android SAF) trees resolve per file through their directory cache
/// and are never enumerated recursively here.
/// </summary>
public static class BveMapSoundLoader
{
    private const int MaximumListBytes = 4 * 1024 * 1024;

    public static BveMapSoundCatalog Load(
        BveRouteDocument route, IBveScenarioTree tree)
    {
        var result = new BveMapSoundCatalog();
        if (route == null || route.Commands == null)
        {
            result.Diagnostics.Add(
                "Sound.Load を検索する路線ドキュメントがありません。");
            return result;
        }
        if (tree == null)
        {
            result.Diagnostics.Add(
                "Sound.Load の参照先を読む Scenarios フォルダーがありません。");
            return result;
        }

        for (int i = 0; i < route.Commands.Count; i++)
        {
            BveRouteCommand command = route.Commands[i];
            if (command == null) continue;
            bool positional = string.Equals(
                command.CommandName, "Sound3D.Load",
                StringComparison.OrdinalIgnoreCase);
            if (!positional && !string.Equals(
                    command.CommandName, "Sound.Load",
                    StringComparison.OrdinalIgnoreCase))
                continue;
            LoadOneList(route, tree, command, result, positional);
        }

        ParsePlayEvents(route, result);
        ParseSound3DPlacements(route, result);
        ParseTrackNoiseEvents(route, result);
        return result;
    }

    private static void LoadOneList(
        BveRouteDocument route, IBveScenarioTree tree,
        BveRouteCommand command, BveMapSoundCatalog result,
        bool positional)
    {
        string commandLabel = positional ? "Sound3D.Load" : "Sound.Load";
        if (!command.HasParentheses || command.Arguments == null ||
            command.Arguments.Count != 1)
        {
            result.Diagnostics.Add(Source(command) + " " + commandLabel +
                " はファイルパス1個が必要です。");
            return;
        }

        string normalizedReference;
        if (!BveScenarioReferenceResolver.TryNormalizeReference(
                command.Arguments[0], out normalizedReference))
        {
            result.Diagnostics.Add(Source(command) + " " + commandLabel +
                " のファイルパスが不正です: " +
                command.Arguments[0]);
            return;
        }

        string sourcePath = string.IsNullOrEmpty(command.SourcePath)
            ? route.SourcePath : command.SourcePath;
        string resolvedListPath;
        string diagnostic;
        if (!TryResolveListPath(tree, sourcePath, normalizedReference,
                out resolvedListPath, out diagnostic))
        {
            result.Diagnostics.Add(Source(command) + " " + diagnostic);
            return;
        }

        BveMapSoundCatalog list;
        try
        {
            byte[] bytes = tree.ReadAllBytes(resolvedListPath);
            if (bytes == null || bytes.Length == 0 ||
                bytes.Length > MaximumListBytes)
                throw new InvalidOperationException(
                    "Sound List が空、またはサイズ上限を超えています。");
            string text = BveTextEncodingDecoder.DecodeAuto(
                bytes, "windows-31j");
            list = BveMapSoundListParser.ParseList(resolvedListPath, text);
        }
        catch (Exception ex)
        {
            result.Diagnostics.Add(Source(command) +
                " Sound List を読み込めません: " + resolvedListPath +
                " (" + ex.Message + ")");
            return;
        }
        result.Diagnostics.AddRange(list.Diagnostics);

        ResolveEntryPaths(tree, resolvedListPath, list, result);

        List<BveMapSoundEntry> targetEntries = positional
            ? result.Sound3DEntries : result.Entries;
        Dictionary<string, BveMapSoundEntry> targetByKey = positional
            ? result.Sound3DByKey : result.ByKey;
        for (int i = 0; i < list.Entries.Count; i++)
        {
            BveMapSoundEntry entry = list.Entries[i];
            if (targetByKey.ContainsKey(entry.Key))
            {
                result.Diagnostics.Add(
                    "Sound List のキーが重複しています: " + entry.Key +
                    "（後の定義を無視します）");
                continue;
            }
            targetEntries.Add(entry);
            targetByKey[entry.Key] = entry;
        }
    }

    private static void ResolveEntryPaths(
        IBveScenarioTree tree, string listPath,
        BveMapSoundCatalog list, BveMapSoundCatalog result)
    {
        var references = new List<BveScenarioReference>();
        var owners = new List<BveMapSoundEntry>();
        for (int i = 0; i < list.Entries.Count; i++)
        {
            BveMapSoundEntry entry = list.Entries[i];
            // An empty path is an intentionally silent key in real packs
            // (Hankyu 普通1130 declares umeda_1/umeda_1a with no file);
            // keep the key so Play events resolve, but never diagnose it.
            if (string.IsNullOrWhiteSpace(entry.OriginalPath)) continue;
            references.Add(new BveScenarioReference
            {
                Path = entry.OriginalPath,
                Weight = 1f
            });
            owners.Add(entry);
        }
        if (references.Count == 0) return;

        List<BveResolvedReference> resolved;
        IBveScenarioSelectiveTree selective =
            tree as IBveScenarioSelectiveTree;
        if (selective != null)
        {
            resolved = BveScenarioReferenceResolver.Resolve(
                listPath, references, selective);
        }
        else
        {
            var available = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string path in tree.EnumerateFilesRecursively())
                {
                    string normalized;
                    if (BveScenarioReferenceResolver.TryNormalizeTreePath(
                            path, out normalized))
                        available.Add(normalized);
                }
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(
                    "Scenarios 内のファイル一覧を取得できません: " +
                    ex.Message);
                return;
            }
            resolved = BveScenarioReferenceResolver.Resolve(
                listPath, references, available);
        }

        for (int i = 0; i < owners.Count; i++)
        {
            BveMapSoundEntry entry = owners[i];
            if (i >= resolved.Count || resolved[i] == null)
            {
                entry.Diagnostic = "マップ音声の参照を解決できません: " +
                    entry.Key + " (" + entry.OriginalPath + ")";
                result.Diagnostics.Add(entry.Diagnostic);
                continue;
            }
            entry.ResolvedPath = resolved[i].ResolvedPath ?? string.Empty;
            entry.Exists = resolved[i].Exists;
            entry.Diagnostic = resolved[i].Diagnostic ?? string.Empty;
            if (!entry.Exists)
                result.Diagnostics.Add("マップ音声ファイルが見つかりません: " +
                    entry.Key + " (" + entry.OriginalPath + ")");
        }
    }

    private static void ParsePlayEvents(
        BveRouteDocument route, BveMapSoundCatalog result)
    {
        var unknownKeys = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < route.Commands.Count; i++)
        {
            BveRouteCommand command = route.Commands[i];
            string key;
            if (command == null ||
                !TryParsePlayCommand(command.CommandName, out key))
                continue;
            if (double.IsNaN(command.TrackPosition) ||
                double.IsInfinity(command.TrackPosition) ||
                command.TrackPosition < 0.0)
            {
                result.Diagnostics.Add(Source(command) +
                    " Sound['" + key + "'].Play の距離程が不正です。");
                continue;
            }
            result.PlayEvents.Add(new BveMapSoundPlayEvent
            {
                Key = key,
                TrackPosition = command.TrackPosition,
                SourcePath = command.SourcePath ??
                    route.SourcePath ?? string.Empty,
                LineNumber = command.LineNumber,
                SourceOrder = i
            });
            if (!result.ByKey.ContainsKey(key) && unknownKeys.Add(key))
                result.Diagnostics.Add("Sound['" + key +
                    "'].Play のキーが Sound List にありません。");
        }

        result.PlayEvents.Sort(delegate(
            BveMapSoundPlayEvent a, BveMapSoundPlayEvent b)
        {
            int byPosition = a.TrackPosition.CompareTo(b.TrackPosition);
            return byPosition != 0 ? byPosition
                : a.SourceOrder.CompareTo(b.SourceOrder);
        });
    }

    private static void ParseSound3DPlacements(
        BveRouteDocument route, BveMapSoundCatalog result)
    {
        var unknownKeys = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < route.Commands.Count; i++)
        {
            BveRouteCommand command = route.Commands[i];
            string key;
            if (command == null ||
                !TryParsePutCommand(command.CommandName, out key))
                continue;
            if (double.IsNaN(command.TrackPosition) ||
                double.IsInfinity(command.TrackPosition) ||
                command.TrackPosition < 0.0)
            {
                result.Diagnostics.Add(Source(command) +
                    " Sound3D['" + key + "'].Put の距離程が不正です。");
                continue;
            }
            // Put(x, y): lateral/vertical offset from the own track.
            // A missing or unparseable offset still places the sound
            // (at the track centre) rather than silencing it.
            double x = 0.0;
            double y = 0.0;
            bool offsetsOk = command.HasParentheses &&
                command.Arguments != null &&
                command.Arguments.Count >= 2 &&
                TryParseFinite(command.Arguments[0], out x) &&
                TryParseFinite(command.Arguments[1], out y);
            if (!offsetsOk)
                result.Diagnostics.Add(Source(command) +
                    " Sound3D['" + key +
                    "'].Put の x, y を読めないため軌道中心に配置します。");
            result.Sound3DPlacements.Add(new BveSound3DPlacement
            {
                Key = key,
                TrackPosition = command.TrackPosition,
                X = x,
                Y = y,
                SourcePath = command.SourcePath ??
                    route.SourcePath ?? string.Empty,
                LineNumber = command.LineNumber,
                SourceOrder = i
            });
            if (!result.Sound3DByKey.ContainsKey(key) &&
                unknownKeys.Add(key))
                result.Diagnostics.Add("Sound3D['" + key +
                    "'].Put のキーが Sound3D List にありません。");
        }

        result.Sound3DPlacements.Sort(delegate(
            BveSound3DPlacement a, BveSound3DPlacement b)
        {
            int byPosition = a.TrackPosition.CompareTo(b.TrackPosition);
            return byPosition != 0 ? byPosition
                : a.SourceOrder.CompareTo(b.SourceOrder);
        });
    }

    // RollingNoise.Change(index) selects the vehicle [Run] band from
    // that distance on; JointNoise.Play(index) plays the vehicle
    // [Joint] one-shot at that distance; FlangeNoise.Change(index)
    // selects the vehicle [Flange] squeal loop from that distance
    // on (volume/pitch follow curvature and speed, see
    // BveFlangeNoiseGain). Hankyu 普通1130 declares 75 Rolling
    // Change commands (bands 0/2/3/5/7), 108 Joint Play commands
    // (keys 0/10/11/30/32/33 plus floor(rand(6)+20) for 20-25) and
    // 69 Flange Change commands (67x index 0, 2x index 1 at
    // 16675 m / 23880 m) in its common map. Every Hankyu vehicle
    // sound file defines [Flange] 0 (29 files) and 12 also define
    // [Flange] 1, so an undefined flange index falls back to the
    // lowest defined one, like rolling bands.
    private static void ParseTrackNoiseEvents(
        BveRouteDocument route, BveMapSoundCatalog result)
    {
        var badExpressions = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < route.Commands.Count; i++)
        {
            BveRouteCommand command = route.Commands[i];
            if (command == null) continue;
            BveTrackNoiseKind kind;
            string label;
            if (string.Equals(command.CommandName, "RollingNoise.Change",
                    StringComparison.OrdinalIgnoreCase))
            {
                kind = BveTrackNoiseKind.Rolling;
                label = "RollingNoise.Change";
            }
            else if (string.Equals(command.CommandName, "JointNoise.Play",
                    StringComparison.OrdinalIgnoreCase))
            {
                kind = BveTrackNoiseKind.Joint;
                label = "JointNoise.Play";
            }
            else if (string.Equals(command.CommandName, "FlangeNoise.Change",
                    StringComparison.OrdinalIgnoreCase))
            {
                kind = BveTrackNoiseKind.Flange;
                label = "FlangeNoise.Change";
            }
            else continue;

            if (double.IsNaN(command.TrackPosition) ||
                double.IsInfinity(command.TrackPosition) ||
                command.TrackPosition < 0.0)
            {
                result.Diagnostics.Add(Source(command) + " " + label +
                    " の距離程が不正です。");
                continue;
            }
            string expression = command.HasParentheses &&
                command.Arguments != null && command.Arguments.Count >= 1
                ? command.Arguments[0] : null;
            double value;
            if (string.IsNullOrWhiteSpace(expression) ||
                !BveRouteVariableProcessor.TryEvaluateNumericExpression(
                    expression, out value) ||
                double.IsNaN(value) || double.IsInfinity(value) ||
                value < 0.0 || value > 999.0)
            {
                if (badExpressions.Add(label + "(" +
                        (expression ?? string.Empty) + ")"))
                    result.Diagnostics.Add(Source(command) + " " + label +
                        " の引数を評価できません: " +
                        (expression ?? "(なし)"));
                continue;
            }
            result.TrackNoiseEvents.Add(new BveTrackNoiseEvent
            {
                Kind = kind,
                Index = (int)Math.Floor(value),
                TrackPosition = command.TrackPosition,
                SourcePath = command.SourcePath ??
                    route.SourcePath ?? string.Empty,
                LineNumber = command.LineNumber,
                SourceOrder = i
            });
        }

        result.TrackNoiseEvents.Sort(delegate(
            BveTrackNoiseEvent a, BveTrackNoiseEvent b)
        {
            int byPosition = a.TrackPosition.CompareTo(b.TrackPosition);
            return byPosition != 0 ? byPosition
                : a.SourceOrder.CompareTo(b.SourceOrder);
        });
    }

    private static bool TryParseFinite(string text, out double value)
    {
        return double.TryParse(text, NumberStyles.Float,
            CultureInfo.InvariantCulture, out value) &&
            !double.IsNaN(value) && !double.IsInfinity(value);
    }

    internal static bool TryParsePlayCommand(
        string commandName, out string key)
    {
        // Sound3D['key'].Put(...) must not match: its name continues
        // with "3D[" after "Sound", not "[".
        return TryParseKeyedCommand(commandName, "Sound[", "Play",
            out key);
    }

    internal static bool TryParsePutCommand(
        string commandName, out string key)
    {
        return TryParseKeyedCommand(commandName, "Sound3D[", "Put",
            out key);
    }

    private static bool TryParseKeyedCommand(
        string commandName, string prefix, string expectedMethod,
        out string key)
    {
        key = null;
        if (string.IsNullOrWhiteSpace(commandName)) return false;
        string value = commandName.Trim();
        if (!value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return false;
        int close = value.IndexOf(']', prefix.Length);
        if (close <= prefix.Length || close + 1 >= value.Length ||
            value[close + 1] != '.')
            return false;
        string method = value.Substring(close + 2).Trim();
        if (!string.Equals(method, expectedMethod,
                StringComparison.OrdinalIgnoreCase))
            return false;
        key = value.Substring(prefix.Length, close - prefix.Length).Trim();
        if (key.Length >= 2 &&
            ((key[0] == '"' && key[key.Length - 1] == '"') ||
             (key[0] == '\'' && key[key.Length - 1] == '\'')))
            key = key.Substring(1, key.Length - 2).Trim();
        return key.Length > 0 && key.Length <= 256;
    }

    private static bool TryResolveListPath(
        IBveScenarioTree tree, string sourcePath, string reference,
        out string resolvedPath, out string diagnostic)
    {
        resolvedPath = string.Empty;
        diagnostic = string.Empty;
        string normalizedSource;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(
                sourcePath, out normalizedSource))
        {
            diagnostic = "Sound.Load の参照元Mapパスが不正です。";
            return false;
        }

        int slash = normalizedSource.LastIndexOf('/');
        string directory = slash < 0 ? string.Empty :
            normalizedSource.Substring(0, slash);
        string localCandidate = directory.Length == 0
            ? reference : directory + "/" + reference;
        string safeLocal;
        bool localSafe = BveScenarioReferenceResolver.TryNormalizeTreePath(
            localCandidate, out safeLocal);
        string safeRoot;
        bool rootSafe = BveScenarioReferenceResolver.TryNormalizeTreePath(
            reference, out safeRoot);

        IBveScenarioSelectiveTree selective =
            tree as IBveScenarioSelectiveTree;
        if (selective != null)
        {
            if (localSafe && selective.FileExists(safeLocal))
            {
                resolvedPath = safeLocal;
                return true;
            }
            if (rootSafe && selective.FileExists(safeRoot))
            {
                resolvedPath = safeRoot;
                return true;
            }
        }
        else
        {
            var available = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string path in tree.EnumerateFilesRecursively())
                {
                    string normalized;
                    if (BveScenarioReferenceResolver.TryNormalizeTreePath(
                            path, out normalized))
                        available.Add(normalized);
                }
            }
            catch (Exception ex)
            {
                diagnostic = "Scenarios のファイル一覧を取得できません: " +
                    ex.Message;
                return false;
            }
            if (localSafe && available.Contains(safeLocal))
            {
                resolvedPath = safeLocal;
                return true;
            }
            if (rootSafe && available.Contains(safeRoot))
            {
                resolvedPath = safeRoot;
                return true;
            }
        }

        diagnostic = "Sound List が見つかりません: " +
            (localSafe ? safeLocal : reference);
        return false;
    }

    private static string Source(BveRouteCommand command)
    {
        return "[" + (command.SourcePath ?? string.Empty) + ":" +
            command.LineNumber + " @" +
            command.TrackPosition.ToString("0.###",
                CultureInfo.InvariantCulture) + "m]";
    }
}

/// <summary>
/// Fires map-sound Play events as the train passes their distances.
/// Events at or behind the start position never fire late, a backward
/// jump (restart/teleport) re-arms later events, and a forward jump of
/// more than <see cref="MaximumAdvanceMeters"/> in one step is treated
/// as a teleport so announcements do not all play at once.
/// </summary>
public sealed class BveMapSoundEventScheduler
{
    public const double MaximumAdvanceMeters = 2000.0;

    private readonly List<BveMapSoundPlayEvent> events =
        new List<BveMapSoundPlayEvent>();
    private int nextIndex;
    private double lastPosition;
    private bool configured;

    public BveMapSoundPlayEvent NextEvent
    {
        get
        {
            return nextIndex < events.Count ? events[nextIndex] : null;
        }
    }

    public int RemainingCount
    {
        get { return events.Count - nextIndex; }
    }

    public void Configure(
        IList<BveMapSoundPlayEvent> playEvents, double startPosition)
    {
        events.Clear();
        if (playEvents != null)
            for (int i = 0; i < playEvents.Count; i++)
                if (playEvents[i] != null) events.Add(playEvents[i]);
        events.Sort(delegate(BveMapSoundPlayEvent a, BveMapSoundPlayEvent b)
        {
            int byPosition = a.TrackPosition.CompareTo(b.TrackPosition);
            return byPosition != 0 ? byPosition
                : a.SourceOrder.CompareTo(b.SourceOrder);
        });
        lastPosition = startPosition;
        configured = true;
        SeekPast(startPosition);
    }

    /// <summary>Returns events crossed since the previous position.</summary>
    public List<BveMapSoundPlayEvent> Advance(double position)
    {
        var due = new List<BveMapSoundPlayEvent>();
        if (!configured || double.IsNaN(position) ||
            double.IsInfinity(position))
            return due;

        if (position < lastPosition - 1.0 ||
            position - lastPosition > MaximumAdvanceMeters)
        {
            // Teleport/restart: do not replay or burst-fire; resume
            // from the first event still ahead of the train.
            lastPosition = position;
            SeekPast(position);
            return due;
        }
        if (position <= lastPosition) return due;

        while (nextIndex < events.Count &&
               events[nextIndex].TrackPosition <= position)
        {
            due.Add(events[nextIndex]);
            nextIndex++;
        }
        lastPosition = position;
        return due;
    }

    private void SeekPast(double position)
    {
        nextIndex = 0;
        while (nextIndex < events.Count &&
               events[nextIndex].TrackPosition <= position)
            nextIndex++;
    }
}

/// <summary>
/// Tracks RollingNoise.Change / FlangeNoise.Change state and fires
/// JointNoise.Play events as the train passes their distances.
/// Rolling and flange noise are state, not events: the index in
/// effect at the start position (the last Change at or behind it,
/// e.g. Change(7) at 0 m for a 5875 m start) applies immediately,
/// and a teleport re-derives it. Joint plays are events: ones at
/// or behind the start never fire late, a forward jump of more
/// than <see cref="MaximumAdvanceMeters"/> is a teleport and does
/// not burst-fire, and a backward jump re-arms later joints
/// (mirroring BveMapSoundEventScheduler).
/// </summary>
public sealed class BveTrackNoiseScheduler
{
    public const double MaximumAdvanceMeters = 2000.0;

    private readonly List<BveTrackNoiseEvent> events =
        new List<BveTrackNoiseEvent>();
    private int nextIndex;
    private double lastPosition;
    private bool configured;

    /// <summary>Band selected by the map, or -1 before any Change.</summary>
    public int CurrentRollingIndex { get; private set; }

    /// <summary>Flange index selected by the map, or -1 before any Change.</summary>
    public int CurrentFlangeIndex { get; private set; }

    public int EventCount
    {
        get { return events.Count; }
    }

    /// <summary>
    /// Next RollingNoise.Change still ahead, so the runtime can
    /// decode that band before the switch instead of hitching on it.
    /// </summary>
    public BveTrackNoiseEvent NextRollingEvent
    {
        get
        {
            for (int i = nextIndex; i < events.Count; i++)
                if (events[i].Kind == BveTrackNoiseKind.Rolling)
                    return events[i];
            return null;
        }
    }

    /// <summary>
    /// Next FlangeNoise.Change still ahead, so the runtime can
    /// decode that loop before the switch instead of hitching on it.
    /// </summary>
    public BveTrackNoiseEvent NextFlangeEvent
    {
        get
        {
            for (int i = nextIndex; i < events.Count; i++)
                if (events[i].Kind == BveTrackNoiseKind.Flange)
                    return events[i];
            return null;
        }
    }

    /// <summary>Next JointNoise.Play still ahead, for diagnostics.</summary>
    public BveTrackNoiseEvent NextJointEvent
    {
        get
        {
            for (int i = nextIndex; i < events.Count; i++)
                if (events[i].Kind == BveTrackNoiseKind.Joint)
                    return events[i];
            return null;
        }
    }

    public BveTrackNoiseScheduler()
    {
        CurrentRollingIndex = -1;
        CurrentFlangeIndex = -1;
    }

    public void Configure(
        IList<BveTrackNoiseEvent> trackNoiseEvents, double startPosition)
    {
        events.Clear();
        if (trackNoiseEvents != null)
            for (int i = 0; i < trackNoiseEvents.Count; i++)
                if (trackNoiseEvents[i] != null)
                    events.Add(trackNoiseEvents[i]);
        events.Sort(delegate(BveTrackNoiseEvent a, BveTrackNoiseEvent b)
        {
            int byPosition = a.TrackPosition.CompareTo(b.TrackPosition);
            return byPosition != 0 ? byPosition
                : a.SourceOrder.CompareTo(b.SourceOrder);
        });
        lastPosition = startPosition;
        configured = true;
        SeekTo(startPosition);
    }

    /// <summary>
    /// Returns JointNoise.Play events crossed since the previous
    /// position. Read CurrentRollingIndex / CurrentFlangeIndex
    /// after the call for the indices now in effect.
    /// </summary>
    public List<BveTrackNoiseEvent> Advance(double position)
    {
        var due = new List<BveTrackNoiseEvent>();
        if (!configured || double.IsNaN(position) ||
            double.IsInfinity(position))
            return due;

        if (position < lastPosition - 1.0 ||
            position - lastPosition > MaximumAdvanceMeters)
        {
            // Teleport/restart: re-derive the rolling band at the new
            // position and resume joints from ahead of the train.
            lastPosition = position;
            SeekTo(position);
            return due;
        }
        if (position <= lastPosition) return due;

        while (nextIndex < events.Count &&
               events[nextIndex].TrackPosition <= position)
        {
            BveTrackNoiseEvent noiseEvent = events[nextIndex];
            if (noiseEvent.Kind == BveTrackNoiseKind.Rolling)
                CurrentRollingIndex = noiseEvent.Index;
            else if (noiseEvent.Kind == BveTrackNoiseKind.Flange)
                CurrentFlangeIndex = noiseEvent.Index;
            else
                due.Add(noiseEvent);
            nextIndex++;
        }
        lastPosition = position;
        return due;
    }

    private void SeekTo(double position)
    {
        nextIndex = 0;
        CurrentRollingIndex = -1;
        CurrentFlangeIndex = -1;
        while (nextIndex < events.Count &&
               events[nextIndex].TrackPosition <= position)
        {
            if (events[nextIndex].Kind == BveTrackNoiseKind.Rolling)
                CurrentRollingIndex = events[nextIndex].Index;
            else if (events[nextIndex].Kind == BveTrackNoiseKind.Flange)
                CurrentFlangeIndex = events[nextIndex].Index;
            nextIndex++;
        }
    }
}

/// <summary>
/// Decides when a station-list arrival/departure sound key fires from
/// BveStationStopRuntime telemetry: the arrival key once when the
/// train comes to a stop at the station, the departure key once when
/// the dwell ends (doors close; Hankyu's departure keys are the
/// door-closing announcements, e.g. tojime_2). The first observation
/// never fires, so starting the scenario already stopped at the
/// origin station does not replay its arrival sound, and each key
/// fires at most once per stop even if the train creeps and re-stops.
/// </summary>
public sealed class BveStationSoundTrigger
{
    private object currentStop;
    private bool observed;
    private bool wasStoppedAtStop;
    private bool arrivalFired;
    private bool departureFired;

    public void Reset()
    {
        currentStop = null;
        observed = false;
        wasStoppedAtStop = false;
        arrivalFired = false;
        departureFired = false;
    }

    /// <summary>
    /// Feeds one telemetry sample; returns the sound keys to play now
    /// (0, 1 or 2 entries: arrival and/or departure key, either may be
    /// null/empty when the station list declares none).
    /// </summary>
    public List<string> Update(
        object stop, bool isStoppedAtStop, bool canDepart,
        string arrivalSoundKey, string departureSoundKey)
    {
        var due = new List<string>();
        if (!object.ReferenceEquals(currentStop, stop))
        {
            currentStop = stop;
            arrivalFired = false;
            departureFired = false;
            wasStoppedAtStop = isStoppedAtStop;
            if (!observed)
            {
                // Scenario start: adopt the initial state silently.
                observed = true;
                if (isStoppedAtStop) arrivalFired = true;
                if (canDepart) departureFired = true;
                return due;
            }
        }
        if (stop == null)
        {
            wasStoppedAtStop = false;
            return due;
        }
        if (isStoppedAtStop && !wasStoppedAtStop && !arrivalFired)
        {
            arrivalFired = true;
            if (!string.IsNullOrWhiteSpace(arrivalSoundKey))
                due.Add(arrivalSoundKey.Trim());
        }
        if (canDepart && !departureFired)
        {
            departureFired = true;
            if (!string.IsNullOrWhiteSpace(departureSoundKey))
                due.Add(departureSoundKey.Trim());
        }
        wasStoppedAtStop = isStoppedAtStop;
        return due;
    }
}
