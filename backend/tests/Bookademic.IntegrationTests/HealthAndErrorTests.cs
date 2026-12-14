using System.Net;
using System.Text.Json;
using Bookademic.SharedKernel.Security;

namespace Bookademic.IntegrationTests;

[Collection(ApiCollection.Name)]
public class HealthAndErrorTests(ApiFactory api)
{
    [Fact]
    public async Task Health_is_200_when_the_database_answers()
    {
        var response = await api.CreateClient().GetAsync("/health");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Without_a_token_every_api_route_is_401_problem_json_with_UNAUTHORIZED()
    {
        var response = await api.CreateClient().GetAsync("/api/v1/does-not-exist");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("code").GetString().ShouldBe("UNAUTHORIZED");
    }

    [Fact]
    public async Task With_a_token_an_unknown_route_is_404_problem_json_with_NOT_FOUND()
    {
        var response = await api.CreateClientAs(Roles.Student).GetAsync("/api/v1/does-not-exist");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("code").GetString().ShouldBe("NOT_FOUND");
    }
}
