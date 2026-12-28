#nullable enable
using System;
using T3.Core.Operator;

namespace T3.Editor.UiModel.Commands.Graph;

/// <summary>Tracks one wire through removal and reinsertion, even when other rows move.</summary>
internal sealed class ConnectionEdit(Symbol.Connection connection, int? insertionIndex)
{
    public static ConnectionEdit? Capture(Symbol owner, Symbol.Connection wire)
        => owner.TryGetMultiInputIndexFor(wire, out var index)
               ? new ConnectionEdit(wire, index) { _wasMultiInput = owner.IsTargetMultiInput(wire) }
               : null;

    public bool TryRemove(Symbol symbol)
    {
        if (_insertionIndex != null)
            return false;

        var index = 0;
        _previous = _next = null;
        foreach (var current in symbol.Connections)
        {
            if (!SameInput(current))
                continue;
            if (_insertionIndex.HasValue)
            {
                _next = current;
                break;
            }

            // Equal endpoints can belong to a different occurrence.
            if (ReferenceEquals(current, connection))
            {
                _insertionIndex = index;
                continue;
            }

            _previous = current;
            index++;
        }

        if (!_insertionIndex.HasValue)
            return false;

        _wasMultiInput = symbol.IsTargetMultiInput(connection);
        symbol.RemoveConnection(connection, index);
        if (_replaced != null && HasEndpoints(symbol, _replaced))
            symbol.AddConnection(_replaced);
        return true;
    }

    public bool TryAdd(Symbol symbol)
    {
        if (_insertionIndex is not { } index || index < 0 || !HasEndpoints(symbol, connection))
            return false;

        var multi = symbol.IsTargetMultiInput(connection);
        if (_wasMultiInput.HasValue && _wasMultiInput != multi)
            return false;

        var count = 0;
        int? anchoredIndex = null;
        Symbol.Connection? occupant = null;
        foreach (var current in symbol.Connections)
        {
            if (!SameInput(current))
                continue;
            if (ReferenceEquals(current, connection))
                return false;
            if (ReferenceEquals(current, _previous))
                anchoredIndex ??= count + 1;
            if (ReferenceEquals(current, _next))
                anchoredIndex = count;
            occupant = current;
            count++;
        }

        if (!_wasMultiInput.HasValue && index > count)
            return false;
        if (!multi)
        {
            // Only an initial add can displace an unrelated wire.
            if (_wasMultiInput.HasValue && !ReferenceEquals(occupant, _replaced))
                return false;
            _replaced = occupant;
        }

        symbol.AddConnection(connection, anchoredIndex ?? Math.Min(index, count));
        _insertionIndex = null;
        return true;
    }

    private bool SameInput(Symbol.Connection wire) => wire.IsTargetOf(connection.TargetParentOrChildId, connection.TargetSlotId);

    private static bool HasEndpoints(Symbol symbol, Symbol.Connection wire)
    {
        var sourceExists = wire.IsConnectedToSymbolInput
                               ? symbol.InputDefinitions.Exists(input => input.Id == wire.SourceSlotId)
                               : symbol.Children.TryGetValue(wire.SourceParentOrChildId, out var source) && source.Outputs.ContainsKey(wire.SourceSlotId);
        if (!sourceExists)
            return false;

        return wire.IsConnectedToSymbolOutput
                   ? symbol.OutputDefinitions.Exists(output => output.Id == wire.TargetSlotId)
                   : symbol.Children.TryGetValue(wire.TargetParentOrChildId, out var target) && target.Inputs.ContainsKey(wire.TargetSlotId);
    }

    private int? _insertionIndex = insertionIndex;
    private bool? _wasMultiInput;
    private Symbol.Connection? _previous;
    private Symbol.Connection? _next;
    private Symbol.Connection? _replaced;
}
