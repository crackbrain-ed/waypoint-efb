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

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Number { public double Value; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
    private struct Text
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string Value;
    }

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
        };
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

    public void Dispose()
    {
        sim.Dispose();
        _signal.Dispose();
    }
}
