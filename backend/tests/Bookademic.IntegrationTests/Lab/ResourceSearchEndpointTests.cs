using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Persistence;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Persistence;
using Bookademic.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.Lab;

/// <summary>
/// US-12 (#16): GET /resources with type, category and availability filters against a real PostgreSQL.
/// Acceptance criteria: filters work together (availability = free for the whole requested interval);
/// no results → 200 + empty list; with a 500-record dataset, p95 response time &lt; 200 ms.
/// The database is shared by all tests, so every test uses its own category name and filters on it.
/// </summary>
[Collection(ApiCollection.Name)]
public class ResourceSearchEndpointTests(ApiFactory api)
{
    private const string Url = "/api/v1/resources";
    private static readonly DateTimeOffset Tomorrow10 = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(1).AddHours(7);

    private static string NewCategory() => "Cat-" + Guid.NewGuid().ToString("N")[..10];

    private static string Iso(DateTimeOffset t) => Uri.EscapeDataString(t.ToString("O"));

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.Clone();
    }

    private static async Task ShouldBeProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        (await JsonOf(response)).GetProperty("code").GetString().ShouldBe(code);
    }

    private async Task<List<Guid>> SearchAsync(string query)
    {
        var response = await api.CreateClientAs(Roles.Student).GetAsync($"{Url}?{query}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await JsonOf(response);
        return body.EnumerateArray().Select(r => r.GetProperty("id").GetGuid()).ToList();
    }

    private async Task<Guid> AddResourceAsync(string category, ResourceType type = ResourceType.DEVICE, string name = "Test device")
    {
        var resource = new Resource(Guid.NewGuid(), name, type, category, "B-204 Electronics Lab", serialNumber: null);
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LabDbContext>();
        db.Resources.Add(resource);
        await db.SaveChangesAsync();
        return resource.Id;
    }

    private async Task PutInMaintenanceAsync(Guid resourceId)
    {
        // US-16 (maintenance endpoints) is Final; the status is set directly for this test.
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LabDbContext>();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE lab.resources SET status = 'MAINTENANCE', maintenance_reason = 'Calibration' WHERE id = {resourceId}");
    }

    private async Task ReserveAsync(Guid resourceId, DateTimeOffset start, DateTimeOffset end,
        ReservationStatus status = ReservationStatus.APPROVED)
    {
        var owner = Guid.NewGuid();
        var reservation = new Reservation(Guid.NewGuid(), ReservationKind.LAB, resourceId, owner, start, end, "search test", status);
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        db.Reservations.Add(reservation);
        db.StatusChanges.Add(new StatusChange(reservation.Id, null, status, owner, null));
        await db.SaveChangesAsync();
    }

    // ---- type and category ---------------------------------------------------------------------------

    [Fact]
    public async Task Category_filter_returns_only_that_category_case_insensitive()
    {
        var category = NewCategory();
        var a = await AddResourceAsync(category);
        var b = await AddResourceAsync(category, ResourceType.ROOM);
        await AddResourceAsync(NewCategory());

        var found = await SearchAsync($"category={category.ToUpperInvariant()}");

        found.ShouldBe(new[] { a, b }, ignoreOrder: true);
    }

    [Fact]
    public async Task Type_and_category_combine_with_AND()
    {
        var category = NewCategory();
        var device = await AddResourceAsync(category, ResourceType.DEVICE);
        await AddResourceAsync(category, ResourceType.ROOM);

        var found = await SearchAsync($"category={category}&type=DEVICE");

        found.ShouldBe(new[] { device });
    }

    [Fact]
    public async Task The_response_has_the_Resource_fields_of_the_contract()
    {
        var category = NewCategory();
        var id = await AddResourceAsync(category, ResourceType.DEVICE, "Rigol DS1054Z");

        var body = await JsonOf(await api.CreateClientAs(Roles.Student).GetAsync($"{Url}?category={category}"));

        var item = body[0];
        item.GetProperty("id").GetGuid().ShouldBe(id);
        item.GetProperty("name").GetString().ShouldBe("Rigol DS1054Z");
        item.GetProperty("type").GetString().ShouldBe("DEVICE");
        item.GetProperty("category").GetString().ShouldBe(category);
        item.GetProperty("location").GetString().ShouldBe("B-204 Electronics Lab");
        item.GetProperty("status").GetString().ShouldBe("AVAILABLE");
    }

    [Fact]
    public async Task No_match_is_200_with_an_empty_list()
    {
        var found = await SearchAsync($"category={NewCategory()}");

        found.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_filters_every_resource_is_listed()
    {
        var category = NewCategory();
        var id = await AddResourceAsync(category);

        var found = await SearchAsync("");

        found.ShouldContain(id);
    }

    // ---- availability --------------------------------------------------------------------------------

    [Fact]
    public async Task Availability_returns_only_resources_free_for_the_whole_interval()
    {
        var category = NewCategory();
        var free = await AddResourceAsync(category, name: "free");
        var busyAtStart = await AddResourceAsync(category, name: "busy at start");
        var busyInMiddle = await AddResourceAsync(category, name: "busy in the middle");
        var busyBefore = await AddResourceAsync(category, name: "busy just before");

        var from = Tomorrow10;
        var to = Tomorrow10.AddHours(2);
        await ReserveAsync(busyAtStart, from.AddMinutes(-30), from.AddMinutes(30));
        await ReserveAsync(busyInMiddle, from.AddMinutes(45), from.AddMinutes(75));
        await ReserveAsync(busyBefore, from.AddHours(-1), from);   // ends exactly at "from": [start, end) does not overlap

        var found = await SearchAsync($"category={category}&availableFrom={Iso(from)}&availableTo={Iso(to)}");

        found.ShouldBe(new[] { free, busyBefore }, ignoreOrder: true);
    }

    [Theory]
    [InlineData(ReservationStatus.CANCELLED)]
    [InlineData(ReservationStatus.REJECTED)]
    public async Task Cancelled_or_rejected_reservations_do_not_make_a_resource_busy(ReservationStatus status)
    {
        var category = NewCategory();
        var id = await AddResourceAsync(category);
        await ReserveAsync(id, Tomorrow10, Tomorrow10.AddHours(1), status);

        var found = await SearchAsync($"category={category}&availableFrom={Iso(Tomorrow10)}&availableTo={Iso(Tomorrow10.AddHours(1))}");

        found.ShouldBe(new[] { id });
    }

    [Fact]
    public async Task A_resource_in_maintenance_is_not_available()
    {
        var category = NewCategory();
        var ok = await AddResourceAsync(category);
        var broken = await AddResourceAsync(category);
        await PutInMaintenanceAsync(broken);

        var available = await SearchAsync($"category={category}&availableFrom={Iso(Tomorrow10)}&availableTo={Iso(Tomorrow10.AddHours(1))}");
        var all = await SearchAsync($"category={category}");

        available.ShouldBe(new[] { ok });
        all.ShouldBe(new[] { ok, broken }, ignoreOrder: true);
    }

    [Fact]
    public async Task All_three_filters_combine_with_AND()
    {
        var category = NewCategory();
        var freeDevice = await AddResourceAsync(category, ResourceType.DEVICE);
        var busyDevice = await AddResourceAsync(category, ResourceType.DEVICE);
        await AddResourceAsync(category, ResourceType.ROOM);
        await ReserveAsync(busyDevice, Tomorrow10, Tomorrow10.AddHours(1));

        var found = await SearchAsync(
            $"type=DEVICE&category={category}&availableFrom={Iso(Tomorrow10)}&availableTo={Iso(Tomorrow10.AddHours(1))}");

        found.ShouldBe(new[] { freeDevice });
    }

    // ---- errors --------------------------------------------------------------------------------------

    [Fact]
    public async Task Only_one_end_of_the_interval_is_400_VALIDATION_ERROR()
    {
        var client = api.CreateClientAs(Roles.Student);

        await ShouldBeProblem(await client.GetAsync($"{Url}?availableFrom={Iso(Tomorrow10)}"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ShouldBeProblem(await client.GetAsync($"{Url}?availableTo={Iso(Tomorrow10)}"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task An_interval_that_ends_before_it_starts_is_400_INVALID_INTERVAL()
    {
        var response = await api.CreateClientAs(Roles.Student)
            .GetAsync($"{Url}?availableFrom={Iso(Tomorrow10)}&availableTo={Iso(Tomorrow10.AddHours(-1))}");

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "INVALID_INTERVAL");
    }

    [Theory]
    [InlineData("LAPTOP")]
    [InlineData("7")]
    public async Task An_unknown_type_is_400_VALIDATION_ERROR(string type)
    {
        var response = await api.CreateClientAs(Roles.Student).GetAsync($"{Url}?type={type}");

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task Without_a_token_it_is_401()
    {
        var response = await api.CreateClient().GetAsync(Url);

        await ShouldBeProblem(response, HttpStatusCode.Unauthorized, "UNAUTHORIZED");
    }

    // ---- performance (NFR-PERF-01) -------------------------------------------------------------------

    [Fact]
    public async Task With_500_resources_the_combined_filter_has_p95_under_200_ms()
    {
        var category = NewCategory();
        await using (var scope = api.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LabDbContext>();
            for (var i = 0; i < 500; i++)
                db.Resources.Add(new Resource(Guid.NewGuid(), $"Device {i}", i % 5 == 0 ? ResourceType.ROOM : ResourceType.DEVICE,
                    category, "B-204", serialNumber: null));
            await db.SaveChangesAsync();
        }

        var client = api.CreateClientAs(Roles.Student);
        var url = $"{Url}?type=DEVICE&category={category}&availableFrom={Iso(Tomorrow10)}&availableTo={Iso(Tomorrow10.AddHours(1))}";

        for (var i = 0; i < 3; i++)   // warm-up: JIT and connection pool
            (await client.GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var times = new List<double>();
        for (var i = 0; i < 20; i++)
        {
            var watch = Stopwatch.StartNew();
            var response = await client.GetAsync(url);
            watch.Stop();
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            times.Add(watch.Elapsed.TotalMilliseconds);
        }

        times.Sort();
        var p95 = times[(int)Math.Ceiling(0.95 * times.Count) - 1];
        p95.ShouldBeLessThan(200);
    }
}
