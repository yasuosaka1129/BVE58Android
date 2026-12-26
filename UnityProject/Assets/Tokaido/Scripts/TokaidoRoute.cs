using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Tokaido Line (Kyoto - Kobe) driving game, Unity edition.
// Route data, path maths, procedural mesh building and shared materials.
//
// v1.2 alignment & scale rebuild:
//   * The centreline is a smooth spline through the real station
//     coordinates (latitude/longitude from public station data) plus
//     intermediate waypoints shaped to the alignment visible on public
//     maps: Kyoto -> Nishioji -> Katsuragawa heading south-west, the
//     Yodo-river-side run Yamazaki - Shimamoto, the Suita - Higashi-
//     Yodogawa - Shin-Osaka curve, the big Shin-Osaka -> Osaka curve
//     over the Yodo River, Osaka -> Tsukamoto -> Amagasaki, the long
//     straight Amagasaki - Nishinomiya - Ashiya, Sumiyoshi - Rokkomichi
//     - Sannomiya and Motomachi -> Kobe. The Northern Freight Line
//     (Hokko) bypass north of Osaka, the Miyara depot south of it and
//     the Suita Freight Terminal -> Osaka Freight Terminal (Torikai)
//     branch are placed in their real relative positions.
//   * ONE uniform scale everywhere: all design coordinates are real
//     metres (station spacing, curve radius, track spacing, platform
//     length, vehicle and building size, camera height). The whole
//     world is rendered at WorldScale = 1/4 under a scaled root, so
//     Kyoto-Kobe is 75.9 km of design distance = about 19.0 km of
//     world units, a 20 m car is 5 world units, and every ratio
//     (platform : train : station spacing : curve radius) is the real
//     one. Game time can be accelerated (1x/2x/4x/8x, default 1x since
//     v1.4: at the old 4x default the scenery passed four times faster
//     than the speedometer suggested); the speedometer always shows
//     real km/h and the HUD always shows the time acceleration.
//   * Clearances follow vehicle/structure gauge: island platform
//     edges sit 1.65 m from track centres (train half width 1.47 m),
//     signals / catenary portals / sound barriers / buildings / trees
//     / roads all keep a defined minimum distance from the nearest
//     track centre. The constants below are checked by the local
//     validation test (TestTokaidoRouteAndAudio).
//
// References (facts only; no map tiles or aerial imagery are copied or
// embedded): JR West official line/station information; station
// coordinates and operating kilometres from public station data
// (Wikipedia station articles, CC BY-SA); alignment, river crossings,
// depot/yard footprints as visible on Google Maps and OpenStreetMap
// (© OpenStreetMap contributors, ODbL); track layout character from
// haisenryakuzu.net Tokaido Line diagrams. See README_TOKAIDO.md.
public static class TokaidoRoute
{
    public const string BuildId = "TOKAIDO-UNITY v1.4 20261227";
    // Design metres per operating kilometre (real metres).
    public const float MetresPerKm = 1000f;
    // Uniform render scale applied at the world root: 1/4.
    public const float WorldScale = 0.25f;
    public const string ScaleLabel = "縮尺1/4";
    // Scenery chunk length in design metres (100 world units).
    public const float ChunkLength = 400f;

    public sealed class Station
    {
        public string Name;
        public float Km;        // operating km from Kyoto
        public double Lat;
        public double Lon;
        public float Elevation; // railhead height above ground (design m)
        public int Urban;       // 0 rural .. 3 dense city centre
        public string Landmark;
        public float S { get { return Km * MetresPerKm; } }
    }

    // Kyoto -> Kobe. Km = operating distance from Kyoto; Lat/Lon =
    // published station coordinates.
    public static readonly Station[] Stations =
    {
        St("京都",     0.0f, 34.9854583, 135.7577556, 8f, 3, "京都駅ビル・京都タワー"),
        St("西大路",   2.5f, 34.980995,  135.7324,    7f, 2, "京都貨物駅・梅小路"),
        St("桂川",     5.3f, 34.9645028, 135.7103778, 6f, 2, "桂川橋梁"),
        St("向日町",   6.4f, 34.9549361, 135.7096,    5f, 1, "向日町運転区・竹林"),
        St("長岡京",  10.1f, 34.9235167, 135.700694,  5f, 2, "長岡天満宮方面"),
        St("山崎",    14.1f, 34.892194,  135.679889,  4f, 1, "天王山・サントリー山崎蒸溜所"),
        St("島本",    16.3f, 34.8806472, 135.66278,   4f, 1, "水無瀬川"),
        St("高槻",    21.6f, 34.8517139, 135.6176806, 7f, 3, "高槻駅前・芥川"),
        St("摂津富田",24.5f, 34.8376722, 135.59335,   6f, 2, "安満遺跡公園"),
        St("JR総持寺",26.2f, 34.82861,   135.57778,   6f, 2, "総持寺"),
        St("茨木",    28.2f, 34.8153528, 135.5622444, 6f, 3, "茨木駅前・貨物線分岐"),
        St("千里丘",  31.1f, 34.7912889, 135.5513444, 6f, 2, "千里丘陵"),
        St("岸辺",    32.8f, 34.7768139, 135.5416222, 6f, 2, "吹田総合車両所"),
        St("吹田",    35.2f, 34.763175,  135.5236694, 6f, 3, "吹田貨物ターミナル"),
        St("東淀川",  38.3f, 34.7395083, 135.5041917, 8f, 3, "神崎川橋梁・宮原方面分岐"),
        St("新大阪",  39.0f, 34.7334833, 135.5001139,10f, 3, "新幹線高架・新大阪駅"),
        St("大阪",    42.8f, 34.701889,  135.494972, 10f, 3, "梅田ビル群・淀川橋梁"),
        St("塚本",    46.2f, 34.7125806, 135.4688778, 8f, 2, "塚本信号場・北方貨物線合流"),
        St("尼崎",    50.5f, 34.7316333, 135.4316861, 8f, 3, "尼崎駅前・JR東西線分岐"),
        St("立花",    53.5f, 34.7379611, 135.3991222, 7f, 2, "猪名川橋梁"),
        St("甲子園口",55.7f, 34.7389528, 135.3747028, 7f, 2, "甲子園球場方面"),
        St("西宮",    58.2f, 34.7387639, 135.3478667, 7f, 3, "西宮駅前・武庫川橋梁"),
        St("さくら夙川",59.7f,34.7389889,135.3310444, 7f, 2, "夙川・桜並木"),
        St("芦屋",    62.0f, 34.7342417, 135.3070694, 7f, 3, "芦屋川・六甲山系"),
        St("甲南山手",63.4f, 34.730583,  135.292425,  7f, 2, "甲南大学方面"),
        St("摂津本山",64.9f, 34.7266806, 135.27645,   7f, 2, "岡本・保久良山"),
        St("住吉",    66.5f, 34.7195722, 135.2618556, 7f, 2, "住吉川橋梁・六甲ライナー"),
        St("六甲道",  68.7f, 34.7149889, 135.2385083, 8f, 3, "六甲道駅前"),
        St("摩耶",    70.1f, 34.708667,  135.225167,  7f, 2, "摩耶山"),
        St("灘",      71.0f, 34.7060,    135.2158,    7f, 2, "都賀川"),
        St("三ノ宮",  73.4f, 34.6948389, 135.1949417, 8f, 3, "三宮ビル群・ポートタワー方面"),
        St("元町",    74.3f, 34.6895667, 135.1873722, 8f, 3, "元町商店街・南京町"),
        St("神戸",    75.9f, 34.679528,  135.178025,  8f, 3, "神戸駅・ハーバーランド"),
    };

    private static Station St(string name, float km, double lat, double lon,
        float elev, int urban, string landmark)
    {
        return new Station
        {
            Name = name, Km = km, Lat = lat, Lon = lon,
            Elevation = elev, Urban = urban, Landmark = landmark
        };
    }

    public static float TotalLength
    {
        get { return Stations[Stations.Length - 1].S; }
    }

    // Rivers crossed, in order. Km from Kyoto, width in design metres.
    public static readonly float[] RiverKm =
        { 4.6f, 11.5f, 23.3f, 36.9f, 41.2f, 51.9f, 57.4f, 59.3f, 61.6f, 65.9f, 71.6f };
    public static readonly string[] RiverNames =
        { "桂川", "小畑川", "芥川", "神崎川", "淀川", "猪名川",
          "武庫川", "夙川", "芦屋川", "住吉川", "都賀川" };
    public static readonly float[] RiverWidths =
        { 180f, 30f, 60f, 220f, 400f, 180f, 220f, 60f, 50f, 50f, 40f };

    // Track lateral offsets in design metres. +lateral is the left side
    // facing Kobe (generally the south side). Order south->north: down
    // outer, down inner, up inner, up outer, then the freight pair on
    // the north side. Inner pair spacing 4.6 m, inner-to-outer 8.7 m so
    // a 5.4 m island platform fits between them with a real gap to the
    // train side (platform edge 1.65 m from track centre, train half
    // width 1.47 m). Adjacent trains never touch: closest centres are
    // 4.6 m apart, train width 2.94 m.
    public const float DownOuter = 11.0f;
    public const float DownInner = 2.3f;
    public const float UpInner = -2.3f;
    public const float UpOuter = -11.0f;
    public const float FreightDown = -16.5f;
    public const float FreightUp = -21.1f;
    public static readonly float[] AllTrackOffsets =
        { DownOuter, DownInner, UpInner, UpOuter, FreightDown, FreightUp };

    // Vehicle / structure gauge constants (design metres). Every lineside
    // object is placed outside these limits; the validation test checks
    // the arithmetic.
    public const float TrainHalfWidth = 1.47f;
    public const float PlatformCentre = 6.65f;   // island platform centre
    public const float PlatformWidth = 5.4f;
    public const float PlatformEdgeFromTrack = 1.65f;
    public const float SignalLateral = 14.8f;    // outside the outer tracks
    public const float PortalSouthLateral = 14.8f;
    public const float PortalNorthLateral = -24.8f;
    public const float BarrierSouthLateral = 14.5f;
    public const float BarrierNorthLateral = -24.5f;
    public const float TreeSouthLateral = 18.5f;
    public const float TreeNorthLateral = -19.5f;
    public const float RoadSouthLateral = 27f;   // road centre, width 7.5
    public const float RoadNorthLateral = -31f;
    public const float BuildingMinLateral = 45f; // nearest facade
    public const float WireHeight = 5.25f;       // contact wire above rail

