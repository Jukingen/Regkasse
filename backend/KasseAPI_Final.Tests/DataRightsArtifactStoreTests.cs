using KasseAPI_Final.Services.DataRights;
using Microsoft.Extensions.Hosting;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class DataRightsArtifactStoreTests
{
    [Fact]
    public async Task SaveReadDelete_RoundTripsZipBytes()
    {
        var root = CreateRoot();
        try
        {
            var store = CreateStore(root);
            var tenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
            var requestId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
            var bytes = "zip-payload"u8.ToArray();

            var relative = await store.SaveExportAsync(tenantId, requestId, bytes);
            Assert.Contains(requestId.ToString("N"), relative, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(bytes, await store.ReadAsync(relative));

            store.TryDelete(relative);
            Assert.Null(await store.ReadAsync(relative));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ReadAsync_MissingFile_ReturnsNull()
    {
        var root = CreateRoot();
        try
        {
            var store = CreateStore(root);
            Assert.Null(await store.ReadAsync("missing/file.zip"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void GetAbsolutePath_RejectsDirectoryTraversal()
    {
        var root = CreateRoot();
        try
        {
            var store = CreateStore(root);
            var ex = Assert.Throws<InvalidOperationException>(() => store.GetAbsolutePath("../secret.zip"));
            Assert.Contains("Invalid artifact path", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TryDelete_IgnoresBlankAndTraversal()
    {
        var root = CreateRoot();
        try
        {
            var store = CreateStore(root);
            store.TryDelete(null);
            store.TryDelete("  ");
            store.TryDelete("../outside.zip");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "regkasse-artifacts-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static DataRightsArtifactStore CreateStore(string contentRoot)
    {
        var env = new Mock<IHostEnvironment>();
        env.SetupGet(e => e.ContentRootPath).Returns(contentRoot);
        return new DataRightsArtifactStore(env.Object);
    }
}
