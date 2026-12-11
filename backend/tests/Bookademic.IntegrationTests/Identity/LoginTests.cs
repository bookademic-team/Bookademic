using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.SharedKernel.Security;

namespace Bookademic.IntegrationTests.Identity;

/// <summary>US-02 against the real API: login, the issued token on a protected endpoint, GET /users/me.</summary>
[Collection(ApiCollection.Name)]
public class LoginTests(ApiFactory api)
{
    private const string Password = "CorrectHorse42!";

    private async Task<string> RegisterAsync()
    {
        var email = $"student-{Guid.NewGuid():N}@ankarabilim.edu.tr";
        var response = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = Password, fullName = "Ayşe Yılmaz" });
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return email;
    }

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        api.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { email, password });

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    [Fact]
    public async Task Valid_credentials_are_200_with_a_TokenResponse()
    {
        var email = await RegisterAsync();

        var response = await LoginAsync(email, Password);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await JsonAsync(response);
        body.GetProperty("tokenType").GetString().ShouldBe("Bearer");
        body.GetProperty("expiresIn").GetInt32().ShouldBe(3600);
        body.GetProperty("accessToken").GetString().ShouldNotBeNullOrWhiteSpace();
        body.GetProperty("user").GetProperty("email").GetString().ShouldBe(email);
        body.GetProperty("user").GetProperty("role").GetString().ShouldBe("STUDENT");
    }

    [Fact]
    public async Task The_issued_token_opens_users_me_with_the_callers_role()
    {
        var email = await RegisterAsync();
        var token = (await JsonAsync(await LoginAsync(email, Password))).GetProperty("accessToken").GetString();
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.GetAsync("/api/v1/users/me");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var me = await JsonAsync(response);
        me.GetProperty("email").GetString().ShouldBe(email);
        me.GetProperty("role").GetString().ShouldBe("STUDENT");
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_are_the_same_401_UNAUTHORIZED()
    {
        var email = await RegisterAsync();

        var wrongPassword = await LoginAsync(email, "wrong-password");
        var unknownEmail = await LoginAsync($"nobody-{Guid.NewGuid():N}@ankarabilim.edu.tr", Password);

        foreach (var response in new[] { wrongPassword, unknownEmail })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        }
        var a = await JsonAsync(wrongPassword);
        var b = await JsonAsync(unknownEmail);
        a.GetProperty("code").GetString().ShouldBe("UNAUTHORIZED");
        b.GetProperty("code").GetString().ShouldBe("UNAUTHORIZED");
        b.GetProperty("detail").GetString().ShouldBe(a.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task A_missing_field_is_400_VALIDATION_ERROR()
    {
        var response = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { email = "x@ankarabilim.edu.tr" });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await JsonAsync(response)).GetProperty("code").GetString().ShouldBe("VALIDATION_ERROR");
    }

    [Fact]
    public async Task Users_me_without_a_token_is_401_UNAUTHORIZED()
    {
        var response = await api.CreateClient().GetAsync("/api/v1/users/me");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await JsonAsync(response)).GetProperty("code").GetString().ShouldBe("UNAUTHORIZED");
    }

    [Fact]
    public async Task Users_me_with_a_token_of_an_unknown_user_is_401()
    {
        var response = await api.CreateClientAs(Roles.Student, Guid.NewGuid()).GetAsync("/api/v1/users/me");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await JsonAsync(response)).GetProperty("code").GetString().ShouldBe("UNAUTHORIZED");
    }
}