    // Miyara depot / yard (網干総合車両所宮原支所・宮原操車場): north of
    // the passenger line between Higashi-Yodogawa and Shin-Osaka, south
    // of the Northern Freight Line. YardLateral is the arrival track;
    // storage tracks run north from it at 6 m spacing, sheds further
    // north again so nothing covers the arrival track.
    public const float YardCenterKm = 38.6f;
    public const float YardLateral = -140f;
    public const float YardTrackSpacing = 6f;
    public const int YardTrackCount = 7;
    public static float YardS { get { return YardCenterKm * MetresPerKm; } }

    // Suita Freight Terminal (km 33.7, between Kishibe and Suita) and
    // Osaka Freight Terminal (Torikai, Settsu), 8.7 km away by the
    // single-track branch: north-east past Senrioka, across the Ai
    // River, into the terminal between the river (north) and the
    // Shinkansen Torikai depot (south). 3 container platforms,
    // 6 loading tracks, 4 arrival/departure tracks, 2 sorting tracks.
    public const float SuitaFreightKm = 33.7f;
    public const double OsakaFreightLat = 34.772389;
    public const double OsakaFreightLon = 135.564194;
    public const double SuitaFreightLat = 34.772167;
    public const double SuitaFreightLon = 135.534194;

    // ------------------------------------------------------------------
    // Centreline spline through station coordinates + shaped waypoints
    // ------------------------------------------------------------------
    private struct Waypoint
    {
        public float Km;
        public double Lat;
        public double Lon;
    }

    // Intermediate waypoints (lat/lon) between stations, shaped so the
    // spline follows the real alignment: curve direction and position,
    // river crossings and junction throats match the map. Km values are
    // interpolated between the neighbouring stations by chord length.
    private static readonly double[][] MidWaypoints =
    {
        // Kyoto - Nishioji - Katsuragawa: south-west out of Kyoto
        new[] { 34.9835, 135.7450 }, new[] { 34.9720, 135.7210 },
        // Katsuragawa - Mukomachi: due south
        new[] { 34.9597, 135.7100 },
        // Mukomachi - Nagaokakyo
        new[] { 34.9430, 135.7060 }, new[] { 34.9330, 135.7030 },
        // Nagaokakyo - Yamazaki: along the Yodo river plain
        new[] { 34.9130, 135.6950 }, new[] { 34.9020, 135.6880 },
        // Yamazaki - Shimamoto
        new[] { 34.8860, 135.6710 },
        // Shimamoto - Takatsuki: long gentle curve
        new[] { 34.8680, 135.6420 }, new[] { 34.8580, 135.6280 },
        // Takatsuki - Settsu-Tonda - Sojiji - Ibaraki
        new[] { 34.8450, 135.6050 }, new[] { 34.8330, 135.5860 },
        new[] { 34.8220, 135.5700 },
        // Ibaraki - Senrioka - Kishibe - Suita
        new[] { 34.8030, 135.5570 }, new[] { 34.7840, 135.5460 },
        new[] { 34.7700, 135.5330 },
        // Suita - Higashi-Yodogawa (Kanzaki River) - Shin-Osaka
        new[] { 34.7510, 135.5140 }, new[] { 34.7365, 135.5020 },
        // Shin-Osaka -> Osaka: the big curve south over the Yodo River
        new[] { 34.7240, 135.4980 }, new[] { 34.7145, 135.4968 },
        new[] { 34.7075, 135.4958 },
        // Osaka -> Tsukamoto: west-north-west
        new[] { 34.7008, 135.4875 }, new[] { 34.7038, 135.4780 },
        // Tsukamoto -> Amagasaki: north-west then west
        new[] { 34.7210, 135.4520 }, new[] { 34.7280, 135.4410 },
        // Amagasaki - Tachibana (Ina River) - Koshien-guchi
        new[] { 34.7350, 135.4150 }, new[] { 34.7385, 135.3870 },
        // Koshien-guchi - Nishinomiya (Muko River) - Sakura-Shukugawa
        new[] { 34.7389, 135.3610 },
        // Sakura-Shukugawa - Ashiya - Konan-Yamate - Settsu-Motoyama
        new[] { 34.7365, 135.3190 }, new[] { 34.7324, 135.3000 },
        new[] { 34.7286, 135.2840 },
        // Settsu-Motoyama - Sumiyoshi - Rokkomichi
        new[] { 34.7230, 135.2690 }, new[] { 34.7172, 135.2500 },
        // Rokkomichi - Maya - Nada - Sannomiya
        new[] { 34.7118, 135.2320 }, new[] { 34.7073, 135.2205 },
        new[] { 34.7010, 135.2050 },
        // Sannomiya - Motomachi - Kobe
        new[] { 34.6922, 135.1910 }, new[] { 34.6845, 135.1825 },
    };

    // Local tangent-plane projection around Shin-Osaka. x = east,
    // z = north, in design metres.
    private const double OriginLat = 34.7334833;
    private const double OriginLon = 135.5001139;
    private const double MetresPerDegLat = 110990.0;
    private const double MetresPerDegLon = 91460.0; // at lat 34.73

    public static void Project(double lat, double lon, out float x, out float z)
    {
        x = (float)((lon - OriginLon) * MetresPerDegLon);
        z = (float)((lat - OriginLat) * MetresPerDegLat);
    }

    private sealed class Sample
    {
        public float S;
        public float X;
        public float Z;
        public float YawDeg;
        public float Curvature; // signed, 1/design-metre, + = turning left
    }

    private static Sample[] samples;
    private static float splineArcLength;

    // Arc length of the spline itself (design metres), for reporting.
    public static float SplineArcLength
    {
        get { EnsureSamples(); return splineArcLength; }
    }

    private static void EnsureSamples()
    {
        if (samples != null) return;
        // Build waypoint list: stations merged with mid waypoints. Mid
        // waypoints carry no km; assign by position between stations.
        var wps = new List<Waypoint>();
        // Merge by walking stations and inserting mids whose latitude is
        // between the two station latitudes (the route runs broadly
        // south-west, so latitude decreases monotonically enough when
        // combined with the authored order). Simpler and robust: the
        // mid list is authored in route order with known counts per
        // inter-station gap.
        int[] midsPerGap =
        {
            1, 1, 1, 2, 2, 1, 2, 1, 1, 1, 1, 1, 1, 1, 1, 3, 2, 2, 1, 1,
            1, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1
        };
        int midIndex = 0;
        for (int i = 0; i < Stations.Length; i++)
        {
            wps.Add(new Waypoint
            {
                Km = Stations[i].Km, Lat = Stations[i].Lat, Lon = Stations[i].Lon
            });
            if (i >= Stations.Length - 1) break;
            int count = i < midsPerGap.Length ? midsPerGap[i] : 0;
            // chord fractions for km interpolation
            double[] frac = new double[count];
            double total = 0;
            double prevLat = Stations[i].Lat, prevLon = Stations[i].Lon;
            for (int m = 0; m < count; m++)
            {
                double[] mid = MidWaypoints[midIndex + m];
                total += Chord(prevLat, prevLon, mid[0], mid[1]);
                frac[m] = total;
                prevLat = mid[0]; prevLon = mid[1];
            }
            total += Chord(prevLat, prevLon,
                Stations[i + 1].Lat, Stations[i + 1].Lon);
            for (int m = 0; m < count; m++)
            {
                double[] mid = MidWaypoints[midIndex + m];
                float km = Stations[i].Km + (Stations[i + 1].Km -
                    Stations[i].Km) * (float)(frac[m] / total);
                wps.Add(new Waypoint { Km = km, Lat = mid[0], Lon = mid[1] });
            }
            midIndex += count;
        }

        // Project waypoints and build Catmull-Rom samples every ~20 m.
        int n = wps.Count;
        float[] wx = new float[n];
        float[] wz = new float[n];
        for (int i = 0; i < n; i++)
            Project(wps[i].Lat, wps[i].Lon, out wx[i], out wz[i]);

        var list = new List<Sample>();
        for (int i = 0; i < n - 1; i++)
        {
            float segKm = wps[i + 1].Km - wps[i].Km;
            int steps = Math.Max(2, (int)Math.Ceiling(segKm * 1000f / 20f));
            for (int step = 0; step < steps; step++)
            {
                float t = step / (float)steps;
                float x, z;
                CatmullRom(wx, wz, i, t, out x, out z);
                list.Add(new Sample
                {
                    S = (wps[i].Km + segKm * t) * MetresPerKm,
                    X = x, Z = z
                });
            }
        }
        list.Add(new Sample
        {
            S = wps[n - 1].Km * MetresPerKm, X = wx[n - 1], Z = wz[n - 1]
        });

        // Yaw + curvature from neighbouring samples, smoothed.
        int m2 = list.Count;
        float[] yaw = new float[m2];
        for (int i = 0; i < m2; i++)
        {
            int a = Math.Max(0, i - 2);
            int b = Math.Min(m2 - 1, i + 2);
            yaw[i] = (float)(Math.Atan2(list[b].X - list[a].X,
                list[b].Z - list[a].Z) * 180.0 / Math.PI);
        }
        splineArcLength = 0f;
        for (int i = 1; i < m2; i++)
        {
            float dx = list[i].X - list[i - 1].X;
            float dz = list[i].Z - list[i - 1].Z;
            splineArcLength += (float)Math.Sqrt(dx * dx + dz * dz);
        }
        for (int i = 0; i < m2; i++)
        {
            list[i].YawDeg = yaw[i];
            int a = Math.Max(0, i - 5);
            int b = Math.Min(m2 - 1, i + 5);
            float dyaw = yaw[b] - yaw[a];
            while (dyaw > 180f) dyaw -= 360f;
            while (dyaw < -180f) dyaw += 360f;
            float ds = list[b].S - list[a].S;
            // Heading change per metre. Yaw is measured clockwise from
            // north (+Z toward +X); turning toward the left (south side,
            // +lateral) decreases yaw, hence the sign flip so that
            // positive curvature = turning toward +lateral.
            list[i].Curvature = ds > 1f
                ? -(float)(dyaw * Math.PI / 180.0) / ds : 0f;
        }
        samples = list.ToArray();
    }

