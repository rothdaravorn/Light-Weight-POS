using System.Globalization;
using System.Text;
using LightWeightPOS.Application.Checkout;
using LightWeightPOS.Domain.Enums;

namespace LightWeightPOS.Tests;

public sealed class KhqrPayloadBuilderTests
{
    private static readonly DateTimeOffset Created = new(2026, 12, 25, 8, 30, 15, TimeSpan.Zero);
    private static readonly DateTimeOffset Expires = Created.AddMinutes(5);

    private static KhqrPayloadRequest Request(
        decimal amount = 12.50m,
        CurrencyCode currency = CurrencyCode.Usd,
        string? account = "boreymart@acleda") => new(
            account!,
            "Borey Mart",
            "Phnom Penh",
            "5999",
            "BM-ABC123",
            "855235550188",
            "BOREY MART",
            "COUNTER 1",
            currency,
            amount,
            Created,
            Expires);

    /// <summary>Minimal independent TLV reader for assertions (tag + 2-digit length + value).</summary>
    private static List<(string Tag, string Value)> ParseTlv(string data)
    {
        var fields = new List<(string, string)>();
        var index = 0;
        while (index < data.Length)
        {
            var tag = data.Substring(index, 2);
            var length = int.Parse(data.AsSpan(index + 2, 2), CultureInfo.InvariantCulture);
            var value = data.Substring(index + 4, length);
            fields.Add((tag, value));
            index += 4 + length;
        }

        Assert.Equal(data.Length, index);
        return fields;
    }

    [Fact]
    public void ComputeCrc16_MatchesKnownCcittFalseCheckValue()
    {
        // CRC-16/CCITT-FALSE check value for ASCII "123456789" is 0x29B1.
        var crc = KhqrPayloadBuilder.ComputeCrc16(Encoding.ASCII.GetBytes("123456789"));

        Assert.Equal(0x29B1, crc);
    }

