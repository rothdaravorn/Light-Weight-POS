using LightWeightPOS.Application.Common;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Infrastructure.Options;
using LightWeightPOS.Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LightWeightPOS.Application.Products;

/// <summary>
/// Handles product image upload, validation, storage and retrieval.
/// Files are stored under wwwroot/images/products/ with unique names.
/// Only image/* content types allowed, max 2MB per file.
/// </summary>
public sealed class ProductImageService
{
    private const long MaxFileSizeBytes = 2 * 1024 * 1024; // 2MB
    private static readonly string[] AllowedContentTypes = ["image/jpeg", "image/png", "image/webp", "image/gif"];
    private static readonly string[] AllowedExtensions = [".jpg", ".jpeg", ".png", ".webp", ".gif"];

    private readonly ApplicationDbContext _db;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<ProductImageService> _logger;
    private readonly StoreOptions _storeOptions;

    public ProductImageService(
        ApplicationDbContext db,
        IWebHostEnvironment env,
        ILogger<ProductImageService> logger,
        IOptions<StoreOptions> storeOptions)
    {
        _db = db;
        _env = env;
        _logger = logger;
        _storeOptions = storeOptions.Value;
    }

    public async Task<OperationResult<string>> UploadAsync(int productId, IFormFile file, string userId, CancellationToken cancellationToken = default)
    {
        if (file is null || file.Length == 0)
        {
            return OperationResult<string>.Failure("file", "No file provided.");
        }

        if (file.Length > MaxFileSizeBytes)
        {
            return OperationResult<string>.Failure("file", "File size must not exceed 2 MB.");
        }

        var contentType = file.ContentType?.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(contentType) || !AllowedContentTypes.Contains(contentType))
        {
            return OperationResult<string>.Failure("file", "Only JPEG, PNG, WebP and GIF images are allowed.");
        }

        var extension = Path.GetExtension(file.FileName)?.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
        {
            return OperationResult<string>.Failure("file", "Invalid file extension. Use .jpg, .jpeg, .png, .webp or .gif.");
        }

        var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
        if (product is null)
        {
            return OperationResult<string>.Failure("productId", "Product not found.");
        }

        // Delete old image if exists
        if (!string.IsNullOrWhiteSpace(product.ImagePath))
        {
            DeletePhysicalFile(product.ImagePath);
        }

        // Generate unique filename
        var fileName = $"product-{productId}-{Guid.NewGuid():N}{extension}";
        var relativePath = $"images/products/{fileName}";
        var absolutePath = Path.Combine(_env.WebRootPath ?? "wwwroot", relativePath);

        Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);

        using var stream = File.Create(absolutePath);
        await file.CopyToAsync(stream, cancellationToken);

        // Update product
        product.ImagePath = relativePath;
        product.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Product {ProductId} image uploaded: {Path}", productId, relativePath);
        return OperationResult<string>.Success(relativePath);
    }

    public async Task<OperationResult> RemoveAsync(int productId, string userId, CancellationToken cancellationToken = default)
    {
        var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
        if (product is null)
        {
            return OperationResult.Failure("productId", "Product not found.");
        }

        if (!string.IsNullOrWhiteSpace(product.ImagePath))
        {
            DeletePhysicalFile(product.ImagePath);
            product.ImagePath = null;
            product.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);
        }

        _logger.LogInformation("Product {ProductId} image removed.", productId);
        return OperationResult.Success();
    }

    public string GetImageUrl(string? imagePath) => string.IsNullOrWhiteSpace(imagePath)
        ? "/images/products/placeholder.svg"
        : $"/{imagePath}";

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
            _logger.LogWarning(ex, "Failed to delete image file: {Path}", relativePath);
        }
    }
}