using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.Lab.Persistence;
using Bookademic.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.Lab;

/// <summary>
/// US-11 (#15): POST /resources, GET /resources/{id}, PUT /resources/{id} against a real PostgreSQL.
/// Every acceptance criterion of the backlog has at least one test here (DoD).
/// The database is shared by all tests, so every test uses its own serial numbers.
/// </summary>
[Collection(ApiCollection.Name)]
public class ResourcesEndpointTests(ApiFactory api)
{
    private const string Url = "/api/v1/resources";

    private static string NewSerial() => "SN-" + Guid.NewGuid().ToString("N")[..12];

    private static object Body(string name = "Rigol DS1054Z", string? type = "DEVICE", string? category = "Oscilloscope",
        string? location = "B-204 Electronics Lab", string? serialNumber = null) =>
        new { name, type, category, location, serialNumber };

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

    private async Task<string> CreateAsync(string? serialNumber = null, string name = "Rigol DS1054Z")
    {
        var response = await api.CreateClientAs(Roles.ResearchAssistant).PostAsJsonAsync(Url, Body(name, serialNumber: serialNumber));
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await JsonOf(response)).GetProperty("id").GetString()!;
    }

    // ---- POST /resources ---------------------------------------------------------------------------

    [Fact]
    public async Task Research_assistant_creates_a_device_201_AVAILABLE_with_Location_header()
    {
        var serial = NewSerial();
        var response = await api.CreateClientAs(Roles.ResearchAssistant).PostAsJsonAsync(Url, Body(serialNumber: serial));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await JsonOf(response);
        var id = body.GetProperty("id").GetString();
        body.GetProperty("name").GetString().ShouldBe("Rigol DS1054Z");
        body.GetProperty("type").GetString().ShouldBe("DEVICE");
        body.GetProperty("serialNumber").GetString().ShouldBe(serial);
        body.GetProperty("status").GetString().ShouldBe("AVAILABLE");
        response.Headers.Location?.ToString().ShouldBe($"/api/v1/resources/{id}");
    }

    [Fact]
    public async Task Admin_creates_a_room_without_serial_number()
    {
        var response = await api.CreateClientAs(Roles.Admin)
            .PostAsJsonAsync(Url, Body("B-205 Computer Lab", "ROOM", "Lab room", "Building B, floor 2"));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await JsonOf(response);
        body.GetProperty("type").GetString().ShouldBe("ROOM");
        body.GetProperty("serialNumber").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Two_resources_without_serial_number_do_not_clash()
    {
        await CreateAsync(serialNumber: null);
        await CreateAsync(serialNumber: "   "); // blank = no serial number
    }

    [Theory]
    [InlineData("name")]
    [InlineData("type")]
    [InlineData("category")]
    [InlineData("location")]
    public async Task A_missing_required_field_is_400_VALIDATION_ERROR(string missing)
    {
        var body = new Dictionary<string, object?>
        {
            ["name"] = "Rigol DS1054Z",
            ["type"] = "DEVICE",
            ["category"] = "Oscilloscope",
            ["location"] = "B-204"
        };
        body.Remove(missing);

        var response = await api.CreateClientAs(Roles.ResearchAssistant).PostAsJsonAsync(Url, body);

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task A_name_longer_than_120_characters_is_400()
    {
        var response = await api.CreateClientAs(Roles.ResearchAssistant).PostAsJsonAsync(Url, Body(new string('a', 121)));
        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task An_unknown_type_is_400()
    {
        var response = await api.CreateClientAs(Roles.ResearchAssistant).PostAsJsonAsync(Url, Body(type: "LAPTOP"));
        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    // A number is read as an enum value; 7 is not DEVICE (0) or ROOM (1) and must stop at validation,
    // not at the database CHECK (which would be a 500).
    [Theory]
    [InlineData(7)]
    [InlineData(-1)]
    public async Task A_numeric_type_that_is_not_DEVICE_or_ROOM_is_400(int type)
    {
        var body = new { name = "Rigol DS1054Z", type, category = "Oscilloscope", location = "B-204" };

        var create = await api.CreateClientAs(Roles.ResearchAssistant).PostAsJsonAsync(Url, body);
        await ShouldBeProblem(create, HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        var id = await CreateAsync(NewSerial());
        var edit = await api.CreateClientAs(Roles.ResearchAssistant).PutAsJsonAsync($"{Url}/{id}", body);
        await ShouldBeProblem(edit, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task A_duplicate_serial_number_is_409_DUPLICATE_SERIAL_NUMBER()
    {
        var serial = NewSerial();
        await CreateAsync(serial);

        var response = await api.CreateClientAs(Roles.Admin).PostAsJsonAsync(Url, Body("Second scope", serialNumber: serial));

        await ShouldBeProblem(response, HttpStatusCode.Conflict, "DUPLICATE_SERIAL_NUMBER");
    }

    [Fact]
    public async Task The_same_serial_number_sent_twice_at_the_same_moment_creates_one_resource()
    {
        var serial = NewSerial();
        var client = api.CreateClientAs(Roles.ResearchAssistant);

        var responses = await Task.WhenAll(
            client.PostAsJsonAsync(Url, Body("Scope A", serialNumber: serial)),
            client.PostAsJsonAsync(Url, Body("Scope B", serialNumber: serial)));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(1);
    }

    [Theory]
    [InlineData(Roles.Student)]
    [InlineData(Roles.Instructor)]
    [InlineData(Roles.Secretary)]
    public async Task Other_roles_cannot_create_403_FORBIDDEN(string role)
    {
        var response = await api.CreateClientAs(role).PostAsJsonAsync(Url, Body());
        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task Without_a_token_it_is_401()
    {
        var response = await api.CreateClient().PostAsJsonAsync(Url, Body());
        await ShouldBeProblem(response, HttpStatusCode.Unauthorized, "UNAUTHORIZED");
    }

    // ---- GET /resources/{id} -----------------------------------------------------------------------

    [Fact]
    public async Task Any_signed_in_user_reads_one_resource()
    {
        var id = await CreateAsync(NewSerial());

        var response = await api.CreateClientAs(Roles.Student).GetAsync($"{Url}/{id}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(response)).GetProperty("id").GetString().ShouldBe(id);
    }

    [Fact]
    public async Task Reading_an_unknown_resource_is_404_NOT_FOUND()
    {
        var response = await api.CreateClientAs(Roles.Student).GetAsync($"{Url}/{Guid.NewGuid()}");
        await ShouldBeProblem(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    // ---- PUT /resources/{id} -----------------------------------------------------------------------

    [Fact]
    public async Task Edit_changes_name_and_location_200()
    {
        var serial = NewSerial();
        var id = await CreateAsync(serial);

        var response = await api.CreateClientAs(Roles.ResearchAssistant)
            .PutAsJsonAsync($"{Url}/{id}", Body("Rigol DS1104Z", location: "B-206", serialNumber: serial));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await JsonOf(response);
        body.GetProperty("name").GetString().ShouldBe("Rigol DS1104Z");
        body.GetProperty("location").GetString().ShouldBe("B-206");
    }

    [Fact]
    public async Task Keeping_its_own_serial_number_is_not_a_duplicate()
    {
        var serial = NewSerial();
        var id = await CreateAsync(serial);

        var response = await api.CreateClientAs(Roles.ResearchAssistant)
            .PutAsJsonAsync($"{Url}/{id}", Body("Renamed", serialNumber: serial));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Edit_to_a_serial_number_of_another_resource_is_409()
    {
        var taken = NewSerial();
        await CreateAsync(taken);
        var id = await CreateAsync(NewSerial());

        var response = await api.CreateClientAs(Roles.ResearchAssistant)
            .PutAsJsonAsync($"{Url}/{id}", Body(serialNumber: taken));

        await ShouldBeProblem(response, HttpStatusCode.Conflict, "DUPLICATE_SERIAL_NUMBER");
    }

    [Fact]
    public async Task Edit_with_a_missing_field_is_400()
    {
        var id = await CreateAsync(NewSerial());

        var response = await api.CreateClientAs(Roles.ResearchAssistant)
            .PutAsJsonAsync($"{Url}/{id}", Body(category: null));

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task Edit_of_an_unknown_resource_is_404()
    {
        var response = await api.CreateClientAs(Roles.ResearchAssistant)
            .PutAsJsonAsync($"{Url}/{Guid.NewGuid()}", Body());

        await ShouldBeProblem(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task A_student_cannot_edit_403()
    {
        var id = await CreateAsync(NewSerial());

        var response = await api.CreateClientAs(Roles.Student).PutAsJsonAsync($"{Url}/{id}", Body());

        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task Edit_does_not_change_status_or_maintenance_reason()
    {
        var id = await CreateAsync(NewSerial());
        await using (var scope = api.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LabDbContext>();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE lab.resources SET status = 'MAINTENANCE', maintenance_reason = 'Calibration' WHERE id = {Guid.Parse(id)}");
        }

        var response = await api.CreateClientAs(Roles.ResearchAssistant).PutAsJsonAsync($"{Url}/{id}", Body("Renamed"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(response)).GetProperty("status").GetString().ShouldBe("MAINTENANCE");
    }
}