    private static double Chord(double lat1, double lon1, double lat2, double lon2)
    {
        double dx = (lon2 - lon1) * MetresPerDegLon;
        double dz = (lat2 - lat1) * MetresPerDegLat;
        return Math.Sqrt(dx * dx + dz * dz);
    }

    // Chordal (non-uniform) Catmull-Rom: tangents are scaled by the
    // neighbouring chord lengths, so unevenly spaced waypoints (a mid
    // point 400 m from a station, the next 1 km away) do not kink the
    // centreline into an impossibly sharp curve.
    private static void CatmullRom(float[] xs, float[] zs, int i, float t,
        out float x, out float z)
    {
        int n = xs.Length;
        int i0 = Math.Max(0, i - 1);
        int i3 = Math.Min(n - 1, i + 2);
        float d01 = Dist(xs, zs, i0, i);
        float d12 = Dist(xs, zs, i, i + 1);
        float d23 = Dist(xs, zs, i + 1, i3);
        x = Hermite(xs[i0], xs[i], xs[i + 1], xs[i3], d01, d12, d23, t);
        z = Hermite(zs[i0], zs[i], zs[i + 1], zs[i3], d01, d12, d23, t);
    }

    private static float Dist(float[] xs, float[] zs, int a, int b)
    {
        float dx = xs[b] - xs[a];
        float dz = zs[b] - zs[a];
        return Math.Max(1f, (float)Math.Sqrt(dx * dx + dz * dz));
    }

    private static float Hermite(float p0, float p1, float p2, float p3,
        float d01, float d12, float d23, float t)
    {
        float m1 = (p2 - p0) / (d01 + d12) * d12;
        float m2 = (p3 - p1) / (d12 + d23) * d12;
        float t2 = t * t;
        float t3 = t2 * t;
        return (2f * t3 - 3f * t2 + 1f) * p1 +
            (t3 - 2f * t2 + t) * m1 +
            (-2f * t3 + 3f * t2) * p2 +
            (t3 - t2) * m2;
    }

