using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Bookademic.IntegrationTests.Identity;

/// <summary>US-01 against the real API and PostgreSQL 17 (citext, uq_users_email).</summary>
[Collection(ApiCollection.Name)]
public class RegisterTests(ApiFactory api)
{
    private const string Url = "/api/v1/auth/register";

    private static object Body(string email, string password = "CorrectHorse42!", string fullName = "Ayşe Yılmaz") =>
        new { email, password, fullName };

    private static string NewEmail() => $"student-{Guid.NewGuid():N}@ankarabilim.edu.tr";

    private static async Task<string?> CodeOf(HttpResponseMessage response)
    {
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("code").GetString();
    }

    [Fact]
    public async Task A_school_address_is_201_with_role_STUDENT_and_no_token_needed()
    {
        var email = NewEmail();

        var response = await api.CreateClient().PostAsJsonAsync(Url, Body(email));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("email").GetString().ShouldBe(email);
        body.RootElement.GetProperty("fullName").GetString().ShouldBe("Ayşe Yılmaz");
        body.RootElement.GetProperty("role").GetString().ShouldBe("STUDENT");
        Guid.TryParse(body.RootElement.GetProperty("id").GetString(), out _).ShouldBeTrue();
        body.RootElement.TryGetProperty("passwordHash", out _).ShouldBeFalse();
        response.Headers.Location?.OriginalString
            .ShouldBe($"/api/v1/users/{body.RootElement.GetProperty("id").GetString()}");
    }

    [Fact]
    public async Task Another_domain_is_400_EMAIL_DOMAIN_NOT_ALLOWED()
    {
        var response = await api.CreateClient().PostAsJsonAsync(Url, Body("someone@gmail.com"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("EMAIL_DOMAIN_NOT_ALLOWED");
    }

    [Fact]
    public async Task The_same_address_twice_is_409_EMAIL_ALREADY_REGISTERED_case_insensitive()
    {
        var email = NewEmail();
        var client = api.CreateClient();
        (await client.PostAsJsonAsync(Url, Body(email))).StatusCode.ShouldBe(HttpStatusCode.Created);

        var second = await client.PostAsJsonAsync(Url, Body(email.ToUpperInvariant()));

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(second)).ShouldBe("EMAIL_ALREADY_REGISTERED");
    }

    [Fact]
    public async Task Two_parallel_requests_for_one_address_give_one_201_and_one_409()
    {
        var email = NewEmail();
        var client = api.CreateClient();

        var responses = await Task.WhenAll(
            client.PostAsJsonAsync(Url, Body(email)),
            client.PostAsJsonAsync(Url, Body(email)));

        responses.Select(r => r.StatusCode).OrderBy(s => s)
            .ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict]);
    }

    [Theory]
    [InlineData("not-an-email", "CorrectHorse42!", "Ayşe Yılmaz")]
    [InlineData("x@ankarabilim.edu.tr", "short", "Ayşe Yılmaz")]
    [InlineData("x@ankarabilim.edu.tr", "CorrectHorse42!", "A")]
    [InlineData("x@ankarabilim.edu.tr", "CorrectHorse42!", "A ")]     // too short once trimmed
    [InlineData("x@ankarabilim.edu.tr", "CorrectHorse42!", "  ")]
    public async Task Invalid_fields_are_400_VALIDATION_ERROR(string email, string password, string fullName)
    {
        var response = await api.CreateClient().PostAsJsonAsync(Url, Body(email, password, fullName));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("VALIDATION_ERROR");
    }
}
