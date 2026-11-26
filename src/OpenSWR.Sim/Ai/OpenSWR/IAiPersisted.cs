using System.Text.Json.Nodes;

namespace OpenSWR.Sim.Ai;

/// <summary>A part of the OpenSWR computer opponent that keeps state in the controller's save.</summary>
internal interface IAiPersisted
{
    /// <summary>Writes the part's keys into the controller's save object.</summary>
    void Save(JsonObject json);

    /// <summary>Reads the part's keys back from the controller's save object.</summary>
    void Load(GameState game, JsonObject json);
}
