using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Persistence;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Persistence;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Persistence;
using Bookademic.SharedKernel.Security;
using Bookademic.SharedKernel.Time;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.Identity;

/// <summary>
/// US-05 (#9, FR-M1-09, UC-7) against the real API and PostgreSQL: GET /reports/usage reads M2, M3 and M4
/// through their contracts. The database is shared with other tests, so every test looks only at its own rows.
/// </summary>
[Collection(ApiCollection.Name)]
public class UsageReportTests(ApiFactory api)
{
    private const string Url = "/api/v1/reports/usage";

    // The next Monday (never today), so the slots of a new weekly hour exist and no rule about the past applies.
    private static readonly DateOnly Monday = NextMonday();

    private static DateOnly NextMonday()
    {
        var today = Istanbul.DateOf(DateTimeOffset.UtcNow);
        var days = ((int)DayOfWeek.Monday - (int)today.DayOfWeek + 7) % 7;
        return today.AddDays(days == 0 ? 7 : days);
    }

    private static DateTimeOffset At(DateOnly day, int hour) =>
        new(day.ToDateTime(new TimeOnly(hour, 0)), TimeSpan.FromHours(3));

    private static string Query(DateOnly from, DateOnly to) => $"{Url}?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}";

    private static async Task<string?> CodeOf(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    private async Task<Guid> AddResourceAsync()
    {
        var resource = new Resource(Guid.NewGuid(), $"Report scope {Guid.NewGuid():N}"[..24], ResourceType.DEVICE,
            "Oscilloscope", "B-204 Electronics Lab", null);
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LabDbContext>();
        db.Resources.Add(resource);
        await db.SaveChangesAsync();
        return resource.Id;
    }

    private async Task InsertLabAsync(Guid resourceId, DateTimeOffset start, DateTimeOffset end, ReservationStatus status)
    {
        var owner = Guid.NewGuid();
        var reservation = new Reservation(Guid.NewGuid(), ReservationKind.LAB, resourceId, owner, start, end, "report test", status);
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        db.Reservations.Add(reservation);
        db.StatusChanges.Add(new StatusChange(reservation.Id, null, status, owner, null));
        await db.SaveChangesAsync();
    }

    private async Task<Guid> AddUserAsync(string name)
    {
        var user = User.RegisterStudent($"report-{Guid.NewGuid():N}@ankarabilim.edu.tr", name, DateTimeOffset.UtcNow);
        user.SetPasswordHash("not-used-in-these-tests");
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    [Theory]
    [InlineData(Roles.Student)]
    [InlineData(Roles.Instructor)]
    [InlineData(Roles.ResearchAssistant)]
    public async Task Other_roles_get_403(string role)
    {
        var response = await api.CreateClientAs(role).GetAsync(Query(Monday, Monday.AddDays(4)));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Without_a_token_it_is_401()
    {
        (await api.CreateClient().GetAsync(Query(Monday, Monday.AddDays(4)))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task From_after_to_is_400_VALIDATION_ERROR()
    {
        var response = await api.CreateClientAs(Roles.Secretary).GetAsync(Query(Monday.AddDays(4), Monday));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("VALIDATION_ERROR");
    }

    [Fact]
    public async Task A_missing_date_is_400_VALIDATION_ERROR()
    {
        var response = await api.CreateClientAs(Roles.Admin).GetAsync($"{Url}?from={Monday:yyyy-MM-dd}");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("VALIDATION_ERROR");
    }

    [Fact]
    public async Task A_resource_without_reservations_is_listed_with_zero_values()
    {
        var resourceId = await AddResourceAsync();

        var response = await api.CreateClientAs(Roles.Admin).GetAsync(Query(Monday, Monday.AddDays(4)));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var report = await response.Content.ReadFromJsonAsync<JsonElement>();
        report.GetProperty("from").GetString().ShouldBe(Monday.ToString("yyyy-MM-dd"));
        report.GetProperty("to").GetString().ShouldBe(Monday.AddDays(4).ToString("yyyy-MM-dd"));
        var row = report.GetProperty("resources").EnumerateArray()
            .Single(r => r.GetProperty("resourceId").GetGuid() == resourceId);
        row.GetProperty("utilisationRate").GetDouble().ShouldBe(0);
        row.GetProperty("reservationCount").GetInt32().ShouldBe(0);
        row.GetProperty("cancellationCount").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Secretary_sees_reservations_cancellations_and_utilisation_of_a_device()
    {
        var resourceId = await AddResourceAsync();
        await InsertLabAsync(resourceId, At(Monday, 10), At(Monday, 12), ReservationStatus.APPROVED);        // 120 min
        await InsertLabAsync(resourceId, At(Monday.AddDays(1), 9), At(Monday.AddDays(1), 10), ReservationStatus.COMPLETED); // 60 min
        await InsertLabAsync(resourceId, At(Monday, 14), At(Monday, 15), ReservationStatus.CANCELLED);
        await InsertLabAsync(resourceId, At(Monday.AddDays(7), 10), At(Monday.AddDays(7), 11), ReservationStatus.APPROVED); // outside

        var report = await api.CreateClientAs(Roles.Secretary).GetFromJsonAsync<JsonElement>(Query(Monday, Monday.AddDays(4)));

        var row = report.GetProperty("resources").EnumerateArray()
            .Single(r => r.GetProperty("resourceId").GetGuid() == resourceId);
        row.GetProperty("reservationCount").GetInt32().ShouldBe(2);
        row.GetProperty("cancellationCount").GetInt32().ShouldBe(1);
        row.GetProperty("utilisationRate").GetDouble().ShouldBe(Math.Round(180.0 / 3000, 4));   // 5 days × 10 h open
    }

    [Fact]
    public async Task A_weekly_office_hour_appears_with_its_host_and_slots()
    {
        var hostId = await AddUserAsync("Dr. Report Host");
        var created = await api.CreateClientAs(Roles.Instructor, hostId).PostAsJsonAsync("/api/v1/office-hours",
            new { type = "OFFICE_HOUR", dayOfWeek = "TUESDAY", startTime = "10:00", endTime = "11:00", slotMinutes = 30, location = "A-101" });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var scheduleId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var report = await api.CreateClientAs(Roles.Secretary).GetFromJsonAsync<JsonElement>(Query(Monday, Monday.AddDays(6)));

        var row = report.GetProperty("officeHours").EnumerateArray()
            .Single(r => r.GetProperty("scheduleId").GetGuid() == scheduleId);
        row.GetProperty("hostName").GetString().ShouldBe("Dr. Report Host");
        row.GetProperty("type").GetString().ShouldBe("OFFICE_HOUR");
        row.GetProperty("slotCount").GetInt32().ShouldBe(2);   // one Tuesday, 10:00 and 10:30
        row.GetProperty("bookedCount").GetInt32().ShouldBe(0);
        row.GetProperty("cancelledCount").GetInt32().ShouldBe(0);
    }
}
