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

    public void Do() => TryDo();

    internal bool TryDo()
    {
        _removedSlots.Clear();
        if (!SymbolUiRegistry.TryGetSymbolUi(symbolId, out var symbolUi))
        {
            Log.Warning($"Can't remove inputs/outputs - symbol {symbolId} is no longer available.");
            return false;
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
        var internalWires = _removedConnections[symbolId] = [];
        foreach (var con in symbol.Connections)
        {
            var willBePruned = (con.IsConnectedToSymbolInput && inputIds.Contains(con.SourceSlotId))
                               || (con.IsConnectedToSymbolOutput && outputIds.Contains(con.TargetSlotId));
            if (willBePruned && ConnectionEdit.Capture(symbol, con) is { } wire)
                internalWires.Add(wire);
        }

        // Scan each parent once: one wire can connect two children of this symbol.
        var children = symbol.ChildrenCreatedFromMe;
        foreach (var child in children.Values)
        {
            if (child.Parent is not { } parent || _removedConnections.ContainsKey(parent.Id))
                continue;

            var wires = _removedConnections[parent.Id] = [];
            foreach (var con in parent.Connections)
            {
                var willBePruned = outputIds.Contains(con.SourceSlotId) && children.ContainsKey(con.SourceParentOrChildId)
                                   || inputIds.Contains(con.TargetSlotId) && children.ContainsKey(con.TargetParentOrChildId);
                if (willBePruned && ConnectionEdit.Capture(parent, con) is { } wire)
                    wires.Add(wire);
            }
        }

        return InputsAndOutputs.RemoveInputsAndOutputsFromSymbol(inputIds, outputIds, symbol, removedSlots: _removedSlots);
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
        foreach (var (ownerId, wires) in _removedConnections)
        {
            if (wires.Count == 0)
                continue;
            if (!SymbolUiRegistry.TryGetSymbolUi(ownerId, out var owner))
            {
                Log.Warning($"Can't restore connections - symbol {ownerId} is no longer available.");
                continue;
            }

            var restored = false;
            foreach (var wire in wires)
                restored |= wire.TryAdd(owner.Symbol);
            if (restored && ownerId != symbolId)
                owner.FlagAsModified();
        }

        symbolUi.FlagAsModified();
    }

    private readonly Dictionary<Guid, (JToken Settings, InputValue? DefaultValue)> _inputs = [];
    private readonly Dictionary<Guid, Vector2> _outputs = [];
    private readonly List<InputsAndOutputs.RemovedSlot> _removedSlots = [];
    private readonly Dictionary<Guid, List<ConnectionEdit>> _removedConnections = [];
}