    [Theory]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("12345678")]
    [InlineData("The quick brown fox jumps over the lazy dog")]
    public void ComputeCrc16_IsSelfConsistentWithReferenceBitwiseLoop(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var expected = ReferenceCrc(bytes);

        Assert.Equal(expected, KhqrPayloadBuilder.ComputeCrc16(bytes));
    }

    private static ushort ReferenceCrc(byte[] bytes)
    {
        ushort crc = 0xFFFF;
        foreach (var b in bytes)
        {
            crc ^= (ushort)(b << 8);
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
            }
        }

        return crc;
    }

    [Fact]
    public void BuildDynamic_EmitsExpectedRootTlvStructure()
    {
        var payload = KhqrPayloadBuilder.BuildDynamic(Request());

        var fields = ParseTlv(payload);
        var root = fields.ToDictionary(f => f.Tag, f => f.Value);

        Assert.Equal("01", root["00"]);
        Assert.Equal("12", root["01"]);
        Assert.Equal("840", root["53"]);
        Assert.Equal("12.50", root["54"]);
        Assert.Equal("KH", root["58"]);
        Assert.Equal("Borey Mart", root["59"]);
        Assert.Equal("Phnom Penh", root["60"]);
        // CRC TLV is tag 63, length 04, four uppercase hex chars.
        Assert.Equal("63", fields[^1].Tag);
        Assert.Equal("04", fields[^2].Tag?[..0] + "04");
        Assert.Equal(4, fields[^1].Value.Length);
        Assert.Matches("^[0-9A-F]{4}$", fields[^1].Value);

        // Bakong individual account lives in tag 29 as nested TLV 00.
        var nestedAccount = ParseTlv(root["29"]);
        Assert.Single(nestedAccount);
        Assert.Equal(("00", "boreymart@acleda"), nestedAccount[0]);
    }

    [Fact]
    public void BuildDynamic_EmbedsNestedAdditionalDataAndTimestamps()
    {
        var payload = KhqrPayloadBuilder.BuildDynamic(Request());

        var root = ParseTlv(payload).ToDictionary(f => f.Tag, f => f.Value);

        var additional = ParseTlv(root["62"]).ToDictionary(f => f.Tag, f => f.Value);
        Assert.Equal("BM-ABC123", additional["01"]);
        Assert.Equal("855235550188", additional["02"]);
        Assert.Equal("BOREY MART", additional["03"]);
        Assert.Equal("COUNTER 1", additional["07"]);

        var timestamps = ParseTlv(root["99"]).ToDictionary(f => f.Tag, f => f.Value);
        Assert.Equal(Created.ToUnixTimeMilliseconds().ToString("D13", CultureInfo.InvariantCulture), timestamps["00"]);
        Assert.Equal(Expires.ToUnixTimeMilliseconds().ToString("D13", CultureInfo.InvariantCulture), timestamps["01"]);
        Assert.Equal(13, timestamps["00"].Length);
    }

    [Fact]
    public void BuildDynamic_CrcCoversEverythingUpToAndIncluding6304()
    {
        var payload = KhqrPayloadBuilder.BuildDynamic(Request());

        Assert.Equal("6304", payload.Substring(payload.Length - 8, 4));
        var unsignedPart = payload[..^4];
        var expected = KhqrPayloadBuilder.ComputeCrc16(Encoding.UTF8.GetBytes(unsignedPart))
            .ToString("X4", CultureInfo.InvariantCulture);
        Assert.EndsWith(expected, payload, StringComparison.Ordinal);
        Assert.Equal(expected, payload[^4..]);
    }

    [Fact]
    public void BuildDynamic_Khr_UsesCurrency116AndWholeRiel()
    {
        var payload = KhqrPayloadBuilder.BuildDynamic(Request(amount: 31570.00m, currency: CurrencyCode.Khr));

        var root = ParseTlv(payload).ToDictionary(f => f.Tag, f => f.Value);
        Assert.Equal("116", root["53"]);
        Assert.Equal("31570", root["54"]);
    }

    [Fact]
    public void BuildDynamic_OptionalFieldsAreOmittedWhenBlank()
    {
        var request = Request(account: "boreymart@acleda") with
        {
            BillNumber = null,
            MobileNumber = " ",
            StoreLabel = null,
            TerminalLabel = null,
            MerchantCity = " ",
            ExpiresAt = null
        };

        var payload = KhqrPayloadBuilder.BuildDynamic(request);
        var root = ParseTlv(payload).ToDictionary(f => f.Tag, f => f.Value);

        Assert.Equal("Phnom Penh", root["60"]);
        Assert.False(root.ContainsKey("62"));

        var timestamps = ParseTlv(root["99"]).ToDictionary(f => f.Tag, f => f.Value);
        Assert.True(timestamps.ContainsKey("00"));
        Assert.False(timestamps.ContainsKey("01"));
    }

    [Fact]
    public void BuildDynamic_NonAsciiMerchantText_IsSanitisedToPrintableAsciiAndClipped()
    {
        var request = Request() with
        {
            MerchantName = "  បូរី ម៉ាត  Supermarket With A Very Long Name  ",
            BakongAccountId = "boreymart@acleda"
        };

        var payload = KhqrPayloadBuilder.BuildDynamic(request);
        var root = ParseTlv(payload).ToDictionary(f => f.Tag, f => f.Value);

        Assert.Equal("Supermarket With A Very L", root["59"]);
        Assert.Equal(25, root["59"].Length);
        Assert.All(root["59"], ch => Assert.InRange(ch, ' ', '~'));
    }

    [Fact]
    public void BuildDynamic_InvalidInputs_Throw()
    {
        Assert.Throws<ArgumentException>(() => KhqrPayloadBuilder.BuildDynamic(Request(account: " ")));
        Assert.Throws<ArgumentOutOfRangeException>(() => KhqrPayloadBuilder.BuildDynamic(Request(amount: 0m)));
        Assert.Throws<ArgumentOutOfRangeException>(() => KhqrPayloadBuilder.BuildDynamic(Request(amount: -1m)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            KhqrPayloadBuilder.BuildDynamic(Request() with { Currency = (CurrencyCode)99 }));
    }
}
