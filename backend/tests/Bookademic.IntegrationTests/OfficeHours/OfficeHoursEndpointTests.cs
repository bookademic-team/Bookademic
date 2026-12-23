using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.SharedKernel.Security;
using Bookademic.SharedKernel.Time;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.OfficeHours;

// US-17 (#21): POST/GET /office-hours and GET /office-hours/{id}/slots against a real PostgreSQL.
[Collection(ApiCollection.Name)]
public class OfficeHoursEndpointTests(ApiFactory api)
{
    private static object Body(string type = "OFFICE_HOUR", string day = "MONDAY", string start = "10:00",
        string end = "12:00", int slotMinutes = 30, string? deviceCategory = null) =>
        new { type, dayOfWeek = day, startTime = start, endTime = end, slotMinutes, location = "A-101", deviceCategory };

    private static async Task<string?> CodeOf(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    [Fact]
    public async Task Instructor_creates_an_office_hour_and_its_slots_are_listed()
    {
        var hostId = Guid.NewGuid();
        var client = api.CreateClientAs(Roles.Instructor, hostId);

        var response = await client.PostAsJsonAsync("/api/v1/office-hours", Body(day: "TUESDAY", start: "14:00", end: "16:00"));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        response.Headers.Location.ShouldBeNull(); // the contract has no GET /office-hours/{id}
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        created.GetProperty("hostId").GetGuid().ShouldBe(hostId);
        created.GetProperty("dayOfWeek").GetString().ShouldBe("TUESDAY");
        created.GetProperty("startTime").GetString().ShouldBe("14:00");
        created.GetProperty("active").GetBoolean().ShouldBeTrue();
        var id = created.GetProperty("id").GetGuid();

        var from = DateTimeOffset.UtcNow;
        var slots = await client.GetFromJsonAsync<JsonElement[]>(
            $"/api/v1/office-hours/{id}/slots?from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(from.AddDays(14).ToString("O"))}");
        slots.ShouldNotBeNull();
        slots.Length.ShouldBeInRange(4, 8); // 4 slots per Tuesday, one or two Tuesdays in 14 days
        slots.ShouldAllBe(s => s.GetProperty("available").GetBoolean());

        var list = await client.GetFromJsonAsync<JsonElement[]>($"/api/v1/office-hours?hostId={hostId}");
        list!.Single().GetProperty("id").GetGuid().ShouldBe(id);
    }

    [Fact]
    public async Task Slots_are_generated_until_the_semester_end_and_not_after_it()
    {
        var client = api.CreateClientAs(Roles.Instructor);
        var response = await client.PostAsJsonAsync("/api/v1/office-hours", Body(day: "FRIDAY"));
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var from = DateTimeOffset.UtcNow;
        var slots = await client.GetFromJsonAsync<JsonElement[]>(
            $"/api/v1/office-hours/{id}/slots?from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(from.AddDays(200).ToString("O"))}");

        var configuration = api.Services.GetRequiredService<IConfiguration>();
        var lastDay = SemesterEnd.For(Istanbul.DateOf(from), configuration[SemesterEnd.ConfigurationKey]);
        var lastSlotDay = Istanbul.DateOf(slots![^1].GetProperty("startsAt").GetDateTimeOffset());
        lastSlotDay.ShouldBeInRange(lastDay.AddDays(-6), lastDay); // the last Friday of the semester
    }

    [Fact]
    public async Task Overlapping_hours_of_the_same_host_are_409_SCHEDULE_OVERLAP()
    {
        var client = api.CreateClientAs(Roles.ResearchAssistant);
        (await client.PostAsJsonAsync("/api/v1/office-hours", Body("SUPPORT", "WEDNESDAY", "10:00", "12:00")))
            .StatusCode.ShouldBe(HttpStatusCode.Created);

        var overlap = await client.PostAsJsonAsync("/api/v1/office-hours",
            Body("TRAINING", "WEDNESDAY", "11:00", "13:00", deviceCategory: "Oscilloscope"));
        overlap.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(overlap)).ShouldBe("SCHEDULE_OVERLAP");

        var backToBack = await client.PostAsJsonAsync("/api/v1/office-hours",
            Body("TRAINING", "WEDNESDAY", "12:00", "13:00", deviceCategory: "Oscilloscope"));
        backToBack.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Another_host_may_use_the_same_time()
    {
        (await api.CreateClientAs(Roles.Instructor).PostAsJsonAsync("/api/v1/office-hours", Body(day: "THURSDAY")))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
        (await api.CreateClientAs(Roles.Instructor).PostAsJsonAsync("/api/v1/office-hours", Body(day: "THURSDAY")))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Theory]
    [InlineData(Roles.Instructor, "SUPPORT")]
    [InlineData(Roles.ResearchAssistant, "OFFICE_HOUR")]
    [InlineData(Roles.Student, "OFFICE_HOUR")]
    public async Task Wrong_role_for_the_type_is_403(string role, string type)
    {
        var response = await api.CreateClientAs(role).PostAsJsonAsync("/api/v1/office-hours", Body(type));
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeOf(response)).ShouldBe("FORBIDDEN");
    }

