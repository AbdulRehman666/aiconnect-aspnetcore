// The shop's catalog of car parts and the search the MCP tools run on it. A real shop reads the same shape from its
// database; the list is in memory so the example runs with nothing to set up.

using System.Globalization;
using System.Text.RegularExpressions;

namespace AutoParts.Web.Catalog;

// `Fits` names each vehicle as "Make Model FirstYear-LastYear", the way a parts counter writes fitment.
public sealed record Part(
    string Sku,
    string Name,
    string Category,
    string Brand,
    IReadOnlyList<string> Fits,
    decimal PriceUsd,
    int InStock);

public sealed partial class PartsCatalog
{
    public static readonly IReadOnlyList<Part> Parts =
    [
        new("BRK-1042", "Front brake pads, ceramic", "brakes", "Bosch",
            ["Toyota Corolla 2014-2019", "Toyota Yaris 2015-2020"], 38.50m, 14),
        new("BRK-2210", "Front brake discs, pair", "brakes", "Brembo",
            ["Honda Civic 2016-2021"], 96.00m, 4),
        new("BRK-3307", "Rear brake shoes", "brakes", "Akebono",
            ["Suzuki Mehran 2005-2019", "Suzuki Alto 2019-2024"], 17.25m, 0),
        new("FLT-0118", "Oil filter", "filters", "Denso",
            ["Toyota Corolla 2014-2019", "Toyota Corolla 2020-2025", "Toyota Yaris 2015-2020"], 6.90m, 52),
        new("FLT-0457", "Cabin air filter, activated carbon", "filters", "Mann",
            ["Honda Civic 2016-2021", "Honda City 2021-2025"], 14.40m, 23),
        new("FLT-0730", "Engine air filter", "filters", "Mann",
            ["Suzuki Alto 2019-2024", "Suzuki Cultus 2017-2024"], 9.80m, 31),
        new("IGN-0505", "Iridium spark plug, set of 4", "ignition", "NGK",
            ["Toyota Corolla 2014-2019", "Honda Civic 2016-2021"], 42.00m, 9),
        new("SUS-6120", "Front shock absorber", "suspension", "KYB",
            ["Toyota Corolla 2014-2019"], 74.00m, 6),
        new("BAT-0070", "Battery 12V 45Ah", "electrical", "Exide",
            ["Suzuki Alto 2019-2024", "Suzuki Cultus 2017-2024", "Toyota Yaris 2015-2020"], 61.00m, 11),
        new("LGT-0902", "LED headlight bulbs H4, pair", "lighting", "Philips",
            ["Suzuki Mehran 2005-2019", "Suzuki Cultus 2017-2024"], 27.50m, 18),
    ];

    // The catalog's categories, offered to the model as the only values of `category`: a word outside them, such as
    // "brake" for "brakes", would find nothing.
    public static readonly IReadOnlyList<string> Categories =
        Parts.Select(part => part.Category).Distinct().OrderBy(category => category, StringComparer.Ordinal).ToList();

    // A price limit above the dearest part filters nothing, so the schema stops there.
    public static readonly decimal HighestPrice = Parts.Max(part => part.PriceUsd);

    [GeneratedRegex(@"^(?<from>\d{4})-(?<to>\d{4})$")]
    private static partial Regex YearRange();

    [GeneratedRegex(@"^\d{4}$")]
    private static partial Regex Year();

    public IReadOnlyList<Part> Search(string? query, string? category, string? vehicle, decimal? maxPrice) =>
        Parts
            .Where(part => category is null || string.Equals(part.Category, category, StringComparison.OrdinalIgnoreCase))
            .Where(part => maxPrice is null || part.PriceUsd <= maxPrice)
            .Where(part => string.IsNullOrWhiteSpace(query) || MatchesQuery(part, query))
            .Where(part => string.IsNullOrWhiteSpace(vehicle) || part.Fits.Any(fit => FitsVehicle(fit, vehicle)))
            .ToList();

    public Part? Find(string sku) =>
        Parts.FirstOrDefault(part => string.Equals(part.Sku, sku.Trim(), StringComparison.OrdinalIgnoreCase));

    // Each word of the query appears in the part's name, brand or SKU, so "bosch pads" finds the Bosch brake pads.
    private static bool MatchesQuery(Part part, string query)
    {
        var text = $"{part.Name} {part.Brand} {part.Sku}";
        return Words(query).All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    // "corolla 2016" fits "Toyota Corolla 2014-2019": a word that is a year falls inside the fitment's year range, and
    // every other word appears in it. A visitor names their car the way they say it, not the way the catalog files it.
    public static bool FitsVehicle(string fit, string vehicle)
    {
        var fitWords = Words(fit);
        var range = fitWords.Select(word => YearRange().Match(word)).FirstOrDefault(match => match.Success);
        foreach (var word in Words(vehicle))
        {
            if (Year().IsMatch(word))
            {
                if (range is null)
                {
                    return false;
                }

                var year = int.Parse(word, CultureInfo.InvariantCulture);
                var from = int.Parse(range.Groups["from"].Value, CultureInfo.InvariantCulture);
                var to = int.Parse(range.Groups["to"].Value, CultureInfo.InvariantCulture);
                if (year < from || year > to)
                {
                    return false;
                }
            }
            else if (!fitWords.Any(fitWord => fitWord.Equals(word, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }
        }

        return true;
    }

    private static string[] Words(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