    private static void SampleAt(float s, out float x, out float z,
        out float yawDeg, out float curvature)
    {
        EnsureSamples();
        int last = samples.Length - 1;
        if (s <= samples[0].S)
        {
            // extrapolate along the end tangent
            float d = s - samples[0].S;
            double yr = samples[0].YawDeg * Math.PI / 180.0;
            x = samples[0].X + (float)Math.Sin(yr) * d;
            z = samples[0].Z + (float)Math.Cos(yr) * d;
            yawDeg = samples[0].YawDeg;
            curvature = 0f;
            return;
        }
        if (s >= samples[last].S)
        {
            float d = s - samples[last].S;
            double yr = samples[last].YawDeg * Math.PI / 180.0;
            x = samples[last].X + (float)Math.Sin(yr) * d;
            z = samples[last].Z + (float)Math.Cos(yr) * d;
            yawDeg = samples[last].YawDeg;
            curvature = 0f;
            return;
        }
        int lo = 0, hi = last;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (samples[mid].S <= s) lo = mid; else hi = mid;
        }
        float span = samples[hi].S - samples[lo].S;
        float t = span > 0.001f ? (s - samples[lo].S) / span : 0f;
        x = samples[lo].X + (samples[hi].X - samples[lo].X) * t;
        z = samples[lo].Z + (samples[hi].Z - samples[lo].Z) * t;
        float dyaw = samples[hi].YawDeg - samples[lo].YawDeg;
        while (dyaw > 180f) dyaw -= 360f;
        while (dyaw < -180f) dyaw += 360f;
        yawDeg = samples[lo].YawDeg + dyaw * t;
        curvature = samples[lo].Curvature +
            (samples[hi].Curvature - samples[lo].Curvature) * t;
    }

    public static float Clamp01(float v)
    {
        return v < 0f ? 0f : (v > 1f ? 1f : v);
    }

    public static float Clamp(float v, float lo, float hi)
    {
        return v < lo ? lo : (v > hi ? hi : v);
    }

    public static float Lerp(float a, float b, float t)
    {
        return a + (b - a) * Clamp01(t);
    }

    public static float Smooth01(float t)
    {
        t = Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    private static void Bracket(float s, out int i0, out int i1, out float t)
    {
        if (s <= Stations[0].S) { i0 = 0; i1 = 0; t = 0f; return; }
        int last = Stations.Length - 1;
        if (s >= Stations[last].S) { i0 = last; i1 = last; t = 0f; return; }
        int lo = 0, hi = last;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (Stations[mid].S <= s) lo = mid; else hi = mid;
        }
        i0 = lo; i1 = hi;
        float span = Stations[i1].S - Stations[i0].S;
        t = span > 0.001f ? (s - Stations[i0].S) / span : 0f;
    }

    // Railhead height: smooth interpolation of station viaduct heights
    // plus a gentle rise over the big river bridges. No artificial
    // undulation, so gradients stay in a realistic permille range.
    public static float Elevation(float s)
    {
        int i0, i1; float t;
        Bracket(s, out i0, out i1, out t);
        float y = Lerp(Stations[i0].Elevation, Stations[i1].Elevation,
            Smooth01(t));
        for (int i = 0; i < RiverKm.Length; i++)
        {
            float d = Math.Abs(s - RiverKm[i] * MetresPerKm);
            float half = RiverWidths[i] * 0.5f + 260f;
            if (d < half)
                y += 2.2f * (1f - Smooth01(d / half));
        }
        return y;
    }

    public static int UrbanAt(float s)
    {
        int i0, i1; float t;
        Bracket(s, out i0, out i1, out t);
        return t < 0.5f ? Stations[i0].Urban : Stations[i1].Urban;
    }

    // Northward swing of the Northern Freight Line where it bypasses
    // Osaka (Suita Freight Terminal - Miyara - Tsukamoto - Amagasaki),
    // as a lateral offset added to the freight track offsets. The
    // passenger line dips south to Osaka station; the freight line
    // stays north of the Yodo River, up to ~620 m away.
    private static readonly float[] BypassKm =
        { 36.0f, 37.5f, 39.0f, 40.5f, 42.8f, 44.5f, 46.2f, 47.5f };
    private static readonly float[] BypassLat =
        { 0f, -120f, -300f, -520f, -620f, -420f, -80f, 0f };

    public static float FreightBypass(float s)
    {
        float km = s / MetresPerKm;
        if (km <= BypassKm[0] || km >= BypassKm[BypassKm.Length - 1])
            return 0f;
        for (int i = 0; i < BypassKm.Length - 1; i++)
        {
            if (km >= BypassKm[i] && km <= BypassKm[i + 1])
            {
                float t = (km - BypassKm[i]) /
                    (BypassKm[i + 1] - BypassKm[i]);
                return Lerp(BypassLat[i], BypassLat[i + 1], Smooth01(t));
            }
        }
        return 0f;
    }

    // World (design-metre) position for a route distance and lateral
    // offset. +lateral is left of the Kobe-bound direction.
    public static Vector3 Pos(float s, float lateral)
    {
        float x, z, yaw, curv;
        SampleAt(s, out x, out z, out yaw, out curv);
        double yr = yaw * Math.PI / 180.0;
        // forward = (sin yaw, cos yaw); left = (-cos yaw, sin yaw)
        float lx = -(float)Math.Cos(yr);
        float lz = (float)Math.Sin(yr);
        return new Vector3(x + lx * lateral, Elevation(s), z + lz * lateral);
    }

    // Centreline position without elevation (ground-level objects).
    public static Vector3 GroundPos(float s, float lateral)
    {
        Vector3 p = Pos(s, lateral);
        p.y = 0f;
        return p;
    }

    public static float YawAt(float s, float lateral)
    {
        float x, z, yaw, curv;
        SampleAt(s, out x, out z, out yaw, out curv);
        return yaw;
    }

    // Longitudinal gradient in real permille.
    public static float GradePermille(float s)
    {
        float d = 25f;
        return (Elevation(s + d) - Elevation(s - d)) / (2f * d) * 1000f;
    }

    public static float PitchDegAt(float s)
    {
        return (float)(Math.Atan(GradePermille(s) / 1000f) * 180.0 / Math.PI);
    }

    // Signed curvature (1/design-metre). Positive = turning toward
    // +lateral (left, facing Kobe).
    public static float CurvatureAt(float s)
    {
        float x, z, yaw, curv;
        SampleAt(s, out x, out z, out yaw, out curv);
        return curv;
    }

    public static float CurveRadius(float s)
    {
        float k = Math.Abs(CurvatureAt(s));
        return k < 1f / 6000f ? 0f : 1f / k; // 0 = straight
    }

    // Cant roll in degrees. Positive tips the roof toward +lateral
    // (inside of a left-hand curve). Max 4.2 degrees = about 78 mm of
    // cant on 1067 mm gauge, in the real range for this line.
    public static float CantRollDeg(float s)
    {
        return Clamp(CurvatureAt(s) * 1680f, -4.2f, 4.2f);
    }

    public static float CantMm(float s)
    {
        return Math.Abs((float)Math.Tan(CantRollDeg(s) * Math.PI / 180.0))
            * 1067f;
    }

    // Height offset of a point offset laterally from the track centre
    // when the track is canted (inside rail lower).
    public static float CantHeight(float s, float lateralFromCentre)
    {
        float rollRad = (float)(CantRollDeg(s) * Math.PI / 180.0);
        return -lateralFromCentre * (float)Math.Sin(rollRad);
    }

    // Unit "up" for a vehicle/camera at a route distance with the given
    // cant roll (degrees, +lateral convention). The physical tilt is the
    // same whichever way the train faces.
    public static Vector3 RolledUp(float s, float lateral, int direction,
        float rollDeg)
    {
        float yaw = YawAt(s, lateral);
        double yr = yaw * Math.PI / 180.0;
        float lx = -(float)Math.Cos(yr);
        float lz = (float)Math.Sin(yr);
        double rr = rollDeg * Math.PI / 180.0;
        float sinR = (float)Math.Sin(rr);
        float cosR = (float)Math.Cos(rr);
        Vector3 up = new Vector3(lx * sinR, cosR, lz * sinR);
        float len = (float)Math.Sqrt(up.x * up.x + up.y * up.y + up.z * up.z);
        if (len < 0.001f) return new Vector3(0f, 1f, 0f);
        return new Vector3(up.x / len, up.y / len, up.z / len);
    }

    public static Vector3 Normalize(Vector3 v)
    {
        float len = (float)Math.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
        if (len < 0.0001f) return new Vector3(0f, 0f, 1f);
        return new Vector3(v.x / len, v.y / len, v.z / len);
    }

    public static int NearestStationIndex(float s)
    {
        int best = 0;
        float bestD = float.MaxValue;
        for (int i = 0; i < Stations.Length; i++)
        {
            float d = Math.Abs(Stations[i].S - s);
            if (d < bestD) { bestD = d; best = i; }
        }
        return best;
    }

    // ------------------------------------------------------------------
    // Torikai branch (Suita Freight Terminal -> Osaka Freight Terminal)
    // Own spline in geographic coordinates; b = arc metres from the
    // Suita end. The terminal yard is laid out in the branch end frame.
    // ------------------------------------------------------------------
    private static readonly double[][] TorikaiWaypoints =
    {
        new[] { SuitaFreightLat, SuitaFreightLon },
        new[] { 34.7795, 135.5435 },
        new[] { 34.7900, 135.5500 },
        new[] { 34.7980, 135.5560 },
        new[] { 34.7920, 135.5620 },
        new[] { 34.7800, 135.5645 },
        new[] { 34.7735, 135.5625 },
        new[] { OsakaFreightLat, OsakaFreightLon },
    };

    private static Sample[] torikaiSamples;
    private static float torikaiLength;

    public static float TorikaiLength
    {
        get { EnsureTorikai(); return torikaiLength; }
    }

    private static void EnsureTorikai()
    {
        if (torikaiSamples != null) return;
        int n = TorikaiWaypoints.Length;
        float[] wx = new float[n];
        float[] wz = new float[n];
        for (int i = 0; i < n; i++)
            Project(TorikaiWaypoints[i][0], TorikaiWaypoints[i][1],
                out wx[i], out wz[i]);
        var list = new List<Sample>();
        float arc = 0f;
        float prevX = wx[0], prevZ = wz[0];
        for (int i = 0; i < n - 1; i++)
        {
            float chord = (float)Math.Sqrt(
                (wx[i + 1] - wx[i]) * (wx[i + 1] - wx[i]) +
                (wz[i + 1] - wz[i]) * (wz[i + 1] - wz[i]));
            int steps = Math.Max(2, (int)Math.Ceiling(chord / 20f));
            for (int step = 0; step < steps; step++)
            {
                float t = step / (float)steps;
                float x, z;
                CatmullRom(wx, wz, i, t, out x, out z);
                if (list.Count > 0)
                    arc += (float)Math.Sqrt((x - prevX) * (x - prevX) +
                        (z - prevZ) * (z - prevZ));
                list.Add(new Sample { S = arc, X = x, Z = z });
                prevX = x; prevZ = z;
            }
        }
        arc += (float)Math.Sqrt((wx[n - 1] - prevX) * (wx[n - 1] - prevX) +
            (wz[n - 1] - prevZ) * (wz[n - 1] - prevZ));
        list.Add(new Sample { S = arc, X = wx[n - 1], Z = wz[n - 1] });
        torikaiLength = arc;
        int m2 = list.Count;
        for (int i = 0; i < m2; i++)
        {
            int a = Math.Max(0, i - 2);
            int b = Math.Min(m2 - 1, i + 2);
            list[i].YawDeg = (float)(Math.Atan2(list[b].X - list[a].X,
                list[b].Z - list[a].Z) * 180.0 / Math.PI);
            int a2 = Math.Max(0, i - 5);
            int b2 = Math.Min(m2 - 1, i + 5);
            float dyaw = list[b2].YawDeg - list[a2].YawDeg;
            while (dyaw > 180f) dyaw -= 360f;
            while (dyaw < -180f) dyaw += 360f;
            float ds = list[b2].S - list[a2].S;
            list[i].Curvature = ds > 1f
                ? -(float)(dyaw * Math.PI / 180.0) / ds : 0f;
        }
        torikaiSamples = list.ToArray();
    }

    private static void TorikaiSampleAt(float b, out float x, out float z,
        out float yawDeg, out float curvature)
    {
        EnsureTorikai();
        int last = torikaiSamples.Length - 1;
        if (b <= 0f)
        {
            float d = b;
            double yr = torikaiSamples[0].YawDeg * Math.PI / 180.0;
            x = torikaiSamples[0].X + (float)Math.Sin(yr) * d;
            z = torikaiSamples[0].Z + (float)Math.Cos(yr) * d;
            yawDeg = torikaiSamples[0].YawDeg;
            curvature = 0f;
            return;
        }
        if (b >= torikaiSamples[last].S)
        {
            float d = b - torikaiSamples[last].S;
            double yr = torikaiSamples[last].YawDeg * Math.PI / 180.0;
            x = torikaiSamples[last].X + (float)Math.Sin(yr) * d;
            z = torikaiSamples[last].Z + (float)Math.Cos(yr) * d;
            yawDeg = torikaiSamples[last].YawDeg;
            curvature = 0f;
            return;
        }
        int lo = 0, hi = last;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (torikaiSamples[mid].S <= b) lo = mid; else hi = mid;
        }
        float span = torikaiSamples[hi].S - torikaiSamples[lo].S;
        float t = span > 0.001f ? (b - torikaiSamples[lo].S) / span : 0f;
        x = torikaiSamples[lo].X + (torikaiSamples[hi].X - torikaiSamples[lo].X) * t;
        z = torikaiSamples[lo].Z + (torikaiSamples[hi].Z - torikaiSamples[lo].Z) * t;
        float dyaw = torikaiSamples[hi].YawDeg - torikaiSamples[lo].YawDeg;
        while (dyaw > 180f) dyaw -= 360f;
        while (dyaw < -180f) dyaw += 360f;
        yawDeg = torikaiSamples[lo].YawDeg + dyaw * t;
        curvature = torikaiSamples[lo].Curvature +
            (torikaiSamples[hi].Curvature - torikaiSamples[lo].Curvature) * t;
    }

    // Railhead height along the branch: elevated through the housing
    // (sound-walled viaduct as built), descending to the terminal yard.
    public static float TorikaiElevation(float b)
    {
        float len = TorikaiLength;
        float t = Clamp01(b / len);
        float yard = 1.2f;
        float viaduct = 7.5f;
        float up = Smooth01(Clamp01(b / 900f));
        float down = Smooth01(Clamp01((len - b) / 1100f));
        float y = yard + (viaduct - yard) * Math.Min(up, down);
        if (t > 0.985f) y = yard;
        return y;
    }

    public static Vector3 TorikaiPos(float b, float lateral)
    {
        float x, z, yaw, curv;
        TorikaiSampleAt(b, out x, out z, out yaw, out curv);
        double yr = yaw * Math.PI / 180.0;
        float lx = -(float)Math.Cos(yr);
        float lz = (float)Math.Sin(yr);
        return new Vector3(x + lx * lateral, TorikaiElevation(b),
            z + lz * lateral);
    }

    public static float TorikaiYawAt(float b)
    {
        float x, z, yaw, curv;
        TorikaiSampleAt(b, out x, out z, out yaw, out curv);
        return yaw;
    }

    public static float TorikaiCurvatureAt(float b)
    {
        float x, z, yaw, curv;
        TorikaiSampleAt(b, out x, out z, out yaw, out curv);
        return curv;
    }

    // Deterministic pseudo-random generator (stable scenery every run).
    public struct Rng
    {
        private uint state;
        public Rng(int seed)
        {
            state = (uint)(seed * 2654435761u + 2246822519u);
            if (state == 0) state = 1;
        }
        public float Next()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0xFFFFFF) / 16777216f;
        }
        public float Range(float lo, float hi) { return lo + Next() * (hi - lo); }
        public int Int(int lo, int hiExclusive)
        {
            return lo + (int)(Next() * (hiExclusive - lo));
        }
        public bool Chance(float p) { return Next() < p; }
    }

    public static Color C(float r, float g, float b)
    {
        return new Color(r, g, b, 1f);
    }

    public static Color Shade(Color c, float f)
    {
        return new Color(
            Clamp01(c.r * f), Clamp01(c.g * f), Clamp01(c.b * f), c.a);
    }
}

/// <summary>
/// Synthesised audio sample generation, kept separate from the game so
/// the local validation can measure peak amplitudes. v1.1 motor sound
/// was an 82 Hz fundamental at ~0.13 peak played at volume &lt;= 0.5, and
/// the brake hiss peaked at ~0.08: both effectively inaudible on a
/// phone speaker. These generators use audible harmonics / broadband
/// noise normalised to a healthy peak.
/// </summary>
public static class TokaidoAudioSynth
{
    public const int SampleRate = 22050;

    public static float Peak(float[] data)
    {
        float peak = 0f;
        for (int i = 0; i < data.Length; i++)
            peak = Math.Max(peak, Math.Abs(data[i]));
        return peak;
    }

    private static float[] Generate(float seconds, Func<float, float> sample,
        float normaliseTo)
    {
        int count = (int)(seconds * SampleRate);
        var data = new float[count];
        for (int i = 0; i < count; i++)
            data[i] = sample(i / (float)SampleRate);
        float peak = Peak(data);
        if (peak > 0.0001f && normaliseTo > 0f)
        {
            float gain = normaliseTo / peak;
            for (int i = 0; i < count; i++) data[i] *= gain;
        }
        return data;
    }

