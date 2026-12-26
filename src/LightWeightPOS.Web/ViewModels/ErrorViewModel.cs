namespace LightWeightPOS.Web.ViewModels;

public sealed class ErrorViewModel
{
    public int StatusCode { get; init; } = 500;
    public string Title { get; init; } = "Something went wrong";
    public string Message { get; init; } = string.Empty;
    public string? RequestId { get; init; }
}
