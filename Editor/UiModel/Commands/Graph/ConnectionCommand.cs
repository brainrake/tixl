#nullable enable
using T3.Core.Operator;

namespace T3.Editor.UiModel.Commands.Graph;

internal sealed class AddConnectionCommand(Symbol symbol, Symbol.Connection connection, int multiInputIndex)
    : ConnectionCommand(symbol.Id, new ConnectionEdit(connection, multiInputIndex), add: true);

internal sealed class DeleteConnectionCommand(Symbol symbol, Symbol.Connection connection)
    : ConnectionCommand(symbol.Id, new ConnectionEdit(connection, null), add: false);

internal abstract class ConnectionCommand(Guid symbolId, ConnectionEdit edit, bool add) : ICommand
{
    public string Name => add ? "Add Connection" : "Delete Connection";
    public bool IsUndoable => true;
    public void Do() => Apply(add);
    public void Undo() => Apply(!add);

    private void Apply(bool connect)
    {
        if (!SymbolUiRegistry.TryGetSymbolUi(symbolId, out var ui))
        {
            Log.Warning($"Can't edit connection - symbol {symbolId} is no longer available.");
            return;
        }

        if (connect ? edit.TryAdd(ui.Symbol) : edit.TryRemove(ui.Symbol))
            ui.FlagAsModified();
    }
}
