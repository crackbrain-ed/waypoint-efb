namespace Microsoft.FlightSimulator.SimConnect
{
    /// <summary>A stand-in that bears the real one's name, for the planted writer. It does nothing.</summary>
    internal sealed class SimConnect
    {
        public void RequestSystemState() { }
        public void SetDataOnSimObject() { }
        public void TransmitClientEvent() { }
    }
}

namespace WayPoint.Tests.Plugins
{
    /// <summary>Never run: what the look at the built program must catch, whatever the object is called.</summary>
    internal static class PlantedSimWriter
    {
        public static Action Writes(Microsoft.FlightSimulator.SimConnect.SimConnect link)
        {
            link.RequestSystemState();
            var other = link;
            other.SetDataOnSimObject();
            return other.TransmitClientEvent;
        }
    }
}
