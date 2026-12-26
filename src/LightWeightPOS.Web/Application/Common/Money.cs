using System.Globalization;

namespace LightWeightPOS.Application.Common;

/// <summary>Central money rounding rules. USD uses cents; KHR is settled in whole riel.</summary>
public static class Money
{
    public static decimal RoundUsd(decimal value)
        => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    public static decimal RoundKhr(decimal value)
        => decimal.Round(value, 0, MidpointRounding.AwayFromZero);

    public static decimal ToKhr(decimal usd, decimal exchangeRateKhrPerUsd)
        => RoundKhr(usd * exchangeRateKhrPerUsd);

    public static decimal ToUsd(decimal khr, decimal exchangeRateKhrPerUsd)
        => exchangeRateKhrPerUsd <= 0m ? 0m : RoundUsd(khr / exchangeRateKhrPerUsd);

    public static decimal RoundRate(decimal exchangeRateKhrPerUsd)
        => decimal.Round(exchangeRateKhrPerUsd, 4, MidpointRounding.AwayFromZero);

    public static decimal RoundPercent(decimal percent)
        => decimal.Round(percent, 2, MidpointRounding.AwayFromZero);
}
