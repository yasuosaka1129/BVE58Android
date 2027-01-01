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
    public const string BuildId = "TOKAIDO-UNITY v1.12 20270101";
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

    // v1.5: two lines share one world (same projection origin), so
    // Osaka station sits at the same place on both. The active line
    // decides which station list / centreline / track layout the
    // static helpers below serve; the world is rebuilt on a switch.
    public enum Line { Tokaido, OsakaLoop }
    public static Line ActiveLine { get; private set; }
    public static bool IsLoop { get { return ActiveLine == Line.OsakaLoop; } }
    public static string LineName
    {
        get { return IsLoop ? "大阪環状線" : "東海道線（京都〜神戸）"; }
    }
    public static void SetLine(Line line)
    {
        if (ActiveLine == line && samples != null) return;
        ActiveLine = line;
        samples = null;
        railProfile = null;
        terrainProfile = null;
    }
    // Wrap a route distance into [0, TotalLength) on the loop line;
    // identity on the Tokaido line.
    public static float WrapS(float s)
    {
        if (!IsLoop) return s;
        float total = TotalLength;
        float w = s % total;
        return w < 0f ? w + total : w;
    }
    // Shortest signed distance from a to b along the active line.
    public static float DeltaS(float from, float to)
    {
        float d = to - from;
        if (IsLoop)
        {
            float total = TotalLength;
            d = WrapS(d);
            if (d > total * 0.5f) d -= total;
        }
        return d;
    }

    public static Station[] Stations
    {
        get { return IsLoop ? LoopStations : TokaidoStations; }
    }

    // Kyoto -> Kobe. Km = operating distance from Kyoto; Lat/Lon =
    // published station coordinates.
    public static readonly Station[] TokaidoStations =
    {
        St("京都",     0.0f, 34.9854583, 135.7577556, 1.5f, 3, "京都駅ビル・京都タワー"),
        St("西大路",   2.5f, 34.980995,  135.7324,    7f, 2, "京都貨物駅・梅小路"),
        St("桂川",     5.3f, 34.9645028, 135.7103778, 6f, 2, "桂川橋梁"),
        St("向日町",   6.4f, 34.9549361, 135.7096,    2f, 1, "向日町運転区・竹林"),
        St("長岡京",  10.1f, 34.9235167, 135.700694,  5f, 2, "長岡天満宮方面"),
        St("山崎",    14.1f, 34.892194,  135.679889,  2f, 1, "天王山・サントリー山崎蒸溜所"),
        St("島本",    16.3f, 34.8806472, 135.66278,   2f, 1, "水無瀬川"),
        St("高槻",    21.6f, 34.8517139, 135.6176806, 1.5f, 3, "高槻駅前・芥川"),
        St("摂津富田",24.5f, 34.8376722, 135.59335,   2.5f, 2, "安満遺跡公園"),
        St("JR総持寺",26.2f, 34.82861,   135.57778,   6f, 2, "総持寺"),
        St("茨木",    28.2f, 34.8153528, 135.5622444, 6f, 3, "茨木駅前・貨物線分岐"),
        St("千里丘",  31.1f, 34.7912889, 135.5513444, 6f, 2, "千里丘陵"),
        St("岸辺",    32.8f, 34.7768139, 135.5416222, 6f, 2, "吹田総合車両所"),
        St("吹田",    35.2f, 34.763175,  135.5236694, 3f, 3, "吹田貨物ターミナル"),
        St("東淀川",  38.3f, 34.7395083, 135.5041917, 8f, 3, "神崎川橋梁・宮原方面分岐"),
        St("新大阪",  39.0f, 34.7334833, 135.5001139,1.5f, 3, "新幹線高架・新大阪駅"),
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

    // Osaka Loop Line, inner-circle order (Osaka -> Fukushima -> ...
    // -> Temma -> Osaka, 21.7 km). Km = operating distance from Osaka
    // in the inner-circle direction; Lat/Lon = published station
    // coordinates; Elevation = structure height above local ground
    // (mostly viaduct, lower on the Uemachi plateau at Tennoji).
    public const float LoopLengthKm = 21.7f;
    public static readonly Station[] LoopStations =
    {
        St("大阪", 0.0f, 34.7018596, 135.4958689, 10f, 3, "大阪ステーションシティ・梅田ビル群"),
        St("福島", 1.0f, 34.6972064, 135.4868816, 9f, 3, "阪神福島駅・新福島駅"),
        St("野田", 2.4f, 34.6890358, 135.4750245, 9f, 2, "野田藤・玉川駅"),
        St("西九条", 3.6f, 34.6827469, 135.4669686, 10f, 2, "阪神なんば線・桜島線分岐"),
        St("弁天町", 5.2f, 34.6703001, 135.4618509, 10f, 2, "ORC200・大阪ベイエリア入口"),
        St("大正", 7.0f, 34.6654536, 135.4803455, 10f, 2, "京セラドーム大阪"),
        St("芦原橋", 8.2f, 34.6587139, 135.4891684, 9f, 2, "南海汐見橋線芦原町駅"),
        St("今宮", 8.8f, 34.6539933, 135.4929565, 11f, 2, "関西本線交差（内回り3階・外回り2階）"),
        St("新今宮", 10.0f, 34.6499494, 135.5022209, 9f, 3, "通天閣・新世界"),
        St("天王寺", 11.0f, 34.6470562, 135.5155639, 1f, 3, "あべのハルカス・天王寺公園"),
        St("寺田町", 12.0f, 34.6477826, 135.5232985, 6f, 2, "天王寺区大道"),
        St("桃谷", 13.2f, 34.6587562, 135.5280475, 6.5f, 2, "桃谷商店街"),
        St("鶴橋", 14.0f, 34.6654042, 135.5301885, 7.5f, 3, "近鉄鶴橋駅・コリアタウン方面"),
        St("玉造", 14.9f, 34.6732082, 135.5328441, 7f, 2, "大阪城南側・玉造稲荷神社"),
        St("森ノ宮", 15.8f, 34.6804448, 135.5339814, 7.5f, 2, "森ノ宮車両所・大阪城公園南端"),
        St("大阪城公園", 16.7f, 34.6877593, 135.5343767, 8f, 2, "大阪城天守閣・大阪城ホール"),
        St("京橋", 17.5f, 34.6967228, 135.5339615, 9f, 3, "京阪京橋駅・寝屋川"),
        St("桜ノ宮", 19.3f, 34.7048244, 135.5202984, 9f, 2, "大川・桜ノ宮公園の桜"),
        St("天満", 20.1f, 34.7048956, 135.5122921, 9f, 3, "天神橋筋商店街・大阪天満宮"),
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

    // ------------------------------------------------------------------
    // v1.9 station layouts, researched per station (OSM track/platform
    // shapes, Wikipedia station articles CC BY-SA, public track
    // diagrams, JR West station information). Platforms = 面 count,
    // PlatformTracks = 線 with a platform face, TotalTracks includes
    // through / passing / centre / siding tracks at the station.
    // Code selects the schematic geometry (platform positions, extra
    // station tracks, track spread around island platforms); the
    // 面/線 data is the real layout even where a large terminal's
    // geometry is simplified. DownNo/UpNo = usual stopping track
    // numbers on the inner pair (loop: inner/outer circle),
    // DownOuterNo/UpOuterNo = outer pair. See
    // tokaido-v19-stations.md for the full table and sources.
    // ------------------------------------------------------------------
    public sealed class StationLayout
    {
        public int Platforms;
        public int PlatformTracks;
        public int TotalTracks;
        public string Code;
        public string Feature;
        public int DownNo;
        public int UpNo;
        public int DownOuterNo;
        public int UpOuterNo;
        public float[] ExtraTracks;
        // v1.10: per-running-track station-zone lateral targets and
        // railhead height offsets (design m), indexed like
        // AllTrackOffsets; NaN / null = schematic spread. Used where
        // the real track order around other lines differs from the
        // symmetric schematic (Imamiya 2-level, Shin-Imamiya outer
        // loop pair around the Yamatoji pair, Tennoji, Kyobashi).
        public float[] TrackTargets;
        public float[] TrackHeights;
    }

    private static StationLayout Lay(int platforms, int platTracks,
        int total, string code, int downNo, int upNo, int downOuterNo,
        int upOuterNo, string feature, params float[] extra)
    {
        return new StationLayout
        {
            Platforms = platforms, PlatformTracks = platTracks,
            TotalTracks = total, Code = code, Feature = feature,
            DownNo = downNo, UpNo = upNo, DownOuterNo = downOuterNo,
            UpOuterNo = upOuterNo, ExtraTracks = extra
        };
    }

    // Pattern A (most Tokaido stations): 1=down outer, 2=down inner,
    // 3=up inner, 4=up outer; outer faces fenced, inner pair stops.
    // Pattern B (Settsu-Motoyama..Kobe): numbering reversed.
    public static readonly StationLayout[] TokaidoLayouts =
    {
        Lay(4, 7, 9, "KYOTO", 5, 2, 5, 2, "中線・留置線・奈良線/嵯峨野線側", 16.5f),
        Lay(2, 4, 4, "A4", 2, 3, 1, 4, "内側のみ乗降・京都貨物線分岐"),
        Lay(1, 2, 4, "I2", 1, 2, 0, 0, "内側島式・外側通過"),
        Lay(2, 4, 5, "A4", 2, 3, 1, 4, "待避線・向日町運転区", -16.5f),
        Lay(2, 4, 4, "A4", 2, 3, 1, 4, "内側のみ乗降"),
        Lay(2, 4, 5, "A4", 2, 3, 1, 4, "下り待避線", 16.5f),
        Lay(1, 2, 4, "I2", 1, 2, 0, 0, "内側島式・外側通過"),
        Lay(4, 6, 8, "TAKATSUKI", 4, 3, 6, 1, "待避2/5番・留置2線", 20f, -20f),
        Lay(2, 4, 4, "A4", 2, 3, 1, 4, "内側のみ乗降"),
        Lay(1, 2, 4, "I2", 1, 2, 0, 0, "内側島式・外側通過"),
        Lay(2, 4, 6, "A4", 2, 3, 1, 4, "上下待避線・貨物線分岐", 16.5f),
        Lay(2, 4, 4, "A4", 2, 3, 1, 4, "内側のみ乗降"),
        Lay(2, 4, 4, "A4", 2, 3, 1, 4, "内側のみ乗降・吹田貨物隣接"),
        Lay(2, 4, 5, "A4", 2, 3, 1, 4, "折返引上線・渡り線", -16.5f),
        Lay(2, 4, 4, "A4", 2, 3, 1, 4, "内側のみ乗降"),
        Lay(5, 10, 11, "SHINOSAKA", 7, 6, 8, 5, "特急・おおさか東線・梅田貨物線", 16.5f, 22.5f),
        Lay(6, 11, 13, "OSAKA_T", 6, 7, 5, 8, "宝塚線・うめきた地下ホーム", 16.5f, 23f),
        Lay(2, 4, 4, "A4", 2, 3, 1, 4, "内側のみ乗降・北方貨物線分岐"),
        Lay(4, 8, 9, "AMAGASAKI", 4, 5, 1, 8, "宝塚線・東西線直通・引上線", 16.5f),
        Lay(2, 4, 4, "A4", 2, 3, 1, 4, "内側のみ乗降"),
        Lay(2, 3, 5, "KOSHENGUCHI", 1, 3, 0, 4, "折返中線", 0f),
        Lay(2, 4, 6, "A4", 2, 3, 1, 4, "外側は朝快速・貨物待避線", 16.5f),
        Lay(1, 2, 4, "I2", 1, 2, 0, 0, "内側島式・外側通過"),
        Lay(2, 4, 6, "ASHIYA", 3, 2, 4, 1, "新快速は待避線・外側は通過線", 8.8f, -8.8f),
        Lay(1, 2, 4, "I2", 1, 2, 0, 0, "内側島式・外側通過"),
        Lay(2, 4, 4, "A4B", 3, 2, 4, 1, "内側のみ乗降"),
        Lay(2, 4, 4, "A4B", 3, 2, 4, 1, "内側快速・普通、外側朝快速"),
        Lay(2, 4, 4, "A4", 2, 3, 1, 4, "内側快速・普通、外側朝快速"),
        Lay(1, 2, 4, "I2", 2, 1, 0, 0, "内側島式・渡り線"),
        Lay(2, 4, 4, "A4B", 3, 2, 4, 1, "内側のみ乗降・渡り線"),
        Lay(2, 4, 4, "A4B", 3, 2, 4, 1, "外側特急・新快速、内側快速・普通"),
        Lay(2, 4, 4, "A4B", 3, 2, 4, 1, "内側快速・普通、外側通過"),
        Lay(3, 5, 6, "KOBE", 4, 3, 5, 2, "留置線・山陽本線起点"),
    };

    // Loop: DownNo = inner circle, UpNo = outer circle.
    public static readonly StationLayout[] LoopLayouts =
    {
        Lay(1, 2, 4, "ISLAND2", 1, 2, 0, 0, "引上2線"),
        Lay(1, 2, 3, "ISLAND2", 2, 1, 0, 0, "梅田貨物線並行"),
        Lay(1, 2, 3, "ISLAND2", 2, 1, 0, 0, "貨物線並行・快速通過"),
        Lay(2, 3, 5, "WESTKUJO", 4, 1, 0, 0, "2面3線・中央線ゆめ咲線・貨物線2本"),
        Lay(2, 2, 2, "SIDE2", 1, 2, 0, 0, "相対式"),
        Lay(2, 2, 2, "SIDE2", 1, 2, 0, 0, "相対式・快速停車"),
        Lay(2, 2, 2, "SIDE2", 1, 2, 0, 0, "相対式・快速通過"),
        Lay(3, 4, 4, "IMAMIYA", 4, 3, 0, 0, "2層・大和路ホーム"),
        Lay(2, 4, 4, "SHINIMAMIYA", 1, 4, 0, 0, "外側環状・内側大和路線・南海交差"),
        Lay(2, 3, 6, "TENNOJI", 11, 14, 0, 0, "2面3線・中央線折返・大和路/阪和線"),
        Lay(2, 2, 2, "SIDE2", 1, 2, 0, 0, "相対式"),
        Lay(2, 2, 2, "SIDE2", 1, 2, 0, 0, "相対式"),
        Lay(2, 2, 2, "SIDE2", 1, 2, 0, 0, "相対式・近鉄上層"),
        Lay(2, 2, 2, "SIDE2", 1, 2, 0, 0, "相対式"),
        Lay(2, 2, 3, "SIDE2", 1, 2, 0, 0, "相対式・森ノ宮支所"),
        Lay(2, 2, 2, "SIDE2", 1, 2, 0, 0, "地上駅・相対式"),
        Lay(4, 4, 5, "KYOBASHI", 3, 4, 0, 0, "東西/学研都市線地上ホーム・引上線"),
        Lay(2, 2, 2, "SIDE2", 1, 2, 0, 0, "相対式"),
        Lay(2, 2, 2, "SIDE2", 1, 2, 0, 0, "相対式"),
    };

    public static StationLayout LayoutFor(int stationIndex)
    {
        StationLayout[] all = IsLoop ? LoopLayouts : TokaidoLayouts;
        if (stationIndex < 0 || stationIndex >= all.Length) return null;
        return all[stationIndex];
    }

    public static string LayoutSummary(int stationIndex)
    {
        StationLayout l = LayoutFor(stationIndex);
        if (l == null) return "";
        return Stations[stationIndex].Name + " " + l.Platforms + "面" +
            l.PlatformTracks + "線";
    }

    // ------------------------------------------------------------------
    // v1.10 centreline-to-real-track lateral correction. The spline
    // centreline follows published station coordinates / one running
    // track, so at many stations the real track group sits metres to
    // tens of metres to one side of it (OSM cross-sections at each
    // station, +lateral = left of km-increasing travel). Without this
    // correction the schematic tracks/platforms landed on top of the
    // real other-line tracks (Shin-Imamiya, Imamiya, Amagasaki,
    // Sannomiya...). ShiftAt interpolates the correction between
    // station centres; loop stations also carry exact inner/outer
    // track laterals (TrackTargets, index 0 = inner-circle track on
    // the +lateral/inside, index 1 = outer-circle track).
    // ------------------------------------------------------------------
    private static readonly float[] TokaidoShift =
    {
        -7.8f, 28.8f, -1.2f, -20.6f, -10.5f, 34f, 2.9f, -8.2f, -0.6f,
        -1.9f, -0.6f, 2.9f, 31.4f, 4.3f, 6.8f, 0f, 11.2f, 7.1f, 29.6f,
        -1.6f, 4.8f, 28.6f, 5.7f, 0.5f, -2.2f, -17.5f, -5.4f, -7.2f,
        1.1f, -26.2f, -8.7f, 9f, -28f
    };
    private static readonly float[] LoopShift =
    {
        9.5f, 6.8f, 5.9f, 10.5f, 2.3f, 1.8f, 1.9f, 3.6f, 11.7f, 12.3f,
        2.3f, 1.6f, 1.9f, 1.7f, 2f, 2.3f, 2.6f, 2f, 4.5f
    };
    // {inner, outer} real laterals at each loop station (OSM).
    private static readonly float[][] LoopTrackTargets =
    {
        new[] { 18.9f, 0f }, new[] { 13.5f, 0f }, new[] { 11.7f, 0f },
        new[] { 21f, 0f }, new[] { 4.6f, 0f }, new[] { 3.6f, 0f },
        new[] { 3.7f, 0f }, new[] { 7.1f, 0.1f }, new[] { 23.3f, 0f },
        new[] { 24.6f, 0f }, new[] { 4.6f, 0f }, new[] { 3.2f, 0f },
        new[] { 3.8f, 0f }, new[] { 3.4f, 0f }, new[] { 4f, 0f },
        new[] { 4.5f, 0f }, new[] { 5.2f, 0f }, new[] { 3.9f, 0f },
        new[] { 8.9f, 0f }
    };

    public static float StationShift(int stationIndex)
    {
        float[] table = IsLoop ? LoopShift : TokaidoShift;
        if (stationIndex < 0 || stationIndex >= table.Length) return 0f;
        return table[stationIndex];
    }

    // Lateral correction of the whole track group at arc s.
    public static float ShiftAt(float s)
    {
        Station[] st = Stations;
        float[] table = IsLoop ? LoopShift : TokaidoShift;
        if (IsLoop)
        {
            float w = WrapS(s);
            for (int i = 0; i < st.Length; i++)
            {
                int j = (i + 1) % st.Length;
                float a = st[i].S;
                float b = j == 0 ? TotalLength : st[j].S;
                if (w >= a && w < b)
                {
                    float t = b > a ? (w - a) / (b - a) : 0f;
                    return Lerp(table[i], table[j], t);
                }
            }
            return table[0];
        }
        if (s <= st[0].S) return table[0];
        for (int i = 0; i + 1 < st.Length; i++)
        {
            if (s < st[i + 1].S)
            {
                float t = (s - st[i].S) / (st[i + 1].S - st[i].S);
                return Lerp(table[i], table[i + 1], t);
            }
        }
        return table[table.Length - 1];
    }

    // Real inner/outer track lateral at a loop station (validation).
    public static float LoopTrackTarget(int stationIndex, int trackIndex)
    {
        if (stationIndex < 0 || stationIndex >= LoopTrackTargets.Length)
            return 0f;
        return LoopTrackTargets[stationIndex][trackIndex == 0 ? 0 : 1];
    }

    private static float LoopTargetAt(int trackIndex, float s)
    {
        Station[] st = LoopStations;
        float w = WrapS(s);
        for (int i = 0; i < st.Length; i++)
        {
            int j = (i + 1) % st.Length;
            float a = st[i].S;
            float b = j == 0 ? TotalLength : st[j].S;
            if (w >= a && w < b)
            {
                float t = b > a ? (w - a) / (b - a) : 0f;
                return Lerp(LoopTrackTargets[i][trackIndex],
                    LoopTrackTargets[j][trackIndex], t);
            }
        }
        return LoopTrackTargets[0][trackIndex];
    }

    // Railhead height offset of a running track inside a station
    // zone (Imamiya inner-circle track runs one storey above the
    // 2/3 island; the outer track and Yamatoji pair are on 2F).
    public static float TrackHeightAt(int trackIndex, float s)
    {
        if (!IsLoop || trackIndex != 0) return 0f;
        float f = StationZoneFactor(s, LoopStations[7].S);
        return 5.6f * f;
    }

    // One platform body: centre lateral, width, face mask
    // (1 = face on +lateral edge, 2 = face on -lateral edge).
    public struct PlatformSpec
    {
        public float Lateral;
        public float Width;
        public int Faces;
        // v1.10: platform surface height offset from the running
        // railhead (Imamiya 4番線 is one storey above the 2/3 island)
        // and along-track centre offset (Shin-Imamiya 3/4番ホーム is
        // shifted east of the 1/2 island).
        public float Height;
        public float ArcOffset;
    }

    private static PlatformSpec Spec(float lat, float width, int faces)
    {
        return SpecH(lat, width, faces, 0f, 0f);
    }

    private static PlatformSpec SpecH(float lat, float width, int faces,
        float height, float arcOffset)
    {
        return new PlatformSpec
        {
            Lateral = lat, Width = width, Faces = faces,
            Height = height, ArcOffset = arcOffset
        };
    }

    public static PlatformSpec[] PlatformSpecsFor(int stationIndex)
    {
        StationLayout l = LayoutFor(stationIndex);
        string code = l != null ? l.Code : "A4";
        // v1.10: loop platforms sit between the real inner/outer
        // track laterals; Tokaido schematic platforms shift with the
        // whole track group (StationShift).
        if (IsLoop)
        {
            float inner = LoopTrackTarget(stationIndex, 0);
            float outer = LoopTrackTarget(stationIndex, 1);
            float mid = (inner + outer) * 0.5f;
            float spacing = Math.Abs(inner - outer);
            switch (code)
            {
                case "ISLAND2":
                    return new[]
                    {
                        Spec(mid, Clamp(spacing - 3.3f, 4.2f, 12f), 3)
                    };
                case "SIDE2":
                    return new[]
                    {
                        Spec(inner + 3.55f, 3.8f, 2),
                        Spec(outer - 3.55f, 3.8f, 1)
                    };
                case "WESTKUJO":
                    // 2面3線: outer 0 / centre (Yumesaki) 10.2 /
                    // inner 21, two islands sharing the centre track
                    return new[]
                    {
                        Spec(5.1f, 6.9f, 3), Spec(15.6f, 7.5f, 3)
                    };
                case "TENNOJI":
                    // 2面3線 in the cutting: outer 0 / centre 10.7 /
                    // inner 24.6; Hanwa (south) and Yamatoji (north)
                    // platforms come from the other-rails data
                    return new[]
                    {
                        Spec(5.35f, 7.4f, 3), Spec(17.65f, 10.6f, 3)
                    };
                case "IMAMIYA":
                    // 3面4線 2層: 1 Yamatoji up side platform (south),
                    // 2 Yamatoji down / 3 loop outer island on 2F,
                    // 4 loop inner side platform one storey above.
                    // Yamatoji tracks themselves are other-rails data.
                    return new[]
                    {
                        Spec(-16.65f, 3.8f, 1),
                        Spec(-4.85f, 6.6f, 3),
                        SpecH(3.55f, 3.8f, 1, 5.6f, 0f)
                    };
                case "SHINIMAMIYA":
                    // 島式2面4線: 1 inner / 2 Yamatoji up island and
                    // 3 Yamatoji down / 4 outer island, the 3/4 island
                    // shifted east (arc +) of the 1/2 island
                    return new[]
                    {
                        SpecH(18.2f, 6.9f, 3, 0f, -22f),
                        SpecH(4.75f, 6.2f, 3, 0f, 22f)
                    };
                case "KYOBASHI":
                    // loop side platforms on the viaduct; the ground
                    // Tozai/Gakkentoshi platforms are other-rails data
                    return new[]
                    {
                        Spec(inner + 3.55f, 3.8f, 2),
                        Spec(outer - 3.55f, 3.8f, 1)
                    };
                default:
                    return new[] { Spec(mid, 6.6f, 3) };
            }
        }
        float shift = StationShift(stationIndex);
        PlatformSpec[] specs;
        switch (code)
        {
            case "I2":
                specs = new[] { Spec(0f, 6.6f, 3) }; break;
            case "TAKATSUKI":
                specs = new[]
                {
                    Spec(23.65f, 3.8f, 2), Spec(6.65f, 5.4f, 3),
                    Spec(-6.65f, 5.4f, 3), Spec(-25.65f, 3.8f, 1)
                }; break;
            case "KYOTO": case "AMAGASAKI":
                specs = new[]
                {
                    Spec(13.75f, 2.2f, 3), Spec(6.65f, 5.4f, 3),
                    Spec(-6.65f, 5.4f, 3), Spec(-13.75f, 2.2f, 3)
                }; break;
            case "SHINOSAKA":
                specs = new[]
                {
                    Spec(19.5f, 2.6f, 3), Spec(13.75f, 2.2f, 3),
                    Spec(6.65f, 5.4f, 3), Spec(-6.65f, 5.4f, 3),
                    Spec(-13.75f, 2.2f, 3)
                }; break;
            case "OSAKA_T":
                specs = new[]
                {
                    Spec(19.75f, 3f, 3), Spec(13.75f, 2.2f, 3),
                    Spec(6.65f, 5.4f, 3), Spec(-6.65f, 5.4f, 3),
                    Spec(-13.75f, 2.2f, 3), Spec(-24.75f, 3.8f, 1)
                }; break;
            case "KOBE":
                specs = new[]
                {
                    Spec(6.65f, 5.4f, 3), Spec(-6.65f, 5.4f, 3),
                    Spec(-13.75f, 2.2f, 3)
                }; break;
            case "ASHIYA":
                specs = new[]
                { Spec(5.55f, 3.3f, 3), Spec(-5.55f, 3.3f, 3) }; break;
            case "KOSHENGUCHI":
                specs = new[]
                { Spec(2.75f, 2.4f, 3), Spec(-2.75f, 2.4f, 3) }; break;
            default: // A4 / A4B islands
                specs = new[]
                { Spec(6.65f, 5.4f, 3), Spec(-6.65f, 5.4f, 3) }; break;
        }
        for (int i = 0; i < specs.Length; i++)
            specs[i].Lateral += shift;
        return specs;
    }

    // Track spread (half spacing) inside the station zone, so island
    // platforms fit between the tracks they serve.
    private static void SpreadFor(string code, out float inner,
        out float outer)
    {
        inner = 2.3f; outer = 11f;
        switch (code)
        {
            case "I2": inner = 4.95f; outer = 12.5f; break;
            case "KOSHENGUCHI": inner = 5.5f; break;
        }
    }

    // 1 inside the station throat, tapering to 0 outside it; turnout
    // transitions happen over the taper.
    public static float StationZoneFactor(float s, float stationS)
    {
        float d = Math.Abs(DeltaS(stationS, s));
        if (d <= 135f) return 1f;
        if (d >= 310f) return 0f;
        return 1f - Smooth01((d - 135f) / 175f);
    }

    // Lateral of a running track (index into AllTrackOffsets) at s.
    // Loop: real inner/outer laterals interpolated between stations.
    // Tokaido: schematic spread plus the centreline shift correction
    // (freight pair keeps its own bypass geometry).
    public static float TrackLateralAt(int trackIndex, float s)
    {
        float[] offsets = AllTrackOffsets;
        if (trackIndex < 0 || trackIndex >= offsets.Length) return 0f;
        if (IsLoop) return LoopTargetAt(trackIndex, s);
        float baseLat = offsets[trackIndex];
        // freight pair shifts with the track group where it runs
        // alongside, but not on the northern bypass / yard throat
        float shift = trackIndex < 4 ? ShiftAt(s)
            : ShiftAt(s) * (1f - Clamp(-FreightBypass(s) / 100f, 0f, 1f));
        int nearest = NearestStationIndex(s);
        StationLayout l = LayoutFor(nearest);
        if (l == null) return baseLat + shift;
        float f = StationZoneFactor(s, Stations[nearest].S);
        if (f <= 0f) return baseLat + shift;
        float inner, outer;
        SpreadFor(l.Code, out inner, out outer);
        float target = baseLat;
        if (trackIndex == 1) target = inner;
        else if (trackIndex == 2) target = -inner;
        else if (trackIndex == 0) target = outer;
        else if (trackIndex == 3) target = -outer;
        return Lerp(baseLat, target, f) + shift;
    }

    // South/north extent of tracks+platforms near s, for portals,
    // barriers, track bed and footbridges. Includes the v1.10
    // centreline shift so lineside structures follow the real
    // track group instead of standing on it.
    public static void StationExtentAt(float s, out float south,
        out float north)
    {
        float shift = ShiftAt(s);
        south = (IsLoop ? 6.2f : 14.2f) + shift;
        north = (IsLoop ? -6.2f : -24.2f) + shift;
        if (IsLoop)
        {
            south = Math.Max(south, LoopTargetAt(0, s) + 3.4f);
            north = Math.Min(north, LoopTargetAt(1, s) - 3.4f);
        }
        int nearest = NearestStationIndex(s);
        if (StationZoneFactor(s, Stations[nearest].S) <= 0f) return;
        PlatformSpec[] specs = PlatformSpecsFor(nearest);
        for (int i = 0; i < specs.Length; i++)
        {
            south = Math.Max(south, specs[i].Lateral +
                specs[i].Width * 0.5f + 1.2f);
            north = Math.Min(north, specs[i].Lateral -
                specs[i].Width * 0.5f - 1.2f);
        }
        StationLayout l = LayoutFor(nearest);
        if (l != null && l.ExtraTracks != null)
            for (int i = 0; i < l.ExtraTracks.Length; i++)
            {
                float lat = l.ExtraTracks[i] + StationShift(nearest);
                south = Math.Max(south, lat + 3.2f);
                north = Math.Min(north, lat - 3.2f);
            }
        if (!IsLoop)
        {
            float inner, outer;
            SpreadFor(l != null ? l.Code : "", out inner, out outer);
            south = Math.Max(south, outer + shift + 3.2f);
            north = Math.Min(north, -outer + shift - 3.2f);
        }
    }

    public static float TotalLength
    {
        get
        {
            return IsLoop ? LoopLengthKm * MetresPerKm
                : TokaidoStations[TokaidoStations.Length - 1].S;
        }
    }

    // Rivers crossed, in order. Km from the line origin, width in
    // design metres. Loop: Ajigawa, Shirinashigawa, Kizugawa,
    // Neyagawa and the Okawa (former Yodo) at Sakuranomiya.
    private static readonly float[] TokaidoRiverKm =
        { 4.6f, 11.5f, 23.3f, 36.9f, 41.2f, 51.9f, 57.4f, 59.3f, 61.6f, 65.9f, 71.6f };
    private static readonly string[] TokaidoRiverNames =
        { "桂川", "小畑川", "芥川", "神崎川", "淀川", "猪名川",
          "武庫川", "夙川", "芦屋川", "住吉川", "都賀川" };
    private static readonly float[] TokaidoRiverWidths =
        { 180f, 30f, 60f, 220f, 400f, 180f, 220f, 60f, 50f, 50f, 40f };
    private static readonly float[] LoopRiverKm =
        { 3.1f, 6.1f, 7.6f, 17.2f, 19.7f };
    private static readonly string[] LoopRiverNames =
        { "安治川", "尻無川", "木津川", "寝屋川", "大川" };
    private static readonly float[] LoopRiverWidths =
        { 160f, 110f, 90f, 70f, 130f };
    public static float[] RiverKm
    { get { return IsLoop ? LoopRiverKm : TokaidoRiverKm; } }
    public static string[] RiverNames
    { get { return IsLoop ? LoopRiverNames : TokaidoRiverNames; } }
    public static float[] RiverWidths
    { get { return IsLoop ? LoopRiverWidths : TokaidoRiverWidths; } }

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
    private static readonly float[] TokaidoTrackOffsets =
        { DownOuter, DownInner, UpInner, UpOuter, FreightDown, FreightUp };
    // Loop line is double track: +lateral (left of the inner-circle
    // direction) faces the city centre, so the inner-circle track is
    // at +2.3 and the outer-circle track at -2.3.
    private static readonly float[] LoopTrackOffsets = { 2.3f, -2.3f };
    public static float[] AllTrackOffsets
    { get { return IsLoop ? LoopTrackOffsets : TokaidoTrackOffsets; } }
    public static bool HasFreightPair { get { return !IsLoop; } }

    // Vehicle / structure gauge constants (design metres). Every lineside
    // object is placed outside these limits; the validation test checks
    // the arithmetic.
    public const float TrainHalfWidth = 1.47f;
    public const float PlatformCentre = 6.65f;   // island platform centre
    public const float PlatformWidth = 5.4f;
    public const float PlatformEdgeFromTrack = 1.65f;
    public const float SignalLateral = 14.8f;    // outside the outer tracks
    // Lineside laterals per line. On the loop the double track sits
    // in a tight urban corridor, so portals / barriers / roads close
    // in; every value still clears the vehicle gauge (train half
    // width 1.47 m from the nearest track centre at +/-2.3 m).
    public static float PortalSouthLateral
    { get { return IsLoop ? 6.6f : 14.8f; } }
    public static float PortalNorthLateral
    { get { return IsLoop ? -6.6f : -24.8f; } }
    public static float BarrierSouthLateral
    { get { return IsLoop ? 7.4f : 14.5f; } }
    public static float BarrierNorthLateral
    { get { return IsLoop ? -7.4f : -24.5f; } }
    public static float TreeSouthLateral
    { get { return IsLoop ? 11f : 18.5f; } }
    public static float TreeNorthLateral
    { get { return IsLoop ? -11f : -19.5f; } }
    public static float RoadSouthLateral
    { get { return IsLoop ? 17f : 27f; } }   // road centre, width 7.5
    public static float RoadNorthLateral
    { get { return IsLoop ? -17f : -31f; } }
    public static float BuildingMinLateral
    { get { return IsLoop ? 14f : 45f; } } // nearest facade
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
    private static readonly double[][] TokaidoMidWaypoints =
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

    // Tokaido centreline corrected against OpenStreetMap railway
    // geometry (© OpenStreetMap contributors, ODbL): station
    // coordinates merged with nearest-rail points every 1 km. The
    // old station-only spline deviated up to 771 m from the real
    // line (Shimamoto-Takatsuki), which would have left the real
    // OSM buildings stranded away from the tracks.
    private static readonly double[][] TokaidoCentreline =
    {
        new[] { 0.00f, 34.9854580, 135.7577560 },
        new[] { 1.00f, 34.9846780, 135.7480260 },
        new[] { 2.00f, 34.9831700, 135.7374560 },
        new[] { 2.50f, 34.9809950, 135.7324000 },
        new[] { 3.00f, 34.9788520, 135.7277900 },
        new[] { 4.00f, 34.9726260, 135.7194240 },
        new[] { 5.30f, 34.9645030, 135.7103780 },
        new[] { 6.00f, 34.9583590, 135.7099600 },
        new[] { 6.40f, 34.9549360, 135.7096000 },
        new[] { 7.00f, 34.9492070, 135.7094330 },
        new[] { 8.00f, 34.9417830, 135.7039930 },
        new[] { 9.00f, 34.9328170, 135.7051620 },
        new[] { 10.10f, 34.9235170, 135.7006940 },
        new[] { 11.00f, 34.9161620, 135.6972620 },
        new[] { 12.00f, 34.9086240, 135.6913650 },
        new[] { 13.00f, 34.9006200, 135.6854400 },
        new[] { 14.10f, 34.8921940, 135.6798890 },
        new[] { 15.00f, 34.8890970, 135.6705290 },
        new[] { 16.30f, 34.8806470, 135.6627800 },
        new[] { 17.00f, 34.8755010, 135.6595540 },
        new[] { 18.00f, 34.8667460, 135.6539670 },
        new[] { 19.00f, 34.8615210, 135.6418290 },
        new[] { 20.00f, 34.8582580, 135.6323300 },
        new[] { 21.00f, 34.8547170, 135.6229480 },
        new[] { 21.60f, 34.8517140, 135.6176810 },
        new[] { 22.00f, 34.8498790, 135.6144330 },
        new[] { 23.00f, 34.8448900, 135.6056630 },
        new[] { 24.00f, 34.8403560, 135.5980830 },
        new[] { 24.50f, 34.8376720, 135.5933500 },
        new[] { 25.00f, 34.8352700, 135.5893520 },
        new[] { 26.20f, 34.8286100, 135.5777800 },
        new[] { 27.00f, 34.8242760, 135.5705230 },
        new[] { 28.20f, 34.8153530, 135.5622440 },
        new[] { 29.00f, 34.8085830, 135.5591470 },
        new[] { 30.00f, 34.8001610, 135.5558010 },
        new[] { 31.10f, 34.7912890, 135.5513440 },
        new[] { 32.00f, 34.7833670, 135.5464230 },
        new[] { 32.80f, 34.7768140, 135.5416220 },
        new[] { 34.00f, 34.7698780, 135.5328560 },
        new[] { 35.20f, 34.7631750, 135.5236690 },
        new[] { 36.00f, 34.7568670, 135.5190850 },
        new[] { 37.00f, 34.7493700, 135.5126050 },
        new[] { 38.30f, 34.7395080, 135.5041920 },
        new[] { 39.00f, 34.7334830, 135.5001140 },
        new[] { 40.00f, 34.7256590, 135.4983210 },
        new[] { 41.00f, 34.7134030, 135.4982850 },
        new[] { 42.00f, 34.7088620, 135.4961590 },
        new[] { 42.80f, 34.7018890, 135.4949720 },
        new[] { 44.00f, 34.6998060, 135.4828900 },
        new[] { 45.00f, 34.7040910, 135.4764250 },
        new[] { 46.20f, 34.7125810, 135.4688780 },
        new[] { 47.00f, 34.7175580, 135.4645000 },
        new[] { 48.00f, 34.7199500, 135.4555480 },
        new[] { 49.00f, 34.7289220, 135.4468830 },
        new[] { 50.00f, 34.7309370, 135.4361440 },
        new[] { 50.50f, 34.7316330, 135.4316860 },
        new[] { 51.00f, 34.7327700, 135.4263100 },
        new[] { 52.00f, 34.7349460, 135.4152940 },
        new[] { 53.00f, 34.7370990, 135.4037230 },
        new[] { 53.50f, 34.7379610, 135.3991220 },
        new[] { 54.00f, 34.7388730, 135.3934890 },
        new[] { 55.00f, 34.7390990, 135.3827710 },
        new[] { 55.70f, 34.7389530, 135.3747030 },
        new[] { 57.00f, 34.7389710, 135.3614760 },
        new[] { 58.20f, 34.7387640, 135.3478670 },
        new[] { 59.00f, 34.7389670, 135.3392170 },
        new[] { 59.70f, 34.7389890, 135.3310440 },
        new[] { 61.00f, 34.7359850, 135.3165810 },
        new[] { 62.00f, 34.7342420, 135.3070690 },
        new[] { 63.00f, 34.7316960, 135.2969610 },
        new[] { 63.40f, 34.7305830, 135.2924250 },
        new[] { 64.00f, 34.7291210, 135.2865830 },
        new[] { 64.90f, 34.7266810, 135.2764500 },
        new[] { 66.00f, 34.7213230, 135.2662190 },
        new[] { 66.50f, 34.7195720, 135.2618560 },
        new[] { 67.00f, 34.7190570, 135.2570760 },
        new[] { 68.00f, 34.7182910, 135.2450690 },
        new[] { 68.70f, 34.7149890, 135.2385080 },
        new[] { 70.10f, 34.7086670, 135.2251670 },
        new[] { 71.00f, 34.7060000, 135.2158000 },
        new[] { 72.00f, 34.7030150, 135.2057590 },
        new[] { 73.00f, 34.6973190, 135.1978110 },
        new[] { 73.40f, 34.6948390, 135.1949420 },
        new[] { 74.30f, 34.6895670, 135.1873720 },
        new[] { 75.00f, 34.6863030, 135.1821480 },
        new[] { 75.90f, 34.6795280, 135.1780250 },
    };

    // Loop centreline from the OpenStreetMap inner-loop route
    // relation (© OpenStreetMap contributors, ODbL), simplified to
    // ~150 points: { operating km from Osaka, lat, lon }. The last
    // point repeats Osaka at 21.7 km to close the loop.
    private static readonly double[][] LoopCentreline =
    {
        new[] { 0.000f, 34.7018596, 135.4958689 },
        new[] { 0.082f, 34.7014789, 135.4951258 },
        new[] { 0.339f, 34.7004372, 135.4927020 },
        new[] { 0.638f, 34.6988867, 135.4901494 },
        new[] { 0.792f, 34.6981957, 135.4887394 },
        new[] { 1.000f, 34.6972063, 135.4868816 },
        new[] { 1.303f, 34.6958511, 135.4839468 },
        new[] { 1.421f, 34.6952049, 135.4828955 },
        new[] { 1.559f, 34.6943442, 135.4817757 },
        new[] { 1.727f, 34.6932456, 135.4804802 },
        new[] { 2.062f, 34.6911405, 135.4777525 },
        new[] { 2.400f, 34.6890355, 135.4750249 },
        new[] { 2.703f, 34.6874788, 135.4729645 },
        new[] { 2.999f, 34.6859220, 135.4709041 },
        new[] { 3.306f, 34.6843653, 135.4688438 },
        new[] { 3.600f, 34.6827467, 135.4669688 },
        new[] { 3.782f, 34.6815206, 135.4656652 },
        new[] { 3.963f, 34.6802945, 135.4643615 },
        new[] { 4.144f, 34.6791229, 135.4629999 },
        new[] { 4.204f, 34.6787060, 135.4625830 },
        new[] { 4.274f, 34.6781602, 135.4622004 },
        new[] { 4.595f, 34.6754988, 135.4608523 },
        new[] { 4.665f, 34.6748890, 135.4606581 },
        new[] { 4.736f, 34.6742647, 135.4605508 },
        new[] { 4.806f, 34.6736343, 135.4605325 },
        new[] { 4.876f, 34.6730060, 135.4605997 },
        new[] { 4.956f, 34.6723013, 135.4607831 },
        new[] { 5.017f, 34.6717902, 135.4609966 },
        new[] { 5.200f, 34.6703000, 135.4618507 },
        new[] { 5.494f, 34.6675586, 135.4634418 },
        new[] { 5.546f, 34.6670871, 135.4637624 },
        new[] { 5.599f, 34.6666687, 135.4641770 },
        new[] { 5.634f, 34.6664315, 135.4645060 },
        new[] { 5.677f, 34.6661929, 135.4649692 },
        new[] { 5.721f, 34.6660192, 135.4654730 },
        new[] { 5.765f, 34.6659197, 135.4660058 },
        new[] { 5.799f, 34.6658943, 135.4664420 },
        new[] { 5.834f, 34.6659195, 135.4668780 },
        new[] { 5.878f, 34.6660141, 135.4674122 },
        new[] { 5.939f, 34.6662643, 135.4681137 },
        new[] { 6.209f, 34.6676075, 135.4710855 },
        new[] { 6.297f, 34.6678394, 135.4721403 },
        new[] { 6.375f, 34.6678870, 135.4731210 },
        new[] { 6.436f, 34.6677914, 135.4738769 },
        new[] { 6.497f, 34.6675884, 135.4746010 },
        new[] { 6.750f, 34.6665211, 135.4774732 },
        new[] { 7.000f, 34.6654537, 135.4803455 },
        new[] { 7.204f, 34.6647215, 135.4823082 },
        new[] { 7.414f, 34.6639893, 135.4842708 },
        new[] { 7.477f, 34.6637285, 135.4848453 },
        new[] { 7.540f, 34.6633982, 135.4853638 },
        new[] { 7.593f, 34.6630749, 135.4857444 },
        new[] { 7.645f, 34.6627163, 135.4860752 },
        new[] { 7.866f, 34.6611279, 135.4872205 },
        new[] { 8.076f, 34.6595394, 135.4883659 },
        new[] { 8.200f, 34.6587137, 135.4891682 },
        new[] { 8.391f, 34.6573816, 135.4906815 },
        new[] { 8.495f, 34.6566036, 135.4914258 },
        new[] { 8.599f, 34.6557499, 135.4920357 },
        new[] { 8.800f, 34.6539938, 135.4929578 },
        new[] { 8.918f, 34.6532249, 135.4934766 },
        new[] { 9.039f, 34.6525372, 135.4941813 },
        new[] { 9.159f, 34.6519730, 135.4950328 },
        new[] { 9.256f, 34.6516131, 135.4957910 },
        new[] { 9.413f, 34.6511697, 135.4971054 },
        new[] { 9.702f, 34.6505595, 135.4996631 },
        new[] { 10.000f, 34.6499494, 135.5022209 },
        new[] { 10.184f, 34.6493195, 135.5046353 },
        new[] { 10.366f, 34.6486895, 135.5070497 },
        new[] { 10.525f, 34.6482118, 135.5091588 },
        new[] { 10.683f, 34.6477340, 135.5112680 },
        new[] { 10.730f, 34.6476222, 135.5119096 },
        new[] { 10.896f, 34.6473852, 135.5141880 },
        new[] { 11.000f, 34.6470561, 135.5155639 },
        new[] { 11.048f, 34.6469306, 135.5159614 },
        new[] { 11.184f, 34.6464568, 135.5170182 },
        new[] { 11.320f, 34.6460436, 135.5181114 },
        new[] { 11.418f, 34.6458792, 135.5189622 },
        new[] { 11.505f, 34.6458802, 135.5197264 },
        new[] { 11.567f, 34.6459490, 135.5202667 },
        new[] { 11.628f, 34.6460781, 135.5207901 },
        new[] { 11.739f, 34.6464460, 135.5216649 },
        new[] { 11.863f, 34.6470274, 135.5224985 },
        new[] { 12.000f, 34.6477825, 135.5232987 },
        new[] { 12.091f, 34.6484427, 135.5240238 },
        new[] { 12.146f, 34.6488743, 135.5244189 },
        new[] { 12.210f, 34.6494104, 135.5248220 },
        new[] { 12.283f, 34.6500691, 135.5251771 },
        new[] { 12.348f, 34.6506695, 135.5254113 },
        new[] { 12.632f, 34.6533651, 135.5262900 },
        new[] { 12.917f, 34.6560606, 135.5271688 },
        new[] { 13.200f, 34.6587562, 135.5280475 },
        new[] { 13.463f, 34.6609722, 135.5287612 },
        new[] { 13.736f, 34.6631882, 135.5294749 },
        new[] { 14.000f, 34.6654042, 135.5301887 },
        new[] { 14.308f, 34.6680497, 135.5310548 },
        new[] { 14.607f, 34.6706952, 135.5319209 },
        new[] { 14.777f, 34.6721210, 135.5325984 },
        new[] { 14.900f, 34.6732082, 135.5328443 },
        new[] { 15.007f, 34.6740729, 135.5330168 },
        new[] { 15.381f, 34.6770394, 135.5339501 },
        new[] { 15.480f, 34.6778325, 135.5341558 },
        new[] { 15.601f, 34.6788226, 135.5341928 },
        new[] { 15.800f, 34.6804448, 135.5339814 },
        new[] { 15.887f, 34.6811525, 135.5338907 },
        new[] { 15.987f, 34.6819635, 135.5338852 },
        new[] { 16.341f, 34.6848614, 135.5341310 },
        new[] { 16.700f, 34.6877593, 135.5343767 },
        new[] { 16.798f, 34.6888842, 135.5345079 },
        new[] { 17.009f, 34.6912664, 135.5351113 },
        new[] { 17.111f, 34.6924225, 135.5353425 },
        new[] { 17.150f, 34.6928727, 135.5353536 },
        new[] { 17.197f, 34.6934097, 135.5352814 },
        new[] { 17.236f, 34.6938465, 135.5351482 },
        new[] { 17.500f, 34.6967228, 135.5339615 },
        new[] { 17.794f, 34.6990296, 135.5329276 },
        new[] { 17.859f, 34.6994916, 135.5325881 },
        new[] { 17.924f, 34.6999049, 135.5321660 },
        new[] { 17.988f, 34.7002668, 135.5316794 },
        new[] { 18.269f, 34.7016591, 135.5293917 },
        new[] { 18.549f, 34.7030514, 135.5271040 },
        new[] { 18.830f, 34.7044436, 135.5248163 },
        new[] { 18.938f, 34.7048903, 135.5238689 },
        new[] { 18.991f, 34.7050393, 135.5233530 },
        new[] { 19.056f, 34.7051459, 135.5227102 },
        new[] { 19.121f, 34.7051673, 135.5220548 },
        new[] { 19.175f, 34.7051287, 135.5215103 },
        new[] { 19.229f, 34.7050283, 135.5209776 },
        new[] { 19.300f, 34.7048241, 135.5202986 },
        new[] { 19.626f, 34.7037458, 135.5170068 },
        new[] { 19.677f, 34.7036509, 135.5164727 },
        new[] { 19.747f, 34.7036152, 135.5157092 },
        new[] { 19.828f, 34.7037082, 135.5148432 },
        new[] { 19.908f, 34.7039386, 135.5140154 },
        new[] { 19.959f, 34.7041483, 135.5135320 },
        new[] { 20.100f, 34.7048956, 135.5122921 },
        new[] { 20.278f, 34.7059100, 135.5106248 },
        new[] { 20.335f, 34.7061625, 135.5100450 },
        new[] { 20.382f, 34.7063211, 135.5095336 },
        new[] { 20.457f, 34.7064569, 135.5086757 },
        new[] { 20.617f, 34.7065530, 135.5068198 },
        new[] { 20.683f, 34.7065717, 135.5060548 },
        new[] { 20.740f, 34.7065110, 135.5054035 },
        new[] { 20.824f, 34.7062704, 135.5044642 },
        new[] { 20.900f, 34.7059808, 135.5036637 },
        new[] { 21.097f, 34.7049252, 135.5017585 },
        new[] { 21.286f, 34.7041415, 135.4997892 },
        new[] { 21.436f, 34.7033718, 135.4983095 },
        new[] { 21.587f, 34.7024384, 135.4969775 },
        new[] { 21.700f, 34.7018596, 135.4958689 },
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
        bool loop = IsLoop;
        // Build waypoint list: stations merged with mid waypoints.
        // On the loop the last gap runs Temma -> Osaka (km wraps to
        // the full 21.7 km), and the spline is closed.
        var wps = new List<Waypoint>();
        double[][] centreline = loop
            ? LoopCentreline : TokaidoCentreline;
        for (int i = 0; i < centreline.Length; i++)
            wps.Add(new Waypoint
            {
                Km = (float)centreline[i][0],
                Lat = centreline[i][1],
                Lon = centreline[i][2]
            });

        // Project waypoints and build Catmull-Rom samples every ~10 m
        // (v1.5: halved from 20 m so heading changes are spread over
        // twice as many steps; with the curvature smoothing below the
        // cant ramps like a real transition curve instead of jumping
        // at sample boundaries).
        int n = wps.Count;
        float[] wx = new float[n];
        float[] wz = new float[n];
        for (int i = 0; i < n; i++)
            Project(wps[i].Lat, wps[i].Lon, out wx[i], out wz[i]);

        var list = new List<Sample>();
        for (int i = 0; i < n - 1; i++)
        {
            float segKm = wps[i + 1].Km - wps[i].Km;
            int steps = Math.Max(2, (int)Math.Ceiling(segKm * 1000f / 10f));
            for (int step = 0; step < steps; step++)
            {
                float t = step / (float)steps;
                float x, z;
                CatmullRom(wx, wz, i, t, loop, out x, out z);
                list.Add(new Sample
                {
                    S = (wps[i].Km + segKm * t) * MetresPerKm,
                    X = x, Z = z
                });
            }
        }
        if (!loop)
            list.Add(new Sample
            {
                S = wps[n - 1].Km * MetresPerKm, X = wx[n - 1],
                Z = wz[n - 1]
            });

        int m2 = list.Count;
        // Yaw from a +/-30 m window (3 samples each way at 10 m).
        float[] yaw = new float[m2];
        for (int i = 0; i < m2; i++)
        {
            int a = IndexWrap(i - 3, m2, loop);
            int b = IndexWrap(i + 3, m2, loop);
            yaw[i] = (float)(Math.Atan2(list[b].X - list[a].X,
                list[b].Z - list[a].Z) * 180.0 / Math.PI);
        }
        // Unwrap yaw so interpolation never spins the long way round
        // (the loop line turns through a full 360 degrees).
        for (int i = 1; i < m2; i++)
        {
            float d = yaw[i] - yaw[i - 1];
            while (d > 180f) { yaw[i] -= 360f; d -= 360f; }
            while (d < -180f) { yaw[i] += 360f; d += 360f; }
        }
        splineArcLength = 0f;
        for (int i = 1; i < m2; i++)
        {
            float dx = list[i].X - list[i - 1].X;
            float dz = list[i].Z - list[i - 1].Z;
            splineArcLength += (float)Math.Sqrt(dx * dx + dz * dz);
        }
        if (loop && m2 > 1)
        {
            float dx = list[0].X - list[m2 - 1].X;
            float dz = list[0].Z - list[m2 - 1].Z;
            splineArcLength += (float)Math.Sqrt(dx * dx + dz * dz);
        }
        // Raw curvature over a +/-60 m window, then two moving-average
        // passes over +/-50 m: curvature (and therefore cant and the
        // vehicle roll) ramps gradually at curve entry/exit, a
        // clothoid-like transition, instead of stepping.
        float[] curv = new float[m2];
        for (int i = 0; i < m2; i++)
        {
            int a = IndexWrap(i - 6, m2, loop);
            int b = IndexWrap(i + 6, m2, loop);
            float dyaw = yaw[b] - yaw[a];
            // heading change over 120 m is well under 180 degrees;
            // normalise away the unwrapped-yaw seam on the loop
            while (dyaw > 180f) dyaw -= 360f;
            while (dyaw < -180f) dyaw += 360f;
            float ds = SampleSpan(list, a, b, loop);
            // Yaw is clockwise from north; turning toward +lateral
            // (left) decreases yaw, hence the sign flip.
            curv[i] = ds > 1f
                ? -(float)(dyaw * Math.PI / 180.0) / ds : 0f;
        }
        for (int pass = 0; pass < 2; pass++)
        {
            float[] smooth = new float[m2];
            for (int i = 0; i < m2; i++)
            {
                float sum = 0f;
                for (int k = -5; k <= 5; k++)
                    sum += curv[IndexWrap(i + k, m2, loop)];
                smooth[i] = sum / 11f;
            }
            curv = smooth;
        }
        for (int i = 0; i < m2; i++)
        {
            list[i].YawDeg = yaw[i];
            list[i].Curvature = curv[i];
        }
        samples = list.ToArray();
        BuildProfiles();
    }

    private static int IndexWrap(int i, int count, bool loop)
    {
        if (loop)
        {
            int w = i % count;
            return w < 0 ? w + count : w;
        }
        return i < 0 ? 0 : (i >= count ? count - 1 : i);
    }

    private static float SampleSpan(List<Sample> list, int a, int b,
        bool loop)
    {
        float ds = list[b].S - list[a].S;
        if (loop && ds < 0f) ds += TotalLength;
        return ds;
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
        CatmullRom(xs, zs, i, t, false, out x, out z);
    }

    private static void CatmullRom(float[] xs, float[] zs, int i, float t,
        bool closed, out float x, out float z)
    {
        int n = xs.Length;
        // On the closed loop the waypoint list ends with a repeat of
        // the first station, so neighbours wrap over the seam using
        // the distinct points (indices modulo n-1).
        int distinct = closed ? n - 1 : n;
        int i0 = closed ? (i - 1 + distinct) % distinct
            : Math.Max(0, i - 1);
        int i3 = closed ? (i + 2) % distinct
            : Math.Min(n - 1, i + 2);
        if (closed && i3 == 0) i3 = n - 1;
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
        if (IsLoop)
        {
            float w = WrapS(s);
            int lo = 0, hi = last;
            if (w >= samples[last].S)
            {
                // seam segment: last sample -> first sample (Osaka)
                float span = TotalLength - samples[last].S;
                float t = span > 0.001f ? (w - samples[last].S) / span : 0f;
                x = samples[last].X + (samples[0].X - samples[last].X) * t;
                z = samples[last].Z + (samples[0].Z - samples[last].Z) * t;
                float dyaw = samples[0].YawDeg - samples[last].YawDeg;
                while (dyaw > 180f) dyaw -= 360f;
                while (dyaw < -180f) dyaw += 360f;
                yawDeg = samples[last].YawDeg + dyaw * t;
                curvature = samples[last].Curvature +
                    (samples[0].Curvature - samples[last].Curvature) * t;
                return;
            }
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (samples[mid].S <= w) lo = mid; else hi = mid;
            }
            float span2 = samples[hi].S - samples[lo].S;
            float t2 = span2 > 0.001f ? (w - samples[lo].S) / span2 : 0f;
            x = samples[lo].X + (samples[hi].X - samples[lo].X) * t2;
            z = samples[lo].Z + (samples[hi].Z - samples[lo].Z) * t2;
            float dyaw2 = samples[hi].YawDeg - samples[lo].YawDeg;
            while (dyaw2 > 180f) dyaw2 -= 360f;
            while (dyaw2 < -180f) dyaw2 += 360f;
            yawDeg = samples[lo].YawDeg + dyaw2 * t2;
            curvature = samples[lo].Curvature +
                (samples[hi].Curvature - samples[lo].Curvature) * t2;
            return;
        }
        if (s <= samples[0].S)
        {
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
        int lo2 = 0, hi2 = last;
        while (hi2 - lo2 > 1)
        {
            int mid = (lo2 + hi2) / 2;
            if (samples[mid].S <= s) lo2 = mid; else hi2 = mid;
        }
        float span3 = samples[hi2].S - samples[lo2].S;
        float t3 = span3 > 0.001f ? (s - samples[lo2].S) / span3 : 0f;
        x = samples[lo2].X + (samples[hi2].X - samples[lo2].X) * t3;
        z = samples[lo2].Z + (samples[hi2].Z - samples[lo2].Z) * t3;
        float dyaw3 = samples[hi2].YawDeg - samples[lo2].YawDeg;
        while (dyaw3 > 180f) dyaw3 -= 360f;
        while (dyaw3 < -180f) dyaw3 += 360f;
        yawDeg = samples[lo2].YawDeg + dyaw3 * t3;
        curvature = samples[lo2].Curvature +
            (samples[hi2].Curvature - samples[lo2].Curvature) * t3;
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
        Station[] stations = Stations;
        if (IsLoop)
        {
            float w = WrapS(s);
            int last = stations.Length - 1;
            if (w >= stations[last].S)
            {
                // Temma -> Osaka gap wraps to the full loop length
                i0 = last; i1 = 0;
                float span = TotalLength - stations[last].S;
                t = span > 0.001f ? (w - stations[last].S) / span : 0f;
                return;
            }
            int lo = 0, hi = last;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (stations[mid].S <= w) lo = mid; else hi = mid;
            }
            i0 = lo; i1 = hi;
            float span2 = stations[i1].S - stations[i0].S;
            t = span2 > 0.001f ? (w - stations[i0].S) / span2 : 0f;
            return;
        }
        if (s <= stations[0].S) { i0 = 0; i1 = 0; t = 0f; return; }
        int lastIdx = stations.Length - 1;
        if (s >= stations[lastIdx].S)
        { i0 = lastIdx; i1 = lastIdx; t = 0f; return; }
        int lo2 = 0, hi2 = lastIdx;
        while (hi2 - lo2 > 1)
        {
            int mid = (lo2 + hi2) / 2;
            if (stations[mid].S <= s) lo2 = mid; else hi2 = mid;
        }
        i0 = lo2; i1 = hi2;
        float span3 = stations[i1].S - stations[i0].S;
        t = span3 > 0.001f ? (s - stations[i0].S) / span3 : 0f;
    }

    // ------------------------------------------------------------------
    // Terrain and longitudinal profile (v1.5).
    //
    // Ground height comes from public elevation data (Geospatial
    // Information Authority of Japan DEM, sampled along the line and
    // distilled into the station-anchored profiles below; datum is
    // Osaka ground = 0). Kyoto sits ~25 m above Osaka in its basin,
    // the line descends the Yodo plain, crosses the low river
    // terraces, then rises along the Rokko foothills toward Kobe.
    // On the loop, the Uemachi plateau lifts Tennoji ~10 m above the
    // bay-side stations. Railhead = terrain + structure height
    // (viaduct / embankment), then the profile is slope-limited and
    // smoothed over +/-150 m (vertical curves), so gradients change
    // gradually and never exceed a realistic permille.
    // ------------------------------------------------------------------
    // Terrain height at each station (design metres, Osaka = 0).
    // Station ground heights from GSI DEM5A (relative to Osaka
    // ground = 0), hand-smoothed where the DEM sample sits on the
    // station structure itself.
    private static readonly float[] TokaidoTerrain =
    {
        27f, 18.5f, 17f, 16f, 18f, 16f, 13f, 12f, 13f, 14f, 14f,
        10f, 7.5f, 7f, 2f, 1f, 0f, 3f, 1f, 3f, 5f, 3.5f, 5.5f, 11f,
        12f, 15f, 19f, 15f, 13.5f, 13f, 10.5f, 6f, 2f
    };
    private static readonly float[] LoopTerrain =
    {
        0f, 0f, 0f, 0.5f, 0.5f, 0.5f, 1f, 2f, 4f, 10.5f, 8.5f, 7.5f,
        6.5f, 5.5f, 4.5f, 3.5f, 2.5f, 1.5f, 1f
    };
    private static float[] StationTerrain
    { get { return IsLoop ? LoopTerrain : TokaidoTerrain; } }

    // Lateral terrain shaping: how much the ground rises away from
    // the centreline (hills). Positive lateral is the south side on
    // the Tokaido line (Rokko range is north = negative, handled in
    // TerrainHeight), the city-centre side on the loop.
    public static float TerrainHeight(float s, float lateral)
    {
        EnsureSamples();
        float centre = ProfileAt(terrainProfile, s);
        float a = Math.Abs(lateral);
        if (a < 30f) return centre;
        float rise = 0f;
        if (!IsLoop)
        {
            float km = s / MetresPerKm;
            // Rokko foothills north of Ashiya - Kobe
            if (lateral < 0f && km > 54f)
                rise = Math.Min(1f, (km - 54f) / 8f) *
                    Math.Min(1f, (a - 30f) / 500f) * 150f;
            // Kyoto basin rim / Takatsuki hills to the north
            else if (lateral < 0f && km < 28f)
                rise = Math.Min(1f, (a - 30f) / 500f) * 90f;
            // Tenno / Otokoyama hills south of Yamazaki - Shimamoto
            else if (lateral > 0f && km > 10f && km < 18f)
                rise = Math.Min(1f, (a - 30f) / 450f) * 80f;
            // gentle urban undulation elsewhere
            else
                rise = Math.Min(1f, (a - 30f) / 600f) * 6f;
        }
        else
        {
            // Uemachi plateau shoulder east of Tennoji - Tsuruhashi
            float km = WrapS(s) / MetresPerKm;
            if (km > 9f && km < 16f)
                rise = Math.Min(1f, (a - 30f) / 400f) * 8f;
            else
                rise = Math.Min(1f, (a - 30f) / 600f) * 3f;
        }
        return centre + rise;
    }

    // Precomputed profiles every 25 m: terrain at the centreline and
    // railhead height (terrain + structure, slope-limited, smoothed).
    private static float[] terrainProfile;
    private static float[] railProfile;
    private const float ProfileStep = 25f;

    private static void BuildProfiles()
    {
        int count = (int)(TotalLength / ProfileStep) + 2;
        terrainProfile = new float[count];
        railProfile = new float[count];
        float[] terrain = StationTerrain;
        for (int i = 0; i < count; i++)
        {
            float s = i * ProfileStep;
            int i0, i1; float t;
            Bracket(s, out i0, out i1, out t);
            float smooth = Smooth01(t);
            terrainProfile[i] = Lerp(terrain[i0], terrain[i1], smooth);
            float structure = Lerp(Stations[i0].Elevation,
                Stations[i1].Elevation, smooth);
            // gentle rise over the big river bridges
            for (int r = 0; r < RiverKm.Length; r++)
            {
                float d = Math.Abs(DeltaS(RiverKm[r] * MetresPerKm, s));
                float half = RiverWidths[r] * 0.5f + 260f;
                if (d < half)
                    structure += 2.2f * (1f - Smooth01(d / half));
            }
            railProfile[i] = terrainProfile[i] + structure;
        }
        // Slope-limit the railhead (max gradient), forward and back,
        // then smooth with a +/-150 m box filter (vertical curves).
        float maxGrade = IsLoop ? 0.025f : 0.013f;
        for (int pass = 0; pass < 3; pass++)
        {
            for (int i = 1; i < count; i++)
            {
                float limit = railProfile[i - 1] + maxGrade * ProfileStep;
                if (railProfile[i] > limit) railProfile[i] = limit;
                float limitDown = railProfile[i - 1] -
                    maxGrade * ProfileStep;
                if (railProfile[i] < limitDown) railProfile[i] = limitDown;
            }
            for (int i = count - 2; i >= 0; i--)
            {
                float limit = railProfile[i + 1] + maxGrade * ProfileStep;
                if (railProfile[i] > limit) railProfile[i] = limit;
                float limitDown = railProfile[i + 1] -
                    maxGrade * ProfileStep;
                if (railProfile[i] < limitDown) railProfile[i] = limitDown;
            }
        }
        for (int pass = 0; pass < 2; pass++)
        {
            float[] smooth = new float[count];
            int radius = 6; // 6 * 25 m = 150 m each way
            for (int i = 0; i < count; i++)
            {
                float sum = 0f;
                int n2 = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    int j = i + k;
                    if (IsLoop)
                    {
                        int period = (int)(TotalLength / ProfileStep);
                        j = ((j % period) + period) % period;
                    }
                    else if (j < 0 || j >= count) continue;
                    sum += railProfile[j];
                    n2++;
                }
                smooth[i] = sum / n2;
            }
            railProfile = smooth;
        }
    }

    private static float ProfileAt(float[] profile, float s)
    {
        if (profile == null) return 0f;
        float w = IsLoop ? WrapS(s) : Clamp(s, 0f, TotalLength);
        float f = w / ProfileStep;
        int i = (int)Math.Floor(f);
        if (i >= profile.Length - 1) return profile[profile.Length - 1];
        float t = f - i;
        // smoothstep between profile points: no slope kinks
        return Lerp(profile[i], profile[i + 1], Smooth01(t));
    }

    // Railhead height above datum at a route distance.
    public static float Elevation(float s)
    {
        EnsureSamples();
        return ProfileAt(railProfile, s);
    }

    // Structure height above local ground (viaduct / embankment).
    public static float StructureHeight(float s)
    {
        return Elevation(s) - TerrainHeight(s, 0f);
    }

    // Altitude datum: Osaka station ground = 0 m in the DEM profile;
    // real Osaka ground is about 1 m above sea level, Kyoto about
    // 28 m, so displayed altitude = profile height + 1 m.
    public const float AltitudeDatum = 1f;

    // Railhead altitude above sea level (approx., for the HUD).
    public static float Altitude(float s)
    {
        return Elevation(s) + AltitudeDatum;
    }

    // Ground altitude above sea level at a route position/lateral.
    public static float GroundAltitude(float s, float lateral)
    {
        return TerrainHeight(s, lateral) + AltitudeDatum;
    }

    // Station ground / railhead altitudes (validation + report).
    public static float StationGroundAltitude(int index)
    {
        return StationTerrain[index] + AltitudeDatum;
    }

    public static float StationRailAltitude(int index)
    {
        return Altitude(Stations[index].S);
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
        if (IsLoop) return 0f;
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

    // Ground-level position: centreline XZ with terrain height at
    // that lateral offset (v1.5 elevation data).
    public static Vector3 GroundPos(float s, float lateral)
    {
        Vector3 p = Pos(s, lateral);
        p.y = TerrainHeight(s, lateral);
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
        float d = 60f;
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
            float d = Math.Abs(DeltaS(s, Stations[i].S));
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
        float yard = 8.2f;
        float viaduct = 14.5f;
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

    // ---- v1.10 motor sound, referenced to real stock ----
    // Real traction sound = fundamental + gear mesh (proportional to
    // speed) + inverter carrier sidebands (near-constant in async
    // mode, sawtooth fc=N*f1 in sync mode) + rolling noise
    // (30*log10(v)). Groups by control gear (public specs):
    // A IGBT 3-level (223/207-2000/283/683/289/285), B IGBT 2-level
    // (225/321/287/521), C full-SiC (323/271), D GTO (281/681),
    // E DC field-addition (221), F DC resistor (103/EF66),
    // G VVVF loco (EF210/EF510/M250), H diesel hydraulic
    // (HOT7000/kiha189), I diesel-electric hybrid (HC85/HD300/DD200).
    // No recordings are used; fc values are design values inside the
    // published ranges (IGBT ~1kHz class, GTO few-hundred Hz, SiC
    // higher). 223/225 have no "doremi" scale (that is Siemens GTO).
    // Every loop is RMS-normalised to -20 dBFS (the old clip was
    // peak-normalised pure tones at RMS -6.5 dBFS: monotonous and
    // headache-loud), with detuned partial triplets, a noise skirt
    // and slow AM so no single sine sustains.
    public static int MotorGroupOfKind(int kind)
    {
        switch (kind)
        {
            case 3: case 4: case 9: case 11: case 17: case 19:
            case 24: case 32: case 33: return 0;          // A
            case 0: case 1: case 8: case 22: case 23: return 1; // B
            case 7: case 31: return 2;                    // C SiC
            case 6: case 10: return 3;                    // D GTO
            case 5: return 4;                             // E 221
            case 13: case 25: case 26: case 27: case 28: return 5; // F
            case 2: case 14: case 20: case 29: case 30:
            case 34: case 35: return 6;                   // G loco
            case 12: case 18: return 7;                   // H DMU
            case 15: case 16: case 21: return 8;          // I hybrid
            default: return 1;
        }
    }

    public static string MotorGroupName(int group)
    {
        string[] names = { "IGBT3レベル", "IGBT2レベル", "SiC",
            "GTO", "界磁添加", "抵抗制御", "機関車VVVF", "気動車",
            "ハイブリッド" };
        return names[Math.Max(0, Math.Min(8, group))];
    }

    // fundamental Hz per km/h (2*gearRatio/(3.6*pi*wheelDia) for AC,
    // rotation Hz for DC groups E/F)
    public static float MotorF1Coef(int group, int kind)
    {
        if (kind == 3) return 1.455f;   // 207: gear 7.07
        if (kind == 9 || kind == 11 || kind == 10) return 1.074f;
        if (kind == 6 || kind == 7 || kind == 8 || kind == 19)
            return 1.162f;
        if (kind == 13) return 0.280f;  // EF66 rotation
        float[] coef = { 1.343f, 1.343f, 1.343f, 1.162f, 0.534f,
            0.590f, 0.711f, 0f, 1.162f };
        return coef[Math.Max(0, Math.Min(8, group))];
    }

    public static float MotorCarrierGain(int group)
    {
        float[] g = { 0.42f, 0.46f, 0.26f, 0.55f, 0f, 0f, 0.44f,
            0f, 0.24f };
        return g[Math.Max(0, Math.Min(8, group))];
    }

    // carrier frequency at speed v km/h: async ramp then sync
    // fc = N*f1 with N stepping down (the gear-change whine)
    public static float MotorCarrierFreq(int group, int kind, float v)
    {
        float fc0, fc1, vsync, fcmax;
        switch (group)
        {
            case 0: fc0 = 750; fc1 = 1050; vsync = 55; fcmax = 1400; break;
            case 1: fc0 = 950; fc1 = 1350; vsync = 60; fcmax = 1400; break;
            case 2: fc0 = 1600; fc1 = 2100; vsync = 70; fcmax = 2300; break;
            case 3: fc0 = 420; fc1 = 560; vsync = 40; fcmax = 950; break;
            case 6: fc0 = 650; fc1 = 900; vsync = 45; fcmax = 1100; break;
            case 8: fc0 = 1200; fc1 = 1600; vsync = 65; fcmax = 1900; break;
            default: return 0f;
        }
        if (v < vsync)
            return fc0 + (fc1 - fc0) *
                (float)Math.Pow(Math.Max(0f, v) / vsync, 0.8);
        float f1 = Math.Max(1f, MotorF1Coef(group, kind) * v);
        int[] pulses = { 27, 21, 15, 11, 9, 7, 5, 3 };
        for (int i = 0; i < pulses.Length; i++)
            if (pulses[i] * f1 <= fcmax) return pulses[i] * f1;
        return 3f * f1;
    }

    public static float Rms(float[] data)
    {
        double sum = 0;
        for (int i = 0; i < data.Length; i++) sum += data[i] * data[i];
        return (float)Math.Sqrt(sum / Math.Max(1, data.Length));
    }

    private static float[] FinishLoop(float[] data, float targetRms)
    {
        // equal-power crossfade of the last 100 ms into the head so
        // detuned/noise content loops without a click, then RMS norm
        int fade = SampleRate / 10;
        int n = data.Length;
        for (int i = 0; i < fade; i++)
        {
            float t = i / (float)fade;
            float a = (float)Math.Cos(t * Math.PI * 0.5);
            float b = (float)Math.Sin(t * Math.PI * 0.5);
            data[i] = data[i] * b + data[n - fade + i] * a;
        }
        float rms = Rms(data);
        if (rms > 0.0001f)
        {
            float gain = targetRms / rms;
            for (int i = 0; i < n; i++) data[i] *= gain;
        }
        return data;
    }

    private static void PartialTable(int group, out float[] mult,
        out float[] amp, out float noiseAmt)
    {
        switch (group)
        {
            case 0:
                mult = new float[] { 1, 2, 3, 5, 6, 7.5f, 12, 15 };
                amp = new float[] { .20f, .40f, .20f, .13f, .24f,
                    .30f, .11f, .07f };
                noiseAmt = 0.14f; break;
            case 2:
                mult = new float[] { 1, 2, 3, 6, 7.5f, 12 };
                amp = new float[] { .18f, .36f, .16f, .18f, .26f, .08f };
                noiseAmt = 0.13f; break;
            case 3:
                mult = new float[] { 1, 2, 3, 5, 6, 8.5f, 12, 17 };
                amp = new float[] { .22f, .42f, .26f, .18f, .26f,
                    .30f, .14f, .09f };
                noiseAmt = 0.16f; break;
            case 4: // 221, multiples of rotation freq
                mult = new float[] { 2, 4, 6, 8, 12, 16 };
                amp = new float[] { .30f, .34f, .20f, .30f, .16f, .20f };
                noiseAmt = 0.22f; break;
            case 5: // 103 / EF66 resistor control
                mult = new float[] { 2, 4, 6, 8, 12, 15 };
                amp = new float[] { .26f, .36f, .22f, .34f, .18f, .24f };
                noiseAmt = 0.30f; break;
            case 6:
                mult = new float[] { 1, 2, 3, 6, 9, 12, 18 };
                amp = new float[] { .12f, .30f, .26f, .30f, .34f,
                    .16f, .10f };
                noiseAmt = 0.30f; break;
            case 8:
                mult = new float[] { 1, 2, 6, 8.5f };
                amp = new float[] { .16f, .30f, .14f, .22f };
                noiseAmt = 0.13f; break;
            default: // B (225/321/287/521) and fallback
                mult = new float[] { 1, 2, 3, 5, 6, 7.5f, 12 };
                amp = new float[] { .20f, .38f, .18f, .12f, .22f,
                    .28f, .10f };
                noiseAmt = 0.14f; break;
        }
    }

    // fundamental + gear-mesh loop at reference f1 = 100 Hz
    public static float[] MotorFundSamples(int group)
    {
        float[] mult, amp; float noiseAmt;
        PartialTable(group, out mult, out amp, out noiseAmt);
        int count = 2 * SampleRate;
        var data = new float[count];
        var rng = new TokaidoRoute.Rng(7000 + group);
        float lp = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            double v = 0;
            for (int k = 0; k < mult.Length; k++)
            {
                double f = 100.0 * mult[k];
                double am = 1.0 + 0.18 *
                    Math.Sin(2 * Math.PI * (0.7 + 0.23 * k) * t + k * 1.7);
                v += amp[k] * am * (
                    0.55 * Math.Sin(2 * Math.PI * f * 0.9984 * t + k) +
                    0.55 * Math.Sin(2 * Math.PI * f * t + k * 2.1) +
                    0.35 * Math.Sin(2 * Math.PI * f * 1.0016 * t + k * 3.3));
            }
            float white = rng.Next() * 2f - 1f;
            lp += (white - lp) * 0.25f;
            v += noiseAmt * (white - lp) * 1.4;
            data[i] = (float)v;
        }
        return FinishLoop(data, 0.10f);
    }

    // inverter carrier sideband cluster at reference fc = 1000 Hz
    public static float[] MotorCarrierSamples(int group)
    {
        int count = 2 * SampleRate;
        var data = new float[count];
        var rng = new TokaidoRoute.Rng(8100 + group);
        float lp = 0f, lp2 = 0f;
        float[] freqs = { 840, 920, 1000, 1080, 1160 };
        float[] amps = { 0.35f, 0.6f, 1f, 0.6f, 0.35f };
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            double vib = 0.4 * Math.Sin(2 * Math.PI * 5.3 * t);
            double am = 1.0 + 0.15 * Math.Sin(2 * Math.PI * 1.3 * t);
            double v = 0;
            for (int k = 0; k < freqs.Length; k++)
                v += amps[k] * Math.Sin(2 * Math.PI * freqs[k] * t +
                    vib + k * 1.3);
            float white = rng.Next() * 2f - 1f;
            lp += (white - lp) * 0.35f;
            lp2 += (lp - lp2) * 0.35f;
            v = v * am + 0.55 * (lp - lp2) * 2.2; // noise skirt
            data[i] = (float)v;
        }
        return FinishLoop(data, 0.10f);
    }

    // diesel engine loop at reference 1500 rpm (firing 75 Hz)
    public static float[] EngineSamples()
    {
        int count = 2 * SampleRate;
        var data = new float[count];
        var rng = new TokaidoRoute.Rng(9100);
        float lp = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            double v = 0;
            for (int k = 1; k <= 8; k++)
                v += 0.34 / Math.Pow(k, 0.55) *
                    Math.Sin(2 * Math.PI * 75 * k * t + k * 0.9);
            v *= 1.0 + 0.25 * Math.Sin(2 * Math.PI * 75 * t);
            float white = rng.Next() * 2f - 1f;
            lp += (white - lp) * 0.18f;
            v += 0.35 * lp;
            data[i] = (float)v;
        }
        return FinishLoop(data, 0.10f);
    }

    public static float[] MotorSamples()
    {
        return MotorFundSamples(0);
    }

    // Rolling / wind noise loop, band-limited, RMS-normalised.
    public static float[] RollingSamples()
    {
        int count = 4 * SampleRate;
        var data = new float[count];
        var rng = new TokaidoRoute.Rng(99);
        float lp = 0f, lp2 = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float white = rng.Next() * 2f - 1f;
            lp += (white - lp) * 0.16f;
            lp2 += (lp - lp2) * 0.05f;
            float am = 1f + 0.12f *
                (float)Math.Sin(2 * Math.PI * 0.9 * t);
            data[i] = (lp - lp2) * 2.4f * am;
        }
        return FinishLoop(data, 0.10f);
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
        Quad(p[4], p[6], p[7], p[5], top);        // top (+Y) v1.6 winding
        Quad(p[1], p[3], p[2], p[0], dark);       // bottom (-Y)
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
            if (axis == 2) Quad(ringA[i], ringA[j], ringB[j], ringB[i], sideCol);
            else if (axis == 0) Quad(ringB[j], ringB[i], ringA[i], ringA[j], sideCol);
            else Quad(ringA[j], ringA[i], ringB[i], ringB[j], sideCol);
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
            Quad(back[3], front[3], front[2], back[2], top);
            Quad(back[1], front[1], front[0], back[0], dark);
            Quad(back[1], back[2], front[2], front[1], side);
            Quad(back[3], back[0], front[0], front[3], side);
            Quad(front[0], front[1], front[2], front[3], end);
            Quad(back[1], back[0], back[3], back[2], end);
        }
        else
        {
            Quad(front[3], back[3], back[2], front[2], top);
            Quad(front[1], back[1], back[0], front[0], dark);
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
        Quad(p[0], p[3], p[5], p[4], TokaidoRoute.Shade(col, 1.05f));
        Quad(p[4], p[5], p[2], p[1], TokaidoRoute.Shade(col, 0.88f));
        // gable ends as degenerate quads (triangles)
        Quad(p[1], p[0], p[4], p[4], TokaidoRoute.Shade(col, 0.8f));
        Quad(p[3], p[2], p[5], p[5], TokaidoRoute.Shade(col, 0.8f));
    }

    // Public quad / triangle for terrain strips and footprint roofs.
    public void QuadPublic(Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Color col)
    {
        Quad(a, b, c, d, col);
    }

    public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col)
    {
        Quad(a, b, c, c, col);
    }

    // Quad with explicit UVs (v1.6 track bed: u across, v along track
    // so sleeper bands baked into the ballast cell stay perpendicular).
    public void QuadUv(Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Color col, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
    {
        int baseIndex = verts.Count;
        Vector3 n = Cross(Sub(b, a), Sub(d, a));
        float len = (float)Math.Sqrt(n.x * n.x + n.y * n.y + n.z * n.z);
        if (len > 0.0001f) n = new Vector3(n.x / len, n.y / len, n.z / len);
        verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
        Vector2[] quv = { ua, ub, uc, ud };
        for (int i = 0; i < 4; i++)
        {
            normals.Add(n); colors.Add(col); uvs.Add(quv[i]);
            uv2s.Add(new Vector2(texRegion, 0f));
        }
        tris.Add(baseIndex); tris.Add(baseIndex + 1); tris.Add(baseIndex + 2);
        tris.Add(baseIndex); tris.Add(baseIndex + 2); tris.Add(baseIndex + 3);
    }

    // Horizontal ribbon with u 0..1 across and v = vA..vB along.
    public void RibbonUv(Vector3 a, Vector3 b, float width, float yOff,
        Color col, float rollDeg, float vA, float vB)
    {
        Vector3 dir = Sub(b, a);
        float len = (float)Math.Sqrt(dir.x * dir.x + dir.z * dir.z);
        if (len < 0.001f) return;
        Vector3 side = new Vector3(dir.z / len, 0f, -dir.x / len);
        float hw = width * 0.5f;
        float dy = hw * (float)Math.Sin(rollDeg * Math.PI / 180.0);
        Vector3 aL = new Vector3(a.x - side.x * hw, a.y + yOff - dy, a.z - side.z * hw);
        Vector3 aR = new Vector3(a.x + side.x * hw, a.y + yOff + dy, a.z + side.z * hw);
        Vector3 bL = new Vector3(b.x - side.x * hw, b.y + yOff - dy, b.z - side.z * hw);
        Vector3 bR = new Vector3(b.x + side.x * hw, b.y + yOff + dy, b.z + side.z * hw);
        QuadUv(aR, aL, bL, bR, col,
            new Vector2(1f, vA), new Vector2(0f, vA),
            new Vector2(0f, vB), new Vector2(1f, vB));
    }

    // Vertical ribbon (catenary wires): visible from below and both
    // sides as a thin band of the given height centred at yOff.
    public void RibbonVertical(Vector3 a, Vector3 b, float height,
        float yOff, Color col)
    {
        float hh = height * 0.5f;
        Vector3 aT = new Vector3(a.x, a.y + yOff + hh, a.z);
        Vector3 aB = new Vector3(a.x, a.y + yOff - hh, a.z);
        Vector3 bT = new Vector3(b.x, b.y + yOff + hh, b.z);
        Vector3 bB = new Vector3(b.x, b.y + yOff - hh, b.z);
        Quad(aT, bT, bB, aB, col);
        Quad(bT, aT, aB, bB, col);
    }

    // Flat ear-clipped polygon at height y (land-use patches, v1.6).
    public void PolygonFlat(float[] xs, float[] zs, float y, Color col)
    {
        var ys = new float[xs.Length];
        for (int i = 0; i < ys.Length; i++) ys[i] = y;
        PolygonTerrain(xs, zs, ys, col);
    }

    // Ear-clipped polygon with per-vertex heights (v1.8): land-use
    // patches follow the DEM terrain instead of floating/sinking
    // as one flat sheet on slopes.
    public void PolygonTerrain(float[] xs, float[] zs, float[] ys,
        Color col)
    {
        int n = xs.Length;
        if (n < 3) return;
        float area = 0f;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            area += xs[i] * zs[j] - xs[j] * zs[i];
        }
        var idx = new List<int>();
        for (int i = 0; i < n; i++) idx.Add(i);
        if (area < 0f) idx.Reverse();
        int guard = 0;
        while (idx.Count > 3 && guard++ < 600)
        {
            bool clipped = false;
            for (int i = 0; i < idx.Count; i++)
            {
                int i0 = idx[(i + idx.Count - 1) % idx.Count];
                int i1 = idx[i];
                int i2 = idx[(i + 1) % idx.Count];
                float cross = (xs[i1] - xs[i0]) * (zs[i2] - zs[i1]) -
                    (zs[i1] - zs[i0]) * (xs[i2] - xs[i1]);
                if (cross <= 0.0001f) continue;
                bool inside = false;
                for (int k = 0; k < idx.Count; k++)
                {
                    int ik = idx[k];
                    if (ik == i0 || ik == i1 || ik == i2) continue;
                    if (PointInTri(xs[ik], zs[ik], xs[i0], zs[i0],
                        xs[i1], zs[i1], xs[i2], zs[i2]))
                    { inside = true; break; }
                }
                if (inside) continue;
                Tri(new Vector3(xs[i0], ys[i0], zs[i0]),
                    new Vector3(xs[i2], ys[i2], zs[i2]),
                    new Vector3(xs[i1], ys[i1], zs[i1]), col);
                idx.RemoveAt(i);
                clipped = true;
                break;
            }
            if (!clipped) break;
        }
        if (idx.Count == 3)
            Tri(new Vector3(xs[idx[0]], ys[idx[0]], zs[idx[0]]),
                new Vector3(xs[idx[2]], ys[idx[2]], zs[idx[2]]),
                new Vector3(xs[idx[1]], ys[idx[1]], zs[idx[1]]), col);
    }

    // Extruded footprint prism (real building outlines from public
    // map data): a wall quad per footprint edge plus an ear-clipped
    // flat roof. Points are XZ in design metres, either winding.
    // The current texture region is used for the walls; the roof
    // uses roofRegion. Returns the triangle count added.
    public int Prism(float[] xs, float[] zs, float baseY, float topY,
        Color wallCol, Color roofCol, int roofRegion)
    {
        int n = xs.Length;
        if (n < 3) return 0;
        // signed area decides winding; walls must face outward
        float area = 0f;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            area += xs[i] * zs[j] - xs[j] * zs[i];
        }
        bool ccw = area > 0f;
        int trisBefore = tris.Count;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            Vector3 a = new Vector3(xs[i], baseY, zs[i]);
            Vector3 b = new Vector3(xs[j], baseY, zs[j]);
            Vector3 bt = new Vector3(xs[j], topY, zs[j]);
            Vector3 at = new Vector3(xs[i], topY, zs[i]);
            Color shade = TokaidoRoute.Shade(wallCol,
                0.86f + 0.14f * ((i * 37 % 5) / 4f));
            if (ccw) Quad(b, a, at, bt, shade);
            else Quad(a, b, bt, at, shade);
        }
        int wallRegion = texRegion;
        SetTexture(roofRegion);
        // ear clipping on a working index list (footprints are small)
        var idx = new List<int>();
        for (int i = 0; i < n; i++) idx.Add(i);
        if (!ccw) idx.Reverse();
        int guard = 0;
        while (idx.Count > 3 && guard++ < 400)
        {
            bool clipped = false;
            for (int i = 0; i < idx.Count; i++)
            {
                int i0 = idx[(i + idx.Count - 1) % idx.Count];
                int i1 = idx[i];
                int i2 = idx[(i + 1) % idx.Count];
                float cross = (xs[i1] - xs[i0]) * (zs[i2] - zs[i1]) -
                    (zs[i1] - zs[i0]) * (xs[i2] - xs[i1]);
                if (cross <= 0.0001f) continue; // reflex or degenerate
                bool inside = false;
                for (int k = 0; k < idx.Count; k++)
                {
                    int ik = idx[k];
                    if (ik == i0 || ik == i1 || ik == i2) continue;
                    if (PointInTri(xs[ik], zs[ik], xs[i0], zs[i0],
                        xs[i1], zs[i1], xs[i2], zs[i2]))
                    { inside = true; break; }
                }
                if (inside) continue;
                Tri(new Vector3(xs[i0], topY, zs[i0]),
                    new Vector3(xs[i2], topY, zs[i2]),
                    new Vector3(xs[i1], topY, zs[i1]), roofCol);
                idx.RemoveAt(i);
                clipped = true;
                break;
            }
            if (!clipped) break;
        }
        if (idx.Count == 3)
        {
            Tri(new Vector3(xs[idx[0]], topY, zs[idx[0]]),
                new Vector3(xs[idx[2]], topY, zs[idx[2]]),
                new Vector3(xs[idx[1]], topY, zs[idx[1]]), roofCol);
        }
        SetTexture(wallRegion);
        return (tris.Count - trisBefore) / 3;
    }

    private static bool PointInTri(float px, float pz,
        float ax, float az, float bx, float bz, float cx, float cz)
    {
        float d1 = (px - bx) * (az - bz) - (ax - bx) * (pz - bz);
        float d2 = (px - cx) * (bz - cz) - (bx - cx) * (pz - cz);
        float d3 = (px - ax) * (cz - az) - (cx - ax) * (pz - az);
        bool neg = d1 < -0.0001f || d2 < -0.0001f || d3 < -0.0001f;
        bool pos = d1 > 0.0001f || d2 > 0.0001f || d3 > 0.0001f;
        return !(neg && pos);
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
                matte = Make(0.16f, TokaidoRoute.C(0.18f, 0.18f, 0.18f),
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
                paint = Make(0.52f, TokaidoRoute.C(0.36f, 0.39f, 0.44f), // v1.11 anti-blowout
                    TokaidoRoute.C(0f, 0f, 0f), false);
            return paint;
        }
    }

    public static Material Shiny
    {
        get
        {
            if (shiny == null)
                shiny = Make(0.8f, TokaidoRoute.C(0.5f, 0.54f, 0.6f),
                    TokaidoRoute.C(0f, 0f, 0f), false);
            return shiny;
        }
    }

    public static Material Emissive
    {
        get
        {
            if (emissive == null)
                emissive = Make(0.3f, TokaidoRoute.C(0.24f, 0.24f, 0.24f),
                    TokaidoRoute.C(0.42f, 0.38f, 0.32f), false);
            return emissive;
        }
    }

    public static Material Glass
    {
        get
        {
            if (glass == null)
                glass = Make(0.74f, TokaidoRoute.C(0.42f, 0.5f, 0.58f),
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
                TokaidoRoute.C(0.42f * scale, 0.38f * scale, 0.32f * scale));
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
        atlas.anisoLevel = 16; // v1.11 resolution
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
                float shade = 0.62f + stone * 0.4f + facet * 0.14f
                    + (blotch - 0.5f) * 0.2f;
                if (grain > 0.93f) shade *= 0.55f;      // dark gaps
                if (grain < 0.05f) shade *= 1.2f;       // pale chips
                // v1.6: concrete sleeper band baked across the cell
                // (u = across track, v = along, one sleeper per tile)
                if (u > 0.16f && u < 0.84f && v < 0.36f)
                {
                    float sl = 0.34f + facet * 0.1f
                        + (grain - 0.5f) * 0.08f;
                    if (v < 0.03f || v > 0.33f) sl *= 0.7f;
                    if (Math.Abs(u - 0.335f) < 0.035f ||
                        Math.Abs(u - 0.665f) < 0.035f)
                        sl *= 0.55f;                    // rail seat shadow
                    return Grey(sl, 0.01f);
                }
                if (u <= 0.16f || u >= 0.84f) shade *= 0.82f; // shoulder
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
                float wall = 0.74f + (blotch - 0.5f) * 0.12f;
                // faint wall tile grid
                if (Frac(u * 32f) < 0.06f || Frac(v * 32f) < 0.06f)
                    wall *= 0.94f;
                // window with frame and glass variation
                if (col > 0.2f && col < 0.8f && row > 0.4f && row < 0.84f)
                {
                    bool frame = col < 0.25f || col > 0.75f
                        || row < 0.45f || row > 0.79f
                        || Math.Abs(col - 0.5f) < 0.02f;
                    if (frame) return Grey(0.62f, 0f);
                    float glassShade = 0.16f + Hash(wid, 3, 91) * 0.22f
                        + row * 0.08f;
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
                    return Grey(0.42f, 0f);             // mullions / spandrel
                float pane = 0.24f + Hash(pid, 5, 101) * 0.3f
                    + row * 0.14f + (blotch - 0.5f) * 0.1f;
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
