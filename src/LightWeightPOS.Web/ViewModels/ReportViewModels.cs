using LightWeightPOS.Application.Branches;
using LightWeightPOS.Application.Reports;
using LightWeightPOS.Application.Sales;

namespace LightWeightPOS.Web.ViewModels;

public sealed class SalesIndexViewModel
{
    public required SalesIndexData Data { get; init; }
    public required SalesFilter Filter { get; init; }
    public bool CanViewAll { get; init; }
    public string? DateError { get; init; }
    public IReadOnlyList<BranchOption> Branches { get; init; } = [];
}

public sealed class ReportsRangeViewModel
{
    public DateTime From { get; init; }
    public DateTime To { get; init; }
    public RangeReport? Report { get; init; }
    public string? Error { get; init; }
    public long? BranchId { get; init; }
    public string? BranchName { get; init; }
    public IReadOnlyList<BranchOption> Branches { get; init; } = [];
}
