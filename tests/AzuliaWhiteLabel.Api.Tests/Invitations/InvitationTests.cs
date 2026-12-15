using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Access.Queries.GetMySchools;
using AzuliaWhiteLabel.Application.Invitations;
using AzuliaWhiteLabel.Application.Profiles;
using AzuliaWhiteLabel.Domain.Access;
using Npgsql;

namespace AzuliaWhiteLabel.Api.Tests.Invitations;

/// <summary>Invitations (022), password reset and forced change (023) and own profile (024).</summary>
[Collection(PostgresCollection.Name)]
public sealed class InvitationTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string ValidCpf = "529.982.247-25";

    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Member_invited_to_two_schools_joins_both_with_the_role()
    {
        var (host, manager, north, south) = await TenantWithManagerOfTwoSchoolsAsync();

        var code = await InviteAsync(host, manager, north, "nova@exemplo.com", "teacher", north, south);

        var preview = await _factory.ClientFor(host).PostAsJsonAsync("/api/signup/preview",
            new { email = "NOVA@exemplo.com", code = code.Code.ToLowerInvariant() });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var dto = (await preview.Content.ReadFromJsonAsync<InvitationPreviewDto>())!;
        Assert.Equal(("Nova Pessoa", "teacher", false), (dto.FullName, dto.Role, dto.HasAccount));
        Assert.Equal(2, dto.Schools.Count);

        Assert.Equal(HttpStatusCode.NoContent, (await CompleteAsync(host, "nova@exemplo.com", code.Code)).StatusCode);

        var userId = _factory.Identity.IdOf("nova@exemplo.com")!.Value;
        var mine = (await _factory.ClientFor(host, userId).GetFromJsonAsync<MySchoolsDto>("/api/me/schools"))!;
        Assert.Equal([north, south], mine.Schools.Select(s => s.Id).Order());
        Assert.All(mine.Schools, s => Assert.Equal("teacher", s.Role));
        Assert.True(mine.ProfileComplete);
    }

    [Fact]
    public async Task Used_expired_or_wrong_codes_are_refused()
    {
        var (host, manager, north, _) = await TenantWithManagerOfTwoSchoolsAsync();
        var used = await InviteAsync(host, manager, north, "usado@exemplo.com", "teacher", north);
        await CompleteAsync(host, "usado@exemplo.com", used.Code);

        await AssertCodeAsync(await CompleteAsync(host, "usado@exemplo.com", used.Code), "Invitation.InvalidCode");

        var expired = await InviteAsync(host, manager, north, "vencido@exemplo.com", "teacher", north);
        await ExecuteSqlAsync("update invitations set expires_at = now() - interval '1 minute' where id = @id", expired.Id);
        await AssertCodeAsync(await CompleteAsync(host, "vencido@exemplo.com", expired.Code), "Invitation.InvalidCode");

        await InviteAsync(host, manager, north, "errado@exemplo.com", "teacher", north);
        await AssertCodeAsync(await CompleteAsync(host, "errado@exemplo.com", "AAAA2222"), "Invitation.InvalidCode");
    }

    [Fact]
    public async Task Reissued_code_replaces_the_old_one_and_cancel_closes_the_invitation()
    {
        var (host, manager, north, _) = await TenantWithManagerOfTwoSchoolsAsync();
        var first = await InviteAsync(host, manager, north, "reenvio@exemplo.com", "coordinator", north);

        var reissued = await SchoolClient(host, manager, north).PostAsync($"/api/invitations/{first.Id}/code", null);
        var second = (await reissued.Content.ReadFromJsonAsync<InvitationCodeDto>())!;

        await AssertCodeAsync(await CompleteAsync(host, "reenvio@exemplo.com", first.Code), "Invitation.InvalidCode");

        Assert.Equal(HttpStatusCode.NoContent,
            (await SchoolClient(host, manager, north).PostAsync($"/api/invitations/{first.Id}/cancel", null)).StatusCode);
        await AssertCodeAsync(await CompleteAsync(host, "reenvio@exemplo.com", second.Code), "Invitation.InvalidCode");
    }

    [Fact]
    public async Task Manager_cannot_invite_to_a_school_it_does_not_manage()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var mine = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var other = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var manager = Guid.NewGuid();
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, manager, mine.Id, SchoolRole.Manager);

        var response = await SchoolClient(tenant.Hosts[0].Value, manager, mine.Id).PostAsJsonAsync("/api/invitations",
            new { email = "x@exemplo.com", fullName = "X", role = "teacher", schoolIds = new[] { mine.Id, other.Id } });

        await AssertCodeAsync(response, "Access.SchoolForbidden");
    }

    [Fact]
    public async Task Existing_account_joins_with_its_own_password()
    {
        var (host, manager, north, _) = await TenantWithManagerOfTwoSchoolsAsync();
        var existing = _factory.Identity.AddAccount("antiga@exemplo.com", "senha-antiga-1");
        await ExecuteSqlAsync(
            "insert into profiles (user_id, full_name, email, created_at, updated_at) values (@id, 'Antiga', 'antiga@exemplo.com', now(), now())",
            existing);
        var code = await InviteAsync(host, manager, north, "antiga@exemplo.com", "teacher", north);

        await AssertCodeAsync(await CompleteAsync(host, "antiga@exemplo.com", code.Code, password: "outra-senha-2"),
            "Invitation.ExistingAccountPasswordMismatch");
        Assert.Equal(HttpStatusCode.NoContent,
            (await CompleteAsync(host, "antiga@exemplo.com", code.Code, password: "senha-antiga-1")).StatusCode);

        var mine = (await _factory.ClientFor(host, existing).GetFromJsonAsync<MySchoolsDto>("/api/me/schools"))!;
        Assert.Equal([north], mine.Schools.Select(s => s.Id));
    }

    [Fact]
    public async Task Reset_code_from_the_manager_sets_a_new_password_once()
    {
        var (host, manager, north, _) = await TenantWithManagerOfTwoSchoolsAsync();
        var invite = await InviteAsync(host, manager, north, "esqueci@exemplo.com", "teacher", north);
        await CompleteAsync(host, "esqueci@exemplo.com", invite.Code);
        var teacher = _factory.Identity.IdOf("esqueci@exemplo.com")!.Value;

        var issued = await SchoolClient(host, manager, north)
            .PostAsync($"/api/team/members/{teacher}/password-reset-code", null);
        var reset = (await issued.Content.ReadFromJsonAsync<PasswordResetCodeDto>())!;

        var redeem = () => _factory.ClientFor(host).PostAsJsonAsync("/api/password-reset",
            new { email = "esqueci@exemplo.com", code = reset.Code, newPassword = "nova-senha-123" });

        Assert.Equal(HttpStatusCode.NoContent, (await redeem()).StatusCode);
        Assert.Equal("nova-senha-123", _factory.Identity.PasswordOf("esqueci@exemplo.com"));
        await AssertCodeAsync(await redeem(), "PasswordReset.InvalidCode");
    }

    [Fact]
    public async Task Pending_password_change_blocks_the_api_until_the_change()
    {
        var (host, manager, north, _) = await TenantWithManagerOfTwoSchoolsAsync();
        var invite = await InviteAsync(host, manager, north, "trocar@exemplo.com", "teacher", north);
        await CompleteAsync(host, "trocar@exemplo.com", invite.Code);
        var teacher = _factory.Identity.IdOf("trocar@exemplo.com")!.Value;
        await ExecuteSqlAsync("update profiles set must_change_password = true where user_id = @id", teacher);

        var client = _factory.ClientFor(host, teacher, TestAuth.TokenFor(teacher, email: "trocar@exemplo.com"));
        client.DefaultRequestHeaders.Add(AccessPolicyExtensions.SchoolHeader, north.ToString());

        await AssertCodeAsync(await client.GetAsync("/api/schools/current"), "Access.PasswordChangeRequired");
        Assert.True((await client.GetFromJsonAsync<MySchoolsDto>("/api/me/schools"))!.MustChangePassword);

        await AssertCodeAsync(await client.PostAsJsonAsync("/api/me/password",
            new { currentPassword = "errada-000", newPassword = "senha-nova-9" }), "PasswordReset.CurrentPasswordWrong");
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/me/password",
            new { currentPassword = "senha-forte-1", newPassword = "senha-nova-9" })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/schools/current")).StatusCode);
    }

    [Fact]
    public async Task Own_profile_is_read_and_updated_with_validation()
    {
        var (host, manager, north, _) = await TenantWithManagerOfTwoSchoolsAsync();
        var client = _factory.ClientFor(host, manager, TestAuth.TokenFor(manager, email: "gestor@exemplo.com"));

        Assert.False((await client.GetFromJsonAsync<MyProfileDto>("/api/me/profile"))!.IsComplete);

        await AssertCodeAsync(await client.PutAsJsonAsync("/api/me/profile",
            new { fullName = "Gestor", cpf = "111.111.111-11" }), "Cpf.Invalid");
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync("/api/me/profile",
            new { fullName = "Gestor Silva", cpf = ValidCpf, phone = "(13) 99876-5432", birthDate = "1985-03-10" })).StatusCode);

        var profile = (await client.GetFromJsonAsync<MyProfileDto>("/api/me/profile"))!;
        Assert.Equal(("Gestor Silva", "52998224725", "13998765432", true),
            (profile.FullName, profile.Cpf, profile.Phone, profile.IsComplete));
    }

    private async Task<(string Host, Guid Manager, Guid North, Guid South)> TenantWithManagerOfTwoSchoolsAsync()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var north = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id, "Unidade Norte");
        var south = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id, "Unidade Sul");
        var manager = Guid.NewGuid();
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, manager, north.Id, SchoolRole.Manager);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, manager, south.Id, SchoolRole.Manager);
        return (tenant.Hosts[0].Value, manager, north.Id, south.Id);
    }

    private HttpClient SchoolClient(string host, Guid userId, Guid schoolId)
    {
        var client = _factory.ClientFor(host, userId);
        client.DefaultRequestHeaders.Add(AccessPolicyExtensions.SchoolHeader, schoolId.ToString());
        return client;
    }

    private async Task<InvitationCodeDto> InviteAsync(
        string host, Guid manager, Guid activeSchool, string email, string role, params Guid[] schools)
    {
        var response = await SchoolClient(host, manager, activeSchool).PostAsJsonAsync("/api/invitations",
            new { email, fullName = "Nova Pessoa", role, schoolIds = schools });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<InvitationCodeDto>())!;
    }

    private Task<HttpResponseMessage> CompleteAsync(string host, string email, string code, string password = "senha-forte-1")
        => _factory.ClientFor(host).PostAsJsonAsync("/api/signup/complete", new
        {
            email, code, fullName = "Nova Pessoa", cpf = ValidCpf, phone = "11912345678", birthDate = "1990-05-01", password
        });

    private async Task ExecuteSqlAsync(string sql, Guid id)
    {
        await using var connection = new NpgsqlConnection(postgres.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task AssertCodeAsync(HttpResponseMessage response, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        using var problem = JsonDocument.Parse(body);
        Assert.True(problem.RootElement.TryGetProperty("code", out var actual), body);
        Assert.Equal(code, actual.GetString());
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