    // Inverter / motor loop: fundamental plus harmonics into the
    // 600-2400 Hz band a phone speaker reproduces. Played with pitch
    // tracking speed and notch. Loop length holds whole cycles of the
    // 110 Hz fundamental so it loops without clicks.
    public static float[] MotorSamples()
    {
        return Generate(1f, delegate(float t)
        {
            double ph = 2 * Math.PI * 110 * t;
            return (float)(
                Math.Sin(ph) * 0.30 +
                Math.Sin(ph * 2) * 0.24 +
                Math.Sin(ph * 4) * 0.20 +
                Math.Sin(ph * 6) * 0.16 +
                Math.Sin(ph * 8) * 0.18 +
                Math.Sin(ph * 12) * 0.13 +
                Math.Sin(ph * 16) * 0.09 +
                Math.Sin(ph * 22) * 0.05);
        }, 0.9f);
    }

    // Rolling noise loop (low-passed white noise).
    public static float[] RollingSamples()
    {
        float state = 0f;
        var rng = new TokaidoRoute.Rng(99);
        return Generate(2f, delegate(float t)
        {
            float white = rng.Next() * 2f - 1f;
            state += (white - state) * 0.14f;
            return state;
        }, 0.85f);
    }

    // Brake release (緩解): valve click + strong broadband exhaust hiss
    // with a high whistle component, decaying over ~0.9 s.
    public static float[] BrakeReleaseSamples()
    {
        var rng = new TokaidoRoute.Rng(1234);
        float lp = 0f;
        return Generate(0.95f, delegate(float t)
        {
            float white = rng.Next() * 2f - 1f;
            lp += (white - lp) * 0.32f;
            float band = white - lp; // emphasise hiss band
            float env = Math.Min(1f, t * 60f) * (float)Math.Exp(-t * 3.4);
            float click = t < 0.012f ? (1f - t / 0.012f) * 0.7f : 0f;
            float whistle = 0.16f * (float)Math.Sin(2 * Math.PI * 2600 * t) *
                (float)Math.Exp(-t * 5.0);
            return env * band * 0.95f + click * band + whistle;
        }, 0.92f);
    }

    // Brake application (込め): shorter, softer air charge hiss.
    public static float[] BrakeApplySamples()
    {
        var rng = new TokaidoRoute.Rng(5678);
        float lp = 0f;
        return Generate(0.55f, delegate(float t)
        {
            float white = rng.Next() * 2f - 1f;
            lp += (white - lp) * 0.22f;
            float band = white - lp;
            float env = Math.Min(1f, t * 40f) * (float)Math.Exp(-t * 5.5);
            return env * band * 0.8f;
        }, 0.8f);
    }

    public static float[] HornSamples()
    {
        return Generate(1.4f, delegate(float t)
        {
            float env = Math.Min(1f, t * 14f) *
                Math.Min(1f, Math.Max(0f, (1.4f - t) * 5f));
            return env * (float)(
                Math.Sin(2 * Math.PI * 370 * t) * 0.55 +
                Math.Sin(2 * Math.PI * 466 * t) * 0.4 +
                Math.Sin(2 * Math.PI * 740 * t) * 0.22 +
                Math.Sin(2 * Math.PI * 1110 * t) * 0.1);
        }, 0.92f);
    }

    public static float[] ChimeSamples()
    {
        return Generate(1.1f, delegate(float t)
        {
            float f = t < 0.45f ? 784f : 587f;
            float local = t < 0.45f ? t : t - 0.45f;
            float env = (float)Math.Exp(-local * 4.5);
            return env * (float)(Math.Sin(2 * Math.PI * f * t) * 0.8 +
                Math.Sin(2 * Math.PI * f * 2 * t) * 0.2);
        }, 0.85f);
    }

    public static float[] BellSamples()
    {
        return Generate(1.6f, delegate(float t)
        {
            float env = (float)Math.Exp(-(t % 0.4f) * 9.0);
            return env * (float)(
                Math.Sin(2 * Math.PI * 1318 * t) * 0.7 +
                Math.Sin(2 * Math.PI * 1975 * t) * 0.35);
        }, 0.85f);
    }

    public static float[] JointSamples()
    {
        var rng = new TokaidoRoute.Rng(4242);
        float lp = 0f;
        return Generate(0.24f, delegate(float t)
        {
            float white = rng.Next() * 2f - 1f;
            lp += (white - lp) * 0.1f;
            float env = (float)Math.Exp(-t * 30.0) +
                0.75f * (float)Math.Exp(-Math.Abs(t - 0.1f) * 44.0);
            return env * (lp * 1.6f +
                0.35f * (float)Math.Sin(2 * Math.PI * 118 * t));
        }, 0.88f);
    }

    public static float[] AtsSamples()
    {
        return Generate(0.5f, delegate(float t)
        {
            float env = (float)Math.Exp(-(t % 0.16f) * 16.0);
            return env * (float)Math.Sin(2 * Math.PI * 1568 * t);
        }, 0.85f);
    }
}

/// <summary>
/// Accumulates coloured boxes / quads / beams into one mesh so a whole
/// scenery chunk is a handful of draw calls with real shadows.
/// </summary>
public sealed class TokaidoMeshBuilder
{
    // Procedural texture atlas regions (4x4 cells, see
    // TokaidoTextures). UVs are planar projections in design metres
    // divided by the region tile size; the scenery shader repeats
    // inside the atlas cell, so one material serves every surface.
    public const int TexBallast = 0;
    public const int TexConcrete = 1;
    public const int TexAsphalt = 2;
    public const int TexGround = 3;
    public const int TexPlatform = 4;
    public const int TexFacadeHome = 5;
    public const int TexFacadeOffice = 6;
    public const int TexFacadeFactory = 7;
    public const int TexMetalPanel = 8;
    public const int TexRoof = 9;
    public const int TexWood = 10;
    public const int TexTactile = 11;
    public const int TexBrick = 12;
    public const int TexFoliage = 13;
    public const int TexWater = 14;
    public const int TexPlain = 15;

    private static readonly float[] TileMetres =
    {
        6f,    // ballast stones
        8f,    // concrete formwork panels
        10f,   // asphalt
        26f,   // ground mottling
        6f,    // platform tiles
        12.4f, // home facade: 4 floors of 3.1 m
        13.6f, // office facade: 4 floors of 3.4 m
        12f,   // factory facade
        4f,    // metal panels / barriers
        6f,    // roof tiles
        4f,    // wood planks
        1.2f,  // tactile paving dots
        6f,    // brick courses
        6f,    // foliage
        34f,   // water
        8f     // plain grain
    };

    private readonly List<Vector3> verts = new List<Vector3>();
    private readonly List<Vector3> normals = new List<Vector3>();
    private readonly List<Color> colors = new List<Color>();
    private readonly List<Vector2> uvs = new List<Vector2>();
    private readonly List<Vector2> uv2s = new List<Vector2>();
    private readonly List<int> tris = new List<int>();
    private int texRegion = TexPlain;
    private float texTile = 8f;
    private bool texYawSet;
    private float texYawDeg;

    // Select the atlas region for subsequently added geometry.
    // yawDeg (route direction) keeps facade windows upright and
    // unstretched on buildings that follow the line.
    public void SetTexture(int region)
    {
        texRegion = region;
        texTile = TileMetres[region];
        texYawSet = false;
    }

    public void SetTexture(int region, float yawDeg)
    {
        texRegion = region;
        texTile = TileMetres[region];
        texYawSet = true;
        texYawDeg = yawDeg;
    }

    private Vector2 UvFor(Vector3 pos, Vector3 normal)
    {
        float inv = 1f / texTile;
        if (texYawSet && Math.Abs(normal.y) < 0.7f)
        {
            double yr = texYawDeg * Math.PI / 180.0;
            float sy = (float)Math.Sin(yr), cy = (float)Math.Cos(yr);
            // u along the route unless the face looks along it
            float alongNormal = Math.Abs(normal.x * sy + normal.z * cy);
            float u = alongNormal < 0.7f
                ? (pos.x * sy + pos.z * cy) * inv
                : (pos.x * cy - pos.z * sy) * inv;
            return new Vector2(u, pos.y * inv);
        }
        float ax = Math.Abs(normal.x), ay = Math.Abs(normal.y);
        float az = Math.Abs(normal.z);
        if (ay >= ax && ay >= az)
            return new Vector2(pos.x * inv, pos.z * inv);
        if (ax >= az)
            return new Vector2(pos.z * inv, pos.y * inv);
        return new Vector2(pos.x * inv, pos.y * inv);
    }

    public int VertexCount { get { return verts.Count; } }

    private static Vector3 Rot(Vector3 p, float yawDeg, float pitchDeg)
    {
        return Rot(p, yawDeg, pitchDeg, 0f);
    }

    // Roll is applied first (around the local forward axis), then pitch,
    // then yaw: a canted sleeper / chamfered car-body edge.
    private static Vector3 Rot(Vector3 p, float yawDeg, float pitchDeg,
        float rollDeg)
    {
        double rr = rollDeg * Math.PI / 180.0;
        float cr = (float)Math.Cos(rr), sr = (float)Math.Sin(rr);
        float x0 = p.x * cr - p.y * sr;
        float y0 = p.x * sr + p.y * cr;
        double pr = pitchDeg * Math.PI / 180.0;
        double yr = yawDeg * Math.PI / 180.0;
        float cp = (float)Math.Cos(pr), sp = (float)Math.Sin(pr);
        float cy = (float)Math.Cos(yr), sy = (float)Math.Sin(yr);
        float y1 = y0 * cp - p.z * sp;
        float z1 = y0 * sp + p.z * cp;
        float x2 = x0 * cy + z1 * sy;
        float z2 = -x0 * sy + z1 * cy;
        return new Vector3(x2, y1, z2);
    }

    private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
    {
        int baseIndex = verts.Count;
        Vector3 n = Cross(Sub(b, a), Sub(d, a));
        float len = (float)Math.Sqrt(n.x * n.x + n.y * n.y + n.z * n.z);
        if (len > 0.0001f) n = new Vector3(n.x / len, n.y / len, n.z / len);
        verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
        Vector3[] quad = { a, b, c, d };
        for (int i = 0; i < 4; i++)
        {
            normals.Add(n);
            colors.Add(col);
            uvs.Add(UvFor(quad[i], n));
            uv2s.Add(new Vector2(texRegion, 0f));
        }
        tris.Add(baseIndex); tris.Add(baseIndex + 1); tris.Add(baseIndex + 2);
        tris.Add(baseIndex); tris.Add(baseIndex + 2); tris.Add(baseIndex + 3);
    }

