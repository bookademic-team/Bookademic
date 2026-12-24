using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Persistence;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.Identity;

/// <summary>
/// US-03 (#7) against the real API and PostgreSQL: only an ADMIN changes roles (FR-M1-05, NFR-SEC-03) and every change
/// is a row in identity.audit_log (FR-M1-06). GET /admin/users feeds the role screen (SCR-09).
/// </summary>
[Collection(ApiCollection.Name)]
public class AdminUsersTests(ApiFactory api)
{
    private const string Password = "CorrectHorse42!";

    private static string RoleUrl(Guid userId) => $"/api/v1/admin/users/{userId}/role";

    private async Task<User> AddUserAsync(string role = Roles.Student, string name = "Ayşe Yılmaz")
    {
        var user = User.RegisterStudent($"roles-{Guid.NewGuid():N}@ankarabilim.edu.tr", name, DateTimeOffset.UtcNow);
        user.SetPasswordHash(new PasswordHasher<User>().HashPassword(user, Password));
        user.ChangeRole(role);
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    /// <summary>A client for a real ADMIN row (the audit log has a foreign key to the actor).</summary>
    private async Task<(HttpClient Client, Guid AdminId)> AdminAsync()
    {
        var admin = await AddUserAsync(Roles.Admin, "Admin Test");
        return (api.CreateClientAs(Roles.Admin, admin.Id), admin.Id);
    }

    private async Task<List<AuditLog>> AuditOfAsync(Guid userId)
    {
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.AuditLog.AsNoTracking().Where(a => a.TargetUserId == userId).OrderBy(a => a.Id).ToListAsync();
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private static async Task ShouldBeProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        (await JsonOf(response)).GetProperty("code").GetString().ShouldBe(code);
    }

    // ---- PUT /admin/users/{userId}/role ------------------------------------------------------------

    [Fact]
    public async Task An_admin_changes_a_role_200_with_the_User()
    {
        var (client, _) = await AdminAsync();
        var user = await AddUserAsync();

        var response = await client.PutAsJsonAsync(RoleUrl(user.Id), new { role = "INSTRUCTOR" });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await JsonOf(response);
        body.GetProperty("id").GetGuid().ShouldBe(user.Id);
        body.GetProperty("role").GetString().ShouldBe("INSTRUCTOR");
        body.TryGetProperty("passwordHash", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task The_change_is_in_the_audit_log_with_actor_old_and_new_role()
    {
        var (client, adminId) = await AdminAsync();
        var user = await AddUserAsync();

        (await client.PutAsJsonAsync(RoleUrl(user.Id), new { role = "RESEARCH_ASSISTANT" })).EnsureSuccessStatusCode();

        var entry = (await AuditOfAsync(user.Id)).ShouldHaveSingleItem();
        entry.ActorId.ShouldBe(adminId);
        entry.Action.ShouldBe("ROLE_CHANGED");
        entry.OldValue.ShouldBe("STUDENT");
        entry.NewValue.ShouldBe("RESEARCH_ASSISTANT");
        entry.CreatedAt.ShouldBe(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task After_the_change_the_next_login_token_carries_the_new_role()
    {
        var (client, _) = await AdminAsync();
        var user = await AddUserAsync();
        (await client.PutAsJsonAsync(RoleUrl(user.Id), new { role = "SECRETARY" })).EnsureSuccessStatusCode();

        var login = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { email = user.Email, password = Password });

        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(login)).GetProperty("user").GetProperty("role").GetString().ShouldBe("SECRETARY");
    }

    [Theory]
    [InlineData(Roles.Student)]
    [InlineData(Roles.Instructor)]
    [InlineData(Roles.ResearchAssistant)]
    [InlineData(Roles.Secretary)]
    public async Task Other_roles_are_403_FORBIDDEN_and_nothing_changes(string role)
    {
        var user = await AddUserAsync();

        var response = await api.CreateClientAs(role).PutAsJsonAsync(RoleUrl(user.Id), new { role = "ADMIN" });

        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "FORBIDDEN");
        (await AuditOfAsync(user.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_token_it_is_401()
    {
        var user = await AddUserAsync();
        var response = await api.CreateClient().PutAsJsonAsync(RoleUrl(user.Id), new { role = "ADMIN" });
        await ShouldBeProblem(response, HttpStatusCode.Unauthorized, "UNAUTHORIZED");
    }

    [Theory]
    [InlineData("""{ "role": "TEACHER" }""")]
    [InlineData("""{ "role": "admin" }""")]
    [InlineData("""{ "role": 4 }""")]
    [InlineData("""{ }""")]
    public async Task An_undefined_role_is_400_VALIDATION_ERROR(string json)
    {
        var (client, _) = await AdminAsync();
        var user = await AddUserAsync();

        var response = await client.PutAsync(RoleUrl(user.Id), new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        (await AuditOfAsync(user.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unknown_user_is_404_NOT_FOUND()
    {
        var (client, _) = await AdminAsync();
        var response = await client.PutAsJsonAsync(RoleUrl(Guid.NewGuid()), new { role = "INSTRUCTOR" });
        await ShouldBeProblem(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task An_admin_cannot_change_their_own_role_400()
    {
        var (client, adminId) = await AdminAsync();
        var response = await client.PutAsJsonAsync(RoleUrl(adminId), new { role = "STUDENT" });
        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    // ---- GET /admin/users --------------------------------------------------------------------------

    [Fact]
    public async Task An_admin_lists_and_searches_users()
    {
        var (client, _) = await AdminAsync();
        var marker = Guid.NewGuid().ToString("N")[..8];
        var user = await AddUserAsync(Roles.Instructor, $"Kaan {marker}");

        var response = await client.GetAsync($"/api/v1/admin/users?search={marker}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var item = (await JsonOf(response)).EnumerateArray().ShouldHaveSingleItem();
        item.GetProperty("id").GetGuid().ShouldBe(user.Id);
        item.GetProperty("role").GetString().ShouldBe("INSTRUCTOR");
    }

    [Theory]
    [InlineData(Roles.Student)]
    [InlineData(Roles.Secretary)]
    public async Task Only_an_admin_can_list_users_403(string role)
    {
        var response = await api.CreateClientAs(role).GetAsync("/api/v1/admin/users");
        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }
}
