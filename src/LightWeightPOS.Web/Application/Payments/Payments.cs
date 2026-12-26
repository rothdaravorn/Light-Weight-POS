using QRCoder;

namespace LightWeightPOS.Application.Payments;

public interface IQrCodeRenderer
{
    /// <summary>Renders a payload to a PNG data URL so the browser never calls a remote QR service.</summary>
    string RenderPngDataUrl(string payload);
}

public sealed class QRCoderRenderer : IQrCodeRenderer
{
    public string RenderPngDataUrl(string payload)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(pixelsPerModule: 12);
        return "data:image/png;base64," + Convert.ToBase64String(png);
    }
}

public sealed record CardAuthorizationRequest(decimal AmountUsd, Guid CheckoutToken, string? ReferenceHint);

public sealed record CardAuthorizationResult(bool Approved, string Provider, string Reference, string? DeclineMessage = null);

/// <summary>
/// Extension point for a real card acquirer/terminal integration. The default implementation
/// deliberately reports itself as unconfigured so checkout can run the documented manual
/// terminal workflow (cashier enters the approval code from a standalone card terminal).
/// </summary>
public interface ICardPaymentGateway
{
    bool IsConfigured { get; }
    string ProviderName { get; }
    Task<CardAuthorizationResult> AuthorizeAsync(CardAuthorizationRequest request, CancellationToken cancellationToken);
}

public sealed class ManualCardTerminalGateway : ICardPaymentGateway
{
    public bool IsConfigured => false;
    public string ProviderName => "Standalone card terminal (manual entry)";

    public Task<CardAuthorizationResult> AuthorizeAsync(CardAuthorizationRequest request, CancellationToken cancellationToken)
        => throw new NotSupportedException(
            "No card gateway is configured. Register an ICardPaymentGateway implementation to process cards programmatically.");
}
