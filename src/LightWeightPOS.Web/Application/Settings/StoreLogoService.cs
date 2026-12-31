using LightWeightPOS.Application.Common;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LightWeightPOS.Application.Settings;

/// <summary>
/// Handles the optional store logo shown on receipts and in the sidebar.
/// Files are stored under wwwroot/images/brand/ with unique names.
/// </summary>
public sealed class StoreLogoService
{
    private const long MaxFileSizeBytes = 2 * 1024 * 1024; // 2MB
    private static readonly string[] AllowedContentTypes = ["image/jpeg", "image/png", "image/webp", "image/gif"];
    private static readonly string[] AllowedExtensions = [".jpg", ".jpeg", ".png", ".webp", ".gif"];

    private readonly ApplicationDbContext _db;
    private readonly IWebHostEnvironment _env;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<StoreLogoService> _logger;

    public StoreLogoService(
        ApplicationDbContext db,
        IWebHostEnvironment env,
        TimeProvider timeProvider,
        ILogger<StoreLogoService> logger)
    {
        _db = db;
        _env = env;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<OperationResult<string>> UploadAsync(IFormFile? file, CancellationToken cancellationToken = default)
    {
        if (file is null || file.Length == 0)
        {
            return OperationResult<string>.Failure("LogoFile", "Choose a logo image to upload.");
        }

        if (file.Length > MaxFileSizeBytes)
        {
            return OperationResult<string>.Failure("LogoFile", "Logo file size must not exceed 2 MB.");
        }

        var contentType = file.ContentType?.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(contentType) || !AllowedContentTypes.Contains(contentType))
        {
            return OperationResult<string>.Failure("LogoFile", "Only JPEG, PNG, WebP and GIF images are allowed.");
        }

        var extension = Path.GetExtension(file.FileName)?.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
        {
            return OperationResult<string>.Failure("LogoFile", "Invalid file extension. Use .jpg, .jpeg, .png, .webp or .gif.");
        }

        var settings = await GetOrCreateSettingsAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(settings.LogoPath))
        {
            DeletePhysicalFile(settings.LogoPath);
        }

        var fileName = $"store-logo-{Guid.NewGuid():N}{extension}";
        var relativePath = $"images/brand/{fileName}";
        var absolutePath = Path.Combine(_env.WebRootPath ?? "wwwroot", relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);

        await using (var stream = File.Create(absolutePath))
        {
            await file.CopyToAsync(stream, cancellationToken);
        }

        settings.LogoPath = relativePath;
        settings.UpdatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Store logo uploaded: {Path}", relativePath);
        return OperationResult<string>.Success(relativePath);
    }

    public async Task<OperationResult> RemoveAsync(CancellationToken cancellationToken = default)
    {
        var settings = await GetOrCreateSettingsAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(settings.LogoPath))
        {
            DeletePhysicalFile(settings.LogoPath);
            settings.LogoPath = null;
            settings.UpdatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
            await _db.SaveChangesAsync(cancellationToken);
        }

        _logger.LogInformation("Store logo removed.");
        return OperationResult.Success();
    }

    private async Task<StoreSettings> GetOrCreateSettingsAsync(CancellationToken cancellationToken)
    {
        var settings = await _db.StoreSettings.FirstOrDefaultAsync(s => s.Id == StoreSettings.SingletonId, cancellationToken);
        if (settings is not null)
        {
            return settings;
        }

        settings = StoreSettingsDefaults.CreateDefault(_timeProvider.GetUtcNow().UtcDateTime);
        _db.StoreSettings.Add(settings);
        await _db.SaveChangesAsync(cancellationToken);
        return settings;
    }

    private void DeletePhysicalFile(string relativePath)
    {
        try
        {
            var absolutePath = Path.Combine(_env.WebRootPath ?? "wwwroot", relativePath);
            if (File.Exists(absolutePath))
            {
                File.Delete(absolutePath);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to delete logo file: {Path}", relativePath);
        }
    }
}
