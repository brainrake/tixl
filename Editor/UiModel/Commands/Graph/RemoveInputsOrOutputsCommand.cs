#nullable enable
using Newtonsoft.Json.Linq;
using T3.Core.Operator;
using T3.Core.Operator.Slots;
using T3.Editor.UiModel.Modification;

namespace T3.Editor.UiModel.Commands.Graph;

/// <summary>
/// Removes inputs and/or outputs from an editable operator. Removing a slot recompiles the operator
/// (which also prunes the connections that referenced it). Undo re-adds the slots with their original
/// ids, positions, input settings, default values, and connections.
/// </summary>
/// <remarks>
/// Connections are captured in <see cref="Do"/> rather than the constructor: when this runs inside a
/// macro alongside a child deletion, the child command removes its own connections first, so capturing
/// here avoids double-restoring a connection that both commands touched.
/// </remarks>
internal sealed class RemoveInputsOrOutputsCommand(Guid symbolId, Guid[] inputIds, Guid[] outputIds) : ICommand
{
    public string Name => "Remove Inputs/Outputs";
    public bool IsUndoable => true;

    public void Do()
    {
        _removedSlots.Clear();
        if (!SymbolUiRegistry.TryGetSymbolUi(symbolId, out var symbolUi))
        {
            Log.Warning($"Can't remove inputs/outputs - symbol {symbolId} is no longer available.");
            return;
        }

        var symbol = symbolUi.Symbol;
        _inputs.Clear();
        foreach (var id in inputIds)
        {
            if (symbolUi.InputUis.TryGetValue(id, out var input))
                _inputs[id] = (SymbolUiJson.SerializeInputUiSettings(input), input.InputDefinition.DefaultValue?.Clone());
        }

        _outputs.Clear();
        foreach (var id in outputIds)
        {
            if (symbolUi.OutputUis.TryGetValue(id, out var output))
                _outputs[id] = output.PosOnCanvas;
        }

        _removedConnections.Clear();
        var connections = _removedConnections[symbolId] = [];
        foreach (var con in symbol.Connections)
        {
            var willBePruned = (con.IsConnectedToSymbolInput && inputIds.Contains(con.SourceSlotId))
                               || (con.IsConnectedToSymbolOutput && outputIds.Contains(con.TargetSlotId));
            if (!willBePruned)
                continue;

            connections.Add(new ConnectionEntry(con, symbol.GetMultiInputIndexFor(con)));
        }

        // Scan each parent once, in wire order, even when several children share this symbol.
        foreach (var child in symbol.ChildrenCreatedFromMe.Values)
        {
            if (child.Parent is not { } parent || _removedConnections.ContainsKey(parent.Id))
                continue;

            var parentConnections = _removedConnections[parent.Id] = [];
            foreach (var con in parent.Connections)
            {
                if (outputIds.Contains(con.SourceSlotId) && symbol.ChildrenCreatedFromMe.ContainsKey(con.SourceParentOrChildId)
                    || inputIds.Contains(con.TargetSlotId) && symbol.ChildrenCreatedFromMe.ContainsKey(con.TargetParentOrChildId))
                    parentConnections.Add(new ConnectionEntry(con, parent.GetMultiInputIndexFor(con)));
            }
        }

        InputsAndOutputs.RemoveInputsAndOutputsFromSymbol(inputIds, outputIds, symbol, removedSlots: _removedSlots);
    }

    public void Undo()
    {
        if (_removedSlots.Count == 0)
            return;

        if (!SymbolUiRegistry.TryGetSymbolUi(symbolId, out var symbolUi))
        {
            Log.Warning($"Can't restore inputs/outputs - symbol {symbolId} is no longer available.");
            return;
        }

        if (!InputsAndOutputs.RestoreSlots(symbolUi.Symbol, _removedSlots)
            || !SymbolUiRegistry.TryGetSymbolUi(symbolId, out symbolUi))
            return;

        foreach (var (id, state) in _inputs)
        {
            if (!symbolUi.InputUis.TryGetValue(id, out var input))
                continue;

            input.Read(state.Settings);
            if (state.DefaultValue != null)
                input.InputDefinition.DefaultValue = state.DefaultValue.Clone();
        }

        foreach (var (id, position) in _outputs)
        {
            if (symbolUi.OutputUis.TryGetValue(id, out var output))
                output.PosOnCanvas = position;
        }

        // Replay in original order so each saved index is valid, including repeated sources.
        foreach (var (ownerId, connections) in _removedConnections)
        {
            if (!SymbolUiRegistry.TryGetSymbolUi(ownerId, out var owner))
            {
                Log.Warning($"Can't restore connections - symbol {ownerId} is no longer available.");
                continue;
            }

            foreach (var entry in connections)
                owner.Symbol.AddConnection(entry.Connection, entry.MultiInputIndex);

            owner.FlagAsModified();
        }
    }

    private readonly Dictionary<Guid, (JToken Settings, InputValue? DefaultValue)> _inputs = [];
    private readonly Dictionary<Guid, Vector2> _outputs = [];
    private readonly List<InputsAndOutputs.RemovedSlot> _removedSlots = [];
    private readonly Dictionary<Guid, List<ConnectionEntry>> _removedConnections = [];

    private readonly record struct ConnectionEntry(Symbol.Connection Connection, int MultiInputIndex);
}
