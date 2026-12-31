using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;

namespace LightWeightPOS.Application.Security;

public sealed record CaptchaChallenge(string Id, string ImageDataUrl);

/// <summary>
/// Local, server-rendered CAPTCHA store. Challenges are single-use, expire after 5 minutes,
/// and answers are matched case-insensitively. The SVG draws glyphs as pixel paths (never as
/// plain text) so the expected answer is not present in the markup.
/// </summary>
public interface ICaptchaService
{
    CaptchaChallenge Create();

    /// <summary>Validates and consumes a challenge. Returns false when missing, expired, wrong or already used.</summary>
    bool Validate(string? challengeId, string? answer);
}

public sealed class CaptchaService : ICaptchaService
{
    private const string CachePrefix = "captcha:";
    private const int CodeLength = 5;
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    private readonly IMemoryCache _cache;

    public CaptchaService(IMemoryCache cache)
    {
        _cache = cache;
    }

    public CaptchaChallenge Create()
    {
        var code = GenerateCode();
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
        _cache.Set(CachePrefix + id, code, TimeSpan.FromMinutes(5));

        var svg = BuildSvg(code);
        var base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
        return new CaptchaChallenge(id, "data:image/svg+xml;base64," + base64);
    }

    public bool Validate(string? challengeId, string? answer)
    {
        if (string.IsNullOrWhiteSpace(challengeId) || string.IsNullOrWhiteSpace(answer))
        {
            return false;
        }

        var key = CachePrefix + challengeId.Trim();
        if (!_cache.TryGetValue<string>(key, out var expected) || expected is null)
        {
            return false;
        }

        // Consume immediately regardless of outcome so a challenge cannot be brute-forced.
        _cache.Remove(key);
        return string.Equals(
            expected,
            string.Concat(answer.Trim().ToUpperInvariant().Where(char.IsLetterOrDigit)),
            StringComparison.OrdinalIgnoreCase);
    }

    private static string GenerateCode()
    {
        var chars = new char[CodeLength];
        for (var i = 0; i < CodeLength; i++)
        {
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }

        return new string(chars);
    }

    private static string BuildSvg(string code)
    {
        var sb = new StringBuilder();
        sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"180\" height=\"52\" viewBox=\"0 0 180 52\" role=\"img\" aria-label=\"Security verification code\">");
        sb.Append("<rect width=\"180\" height=\"52\" rx=\"8\" fill=\"#eef4ec\"/>");

        // Background noise lines
        for (var i = 0; i < 6; i++)
        {
            var x1 = RandomNumberGenerator.GetInt32(0, 40);
            var y1 = RandomNumberGenerator.GetInt32(4, 48);
            var x2 = RandomNumberGenerator.GetInt32(140, 180);
            var y2 = RandomNumberGenerator.GetInt32(4, 48);
            var color = RandomColor(180, 225);
            sb.Append($"<line x1=\"{x1}\" y1=\"{y1}\" x2=\"{x2}\" y2=\"{y2}\" stroke=\"rgb({color.r},{color.g},{color.b})\" stroke-width=\"1.2\"/>");
        }

        // Random dots
        for (var i = 0; i < 26; i++)
        {
            var cx = RandomNumberGenerator.GetInt32(2, 178);
            var cy = RandomNumberGenerator.GetInt32(2, 50);
            var color = RandomColor(150, 215);
            sb.Append($"<circle cx=\"{cx}\" cy=\"{cy}\" r=\"1\" fill=\"rgb({color.r},{color.g},{color.b})\"/>");
        }

