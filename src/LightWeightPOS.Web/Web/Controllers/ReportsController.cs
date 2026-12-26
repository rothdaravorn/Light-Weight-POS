using LightWeightPOS.Web.Helpers;
using System.Globalization;
using LightWeightPOS.Application.Common;
using LightWeightPOS.Application.Reports;
using LightWeightPOS.Authorization;
using LightWeightPOS.Infrastructure.Options;
using LightWeightPOS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace LightWeightPOS.Web.Controllers;

[Authorize(Roles = Roles.Management)]
public sealed class ReportsController : AppController
{
    private readonly ReportService _reports;
    private readonly TimeProvider _timeProvider;
    private readonly StoreOptions _storeOptions;

    public ReportsController(ReportService reports, TimeProvider timeProvider, IOptions<StoreOptions> storeOptions)
    {
        _reports = reports;
        _timeProvider = timeProvider;
        _storeOptions = storeOptions.Value;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
        => View(await _reports.GetDashboardAsync(cancellationToken));

    [HttpGet]
    public async Task<IActionResult> Range(string? from, string? to, CancellationToken cancellationToken)
    {
        var timeZone = TimeZoneHelper.Resolve(_storeOptions.TimeZoneId);
        var today = TimeZoneHelper.LocalToday(_timeProvider.GetUtcNow().UtcDateTime, timeZone);
        var fromDate = ParseDate(from) ?? new DateTime(today.Year, today.Month, 1);
        var toDate = ParseDate(to) ?? today;

        if (fromDate > toDate)
        {
            return View(new ReportsRangeViewModel
            {
                From = fromDate,
                To = toDate,
                Error = "The From date must be on or before the To date."
            });
        }

        if ((toDate - fromDate).TotalDays > 366)
        {
            return View(new ReportsRangeViewModel
            {
                From = fromDate,
                To = toDate,
                Error = "Choose a date range of 366 days or less."
            });
        }

        try
        {
            var report = await _reports.GetRangeAsync(fromDate, toDate, cancellationToken);
            return View(new ReportsRangeViewModel { From = fromDate, To = toDate, Report = report });
        }
        catch (ArgumentException ex)
        {
            return View(new ReportsRangeViewModel { From = fromDate, To = toDate, Error = ex.Message });
        }
    }

    private static DateTime? ParseDate(string? value)
    {
        if (DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return parsed.Date;
        }

        return null;
    }
}
