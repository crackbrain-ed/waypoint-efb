using System.Runtime.InteropServices;

namespace Microsoft.FlightSimulator.SimConnect;

// Only what src/WayPoint.App/SimConnectLink.cs uses, under the names it uses.
public sealed class SimConnect : IDisposable
{
    public const uint SIMCONNECT_UNUSED = uint.MaxValue;
    public const uint SIMCONNECT_OBJECT_ID_USER = 0;

    // The real constructor throws this type too when no sim runs.
    public SimConnect(string name, IntPtr window, uint message, WaitHandle signal, uint configuration) =>
        throw new COMException("No sim: this is the stand-in for SimConnect.", unchecked((int)0x80004005));

    public delegate void Received<T>(SimConnect sender, T data);

    public event Received<SIMCONNECT_RECV_OPEN> OnRecvOpen { add { } remove { } }
    public event Received<SIMCONNECT_RECV> OnRecvQuit { add { } remove { } }
    public event Received<SIMCONNECT_RECV_EXCEPTION> OnRecvException { add { } remove { } }
    public event Received<SIMCONNECT_RECV_SIMOBJECT_DATA> OnRecvSimobjectData { add { } remove { } }
    public event Received<SIMCONNECT_RECV_EVENT> OnRecvEvent { add { } remove { } }
    public event Received<SIMCONNECT_RECV_EVENT_FILENAME> OnRecvEventFilename { add { } remove { } }
    public event Received<SIMCONNECT_RECV_SYSTEM_STATE> OnRecvSystemState { add { } remove { } }
    public event Received<SIMCONNECT_RECV_AIRPORT_LIST> OnRecvAirportList { add { } remove { } }
    public event Received<SIMCONNECT_RECV_FACILITY_DATA> OnRecvFacilityData { add { } remove { } }
    public event Received<SIMCONNECT_RECV_FACILITY_DATA_END> OnRecvFacilityDataEnd { add { } remove { } }

    public void AddToDataDefinition(Enum definition, string variable, string unit, SIMCONNECT_DATATYPE type, float epsilon, uint datum) { }
    public void RegisterDataDefineStruct<T>(Enum definition) { }
    public void RequestDataOnSimObject(Enum request, Enum definition, uint simObject, SIMCONNECT_PERIOD period,
        SIMCONNECT_DATA_REQUEST_FLAG flags, uint origin, uint interval, uint limit) { }
    public void SubscribeToSystemEvent(Enum id, string name) { }
    public void RequestSystemState(Enum request, string state) { }
    public void RequestFacilitiesList_EX1(SIMCONNECT_FACILITY_LIST_TYPE type, Enum request) { }
    public void AddToFacilityDefinition(Enum definition, string field) { }
    public void RegisterFacilityDataDefineStruct<T>(SIMCONNECT_FACILITY_DATA_TYPE type) { }
    public void RequestFacilityData(Enum definition, Enum request, string icao, string region) { }
    public uint GetLastSentPacketID() => 0;
    public void ReceiveMessage() { }
    public void Dispose() { }
}

// The numbers of the real library.
public enum SIMCONNECT_DATATYPE { FLOAT64 = 4, STRING256 = 9 }
public enum SIMCONNECT_PERIOD { SIM_FRAME = 3, SECOND = 4 }
public enum SIMCONNECT_DATA_REQUEST_FLAG { DEFAULT = 0 }
public enum SIMCONNECT_FACILITY_LIST_TYPE { AIRPORT = 0 }
public enum SIMCONNECT_FACILITY_DATA_TYPE { AIRPORT = 0, RUNWAY = 1, TAXI_POINT = 14, TAXI_PARKING = 15, TAXI_PATH = 16, TAXI_NAME = 17 }

public class SIMCONNECT_RECV { }

public sealed class SIMCONNECT_RECV_OPEN : SIMCONNECT_RECV { public string szApplicationName; }

public sealed class SIMCONNECT_RECV_EXCEPTION : SIMCONNECT_RECV { public uint dwSendID; }

public sealed class SIMCONNECT_RECV_SIMOBJECT_DATA : SIMCONNECT_RECV { public uint dwRequestID; public object[] dwData; }

public sealed class SIMCONNECT_RECV_EVENT : SIMCONNECT_RECV { public uint uEventID; public uint dwData; }

public sealed class SIMCONNECT_RECV_EVENT_FILENAME : SIMCONNECT_RECV { public uint uEventID; public string szFileName; }

public sealed class SIMCONNECT_RECV_SYSTEM_STATE : SIMCONNECT_RECV { public uint dwRequestID; public uint dwInteger; public string szString; }

public sealed class SIMCONNECT_DATA_FACILITY_AIRPORT { public string Ident; public double Latitude; public double Longitude; }
public sealed class SIMCONNECT_RECV_AIRPORT_LIST : SIMCONNECT_RECV { public uint dwRequestID; public uint dwEntryNumber; public uint dwOutOf; public object[] rgData; }
public sealed class SIMCONNECT_RECV_FACILITY_DATA : SIMCONNECT_RECV { public uint UserRequestId; public uint ItemIndex; public object[] Data; }
public sealed class SIMCONNECT_RECV_FACILITY_DATA_END : SIMCONNECT_RECV { public uint RequestId; }
