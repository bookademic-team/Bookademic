using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Bookademic.SharedKernel.Security;

namespace Bookademic.IntegrationTests;

/// <summary>
/// Retro R3 (Sprint 3): one global rule for enum values instead of a check in every story (#110, #115, #117, #124).
/// Only the names of the OpenAPI enums are accepted, in JSON bodies and in query strings; numbers are 400 VALIDATION_ERROR.
/// </summary>
[Collection(ApiCollection.Name)]
public class EnumBindingTests(ApiFactory api)
{
    private static async Task ShouldBeValidationError(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        doc.RootElement.GetProperty("code").GetString().ShouldBe("VALIDATION_ERROR");
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    [Theory]
    [InlineData("0")]       // defined value (DEVICE) as a number
    [InlineData("7")]       // undefined value
    [InlineData("\"1\"")]   // number in a string
    public async Task A_number_for_an_enum_in_a_JSON_body_is_400(string type)
    {
        var response = await api.CreateClientAs(Roles.ResearchAssistant).PostAsync("/api/v1/resources",
            Json($$"""{ "name": "Scope", "type": {{type}}, "category": "Oscilloscope", "location": "B-204" }"""));

        await ShouldBeValidationError(response);
    }

    [Fact]
    public async Task A_number_for_a_weekday_in_a_JSON_body_is_400()
    {
        var response = await api.CreateClientAs(Roles.Instructor).PostAsJsonAsync("/api/v1/office-hours",
            new { type = "OFFICE_HOUR", dayOfWeek = 1, startTime = "10:00", endTime = "12:00", slotMinutes = 20, location = "A-101" });

        await ShouldBeValidationError(response);
    }

    [Theory]
    [InlineData("type=0")]
    [InlineData("type=9")]
    [InlineData("type=-1")]
    [InlineData("type=DEVICE,ROOM")]
    [InlineData("type=PRINTER")]
    public async Task A_number_or_an_unknown_name_in_the_query_is_400(string query)
    {
        var response = await api.CreateClientAs(Roles.Student).GetAsync($"/api/v1/resources?{query}");
        await ShouldBeValidationError(response);
    }

    [Theory]
    [InlineData("type=DEVICE")]
    [InlineData("type=device")]
    [InlineData("type=")]
    [InlineData("")]
    public async Task Names_in_any_case_and_an_empty_value_are_accepted(string query)
    {
        var response = await api.CreateClientAs(Roles.Student).GetAsync($"/api/v1/resources?{query}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Enums_are_still_written_as_names()
    {
        var response = await api.CreateClientAs(Roles.ResearchAssistant).PostAsJsonAsync("/api/v1/resources",
            new { name = $"Scope {Guid.NewGuid():N}", type = "DEVICE", category = "Oscilloscope", location = "B-204" });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        doc.RootElement.GetProperty("type").GetString().ShouldBe("DEVICE");
    }
}
