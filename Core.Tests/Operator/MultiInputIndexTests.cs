using T3.Core.Operator;
using Xunit;

namespace Core.Tests.Operator;

public sealed class MultiInputIndexTests
{
    [Fact]
    public void DisconnectingRepeatedSourceLeavesOtherSourcesInPlace()
    {
        using var symbol = new Symbol(typeof(object), Guid.NewGuid(), null);
        var target = Guid.NewGuid();
        var slot = Guid.NewGuid();
        var first = new Symbol.Connection(Guid.NewGuid(), Guid.NewGuid(), target, slot);
        var middle = new Symbol.Connection(Guid.NewGuid(), Guid.NewGuid(), target, slot);
        var last = first.Clone();
        var unrelated = new Symbol.Connection(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), slot);
        symbol.Connections.AddRange([first, unrelated, middle, last]);

        var indices = new[] { symbol.GetMultiInputIndexFor(first), symbol.GetMultiInputIndexFor(last) };
        symbol.RemoveConnection(last, indices[1]);
        symbol.RemoveConnection(first, indices[0]);

        Assert.Equal([unrelated, middle], symbol.Connections);
    }

    [Fact]
    public void RemovingChildOutputKeepsOtherLayersInTheParent()
    {
        using var parent = new Symbol(typeof(object), Guid.NewGuid(), null);
        using var symbol = new Symbol(typeof(object), Guid.NewGuid(), null);
        var output = new Symbol.OutputDefinition { Id = Guid.NewGuid(), ValueType = typeof(float) };
        symbol.OutputDefinitions.Add(output);
        var child = new Symbol.Child(symbol, Guid.NewGuid(), parent, null, false, new object());
        var first = new Symbol.Connection(Guid.NewGuid(), output.Id, Guid.NewGuid(), Guid.NewGuid());
        var removed = new Symbol.Connection(child.Id, output.Id, first.TargetParentOrChildId, first.TargetSlotId);
        var middle = new Symbol.Connection(Guid.NewGuid(), Guid.NewGuid(), first.TargetParentOrChildId, first.TargetSlotId);
        parent.Connections.AddRange([first, removed, middle, removed.Clone()]);

        child.UpdateIOAndConnections(new Symbol.SlotChangeInfo([], [output], [], []));

        Assert.Equal([first, middle], parent.Connections);
    }
}
