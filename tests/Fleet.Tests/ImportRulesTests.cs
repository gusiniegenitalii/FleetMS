using System.Globalization;
using Fleet.Core;

namespace Fleet.Tests;

public class ImportRulesTests
{
    private const string Novokuznetsk = "Asia/Novokuznetsk";
    private const string Berlin = "Europe/Berlin";
    private const string Drive = "https://drive.google.com/file/d/abc/view";

    private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch;

    private static Vehicle Car(long id, string number, bool active = true) =>
        new(id, number, "P" + id, "Make", "Model", null, null, active, Start);

    private static ImportLookup Lookup() => new(
        new[] { Car(1, "31"), Car(2, "31А"), Car(3, "É1"), Car(4, "T-17", active: false) },
        new[] { new Category(10, "Brakes", true), new Category(11, "Двигатель", true), new Category(12, "Old", false) });

    private static SheetRow Row(
        double? serial = 46235.5,
        string? vehicle = "31",
        string? category = "Brakes",
        string? description = "No brakes",
        string? urgency = "Высокая",
        string? link = null,
        int number = 2) =>
        new(number, serial, vehicle, category, description, urgency, link);

    private static MappedRow Map(SheetRow row, string zone = Novokuznetsk) =>
        ImportRules.MapRow(row, Lookup(), TimeZoneInfo.FindSystemTimeZoneById(zone));

    private static string Utc(MappedRow mapped) =>
        mapped.Request!.ReportedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    [Theory]
    [InlineData(46235.0, Novokuznetsk, "2026-07-31T17:00:00Z")]
    [InlineData(46235.5, Novokuznetsk, "2026-08-01T05:00:00Z")]
    [InlineData(46235.00001157408, Novokuznetsk, "2026-07-31T17:00:01Z")]
    [InlineData(46235.99998842592, Novokuznetsk, "2026-08-01T16:59:59Z")]
    [InlineData(46235.99999999999, Novokuznetsk, "2026-08-01T17:00:00Z")]
    [InlineData(46037.416666666664, Berlin, "2026-01-15T09:00:00Z")]
    [InlineData(46218.416666666664, Berlin, "2026-07-15T08:00:00Z")]
    [InlineData(46110.145833333336, Berlin, "2026-03-29T01:30:00Z")]
    [InlineData(46320.104166666664, Berlin, "2026-10-25T01:30:00Z")]
    public void S3_2_The_serial_is_local_time_of_the_sheet_zone_and_becomes_utc(double serial, string zone, string expected)
    {
        var mapped = Map(Row(serial: serial), zone);

        Assert.Null(mapped.Error);
        Assert.Equal(expected, Utc(mapped));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(10000000000.0)]
    [InlineData(2900000.0)]
    public void S3_2_A_missing_negative_or_impossible_time_is_invalid(double? serial)
    {
        var mapped = Map(Row(serial: serial));

        Assert.Null(mapped.Request);
        Assert.Equal(ErrorCode.TimestampInvalid, mapped.Error);
    }

    [Fact]
    public void S3_2_A_time_skipped_by_the_clocks_going_forward_is_invalid()
    {
        var mapped = Map(Row(serial: 46110.104166666664), Berlin);

        Assert.Equal(ErrorCode.TimestampInvalid, mapped.Error);
    }

    [Fact]
    public void S3_2_The_time_is_checked_before_the_other_fields()
    {
        var mapped = Map(Row(serial: null, vehicle: "nope", category: "nope", description: "", urgency: ""));

        Assert.Equal(ErrorCode.TimestampInvalid, mapped.Error);
    }

    [Theory]
    [InlineData("31", 1)]
    [InlineData("  31  ", 1)]
    [InlineData("31А", 2)]
    [InlineData("31а", 2)]
    [InlineData("É1", 3)]
    [InlineData("é1", 3)]
    [InlineData("É1", 3)]
    [InlineData("é1", 3)]
    public void S3_3_The_vehicle_is_found_by_the_folded_number(string cell, long expectedId)
    {
        var mapped = Map(Row(vehicle: cell));

        Assert.Null(mapped.Error);
        Assert.Equal(expectedId, mapped.Request!.VehicleId);
    }