    public static Vector3 Sub(Vector3 a, Vector3 b)
    {
        return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
    }

    public static Vector3 Add(Vector3 a, Vector3 b)
    {
        return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
    }

    public static Vector3 Cross(Vector3 a, Vector3 b)
    {
        return new Vector3(
            a.y * b.z - a.z * b.y,
            a.z * b.x - a.x * b.z,
            a.x * b.y - a.y * b.x);
    }

    // Axis-aligned box rotated by yaw (and optional pitch). Centre + full size.
    public void Box(Vector3 center, Vector3 size, float yawDeg, Color col)
    {
        Box(center, size, yawDeg, 0f, col, true);
    }

    public void Box(Vector3 center, Vector3 size, float yawDeg, float pitchDeg,
        Color col, bool shadeFaces)
    {
        Box(center, size, yawDeg, pitchDeg, 0f, col, shadeFaces);
    }

    public void Box(Vector3 center, Vector3 size, float yawDeg, float pitchDeg,
        float rollDeg, Color col, bool shadeFaces)
    {
        float hx = size.x * 0.5f, hy = size.y * 0.5f, hz = size.z * 0.5f;
        Vector3[] p = new Vector3[8];
        int k = 0;
        for (int yi = 0; yi < 2; yi++)
            for (int zi = 0; zi < 2; zi++)
                for (int xi = 0; xi < 2; xi++)
                {
                    Vector3 local = new Vector3(
                        xi == 0 ? -hx : hx,
                        yi == 0 ? -hy : hy,
                        zi == 0 ? -hz : hz);
                    p[k++] = Add(center, Rot(local, yawDeg, pitchDeg, rollDeg));
                }
        // p index: yi*4 + zi*2 + xi
        Color top = shadeFaces ? TokaidoRoute.Shade(col, 1.12f) : col;
        Color side = shadeFaces ? TokaidoRoute.Shade(col, 0.92f) : col;
        Color end = shadeFaces ? TokaidoRoute.Shade(col, 0.82f) : col;
        Color dark = shadeFaces ? TokaidoRoute.Shade(col, 0.62f) : col;
        Quad(p[4], p[5], p[7], p[6], top);        // top (+Y)
        Quad(p[1], p[0], p[2], p[3], dark);       // bottom
        Quad(p[2], p[3], p[7], p[6], side);       // front (+Z)
        Quad(p[1], p[0], p[4], p[5], end);        // back (-Z)
        Quad(p[3], p[1], p[5], p[7], side);       // right (+X)
        Quad(p[0], p[2], p[6], p[4], end);        // left (-X)
    }

    // Flat ribbon strip between two route positions (ballast, rails, wires,
    // ground). Winding faces up. rollDeg cants the strip (track cant).
    public void Ribbon(Vector3 a, Vector3 b, float width, float yOff, Color col)
    {
        Ribbon(a, b, width, yOff, col, 0f);
    }

    public void Ribbon(Vector3 a, Vector3 b, float width, float yOff, Color col,
        float rollDeg)
    {
        Vector3 dir = Sub(b, a);
        float len = (float)Math.Sqrt(dir.x * dir.x + dir.z * dir.z);
        if (len < 0.001f) return;
        Vector3 side = new Vector3(dir.z / len, 0f, -dir.x / len);
        float hw = width * 0.5f;
        float dy = hw * (float)Math.Sin(rollDeg * Math.PI / 180.0);
        Vector3 aL = new Vector3(a.x - side.x * hw, a.y + yOff - dy,
            a.z - side.z * hw);
        Vector3 aR = new Vector3(a.x + side.x * hw, a.y + yOff + dy,
            a.z + side.z * hw);
        Vector3 bL = new Vector3(b.x - side.x * hw, b.y + yOff - dy,
            b.z - side.z * hw);
        Vector3 bR = new Vector3(b.x + side.x * hw, b.y + yOff + dy,
            b.z + side.z * hw);
        Quad(aR, aL, bL, bR, col);
    }

    // Cylinder whose axis runs across the car (wheels, brake discs) or
    // along it (air tanks) or vertically (air springs, fan housings).
    // axis: 0 = X, 1 = Y, 2 = Z. Local space, no yaw.
    public void Cylinder(Vector3 center, float radius, float length,
        int axis, int segments, Color col)
    {
        if (segments < 6) segments = 6;
        Vector3[] ringA = new Vector3[segments];
        Vector3[] ringB = new Vector3[segments];
        for (int i = 0; i < segments; i++)
        {
            double a = i * 2.0 * Math.PI / segments;
            float c = (float)Math.Cos(a) * radius;
            float sn = (float)Math.Sin(a) * radius;
            float hl = length * 0.5f;
            if (axis == 0)
            {
                ringA[i] = new Vector3(center.x - hl, center.y + c, center.z + sn);
                ringB[i] = new Vector3(center.x + hl, center.y + c, center.z + sn);
            }
            else if (axis == 1)
            {
                ringA[i] = new Vector3(center.x + c, center.y - hl, center.z + sn);
                ringB[i] = new Vector3(center.x + c, center.y + hl, center.z + sn);
            }
            else
            {
                ringA[i] = new Vector3(center.x + c, center.y + sn, center.z - hl);
                ringB[i] = new Vector3(center.x + c, center.y + sn, center.z + hl);
            }
        }
        Color sideCol = TokaidoRoute.Shade(col, 0.9f);
        Color capCol = TokaidoRoute.Shade(col, 1.08f);
        for (int i = 0; i < segments; i++)
        {
            int j = (i + 1) % segments;
            if (axis == 0) Quad(ringB[i], ringB[j], ringA[j], ringA[i], sideCol);
            else Quad(ringA[i], ringA[j], ringB[j], ringB[i], sideCol);
            Quad(center, ringA[i], ringA[j], ringA[j], capCol);
            Quad(center, ringB[j], ringB[i], ringB[i], capCol);
        }
    }

    // Box whose far (+Z * zSign) face is scaled: streamlined noses,
    // tapered skirts and ploughs. Local space.
    public void TaperBox(Vector3 center, Vector3 size, float zSign,
        float frontWidthScale, float frontHeightScale, float frontYOffset,
        Color col)
    {
        float hx = size.x * 0.5f, hy = size.y * 0.5f, hz = size.z * 0.5f;
        float fx = hx * frontWidthScale, fy = hy * frontHeightScale;
        Vector3[] back = new Vector3[4];
        Vector3[] front = new Vector3[4];
        float[] sx = { -1f, 1f, 1f, -1f };
        float[] sy = { -1f, -1f, 1f, 1f };
        for (int i = 0; i < 4; i++)
        {
            back[i] = new Vector3(center.x + sx[i] * hx,
                center.y + sy[i] * hy, center.z - zSign * hz);
            front[i] = new Vector3(center.x + sx[i] * fx,
                center.y + frontYOffset + sy[i] * fy, center.z + zSign * hz);
        }
        Color top = TokaidoRoute.Shade(col, 1.1f);
        Color side = TokaidoRoute.Shade(col, 0.92f);
        Color end = TokaidoRoute.Shade(col, 0.98f);
        Color dark = TokaidoRoute.Shade(col, 0.6f);
        if (zSign > 0f)
        {
            Quad(back[3], back[2], front[2], front[3], top);
            Quad(back[1], back[0], front[0], front[1], dark);
            Quad(back[1], back[2], front[2], front[1], side);
            Quad(back[3], back[0], front[0], front[3], side);
            Quad(front[0], front[1], front[2], front[3], end);
            Quad(back[1], back[0], back[3], back[2], end);
        }
        else
        {
            Quad(front[3], front[2], back[2], back[3], top);
            Quad(front[1], front[0], back[0], back[1], dark);
            Quad(front[1], front[2], back[2], back[1], side);
            Quad(front[3], front[0], back[0], back[3], side);
            Quad(back[0], back[1], back[2], back[3], end);
            Quad(front[1], front[0], front[3], front[2], end);
        }
    }

