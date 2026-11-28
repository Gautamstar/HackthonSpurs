using HackthonSpurs.Resources;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace HackthonSpurs.Api.Http;

internal static class ProblemLanguage
{
    private static readonly string[] Supported = [PublicLanguages.En, PublicLanguages.Es, PublicLanguages.Fr];

    /// <summary>Select a supported base language from weighted Accept-Language values; otherwise retain English.</summary>
    /// <param name="header">Untrusted Accept-Language header values for a single request.</param>
    internal static string Select(StringValues header)
    {
        if (!StringWithQualityHeaderValue.TryParseList([header.ToString()], out var ranges))
            return PublicLanguages.En;

        var best = PublicLanguages.En;
        var bestQuality = 0d;
        var bestOrder = int.MaxValue;
        foreach (var language in Supported)
        {
            var candidate = Preference(language, ranges);
            if (candidate.Quality <= 0 || candidate.Quality < bestQuality ||
                (candidate.Quality == bestQuality && candidate.Order >= bestOrder)) continue;
            best = language;
            bestQuality = candidate.Quality;
            bestOrder = candidate.Order;
        }
        return best;
    }

    /// <summary>Find the highest weighted explicit preference for language, or its wildcard if no explicit range matches.</summary>
    /// <param name="language">Supported base language to evaluate.</param>
    /// <param name="ranges">Header ranges in the original order (the tiebreaker).</param>
    private static (double Quality, int Order) Preference(string language, IList<StringWithQualityHeaderValue> ranges)
    {
        (double Quality, int Order) wildcard = (-1, 0), match = (-1, 0);
        for (var i = 0; i < ranges.Count; i++)
        {
            var range = ranges[i].Value.AsSpan();
            var quality = ranges[i].Quality ?? 1;
            if (range is ['*'])
            {
                if (quality > wildcard.Quality) wildcard = (quality, i);
                continue;
            }
            var separator = range.IndexOf('-');
            var primary = separator < 0 ? range : range[..separator];
            if (primary.Equals(language, StringComparison.OrdinalIgnoreCase) &&
                (separator < 0 || ValidSubtags(range[(separator + 1)..])) && quality > match.Quality)
                match = (quality, i);
        }
        return match.Quality >= 0 ? match : wildcard;
    }

    /// <summary>Reject malformed or empty subtags after the language prefix in a header range.</summary>
    /// <param name="tags">The part after the first hyphen, excluding the language itself.</param>
    private static bool ValidSubtags(ReadOnlySpan<char> tags)
    {
        foreach (var part in tags.Split('-'))
        {
            var subtag = tags[part];
            if (subtag.Length is < 1 or > 8) return false;
            foreach (var letter in subtag)
                if (!char.IsAsciiLetterOrDigit(letter)) return false;
        }
        return !tags.IsEmpty;
    }
}