        // Characters drawn as 5x7 pixel-path glyphs, rotated and vertically offset.
        for (var i = 0; i < code.Length; i++)
        {
            var glyph = Glyphs[code[i]];
            var path = BuildGlyphPath(glyph);

            var x = 20 + i * 31 + RandomNumberGenerator.GetInt32(-2, 3);
            var y = 15 + RandomNumberGenerator.GetInt32(-4, 5);
            var angle = RandomNumberGenerator.GetInt32(-14, 15);
            var scale = 2.9;
            var color = RandomColor(25, 85);
            var fill = $"rgb({color.r},{color.g},{color.b})";

            sb.Append($"<g transform=\"translate({x} {y}) rotate({angle} 7.5 10.5) scale({scale.ToString(System.Globalization.CultureInfo.InvariantCulture)})\"><path fill=\"{fill}\" d=\"{path}\"/></g>");
        }

        sb.Append("</svg>");
        return sb.ToString();
    }

    private static string BuildGlyphPath(string[] rows)
    {
        var sb = new StringBuilder();
        for (var row = 0; row < rows.Length; row++)
        {
            var col = 0;
            while (col < rows[row].Length)
            {
                if (rows[row][col] != '#')
                {
                    col++;
                    continue;
                }

                var start = col;
                while (col < rows[row].Length && rows[row][col] == '#')
                {
                    col++;
                }

                sb.Append($"M{start} {row}h{col - start}v1h-{col - start}z");
            }
        }

        return sb.ToString();
    }

    private static (int r, int g, int b) RandomColor(int min, int max)
    {
        return (
            RandomNumberGenerator.GetInt32(min, max),
            RandomNumberGenerator.GetInt32(min, max),
            RandomNumberGenerator.GetInt32(min, max));
    }

    // 5x7 bitmap glyphs for the CAPTCHA alphabet (no plain-text characters in the SVG).
    private static readonly Dictionary<char, string[]> Glyphs = new()
    {
        ['A'] = [".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#"],
        ['B'] = ["####.", "#...#", "#...#", "####.", "#...#", "#...#", "####."],
        ['C'] = [".###.", "#...#", "#....", "#....", "#....", "#...#", ".###."],
        ['D'] = ["####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####."],
        ['E'] = ["#####", "#....", "#....", "####.", "#....", "#....", "#####"],
        ['F'] = ["#####", "#....", "#....", "####.", "#....", "#....", "#...."],
        ['G'] = [".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".###."],
        ['H'] = ["#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#"],
        ['J'] = ["..###", "....#", "....#", "....#", "....#", "#...#", ".###."],
        ['K'] = ["#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#"],
        ['M'] = ["#...#", "##.##", "#.#.#", "#.#.#", "#...#", "#...#", "#...#"],
        ['N'] = ["#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#", "#...#"],
        ['P'] = ["####.", "#...#", "#...#", "####.", "#....", "#....", "#...."],
        ['Q'] = [".###.", "#...#", "#...#", "#...#", "#.#.#", "#..#.", ".##.#"],
        ['R'] = ["####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#"],
        ['S'] = [".####", "#....", "#....", ".###.", "....#", "....#", "####."],
        ['T'] = ["#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.."],
        ['U'] = ["#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###."],
        ['V'] = ["#...#", "#...#", "#...#", "#...#", "#...#", ".#.#.", "..#.."],
        ['W'] = ["#...#", "#...#", "#...#", "#.#.#", "#.#.#", "##.##", "#...#"],
        ['X'] = ["#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#"],
        ['Y'] = ["#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#.."],
        ['Z'] = ["#####", "....#", "...#.", "..#..", ".#...", "#....", "#####"],
        ['2'] = [".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####"],
        ['3'] = ["####.", "....#", "....#", ".###.", "....#", "....#", "####."],
        ['4'] = ["...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#."],
        ['5'] = ["#####", "#....", "####.", "....#", "....#", "#...#", ".###."],
        ['6'] = [".###.", "#....", "#....", "####.", "#...#", "#...#", ".###."],
        ['7'] = ["#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#..."],
        ['8'] = [".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###."],
        ['9'] = [".###.", "#...#", "#...#", ".####", "....#", "....#", ".###."]
    };
}