    // Rounded car roof: an arc across the width, running along Z.
    public void ArcRoof(Vector3 center, float width, float length,
        float height, Color col)
    {
        int segments = 7;
        float hw = width * 0.5f, hl = length * 0.5f;
        Vector3[] prev = null;
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;         // 0..1 across
            float x = -hw + width * t;
            float y = center.y + height *
                (float)Math.Sin(t * Math.PI) * 0.72f +
                height * 0.28f * (1f - Math.Abs(t - 0.5f) * 2f);
            Vector3[] cur =
            {
                new Vector3(center.x + x, y, center.z - hl),
                new Vector3(center.x + x, y, center.z + hl)
            };
            if (prev != null)
            {
                Color c = TokaidoRoute.Shade(col,
                    0.86f + 0.24f * (float)Math.Sin(t * Math.PI));
                Quad(cur[0], prev[0], prev[1], cur[1], c);
            }
            prev = cur;
        }
        // end caps
        for (int end = 0; end < 2; end++)
        {
            float z = center.z + (end == 0 ? -hl : hl);
            for (int i = 0; i < segments; i++)
            {
                float t0 = i / (float)segments, t1 = (i + 1) / (float)segments;
                float x0 = -hw + width * t0, x1 = -hw + width * t1;
                float y0 = center.y + height * (float)Math.Sin(t0 * Math.PI) * 0.72f
                    + height * 0.28f * (1f - Math.Abs(t0 - 0.5f) * 2f);
                float y1 = center.y + height * (float)Math.Sin(t1 * Math.PI) * 0.72f
                    + height * 0.28f * (1f - Math.Abs(t1 - 0.5f) * 2f);
                Vector3 baseC = new Vector3(center.x, center.y, z);
                if (end == 0)
                    Quad(baseC, new Vector3(center.x + x1, y1, z),
                        new Vector3(center.x + x0, y0, z),
                        new Vector3(center.x + x0, y0, z),
                        TokaidoRoute.Shade(col, 0.8f));
                else
                    Quad(baseC, new Vector3(center.x + x0, y0, z),
                        new Vector3(center.x + x1, y1, z),
                        new Vector3(center.x + x1, y1, z),
                        TokaidoRoute.Shade(col, 0.8f));
            }
        }
    }

    // Vertical wall strip (sound barrier, platform face, building facade).
    public void Wall(Vector3 a, Vector3 b, float y0, float y1, Color col)
    {
        Quad(
            new Vector3(a.x, a.y + y0, a.z),
            new Vector3(b.x, b.y + y0, b.z),
            new Vector3(b.x, b.y + y1, b.z),
            new Vector3(a.x, a.y + y1, a.z), col);
    }

    // Beam between two arbitrary points (catenary droppers, truss diagonals).
    public void Beam(Vector3 a, Vector3 b, float thickness, Color col)
    {
        Vector3 mid = new Vector3(
            (a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f, (a.z + b.z) * 0.5f);
        Vector3 d = Sub(b, a);
        float horiz = (float)Math.Sqrt(d.x * d.x + d.z * d.z);
        float len = (float)Math.Sqrt(horiz * horiz + d.y * d.y);
        if (len < 0.001f) return;
        float yaw = (float)(Math.Atan2(d.x, d.z) * 180.0 / Math.PI);
        float pitch = (float)(-Math.Atan2(d.y, horiz) * 180.0 / Math.PI);
        Box(mid, new Vector3(thickness, thickness, len), yaw, pitch, col, false);
    }

    // Simple gabled roof prism sitting on a footprint.
    public void Roof(Vector3 center, float width, float depth, float height,
        float yawDeg, Color col)
    {
        float hx = width * 0.5f, hz = depth * 0.5f;
        Vector3[] local =
        {
            new Vector3(-hx, 0f, -hz), new Vector3(hx, 0f, -hz),
            new Vector3(hx, 0f, hz), new Vector3(-hx, 0f, hz),
            new Vector3(0f, height, -hz), new Vector3(0f, height, hz)
        };
        Vector3[] p = new Vector3[6];
        for (int i = 0; i < 6; i++)
            p[i] = Add(center, Rot(local[i], yawDeg, 0f));
        Quad(p[0], p[4], p[5], p[3], TokaidoRoute.Shade(col, 1.05f));
        Quad(p[4], p[1], p[2], p[5], TokaidoRoute.Shade(col, 0.88f));
        // gable ends as degenerate quads (triangles)
        Quad(p[1], p[0], p[4], p[4], TokaidoRoute.Shade(col, 0.8f));
        Quad(p[3], p[2], p[5], p[5], TokaidoRoute.Shade(col, 0.8f));
    }

    public Mesh Build(string name)
    {
        var mesh = new Mesh();
        mesh.name = name;
        mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.SetColors(colors);
        mesh.SetUVs(0, uvs);
        mesh.SetUVs(1, uv2s);
        mesh.SetTriangles(tris, 0, true);
        mesh.RecalculateBounds();
        return mesh;
    }
}

/// <summary>Shared materials. Vertex colours carry the detail.</summary>
public static class TokaidoMaterials
{
    private static Material matte;
    private static Material paint;
    private static Material shiny;
    private static Material emissive;
    private static Material glass;
    private static Material water;

    private static int textureSize = 2048;

    // Called by the game before the world is built (quality setting):
    // 2048 atlas on high, 1024 on lighter settings.
    public static void ConfigureTextureSize(int size)
    {
        textureSize = size;
    }

    private static Material Make(float gloss, Color spec, Color emission,
        bool transparent)
    {
        Shader shader = Shader.Find(transparent
            ? "Tokaido/SceneryTransparent"
            : "Tokaido/Scenery");
        if (shader == null)
            shader = Shader.Find(transparent
                ? "BVE/VertexColorStandardTransparent"
                : "BVE/VertexColorStandard");
        if (shader == null) shader = Shader.Find("Standard");
        var m = new Material(shader);
        m.color = Color.white;
        if (m.HasProperty("_MainTex"))
            m.SetTexture("_MainTex", TokaidoTextures.Atlas(textureSize));
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
        if (m.HasProperty("_SpecColor")) m.SetColor("_SpecColor", spec);
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", gloss * 0.6f);
        return m;
    }

    public static Material Matte
    {
        get
        {
            if (matte == null)
                matte = Make(0.18f, TokaidoRoute.C(0.22f, 0.22f, 0.22f),
                    TokaidoRoute.C(0f, 0f, 0f), false);
            return matte;
        }
    }

    // Car-body paint: glossy clear-coat look with a hint of metal flake,
    // so vehicle sides pick up the sun and read as painted metal, not card.
    public static Material Paint
    {
        get
        {
            if (paint == null)
                paint = Make(0.62f, TokaidoRoute.C(0.62f, 0.66f, 0.72f),
                    TokaidoRoute.C(0f, 0f, 0f), false);
            return paint;
        }
    }

    public static Material Shiny
    {
        get
        {
            if (shiny == null)
                shiny = Make(0.92f, TokaidoRoute.C(0.85f, 0.87f, 0.9f),
                    TokaidoRoute.C(0f, 0f, 0f), false);
            return shiny;
        }
    }

    public static Material Emissive
    {
        get
        {
            if (emissive == null)
                emissive = Make(0.3f, TokaidoRoute.C(0.3f, 0.3f, 0.3f),
                    TokaidoRoute.C(0.55f, 0.5f, 0.42f), false);
            return emissive;
        }
    }

    public static Material Glass
    {
        get
        {
            if (glass == null)
                glass = Make(0.85f, TokaidoRoute.C(0.7f, 0.8f, 0.9f),
                    TokaidoRoute.C(0.04f, 0.06f, 0.08f), true);
            return glass;
        }
    }

    public static Material Water
    {
        get
        {
            if (water == null)
                water = Make(0.95f, TokaidoRoute.C(0.75f, 0.85f, 0.95f),
                    TokaidoRoute.C(0.01f, 0.03f, 0.05f), false);
            return water;
        }
    }

    public static Material SignalMaterial(Color color)
    {
        Shader shader = Shader.Find("BVE/VertexColorStandard");
        if (shader == null) shader = Shader.Find("Standard");
        var m = new Material(shader);
        m.color = color;
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", color);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.4f);
        return m;
    }

    // Night / sunset: windows and signals glow more.
    public static void SetEmissionScale(float scale)
    {
        if (emissive != null && emissive.HasProperty("_EmissionColor"))
            emissive.SetColor("_EmissionColor",
                TokaidoRoute.C(0.55f * scale, 0.5f * scale, 0.42f * scale));
    }

    public static GameObject MeshObject(string name, Transform parent,
        TokaidoMeshBuilder builder, Material material, bool castShadow)
    {
        if (builder == null || builder.VertexCount == 0) return null;
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        MeshFilter filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = builder.Build(name);
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = castShadow
            ? ShadowCastingMode.On : ShadowCastingMode.Off;
        renderer.receiveShadows = true;
        return go;
    }
}

/// <summary>
/// Procedural texture atlas for the scenery: a 4x4 grid of 512 px
/// cells (at 2048) generated in code at startup - ballast, concrete,
/// asphalt, ground, platform tiles, three building facades, metal
/// panels, roof tiles, wood, tactile paving, brick, foliage, water
/// and a plain grain. No external imagery is copied. Textures are
/// mostly luminance detail multiplied by the vertex colour, with
/// mipmaps and anisotropic filtering so trackside surfaces stay
/// readable at glancing angles without shimmering.
/// </summary>
public static class TokaidoTextures
{
    private static Texture2D atlas;
    private static int atlasSize;

