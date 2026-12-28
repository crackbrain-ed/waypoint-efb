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

    public void AddToDataDefinition(Enum definition, string variable, string unit, SIMCONNECT_DATATYPE type, float epsilon, uint datum) { }
    public void RegisterDataDefineStruct<T>(Enum definition) { }
    public void RequestDataOnSimObject(Enum request, Enum definition, uint simObject, SIMCONNECT_PERIOD period,
        SIMCONNECT_DATA_REQUEST_FLAG flags, uint origin, uint interval, uint limit) { }
    public void SubscribeToSystemEvent(Enum id, string name) { }
    public void RequestSystemState(Enum request, string state) { }
    public uint GetLastSentPacketID() => 0;
    public void ReceiveMessage() { }
    public void Dispose() { }
}

// The numbers of the real library.
public enum SIMCONNECT_DATATYPE { FLOAT64 = 4, STRING256 = 9 }
public enum SIMCONNECT_PERIOD { SIM_FRAME = 3, SECOND = 4 }
public enum SIMCONNECT_DATA_REQUEST_FLAG { DEFAULT = 0 }

public class SIMCONNECT_RECV { }

public sealed class SIMCONNECT_RECV_OPEN : SIMCONNECT_RECV { public string szApplicationName; }

public sealed class SIMCONNECT_RECV_EXCEPTION : SIMCONNECT_RECV { public uint dwSendID; }

public sealed class SIMCONNECT_RECV_SIMOBJECT_DATA : SIMCONNECT_RECV { public uint dwRequestID; public object[] dwData; }

public sealed class SIMCONNECT_RECV_EVENT : SIMCONNECT_RECV { public uint uEventID; public uint dwData; }

public sealed class SIMCONNECT_RECV_EVENT_FILENAME : SIMCONNECT_RECV { public uint uEventID; public string szFileName; }

public sealed class SIMCONNECT_RECV_SYSTEM_STATE : SIMCONNECT_RECV { public uint dwRequestID; public uint dwInteger; public string szString; }
