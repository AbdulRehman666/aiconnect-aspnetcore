// The catalog's search: vehicles as a visitor names them, the price limit as a model writes it, and the categories.

using System.Text.Json;
using AutoParts.Web.Catalog;

namespace AutoParts.Web.Tests;

public class PartsCatalogTests
{
    private readonly PartsCatalog catalog = new();

    [Theory]
    [InlineData("Toyota Corolla 2014-2019", "corolla 2016", true)]
    [InlineData("Toyota Corolla 2014-2019", "Toyota Corolla", true)]
    [InlineData("Toyota Corolla 2014-2019", "corolla 2021", false)]
    [InlineData("Toyota Corolla 2014-2019", "civic 2016", false)]
    [InlineData("Suzuki Alto 2019-2024", "alto", true)]
    public void A_vehicle_fits_by_its_words_and_a_year_inside_the_range(string fit, string vehicle, bool fits)
    {
        Assert.Equal(fits, PartsCatalog.FitsVehicle(fit, vehicle));
    }

    [Fact]
    public void A_search_for_a_vehicle_and_category_finds_only_its_parts()
    {
        var parts = catalog.Search(query: null, category: "brakes", vehicle: "Corolla 2016", maxPrice: null);

        Assert.Equal(new[] { "BRK-1042" }, parts.Select(part => part.Sku));
    }

    [Fact]
    public void A_search_with_no_arguments_lists_the_whole_catalog()
    {
        Assert.Equal(PartsCatalog.Parts.Count, catalog.Search(null, null, null, null).Count);
    }

    [Fact]
    public void The_query_matches_every_word_of_the_name_or_brand()
    {
        var parts = catalog.Search(query: "bosch pads", category: null, vehicle: null, maxPrice: null);

        Assert.Equal(new[] { "BRK-1042" }, parts.Select(part => part.Sku));
    }

    [Theory]
    [InlineData("50", 50.0)]
    [InlineData("\"50\"", 50.0)]
    [InlineData("19.99", 19.99)]
    public void A_price_limit_is_a_number_or_a_numeric_string(string json, double expected)
    {
        var (value, error) = PartsTools.ReadMaxPrice(JsonDocument.Parse(json).RootElement);

        Assert.Null(error);
        Assert.Equal((decimal)expected, value);
    }

    [Theory]
    [InlineData("\"cheap\"")]
    [InlineData("true")]
    [InlineData("{}")]
    public void A_price_limit_that_is_not_a_number_is_an_error_the_model_reads(string json)
    {
        var (value, error) = PartsTools.ReadMaxPrice(JsonDocument.Parse(json).RootElement);

        Assert.Null(value);
        Assert.Contains("maxPrice must be a price", error);
    }

    [Fact]
    public void No_price_limit_means_any_price()
    {
        foreach (var element in new[] { default(JsonElement), JsonDocument.Parse("null").RootElement })
        {
            var (value, error) = PartsTools.ReadMaxPrice(element);
            Assert.Null(value);
            Assert.Null(error);
        }
    }

    [Fact]
    public void The_categories_are_sorted_and_distinct()
    {
        Assert.Equal(new[] { "brakes", "electrical", "filters", "ignition", "lighting", "suspension" }, PartsCatalog.Categories);
    }
}