    public static Texture2D Atlas(int size)
    {
        if (atlas != null && atlasSize == size) return atlas;
        atlasSize = size;
        int cell = size / 4;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            int regionY = y / cell;
            float v = (y % cell) / (float)cell;
            for (int x = 0; x < size; x++)
            {
                int region = regionY * 4 + x / cell;
                float u = (x % cell) / (float)cell;
                pixels[y * size + x] = Texel(region, u, v, x % cell, y % cell);
            }
        }
        atlas = new Texture2D(size, size, TextureFormat.RGBA32, true);
        atlas.name = "TokaidoSceneryAtlas";
        atlas.wrapMode = TextureWrapMode.Clamp;
        atlas.filterMode = FilterMode.Trilinear;
        atlas.anisoLevel = 8;
        atlas.SetPixels32(pixels);
        atlas.Apply(true, true);
        return atlas;
    }

    // Deterministic integer hash -> 0..1
    private static float Hash(int x, int y, int seed)
    {
        int h = x * 374761393 + y * 668265263 + seed * 1274126177;
        h = (h ^ (h >> 13)) * 1103515245;
        h = h ^ (h >> 16);
        return (h & 0xffffff) / 16777215f;
    }

    private static float Noise(float x, float y, int seed)
    {
        int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
        float fx = x - ix, fy = y - iy;
        float sx = fx * fx * (3f - 2f * fx);
        float sy = fy * fy * (3f - 2f * fy);
        float a = Hash(ix, iy, seed), b = Hash(ix + 1, iy, seed);
        float c = Hash(ix, iy + 1, seed), d = Hash(ix + 1, iy + 1, seed);
        return a + (b - a) * sx + (c - a) * sy + (a - b - c + d) * sx * sy;
    }

    private static float Fbm(float x, float y, int seed)
    {
        return Noise(x, y, seed) * 0.55f
            + Noise(x * 2.13f, y * 2.13f, seed + 7) * 0.3f
            + Noise(x * 4.41f, y * 4.41f, seed + 13) * 0.15f;
    }

    private static float Frac(float x) { return x - (float)Math.Floor(x); }

    private static Color32 Rgb(float r, float g, float b)
    {
        return new Color32(
            (byte)(TokaidoRoute.Clamp(r, 0f, 1f) * 255f),
            (byte)(TokaidoRoute.Clamp(g, 0f, 1f) * 255f),
            (byte)(TokaidoRoute.Clamp(b, 0f, 1f) * 255f), 255);
    }

    private static Color32 Grey(float shade, float warm)
    {
        return Rgb(shade * (1f + warm), shade, shade * (1f - warm));
    }

    private static Color32 Texel(int region, float u, float v, int px, int py)
    {
        float grain = Hash(px, py, region * 31 + 5);
        float blotch = Fbm(u * 6f, v * 6f, region * 17 + 3);
        switch (region)
        {
            case TokaidoMeshBuilder.TexBallast:
            {
                // angular stones: coarse cells with hard shading steps
                float stone = Hash(px / 7, py / 7, 41);
                float facet = Hash(px / 3, py / 3, 43);
                float shade = 0.5f + stone * 0.42f + facet * 0.16f
                    + (blotch - 0.5f) * 0.22f;
                if (grain > 0.93f) shade *= 0.55f;      // dark gaps
                if (grain < 0.05f) shade *= 1.25f;      // pale chips
                return Grey(shade, 0.03f);
            }
            case TokaidoMeshBuilder.TexConcrete:
            {
                float shade = 0.86f + (blotch - 0.5f) * 0.16f
                    + (grain - 0.5f) * 0.07f;
                // formwork panel seams + tie holes
                float seamU = Math.Min(Frac(u * 2f), 1f - Frac(u * 2f));
                float seamV = Math.Min(Frac(v * 2f), 1f - Frac(v * 2f));
                if (seamU < 0.012f || seamV < 0.012f) shade *= 0.72f;
                float du = Frac(u * 2f) - 0.5f, dv = Frac(v * 2f) - 0.5f;
                if (du * du + dv * dv < 0.0012f) shade *= 0.6f;
                // rain streaks running down
                float streak = Noise(u * 90f, v * 2.5f, 51);
                if (streak > 0.72f) shade *= 0.88f;
                return Grey(shade, 0.01f);
            }
            case TokaidoMeshBuilder.TexAsphalt:
            {
                float shade = 0.72f + (blotch - 0.5f) * 0.3f
                    + (grain - 0.5f) * 0.34f;
                if (grain > 0.9f) shade += 0.22f;       // pale aggregate
                float crack = Math.Abs(Fbm(u * 3f, v * 3f, 61) - 0.5f);
                if (crack < 0.012f) shade *= 0.55f;
                return Grey(shade, -0.01f);
            }
            case TokaidoMeshBuilder.TexGround:
            {
                float m = Fbm(u * 8f, v * 8f, 71);
                float shade = 0.78f + (m - 0.5f) * 0.42f
                    + (grain - 0.5f) * 0.18f;
                // dry patches drift toward brown, lush toward green
                float dry = Fbm(u * 3f + 9f, v * 3f, 73);
                return Rgb(shade * (0.92f + dry * 0.22f),
                    shade, shade * (0.82f - dry * 0.12f));
            }
            case TokaidoMeshBuilder.TexPlatform:
            {
                float tx = Frac(u * 6f), ty = Frac(v * 6f);
                float tileShade = 0.88f
                    + Hash((int)(u * 6f), (int)(v * 6f), 81) * 0.14f;
                float shade = tileShade + (blotch - 0.5f) * 0.12f
                    + (grain - 0.5f) * 0.08f;
                if (tx < 0.035f || ty < 0.035f) shade *= 0.62f; // grout
                return Grey(shade, 0.015f);
            }
            case TokaidoMeshBuilder.TexFacadeHome:
            {
                float col = Frac(u * 4f), row = Frac(v * 4f);
                int wid = (int)(u * 4f) + (int)(v * 4f) * 7;
                float wall = 0.92f + (blotch - 0.5f) * 0.12f;
                // faint wall tile grid
                if (Frac(u * 32f) < 0.06f || Frac(v * 32f) < 0.06f)
                    wall *= 0.94f;
                // window with frame and glass variation
                if (col > 0.2f && col < 0.8f && row > 0.4f && row < 0.84f)
                {
                    bool frame = col < 0.25f || col > 0.75f
                        || row < 0.45f || row > 0.79f
                        || Math.Abs(col - 0.5f) < 0.02f;
                    if (frame) return Grey(0.82f, 0f);
                    float glassShade = 0.3f + Hash(wid, 3, 91) * 0.3f
                        + row * 0.12f;
                    if (Hash(wid, 9, 93) > 0.82f)      // lit / curtained
                        return Rgb(0.98f, 0.88f, 0.66f);
                    return Rgb(glassShade * 0.85f, glassShade,
                        glassShade * 1.25f);
                }
                // balcony slab, railing and shadow beneath
                if (row > 0.3f && row <= 0.4f && col > 0.08f && col < 0.92f)
                    return Grey(0.78f, 0f);
                if (row > 0.14f && row <= 0.3f && col > 0.1f && col < 0.9f)
                {
                    if (Frac(u * 48f) < 0.25f) return Grey(0.45f, 0f);
                    return Grey(wall * 0.8f, 0f);
                }
                if (row <= 0.06f) wall *= 0.78f;        // floor shadow line
                return Grey(wall, 0.02f);
            }
            case TokaidoMeshBuilder.TexFacadeOffice:
            {
                float col = Frac(u * 6f), row = Frac(v * 4f);
                int pid = (int)(u * 6f) * 3 + (int)(v * 4f) * 11;
                if (col < 0.07f || col > 0.93f || row < 0.1f || row > 0.9f)
                    return Grey(0.55f, 0f);             // mullions / spandrel
                float pane = 0.42f + Hash(pid, 5, 101) * 0.34f
                    + row * 0.18f + (blotch - 0.5f) * 0.1f;
                if (Hash(pid, 8, 103) > 0.86f)
                    return Rgb(0.95f, 0.86f, 0.64f);    // lit office
                return Rgb(pane * 0.82f, pane * 0.98f, pane * 1.3f);
            }
            case TokaidoMeshBuilder.TexFacadeFactory:
            {
                float corr = 0.86f + 0.14f *
                    (float)Math.Sin(u * Math.PI * 2f * 18f);
                float shade = corr + (blotch - 0.5f) * 0.14f;
                // shutter door in the lower centre
                if (u > 0.32f && u < 0.68f && v < 0.42f)
                {
                    float slat = Frac(v * 14f) < 0.18f ? 0.62f : 0.82f;
                    return Grey(slat, 0f);
                }
                // high window strip
                if (v > 0.78f && v < 0.9f && Frac(u * 8f) > 0.12f)
                    return Rgb(0.34f, 0.44f, 0.56f);
                // rust streaks near the ground
                float rust = Noise(u * 70f, v * 2f, 111);
                if (v < 0.3f && rust > 0.68f)
                    return Rgb(shade * 1.05f, shade * 0.72f, shade * 0.5f);
                return Grey(shade, 0.01f);
            }
            case TokaidoMeshBuilder.TexMetalPanel:
            {
                float shade = 0.88f + (blotch - 0.5f) * 0.14f
                    + (grain - 0.5f) * 0.06f;
                float seam = Frac(u * 6f);
                if (seam < 0.03f) shade *= 0.66f;       // panel seams
                if (Math.Abs(v - 0.5f) < 0.008f) shade *= 0.7f;
                // rivets along the seams
                if (seam > 0.05f && seam < 0.1f && Frac(v * 12f) < 0.12f)
                    shade *= 0.6f;
                float rust = Noise(u * 60f, v * 2f, 121);
                if (rust > 0.74f) shade *= 0.9f;
                if (v < 0.08f) shade *= 0.82f + v;      // grime at base
                return Grey(shade, -0.01f);
            }
            case TokaidoMeshBuilder.TexRoof:
            {
                float row = Frac(v * 9f);
                float tile = Hash((int)(u * 14f), (int)(v * 9f), 131);
                float shade = 0.72f + tile * 0.24f
                    + 0.16f * (float)Math.Sin(Frac(u * 14f) * Math.PI);
                if (row < 0.14f) shade *= 0.62f;        // row shadow
                return Grey(shade, 0.02f);
            }
            case TokaidoMeshBuilder.TexWood:
            {
                float plank = Hash(0, (int)(v * 6f), 141);
                float grainLine = Noise(u * 3f, v * 90f, 143);
                float shade = 0.78f + plank * 0.18f
                    + (grainLine - 0.5f) * 0.22f;
                if (Frac(v * 6f) < 0.05f) shade *= 0.55f;
                return Rgb(shade * 1.08f, shade * 0.92f, shade * 0.74f);
            }
            case TokaidoMeshBuilder.TexTactile:
            {
                float dx = Frac(u * 6f) - 0.5f, dy = Frac(v * 6f) - 0.5f;
                float d = (float)Math.Sqrt(dx * dx + dy * dy);
                float shade = 0.92f + (grain - 0.5f) * 0.06f;
                if (d < 0.3f) shade = 1.02f - d * 0.5f; // raised dot
                else if (d < 0.38f) shade *= 0.78f;     // dot shadow ring
                return Rgb(shade, shade * 0.99f, shade * 0.9f);
            }
            case TokaidoMeshBuilder.TexBrick:
            {
                int course = (int)(v * 12f);
                float offset = (course % 2) * 0.5f;
                float bx = Frac(u * 4f + offset), by = Frac(v * 12f);
                if (bx < 0.045f || by < 0.14f)
                    return Grey(0.8f + (grain - 0.5f) * 0.08f, 0f); // mortar
                float brick = Hash((int)(u * 4f + offset), course, 151);
                float shade = 0.66f + brick * 0.3f + (blotch - 0.5f) * 0.12f;
                return Rgb(shade * 1.12f, shade * 0.78f, shade * 0.66f);
            }
            case TokaidoMeshBuilder.TexFoliage:
            {
                float leaf = Fbm(u * 14f, v * 14f, 161);
                float shade = 0.62f + leaf * 0.55f + (grain - 0.5f) * 0.3f;
                if (grain > 0.92f) shade *= 1.3f;       // sunlit leaves
                if (grain < 0.08f) shade *= 0.55f;      // deep shade
                return Rgb(shade * 0.82f, shade, shade * 0.78f);
            }
            case TokaidoMeshBuilder.TexWater:
            {
                float wave = (float)Math.Sin(
                    (v * 22f + Fbm(u * 5f, v * 5f, 171) * 3.2f) * Math.PI);
                float shade = 0.84f + wave * 0.1f + (blotch - 0.5f) * 0.14f;
                if (grain > 0.965f) shade = 1.15f;      // sparkle
                return Rgb(shade * 0.78f, shade * 0.92f, shade * 1.05f);
            }
            default: // plain grain
            {
                float shade = 0.95f + (blotch - 0.5f) * 0.09f
                    + (grain - 0.5f) * 0.05f;
                return Grey(shade, 0f);
            }
        }
    }
}
