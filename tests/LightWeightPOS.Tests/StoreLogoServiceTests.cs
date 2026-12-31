using LightWeightPOS.Application.Settings;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;

namespace LightWeightPOS.Tests;

public sealed class StoreLogoServiceTests : IDisposable
{
    private sealed class TestWebRoot : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "LightWeightPOS.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private readonly string _webRoot;
    private readonly ApplicationDbContext _db;
    private readonly TestWebRoot _env;
    private readonly FixedTimeProvider _clock = new(new DateTimeOffset(2026, 12, 31, 3, 0, 0, TimeSpan.Zero));
    private readonly StoreLogoService _service;

    public StoreLogoServiceTests()
    {
        _webRoot = Path.Combine(Path.GetTempPath(), "lwpos-logo-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_webRoot);
        _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"logo-{Guid.NewGuid()}")
            .Options);
        _env = new TestWebRoot { WebRootPath = _webRoot };
        _service = new StoreLogoService(_db, _env, _clock, NullLogger<StoreLogoService>.Instance);
    }

    private static FormFile File(byte[] bytes, string fileName, string contentType)
    {
        var stream = new MemoryStream(bytes);
        return new FormFile(stream, 0, bytes.Length, "LogoFile", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType
        };
    }

    [Fact]
    public async Task Upload_StoresFileAndPath_ReplacesOldFile_AndRemoveDeletesIt()
    {
        var firstBytes = new byte[] { 1, 2, 3, 4 };
        var first = await _service.UploadAsync(File(firstBytes, "logo.png", "image/png"));

        Assert.True(first.Succeeded);
        var firstPath = Assert.IsType<string>(first.Value);
        Assert.StartsWith("images/brand/store-logo-", firstPath);
        Assert.EndsWith(".png", firstPath);
        var firstAbsolute = Path.Combine(_webRoot, firstPath);
        Assert.True(System.IO.File.Exists(firstAbsolute));
        Assert.Equal(firstBytes, await System.IO.File.ReadAllBytesAsync(firstAbsolute));
        Assert.Equal(firstPath, (await _db.StoreSettings.SingleAsync()).LogoPath);

        var secondBytes = new byte[] { 9, 8, 7 };
        var second = await _service.UploadAsync(File(secondBytes, "logo.JPG", "image/jpeg"));

        Assert.True(second.Succeeded);
        var secondPath = Assert.IsType<string>(second.Value);
        Assert.NotEqual(firstPath, secondPath);
        Assert.EndsWith(".jpg", secondPath);
        Assert.False(System.IO.File.Exists(firstAbsolute));
        Assert.True(System.IO.File.Exists(Path.Combine(_webRoot, secondPath)));
        Assert.Equal(secondPath, (await _db.StoreSettings.SingleAsync()).LogoPath);

        var removed = await _service.RemoveAsync();

        Assert.True(removed.Succeeded);
        Assert.False(System.IO.File.Exists(Path.Combine(_webRoot, secondPath)));
        Assert.Null((await _db.StoreSettings.SingleAsync()).LogoPath);

        // Removing again is a harmless no-op.
        Assert.True((await _service.RemoveAsync()).Succeeded);
    }

    [Theory]
    [InlineData("text/plain", "logo.png")]
    [InlineData("image/png", "logo.exe")]
    [InlineData("image/svg+xml", "logo.svg")]
    public async Task Upload_RejectsUnsupportedTypeOrExtension(string contentType, string fileName)
    {
        var result = await _service.UploadAsync(File(new byte[] { 1, 2, 3 }, fileName, contentType));

        Assert.False(result.Succeeded);
        Assert.Contains("LogoFile", result.Errors.Keys);
        Assert.Empty(await _db.StoreSettings.ToListAsync());
        Assert.Empty(Directory.GetFiles(_webRoot, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Upload_RejectsEmptyAndOversizedFiles()
    {
        var empty = await _service.UploadAsync(File([], "logo.png", "image/png"));
        Assert.False(empty.Succeeded);
        Assert.Contains("LogoFile", empty.Errors.Keys);

        var oversizedBytes = new byte[(2 * 1024 * 1024) + 1];
        var oversized = await _service.UploadAsync(File(oversizedBytes, "logo.png", "image/png"));
        Assert.False(oversized.Succeeded);
        Assert.Contains("LogoFile", oversized.Errors.Keys);

        var missing = await _service.UploadAsync(null);
        Assert.False(missing.Succeeded);
        Assert.Contains("LogoFile", missing.Errors.Keys);
    }

    public void Dispose()
    {
        _db.Dispose();
        try
        {
            if (Directory.Exists(_webRoot))
            {
                Directory.Delete(_webRoot, recursive: true);
            }
        }
        catch
        {
            // Best-effort temp cleanup.
        }
    }
}
