using LightWeightPOS.Application.Checkout;
using LightWeightPOS.Application.Payments;
using LightWeightPOS.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace LightWeightPOS.Tests;

internal sealed class FixedTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow;

    public FixedTimeProvider(DateTimeOffset utcNow)
    {
        _utcNow = utcNow;
    }

    public void SetUtcNow(DateTimeOffset utcNow) => _utcNow = utcNow;

    public override DateTimeOffset GetUtcNow() => _utcNow;
}

internal sealed class FixedReceiptNumberGenerator : IReceiptNumberGenerator
{
    private readonly string _dateStamp;
    private int _next;

    public FixedReceiptNumberGenerator(string dateStamp = "20261225")
    {
        _dateStamp = dateStamp;
    }

    public int Calls { get; private set; }

    public Task<string> NextAsync(DateTime utcNow, string receiptPrefix, CancellationToken cancellationToken = default, string? receiptNumberFormat = null)
    {
        Calls++;
        _next++;
        var localDate = DateTime.ParseExact(_dateStamp, "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        return Task.FromResult(LightWeightPOS.Application.Settings.ReceiptNumberFormatter.Format(receiptNumberFormat, receiptPrefix, localDate, _next));
    }
}

internal sealed class NoOpTransactionCoordinator : ITransactionCoordinator
{
    public int Calls { get; private set; }

    public Task<T> ExecuteAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken = default)
    {
        Calls++;
        return operation();
    }
}

internal sealed class FakeQrCodeRenderer : IQrCodeRenderer
{
    public string? LastPayload { get; private set; }

    public string RenderPngDataUrl(string payload)
    {
        LastPayload = payload;
        return "data:image/png;base64,TESTQR";
    }
}

internal sealed class FakeCardPaymentGateway : ICardPaymentGateway
{
    public bool IsConfigured { get; set; } = true;
    public string ProviderName { get; set; } = "Fake Acquirer";
    public bool Approved { get; set; } = true;
    public string Reference { get; set; } = "ACQ-9001";
    public string? DeclineMessage { get; set; }
    public CardAuthorizationRequest? LastRequest { get; private set; }

    public Task<CardAuthorizationResult> AuthorizeAsync(CardAuthorizationRequest request, CancellationToken cancellationToken)
    {
        LastRequest = request;
        return Task.FromResult(Approved
            ? new CardAuthorizationResult(true, ProviderName, Reference)
            : new CardAuthorizationResult(false, ProviderName, string.Empty, DeclineMessage));
    }
}

internal sealed class AlwaysValidCaptchaService : LightWeightPOS.Application.Security.ICaptchaService
{
    public LightWeightPOS.Application.Security.CaptchaChallenge Create()
        => new("test-captcha", "data:image/svg+xml;base64,PHN2Zy8+");

    public bool Validate(string? challengeId, string? answer) => true;
}

internal static class TestOptions
{
    public static IOptions<StoreOptions> Store(string timeZoneId = "UTC")
        => Options.Create(new StoreOptions { TimeZoneId = timeZoneId });
}
