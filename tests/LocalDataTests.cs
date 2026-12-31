using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using Xunit;

namespace SeeMe.Tests;

public sealed class LocalDataTests : IDisposable
{
    readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("see-me-tests-");
    readonly byte[] expected = [10, 20, 30, 40];

    sealed class Source(byte[] bytes) : HttpMessageHandler
    {
        public int Requests { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
        }
    }

    Model Model => new("model.bin", "https://example.invalid/file", expected.Length,
        Convert.ToHexString(SHA256.HashData(expected)));

    [Fact]
    public async Task VerifiedCacheWorksOfflineAndSameLengthCorruptionIsRepaired()
    {
        var source = new Source(expected);
        using var client = new HttpClient(source);
        var store = new ModelStore(folder.FullName, client);
        var path = await store.EnsureAsync(Model, default);
        Assert.Equal(path, await store.EnsureAsync(Model, default));
        Assert.Equal(1, source.Requests);
        File.WriteAllBytes(path, [1, 1, 1, 1]);
        await store.EnsureAsync(Model, default);
        Assert.Equal(2, source.Requests);
        Assert.Equal(expected, File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task InvalidDownloadLeavesOriginalIntact(int size)
    {
        var path = Path.Combine(folder.FullName, Model.File);
        File.WriteAllText(path, "old");
        using var client = new HttpClient(new Source(new byte[size]));
        var store = new ModelStore(folder.FullName, client);
        await Assert.ThrowsAsync<InvalidDataException>(() => store.EnsureAsync(Model, default));
        Assert.Equal("old", File.ReadAllText(path));
        Assert.Single(folder.GetFiles());
    }

    [Fact]
    public async Task CancellationLeavesNoPartialModel()
    {
        using var client = new HttpClient(new Source(expected));
        var store = new ModelStore(folder.FullName, client);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.EnsureAsync(Model, new CancellationToken(true)));
        Assert.Empty(folder.GetFiles());
    }

    [Fact]
    public void MissingOrBrokenSettingsEnableLidMuteAndKeepCaptureAndShortcutsOff()
    {
        var path = Path.Combine(folder.FullName, "settings.json");
        var initial = Preferences.Load(path);
        Assert.True(initial.MuteOnLidClose);
        Assert.False(initial.EventPhotos || initial.StartCamera || initial.MinimizeShortcut || initial.CornerClick);
        File.WriteAllText(path, "{");
        var prefs = Preferences.Load(path);
        Assert.True(prefs.MuteOnLidClose);
        Assert.False(prefs.EventPhotos || prefs.StartCamera || prefs.MinimizeShortcut || prefs.CornerClick);
        prefs.MinimizeShortcut = true;
        prefs.Save(path);
        Assert.True(Preferences.Load(path).MinimizeShortcut);
        Assert.False(Preferences.Load(path).EventPhotos);
    }

    [Fact]
    public void OlderSettingsWithoutLidMuteUseTheDefaultAndPreserveOtherOptions()
    {
        var path = Path.Combine(folder.FullName, "settings.json");
        File.WriteAllText(path, """{"StartCamera":true,"AutoMedia":false}""");
        var prefs = Preferences.Load(path);
        Assert.True(prefs.MuteOnLidClose);
        Assert.True(prefs.StartCamera);
        Assert.False(prefs.AutoMedia);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SavedLidMuteChoiceSurvivesRestart(bool enabled)
    {
        var path = Path.Combine(folder.FullName, "settings.json");
        new Preferences { MuteOnLidClose = enabled }.Save(path);
        var prefs = Preferences.Load(path);
        Assert.Equal(enabled, prefs.MuteOnLidClose);
        prefs.EventPhotos = true;
        prefs.Save(path);
        Assert.Equal(enabled, Preferences.Load(path).MuteOnLidClose);
    }

    [Fact]
    public void ModelListHasUniqueFilesAndValidChecksums()
    {
        Assert.Equal(9, Models.All.Select(m => m.File).Distinct().Count());
        Assert.All(Models.All, model =>
        {
            Assert.Equal(model.File, Path.GetFileName(model.File));
            Assert.Equal("https", new Uri(model.Url).Scheme);
            Assert.Equal(32, Convert.FromHexString(model.Sha256).Length);
        });
    }

    public void Dispose() => folder.Delete(true);
}
