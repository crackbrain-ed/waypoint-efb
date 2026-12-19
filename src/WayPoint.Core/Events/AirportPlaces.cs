using System.Text.Json;

namespace WayPoint.Core.Events;

/// <summary>
/// Where airports lie, to a tenth of a degree: enough for a dot on a small world map. Only the large airports that
/// events are usually held at are known, less those the design uses as its example; any other has no dot and is listed
/// only. On the fake source the invented airports come from a fixture file.
/// </summary>
public sealed class AirportPlaces(IReadOnlyDictionary<string, (double Lat, double Lon)>? extra = null)
{
    public (double Lat, double Lon)? Of(string icao) =>
        extra is not null && extra.TryGetValue(icao, out var invented) ? invented : Known.TryGetValue(icao, out var at) ? at : null;

    /// <summary>A fixture file: {"XEXA": [lat, lon], ...}. A broken one adds nothing.</summary>
    public static AirportPlaces WithFile(string file)
    {
        try
        {
            var read = JsonSerializer.Deserialize<Dictionary<string, double[]>>(File.ReadAllText(file)) ?? [];
            return new(read.Where(p => p.Value.Length == 2).ToDictionary(p => p.Key, p => (p.Value[0], p.Value[1])));
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    private static readonly Dictionary<string, (double, double)> Known = new()
    {
        // Europe
        ["EGLL"] = (51.5, -0.5), ["EGKK"] = (51.1, -0.2), ["EGSS"] = (51.9, 0.2), ["EGCC"] = (53.4, -2.3), ["EGPH"] = (55.9, -3.4),
        ["EGPF"] = (55.9, -4.4), ["EGBB"] = (52.5, -1.7), ["EIDW"] = (53.4, -6.3), ["EHAM"] = (52.3, 4.8), ["EBBR"] = (50.9, 4.5),
        ["ELLX"] = (49.6, 6.2), ["LFPG"] = (49.0, 2.6), ["LFPO"] = (48.7, 2.4), ["LFMN"] = (43.7, 7.2), ["LFLL"] = (45.7, 5.1),
        ["LFBO"] = (43.6, 1.4), ["LSZH"] = (47.5, 8.6), ["LSGG"] = (46.2, 6.1), ["EDDM"] = (48.4, 11.8),
        ["EDDB"] = (52.4, 13.5), ["EDDH"] = (53.6, 10.0), ["EDDL"] = (51.3, 6.8), ["EDDS"] = (48.7, 9.2),
        ["EDDP"] = (51.4, 12.2), ["LKPR"] = (50.1, 14.3), ["EPWA"] = (52.2, 21.0), ["LHBP"] = (47.4, 19.3),
        ["LZIB"] = (48.2, 17.2), ["LJLJ"] = (46.2, 14.5), ["LDZA"] = (45.7, 16.1), ["LYBE"] = (44.8, 20.3), ["LROP"] = (44.6, 26.1),
        ["LBBG"] = (42.6, 27.5), ["LBWN"] = (43.2, 27.8), ["LTFM"] = (41.3, 28.8),
        ["LTAI"] = (36.9, 30.8), ["LIRF"] = (41.8, 12.3), ["LIMC"] = (45.6, 8.7), ["LIPZ"] = (45.5, 12.4), ["LEMD"] = (40.5, -3.6),
        ["LEBL"] = (41.3, 2.1), ["LEPA"] = (39.6, 2.7), ["LEMG"] = (36.7, -4.5), ["GCLP"] = (27.9, -15.4), ["GCTS"] = (28.0, -16.6),
        ["LPPT"] = (38.8, -9.1), ["LPPR"] = (41.2, -8.7), ["LPFR"] = (37.0, -8.0), ["EKCH"] = (55.6, 12.6), ["ESSA"] = (59.7, 17.9),
        ["ESGG"] = (57.7, 12.3), ["ENGM"] = (60.2, 11.1), ["ENBR"] = (60.3, 5.2), ["EFHK"] = (60.3, 25.0), ["BIKF"] = (64.0, -22.6),
        ["EVRA"] = (56.9, 23.97), ["EYVI"] = (54.6, 25.3), ["EETN"] = (59.4, 24.8), ["UKBB"] = (50.3, 30.9), ["LMML"] = (35.9, 14.5),
        ["LCLK"] = (34.9, 33.6), ["LLBG"] = (32.0, 34.9), ["UUEE"] = (55.97, 37.4), ["ULLI"] = (59.8, 30.3),
        // Middle East, Africa, Asia, Pacific
        ["OMDB"] = (25.3, 55.4), ["OMAA"] = (24.4, 54.7), ["OTHH"] = (25.3, 51.6), ["OERK"] = (24.96, 46.7), ["OEJN"] = (21.7, 39.2),
        ["HECA"] = (30.1, 31.4), ["GMMN"] = (33.4, -7.6), ["DNMM"] = (6.6, 3.3), ["HKJK"] = (-1.3, 36.9), ["FAOR"] = (-26.1, 28.2),
        ["FACT"] = (-34.0, 18.6), ["VIDP"] = (28.6, 77.1), ["VABB"] = (19.1, 72.9), ["VTBS"] = (13.7, 100.7), ["WSSS"] = (1.4, 104.0),
        ["WMKK"] = (2.7, 101.7), ["WIII"] = (-6.1, 106.7), ["VHHH"] = (22.3, 113.9), ["RCTP"] = (25.1, 121.2), ["ZBAA"] = (40.1, 116.6),
        ["ZSPD"] = (31.1, 121.8), ["RKSI"] = (37.5, 126.4), ["RJTT"] = (35.6, 139.8), ["RJAA"] = (35.8, 140.4), ["RJBB"] = (34.4, 135.2),
        ["RPLL"] = (14.5, 121.0), ["YSSY"] = (-33.9, 151.2), ["YMML"] = (-37.7, 144.8), ["YBBN"] = (-27.4, 153.1), ["YPPH"] = (-31.9, 116.0),
        ["NZAA"] = (-37.0, 174.8), ["NZCH"] = (-43.5, 172.5), ["PHNL"] = (21.3, -157.9),
        // The Americas
        ["KJFK"] = (40.6, -73.8), ["KEWR"] = (40.7, -74.2), ["KLGA"] = (40.8, -73.9), ["KBOS"] = (42.4, -71.0), ["KPHL"] = (39.9, -75.2),
        ["KIAD"] = (38.9, -77.5), ["KDCA"] = (38.9, -77.0), ["KATL"] = (33.6, -84.4), ["KMIA"] = (25.8, -80.3), ["KMCO"] = (28.4, -81.3),
        ["KCLT"] = (35.2, -80.9), ["KORD"] = (42.0, -87.9), ["KDTW"] = (42.2, -83.4), ["KMSP"] = (44.9, -93.2), ["KDFW"] = (32.9, -97.0),
        ["KIAH"] = (30.0, -95.3), ["KDEN"] = (39.9, -104.7), ["KPHX"] = (33.4, -112.0), ["KLAS"] = (36.1, -115.2), ["KLAX"] = (33.9, -118.4),
        ["KSFO"] = (37.6, -122.4), ["KSEA"] = (47.4, -122.3), ["KSLC"] = (40.8, -112.0), ["PANC"] = (61.2, -150.0), ["CYYZ"] = (43.7, -79.6),
        ["CYUL"] = (45.5, -73.7), ["CYVR"] = (49.2, -123.2), ["CYYC"] = (51.1, -114.0), ["MMMX"] = (19.4, -99.1), ["MMUN"] = (21.0, -86.9),
        ["MPTO"] = (9.1, -79.4), ["TJSJ"] = (18.4, -66.0), ["SKBO"] = (4.7, -74.1), ["SPJC"] = (-12.0, -77.1), ["SCEL"] = (-33.4, -70.8),
        ["SAEZ"] = (-34.8, -58.5), ["SBGR"] = (-23.4, -46.5), ["SBGL"] = (-22.8, -43.2),
    };
}