    [Fact]
    public async Task TRAINING_without_device_category_is_400()
    {
        var response = await api.CreateClientAs(Roles.ResearchAssistant)
            .PostAsJsonAsync("/api/v1/office-hours", Body("TRAINING"));
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("VALIDATION_ERROR");
    }

    [Fact]
    public async Task Malformed_time_is_400()
    {
        var response = await api.CreateClientAs(Roles.Instructor)
            .PostAsJsonAsync("/api/v1/office-hours", Body(start: "9am"));
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Slots_of_an_unknown_schedule_are_404()
    {
        var now = DateTimeOffset.UtcNow;
        var response = await api.CreateClientAs(Roles.Student).GetAsync(
            $"/api/v1/office-hours/{Guid.NewGuid()}/slots?from={Uri.EscapeDataString(now.ToString("O"))}&to={Uri.EscapeDataString(now.AddDays(7).ToString("O"))}");
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Two_parallel_overlapping_requests_of_the_same_host_give_one_201_and_one_409()
    {
        var hostId = Guid.NewGuid();
        var first = api.CreateClientAs(Roles.Instructor, hostId);
        var second = api.CreateClientAs(Roles.Instructor, hostId);

        var responses = await Task.WhenAll(
            first.PostAsJsonAsync("/api/v1/office-hours", Body(day: "SATURDAY", start: "10:00", end: "12:00")),
            second.PostAsJsonAsync("/api/v1/office-hours", Body(day: "SATURDAY", start: "11:00", end: "13:00")));

        responses.Select(r => r.StatusCode).OrderBy(s => s)
            .ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict]);
        var list = await first.GetFromJsonAsync<JsonElement[]>($"/api/v1/office-hours?hostId={hostId}");
        list!.Length.ShouldBe(1);
    }

    [Theory]
    [InlineData("""{"type":"OFFICE_HOUR","dayOfWeek":9,"startTime":"10:00","endTime":"12:00","slotMinutes":30,"location":"A-101"}""")]
    [InlineData("""{"type":7,"dayOfWeek":"MONDAY","startTime":"10:00","endTime":"12:00","slotMinutes":30,"location":"A-101"}""")]
    public async Task Numeric_enum_values_outside_the_list_are_400_VALIDATION_ERROR(string json)
    {
        var response = await api.CreateClientAs(Roles.Instructor).PostAsync("/api/v1/office-hours",
            new StringContent(json, System.Text.Encoding.UTF8, "application/json"));
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("VALIDATION_ERROR");
    }

    [Fact]
    public async Task Slots_without_from_and_to_are_400()
    {
        var created = await (await api.CreateClientAs(Roles.Instructor)
            .PostAsJsonAsync("/api/v1/office-hours", Body(day: "SUNDAY"))).Content.ReadFromJsonAsync<JsonElement>();
        var response = await api.CreateClientAs(Roles.Student)
            .GetAsync($"/api/v1/office-hours/{created.GetProperty("id").GetGuid()}/slots");
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("VALIDATION_ERROR");
    }
}
