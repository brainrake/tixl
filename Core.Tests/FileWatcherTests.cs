using System.Diagnostics.CodeAnalysis;
using T3.Core.Resource;
using Xunit;

namespace Core.Tests;

public sealed class FileWatcherTests : IDisposable
{
    [Fact]
    public void ExternalFileReloadsBeforeAndAfterRename()
    {
        var path = Path.Combine(_folder, "before.txt");
        var renamed = Path.Combine(_folder, "after.txt");
        File.WriteAllText(path, "one");
        using var resource = new Resource<string>(path, null, ReadText);
        Assert.Equal("one", resource.Value);
        Assert.True(FileResource.TryGetFileResource(path, null, out var file));

        File.WriteAllText(path, "two");
        PumpUntil(() => resource.Value == "two");
        File.Move(path, renamed);
        PumpUntil(() => file.FileInfo?.FullName == renamed);
        Assert.Equal("two", resource.Value);
        File.WriteAllText(renamed, "three");
        PumpUntil(() => resource.Value == "three");
    }

    [Fact]
    public void ExternalWatcherIsSharedUntilLastRelease()
    {
        var a = Path.Combine(_folder, "a.txt");
        var b = Path.Combine(_folder, "b.txt");
        File.WriteAllText(a, "one");
        File.WriteAllText(b, "two");
        using var first = new Resource<string>(a, null, ReadText);
        var watcher = ResourcePackageManager.GetOrCreateWatcher(a);
        Assert.NotNull(watcher);
        Assert.False(watcher.CanWatch(Path.Combine(_folder, "nested", "child.txt")));
        using var second = new Resource<string>(b, null, ReadText);
        first.Dispose();
        Assert.Same(watcher, ResourcePackageManager.GetOrCreateWatcher(b));
        second.Dispose();
        using var next = ResourcePackageManager.GetOrCreateWatcher(a);
        Assert.NotSame(watcher, next);
    }

    [Fact]
    public void PackageWatcherCoversDescendantsButNotSiblings()
    {
        using var watcher = new ResourceFileWatcher(_folder);
        Assert.Same(watcher, ResourcePackageManager.GetOrCreateWatcher(Path.Combine(_folder, "nested", "child.txt")));
        Assert.False(watcher.CanWatch(Path.Combine(_folder + "-sibling", "child.txt")));
    }

    [Fact]
    public void OnlyPackageWatchersCreateMissingFolders()
    {
        var missing = Path.Combine(_folder, "missing");
        Assert.Null(ResourcePackageManager.GetOrCreateWatcher(Path.Combine(missing, "file.txt")));
        Assert.False(Directory.Exists(missing));
        using var watcher = new ResourceFileWatcher(missing);
        Assert.True(Directory.Exists(missing));
    }

    private static bool ReadText(FileResource file, string? current, [NotNullWhen(true)] out string? value,
                                 [NotNullWhen(false)] out string? error)
    {
        value = File.ReadAllText(file.AbsolutePath);
        error = null;
        return true;
    }

    private static void PumpUntil(Func<bool> condition)
    {
        Assert.True(SpinWait.SpinUntil(() =>
                                      {
                                          Thread.Sleep(25);
                                          ResourcePackageManager.RaiseFileWatchingEvents();
                                          return condition();
                                      }, 4000));
    }

    public void Dispose() => Directory.Delete(_folder, true);

    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;
}
