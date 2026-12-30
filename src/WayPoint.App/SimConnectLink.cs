using System.Runtime.InteropServices;
using Microsoft.FlightSimulator.SimConnect;
using WayPoint.Core.Sim;

namespace WayPoint.App;

/// <summary>The only file that touches SimConnect. It reads; it never writes into the sim or sends an event.</summary>
public sealed class SimConnectLinkFactory : ISimLinkFactory
{
    public ISimLink Open(SimReadList variables)
    {
        try { return new SimConnectLink(variables); }
        catch (COMException e) { throw new SimNotRunningException(inner: e); }
    }
}

internal sealed class SimConnectLink : ISimLink
{
    private enum Id { }
    private enum Ev : uint { Pause, SimStart, SimStop, FlightLoaded }
    /// <summary>Far above the variables, which are asked for by their place in the list.</summary>
    private enum Ask : uint { Sim = 10_000, FlightLoaded, Alive }
    /// <summary>Added to a part's place for its definition, and to the number of a question about airports.</summary>
    private const uint AirportParts = 20_000, AirportAsks = 30_000;

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Number { public double Value; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
    private struct Text
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string Value;
    }

    // The rows of an airport, each in the order of its fields below.
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct HeadRow { public double Lat, Lon; public int Runways, Stands, Points, Paths, Names; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct RunwayRow { public double Lat, Lon; public float Heading, Length, Width; public int Number, Designator, Number2, Designator2; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct StandRow { public int Type, Name, Suffix; public uint Number; public float Heading, Radius, X, Z; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct PointRow { public float X, Z; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct PathRow { public int Type; public float Width; public int Start, End; public uint Name; }
    [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Ansi)] private struct NameRow { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; }

    private static readonly string[] HeadFields = ["LATITUDE", "LONGITUDE", "N_RUNWAYS", "N_TAXI_PARKINGS", "N_TAXI_POINTS", "N_TAXI_PATHS", "N_TAXI_NAMES"];

    /// <summary>By <see cref="AirportPart"/>. Each stands inside the airport, whose own fields come before it.</summary>
    private static readonly (string Name, string[] Fields)[] AirportFields =
    [
        ("AIRPORT", []),
        ("RUNWAY", ["LATITUDE", "LONGITUDE", "HEADING", "LENGTH", "WIDTH", "PRIMARY_NUMBER", "PRIMARY_DESIGNATOR", "SECONDARY_NUMBER", "SECONDARY_DESIGNATOR"]),
        ("TAXI_PARKING", ["TYPE", "NAME", "SUFFIX", "NUMBER", "HEADING", "RADIUS", "BIAS_X", "BIAS_Z"]),
        ("TAXI_POINT", ["BIAS_X", "BIAS_Z"]),
        ("TAXI_PATH", ["TYPE", "WIDTH", "START", "END", "NAME_INDEX"]),
        ("TAXI_NAME", ["NAME"]),
    ];

    /// <summary>What was sent about airports, with the number of its question; null for a definition.</summary>
    private readonly Dictionary<uint, uint?> _sentForAirports = [];
    private bool _airportsDefined;

    private readonly AutoResetEvent _signal = new(false);
    private readonly Dictionary<uint, int> _sent = [];
    private readonly SimConnect sim;
    private Action<SimLinkMessage> _deliver = _ => { };

    public SimConnectLink(SimReadList variables)
    {
        try { sim = new SimConnect("wayPoint", IntPtr.Zero, 0, _signal, 0); }
        catch { _signal.Dispose(); throw; }
        try { Subscribe(variables); }
        catch (COMException e)
        {
            Dispose();
            throw new SimLinkLostException(inner: e);
        }
    }

    private void Subscribe(SimReadList variables)
    {
        sim.OnRecvOpen += (_, d) => Send(new LinkOpened(d.szApplicationName));
        sim.OnRecvQuit += (_, _) => Send(new LinkQuit());
        sim.OnRecvException += (_, d) =>
        {
            if (_sent.TryGetValue(d.dwSendID, out var number)) Send(variables.Rejected(number));
            else if (_sentForAirports.TryGetValue(d.dwSendID, out var request)) Send(new LinkAirportRefused(request));
        };
        sim.OnRecvAirportList += (_, d) => Send(new LinkAirports(d.dwRequestID - AirportAsks,
            [.. d.rgData.Select(o => o is SIMCONNECT_DATA_FACILITY_AIRPORT a ? new AirportNear(a.Ident ?? "", a.Latitude, a.Longitude) : new("", 0, 0))], d.dwEntryNumber + 1 >= d.dwOutOf));
        sim.OnRecvFacilityData += (_, d) =>
        {
            if (Row(d.Data[0]) is { } row) Send(new LinkAirportRow(d.UserRequestId - AirportAsks, d.ItemIndex, row));
        };
        sim.OnRecvFacilityDataEnd += (_, d) => Send(new LinkAirportEnd(d.RequestId - AirportAsks));
        sim.OnRecvSimobjectData += (_, d) =>
        {
            var number = (int)d.dwRequestID;
            Send(variables.All[number].Unit is null ? variables.Text(number, ((Text)d.dwData[0]).Value) : variables.Value(number, ((Number)d.dwData[0]).Value));
        };
        sim.OnRecvEvent += (_, d) =>
        {
            if (d.uEventID == (uint)Ev.Pause) Send(new LinkPause(d.dwData));
            else if (d.uEventID == (uint)Ev.SimStart) Send(new LinkRunning(true));
            else if (d.uEventID == (uint)Ev.SimStop) Send(new LinkRunning(false));
        };
        sim.OnRecvEventFilename += (_, d) =>
        {
            if (d.uEventID == (uint)Ev.FlightLoaded) Send(new LinkFlightLoaded(IsMainMenu(d.szFileName), Initial: false));
        };
        sim.OnRecvSystemState += (_, d) =>
        {
            if (d.dwRequestID == (uint)Ask.Sim) Send(new LinkRunning(d.dwInteger != 0));
            else if (d.dwRequestID == (uint)Ask.FlightLoaded) Send(new LinkFlightLoaded(IsMainMenu(d.szString), Initial: true));
        };

        // One definition and one request for each, both with its number in the list.
        foreach (var (number, variable) in variables.ToAsk)
        {
            var id = (Id)number;
            var text = variable.Unit is null; // a text variable has no unit
            sim.AddToDataDefinition(id, variable.Name, variable.Unit, text ? SIMCONNECT_DATATYPE.STRING256 : SIMCONNECT_DATATYPE.FLOAT64,
                0.0f, SimConnect.SIMCONNECT_UNUSED);
            _sent[sim.GetLastSentPacketID()] = number;
            if (text) sim.RegisterDataDefineStruct<Text>(id);
            else sim.RegisterDataDefineStruct<Number>(id);
            sim.RequestDataOnSimObject(id, id, SimConnect.SIMCONNECT_OBJECT_ID_USER,
                variable.EveryFrame ? SIMCONNECT_PERIOD.SIM_FRAME : SIMCONNECT_PERIOD.SECOND,
                SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);
        }
        sim.SubscribeToSystemEvent(Ev.Pause, "Pause_EX1");
        sim.SubscribeToSystemEvent(Ev.SimStart, "SimStart");
        sim.SubscribeToSystemEvent(Ev.SimStop, "SimStop");
        sim.SubscribeToSystemEvent(Ev.FlightLoaded, "FlightLoaded");
        sim.RequestSystemState(Ask.Sim, "Sim");
        sim.RequestSystemState(Ask.FlightLoaded, "FlightLoaded");
    }

    // The path can hold the Windows user name: only this yes or no leaves the class.
    private static bool IsMainMenu(string? path) =>
        string.Equals(path?.Split('\\', '/')[^1], "MainMenu.flt", StringComparison.OrdinalIgnoreCase);

    private void Send(SimLinkMessage message) => _deliver(message);

    public void Pump(TimeSpan wait, Action<SimLinkMessage> deliver)
    {
        _deliver = deliver;
        if (!_signal.WaitOne(wait)) return;
        try { sim.ReceiveMessage(); }
        catch (COMException e) { throw new SimLinkLostException(inner: e); }
    }

    public void CheckAlive()
    {
        try { sim.RequestSystemState(Ask.Alive, "Sim"); }
        catch (COMException e) { throw new SimLinkLostException(inner: e); }
    }

    /// <summary>The sim's X is metres east and its Z metres north of the airport's position.</summary>
    private static object? Row(object data) => data switch
    {
        HeadRow r => new AirportHead(r.Lat, r.Lon, r.Runways, r.Stands, r.Points, r.Paths, r.Names),
        RunwayRow r => new AirportRunway(r.Lat, r.Lon, r.Heading, r.Length, r.Width, new(r.Number, r.Designator), new(r.Number2, r.Designator2)),
        StandRow r => new AirportStand(r.Type, r.Name, r.Suffix, (int)r.Number, r.Heading, r.Radius, r.X, r.Z),
        PointRow r => new TaxiPoint(r.X, r.Z),
        PathRow r => new TaxiPath(r.Type, r.Width, r.Start, r.End, (int)r.Name),
        NameRow r => r.Name ?? "",
        _ => null,
    };

    public void AskAirports(uint request)
    {
        sim.RequestFacilitiesList_EX1(SIMCONNECT_FACILITY_LIST_TYPE.AIRPORT, (Id)(AirportAsks + request));
        _sentForAirports[sim.GetLastSentPacketID()] = request;
    }

    public void AskAirport(uint request, AirportPart part, string ident)
    {
        if (!_airportsDefined) DefineAirports();
        _airportsDefined = true;
        sim.RequestFacilityData((Id)(AirportParts + (uint)part), (Id)(AirportAsks + request), ident, "");
        _sentForAirports[sim.GetLastSentPacketID()] = request;
    }

    private void DefineAirports()
    {
        for (var part = 0; part < AirportFields.Length; part++)
        {
            var (name, fields) = AirportFields[part];
            string[] own = fields.Length == 0 ? [] : [$"OPEN {name}", .. fields, $"CLOSE {name}"];
            foreach (var field in (string[])["OPEN AIRPORT", .. HeadFields, .. own, "CLOSE AIRPORT"])
            {
                sim.AddToFacilityDefinition((Id)(AirportParts + part), field);
                _sentForAirports[sim.GetLastSentPacketID()] = null;
            }
        }
        sim.RegisterFacilityDataDefineStruct<HeadRow>(SIMCONNECT_FACILITY_DATA_TYPE.AIRPORT);
        sim.RegisterFacilityDataDefineStruct<RunwayRow>(SIMCONNECT_FACILITY_DATA_TYPE.RUNWAY);
        sim.RegisterFacilityDataDefineStruct<StandRow>(SIMCONNECT_FACILITY_DATA_TYPE.TAXI_PARKING);
        sim.RegisterFacilityDataDefineStruct<PointRow>(SIMCONNECT_FACILITY_DATA_TYPE.TAXI_POINT);
        sim.RegisterFacilityDataDefineStruct<PathRow>(SIMCONNECT_FACILITY_DATA_TYPE.TAXI_PATH);
        sim.RegisterFacilityDataDefineStruct<NameRow>(SIMCONNECT_FACILITY_DATA_TYPE.TAXI_NAME);
    }

    public void Dispose()
    {
        sim.Dispose();
        _signal.Dispose();
    }
}