    [Theory]
    [InlineData("99")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void S3_3_An_unknown_or_empty_vehicle_is_refused(string? cell)
    {
        var mapped = Map(Row(vehicle: cell));

        Assert.Null(mapped.Request);
        Assert.Equal(ErrorCode.VehicleUnknown, mapped.Error);
    }

    [Fact]
    public void S3_3_An_inactive_vehicle_is_refused()
    {
        var mapped = Map(Row(vehicle: "t-17"));

        Assert.Null(mapped.Request);
        Assert.Equal(ErrorCode.VehicleInactive, mapped.Error);
    }

    [Theory]
    [InlineData("Brakes", 10)]
    [InlineData("  BRAKES ", 10)]
    [InlineData("двигатель", 11)]
    [InlineData("old", 12)]
    public void S3_4_The_category_is_found_by_the_folded_name_and_an_inactive_one_is_accepted(string cell, long expectedId)
    {
        var mapped = Map(Row(category: cell));

        Assert.Null(mapped.Error);
        Assert.Equal(expectedId, mapped.Request!.CategoryId);
    }

    [Theory]
    [InlineData("Unknown")]
    [InlineData("")]
    [InlineData(null)]
    public void S3_4_An_unknown_category_is_refused(string? cell)
    {
        var mapped = Map(Row(category: cell));

        Assert.Equal(ErrorCode.CategoryUnknown, mapped.Error);
    }

    [Theory]
    [InlineData("Низкая", Urgency.Low)]
    [InlineData("  СРЕДНЯЯ ", Urgency.Medium)]
    [InlineData("высокая", Urgency.High)]
    public void S3_5_The_three_urgency_values_map_in_any_case(string cell, Urgency expected)
    {
        var mapped = Map(Row(urgency: cell));

        Assert.Equal(expected, mapped.Request!.Urgency);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("Срочно")]
    public void S3_5_An_empty_or_unknown_urgency_is_refused(string? cell)
    {
        var mapped = Map(Row(urgency: cell));

        Assert.Equal(ErrorCode.UrgencyUnknown, mapped.Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \r\n\t ")]
    public void S3_6_An_empty_description_is_refused(string? cell)
    {
        var mapped = Map(Row(description: cell));

        Assert.Equal(ErrorCode.DescriptionRequired, mapped.Error);
    }

    [Fact]
    public void S3_6_One_thousand_code_points_pass_and_one_thousand_and_one_are_cut()
    {
        var exact = new string('ж', 1000);

        Assert.Equal(exact, Map(Row(description: exact)).Request!.Description);
        Assert.Equal(exact, Map(Row(description: exact + "ж")).Request!.Description);
    }

    [Fact]
    public void S3_6_The_cut_never_splits_a_surrogate_pair()
    {
        var thousand = string.Concat(Enumerable.Repeat("\U0001F600", 1000));

        var cut = Map(Row(description: thousand + "\U0001F600")).Request!.Description;

        Assert.Equal(thousand, cut);
        Assert.Equal(1000, cut.EnumerateRunes().Count());
    }

    [Fact]
    public void S3_6_Long_text_in_surrogate_pairs_under_the_limit_in_code_points_is_kept()
    {
        var text = string.Concat(Enumerable.Repeat("\U0001F600", 600));

        Assert.Equal(text, Map(Row(description: text)).Request!.Description);
    }

    [Fact]
    public void S3_6_Line_breaks_become_newlines_and_the_ends_are_trimmed()
    {
        var mapped = Map(Row(description: "  one\r\ntwo\rthree\nfour  "));

        Assert.Equal("one\ntwo\nthree\nfour", mapped.Request!.Description);
    }

    [Fact]
    public void S3_7_A_good_attachment_link_is_kept()
    {
        var mapped = Map(Row(link: "  " + Drive + " "));

        Assert.Equal(Drive, mapped.Request!.AttachmentUrl);
        Assert.False(mapped.LinkDropped);
    }

    [Theory]
    [InlineData("http://drive.google.com/file/d/abc/view")]
    [InlineData("https://evil.example/x")]
    [InlineData("javascript:alert(1)")]
    public void S3_7_A_bad_attachment_link_is_dropped_and_the_request_still_loads(string link)
    {
        var mapped = Map(Row(link: link));

        Assert.Null(mapped.Error);
        Assert.NotNull(mapped.Request);
        Assert.Null(mapped.Request.AttachmentUrl);
        Assert.True(mapped.LinkDropped);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void S3_7_No_attachment_is_not_a_dropped_link(string? link)
    {
        var mapped = Map(Row(link: link));

        Assert.Null(mapped.Request!.AttachmentUrl);
        Assert.False(mapped.LinkDropped);
    }

    [Fact]
    public void S3_7_A_mapped_row_carries_the_row_number_and_the_ids()
    {
        var request = Map(Row(number: 17)).Request!;

        Assert.Equal(17, request.SourceRow);
        Assert.Equal(1, request.VehicleId);
        Assert.Equal(10, request.CategoryId);
        Assert.Equal("No brakes", request.Description);
    }

    [Fact]
    public void S3_8_The_key_is_stable_lowercase_hex_of_sha256()
    {
        var first = Map(Row()).Request!.ImportKey;
        var second = Map(Row()).Request!.ImportKey;

        Assert.Equal(first, second);
        Assert.Matches("^[0-9a-f]{64}$", first);
    }

    [Fact]
    public void S3_8_Every_identifying_field_changes_the_key()
    {
        var baseKey = Map(Row()).Request!.ImportKey;

        var changed = new[]
        {
            Map(Row(serial: 46235.6)),
            Map(Row(vehicle: "31А")),
            Map(Row(category: "Двигатель")),
            Map(Row(description: "No brakes at all")),
            Map(Row(urgency: "Низкая")),
            Map(Row(link: Drive)),
        }.Select(m => m.Request!.ImportKey).ToList();

        Assert.DoesNotContain(baseKey, changed);
        Assert.Equal(changed.Count, changed.Distinct().Count());
    }

    [Fact]
    public void S3_8_The_row_number_and_the_case_of_the_cell_do_not_change_the_key()
    {
        var baseKey = Map(Row()).Request!.ImportKey;

        Assert.Equal(baseKey, Map(Row(number: 99)).Request!.ImportKey);
        Assert.Equal(baseKey, Map(Row(category: " BRAKES ")).Request!.ImportKey);
        Assert.Equal(baseKey, Map(Row(urgency: " ВЫСОКАЯ ")).Request!.ImportKey);
        Assert.Equal(
            ImportRules.ImportKey(Start, "T-17", "Brakes", "text", Urgency.Low, null),
            ImportRules.ImportKey(Start, "t-17", "BRAKES", "text", Urgency.Low, null));
    }

    [Fact]
    public void S3_8_The_key_uses_the_documented_line()
    {
        var key = ImportRules.ImportKey(new DateTimeOffset(2026, 8, 1, 5, 0, 0, TimeSpan.Zero), "T-17", "Brakes", "text", Urgency.High, Drive);

        var expected = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes("2026-08-01T05:00:00Z|t-17|brakes|text|высокая|" + Drive)));
        Assert.Equal(expected, key);
    }

    [Fact]
    public void S3_8_The_lookup_keeps_the_first_of_two_equal_folded_names()
    {
        var lookup = new ImportLookup(
            new[] { Car(1, "A1"), Car(2, "a1") },
            new[] { new Category(1, "Brakes", true), new Category(2, "BRAKES", true) });

        Assert.Equal(1, lookup.FindVehicle("A1")!.Id);
        Assert.Equal(1, lookup.FindCategory("brakes")!.Id);
    }

    [Fact]
    public void S3_8_Missing_arguments_are_rejected()
    {
        var zone = TimeZoneInfo.Utc;

        Assert.Throws<ArgumentNullException>(() => ImportRules.MapRow(null!, Lookup(), zone));
        Assert.Throws<ArgumentNullException>(() => ImportRules.MapRow(Row(), null!, zone));
        Assert.Throws<ArgumentNullException>(() => ImportRules.MapRow(Row(), Lookup(), null!));
        Assert.Throws<ArgumentNullException>(() => new ImportLookup(null!, Array.Empty<Category>()));
        Assert.Throws<ArgumentNullException>(() => new ImportLookup(Array.Empty<Vehicle>(), null!));
        Assert.Throws<ArgumentNullException>(() => ImportRules.ImportKey(Start, null!, "c", "d", Urgency.Low, null));
        Assert.Throws<ArgumentNullException>(() => ImportRules.ImportKey(Start, "n", null!, "d", Urgency.Low, null));
        Assert.Throws<ArgumentNullException>(() => ImportRules.ImportKey(Start, "n", "c", null!, Urgency.Low, null));
    }
}
