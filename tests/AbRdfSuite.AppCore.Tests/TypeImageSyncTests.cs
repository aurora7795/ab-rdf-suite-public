using AbRdfSuite.AppCore;
using AbRdfSuite.Ariadne.Tests.Support;
using Xunit;

namespace AbRdfSuite.AppCore.Tests;

public sealed class TypeImageSyncTests : IDisposable
{
    private const string Ns = "http://example.org/ont#";
    private const string PersonIri = Ns + "Person";

    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private readonly InMemoryStoreConnector store = new();
    private readonly string folder = Path.Combine(Path.GetTempPath(), "abrdf-img-sync-" + Guid.NewGuid().ToString("N"));

    public TypeImageSyncTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        store.Dispose();
        Directory.Delete(folder, recursive: true);
    }

    private string Picture(string name, byte[]? bytes = null)
    {
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, bytes ?? Png);
        return path;
    }

    private TypeImageStore Local(string name) => new(Path.Combine(folder, name));

    private async Task<EntityCanvasViewModel> CanvasAsync(TypeImageStore images)
    {
        var editor = new SchemaEditor(store, Ns);
        if ((await editor.LoadAsync()).EntityTypes.Count == 0)
        {
            await editor.CreateEntityTypeAsync("Person", string.Empty, [new AttributeDraft(string.Empty, "name", "string")]);
        }

        var canvas = new EntityCanvasViewModel(store, Ns, images);
        await canvas.RefreshAsync();
        return canvas;
    }

    [Fact]
    public async Task A_store_timeout_while_setting_clearing_or_syncing_pictures_is_reported_not_thrown()
    {
        var canvas = new EntityCanvasViewModel(new TimingOutStore(), Ns, Local("slow"));
        var type = new EntityTypeInfo(Ns, "Person", string.Empty, []);
        canvas.Palette.Add(type);

        Assert.False(await canvas.SetTypeImageAsync(type, Picture("t.png")));
        Assert.Equal("Error: the store did not answer in time.", canvas.Status);

        await canvas.ClearTypeImageAsync(type);
        Assert.Contains("did not answer", canvas.Status, StringComparison.Ordinal);

        await canvas.RefreshAsync();
        Assert.False(string.IsNullOrEmpty(canvas.Status));
    }

    private sealed class TimingOutStore : AbRdfSuite.Ariadne.Connectors.IStoreConnector
    {
        public Uri? DefaultGraph => null;

        public Task<AbRdfSuite.Ariadne.Connectors.QueryResult> QueryAsync(string sparqlQuery, CancellationToken cancellationToken = default) =>
            Task.FromException<AbRdfSuite.Ariadne.Connectors.QueryResult>(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"));

        public Task UpdateAsync(string sparqlUpdate, CancellationToken cancellationToken = default) =>
            Task.FromException(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"));
    }

    [Fact]
    public async Task A_picture_set_on_one_computer_appears_on_another_that_uses_the_same_store()
    {
        var first = Local("first");
        var canvas = await CanvasAsync(first);
        Assert.True(await canvas.SetTypeImageAsync(canvas.Palette.Single(), Picture("a.png")), canvas.Status);
        Assert.NotNull(first.Get(PersonIri));

        var second = Local("second");
        Assert.Null(second.Get(PersonIri));
        var other = await CanvasAsync(second);

        Assert.Equal(Png, File.ReadAllBytes(second.Get(PersonIri)!));
        Assert.Contains("1 fetched", other.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Replacing_and_clearing_a_picture_changes_the_store_too()
    {
        var first = Local("first");
        var canvas = await CanvasAsync(first);
        var type = canvas.Palette.Single();
        var other = Png.Concat(new byte[] { 1, 2, 3 }).ToArray();
        await canvas.SetTypeImageAsync(type, Picture("a.png"));
        await canvas.SetTypeImageAsync(type, Picture("b.jpg", other));

        var second = Local("second");
        await CanvasAsync(second);
        Assert.EndsWith(".jpg", second.Get(PersonIri), StringComparison.Ordinal);
        Assert.Equal(other, File.ReadAllBytes(second.Get(PersonIri)!));

        await canvas.ClearTypeImageAsync(type);
        Assert.Null(first.Get(PersonIri));
        var third = Local("third");
        await CanvasAsync(third);
        Assert.Null(third.Get(PersonIri));
    }

    [Fact]
    public async Task Pictures_that_exist_only_on_this_computer_are_sent_to_the_store_when_the_canvas_refreshes()
    {
        var first = Local("first");
        first.Set(PersonIri, Picture("a.png"));
        var canvas = await CanvasAsync(first);
        Assert.Contains("1 sent", canvas.Status, StringComparison.Ordinal);

        var second = Local("second");
        await CanvasAsync(second);
        Assert.Equal(Png, File.ReadAllBytes(second.Get(PersonIri)!));
    }

    [Fact]
    public async Task A_picture_that_is_too_large_or_not_a_picture_is_refused_and_nothing_changes()
    {
        var first = Local("first");
        var canvas = await CanvasAsync(first);
        var type = canvas.Palette.Single();

        Assert.False(await canvas.SetTypeImageAsync(type, Picture("big.png", new byte[TypeImageSync.MaximumBytes + 1])));
        Assert.Contains("smaller", canvas.Status, StringComparison.Ordinal);
        Assert.False(await canvas.SetTypeImageAsync(type, Picture("notes.txt")));
        Assert.StartsWith("Error: ", canvas.Status, StringComparison.Ordinal);
        Assert.Null(first.Get(PersonIri));
    }

    [Fact]
    public async Task The_store_wins_when_local_and_stored_pictures_differ()
    {
        var first = Local("first");
        var canvas = await CanvasAsync(first);
        await canvas.SetTypeImageAsync(canvas.Palette.Single(), Picture("a.png"));
        var second = Local("second");
        second.Set(PersonIri, Picture("c.png", [9, 9, 9]));

        var (fetched, sent) = await TypeImageSync.SyncAsync(store, second, [PersonIri]);

        Assert.Equal((1, 0), (fetched, sent));
        Assert.Equal(Png, File.ReadAllBytes(second.Get(PersonIri)!));
    }
}
