using WayPoint.Core.Sim;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>What a plugin's own variables read at one sample, by the plugin's own names for them. Another's are not to be had from it.</summary>
public sealed class OwnValues
{
    private readonly string _plugin;
    private readonly SimSample _sample;

    internal OwnValues(string plugin, SimSample sample) => (_plugin, _sample) = (plugin, sample);

    /// <summary>A variable that counts or numbers something; null when it was not read. One that is absent in the sim may read 0.</summary>
    public int? Whole(string key) => _sample.Whole($"{_plugin}.{key}");
}
