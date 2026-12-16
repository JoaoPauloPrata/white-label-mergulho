using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Domain.Access;
using Dapper;
using Npgsql;

namespace AzuliaWhiteLabel.Api.Tests.Students;

/// <summary>Spreadsheet import (049) and bulk removal (050).</summary>
[Collection(PostgresCollection.Name)]
public sealed class ImportTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Thousand_rows_import_once_and_bulk_removal_goes_through_the_preview()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var school = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var (admin, manager, teacher) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, admin);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, manager, school.Id, SchoolRole.Manager);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, teacher, school.Id, SchoolRole.Teacher);
        HttpClient C(Guid u)
        {
            var c = _factory.ClientFor(tenant.Hosts[0].Value, u);
            c.DefaultRequestHeaders.Add(AccessPolicyExtensions.SchoolHeader, school.Id.ToString());
            return c;
        }
        var level = (await (await C(admin).PostAsJsonAsync("/api/levels", new { name = "Básico", isActive = true, competencies = Array.Empty<object>() }))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var created = await C(manager).PostAsJsonAsync("/api/classes", new
        {
            name = "Manhã", teacherId = teacher, capacity = (int?)null, levelId = level,
            schedules = new[] { new { weekday = 1, start = "09:00:00", end = "10:00:00" } }
        });
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync());

        var csv = new StringBuilder("Nome;Nascimento;Sexo;Responsável;Telefone;E-mail;Turma;Atendimento especial\n");
        for (var i = 1; i <= 1000; i++) csv.Append($"Aluno {i};01/02/2015;F;Resp {i};;;manhã;não\n");
        csv.Append("Sem Responsável;01/02/2015;;;;;Manhã;\n");
        csv.Append("Data Ruim;31/02/2015;;Resp;;;Manhã;\n");
        csv.Append("Aluno 1;01/02/2015;;Resp;;;Manhã;\n");
        csv.Append("Turma Errada;;;Resp;;;Noite;\n");

        async Task<JsonElement> SendAsync(Guid user, string path, string content)
        {
            var form = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(content)), "file", "alunos.csv" } };
            var response = await C(user).PostAsync(path, form);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }
        int Count(JsonElement result, string action) => result.GetProperty("counts").TryGetProperty(action, out var v) ? v.GetInt32() : 0;

        var preview = await SendAsync(manager, "/api/students/import", csv.ToString());
        Assert.True(Count(preview, "create") == 1000, preview.GetProperty("rows")[0].ToString());
        Assert.Equal(1000, Count(preview, "create"));
        Assert.Equal(4, Count(preview, "ignore"));
        await using var db = new NpgsqlConnection(postgres.ConnectionString);
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("select count(*) from students where school_id = @Id", new { school.Id }));

        await SendAsync(manager, "/api/students/import?apply=true", csv.ToString());
        var again = await SendAsync(manager, "/api/students/import?apply=true", csv.ToString());
        Assert.Equal(1001, Count(again, "unchanged")); // the duplicate row matches the student created by the first run
        Assert.Equal(1000, await db.ExecuteScalarAsync<int>("select count(*) from students where school_id = @Id", new { school.Id }));
        Assert.Equal(1000, await db.ExecuteScalarAsync<int>(
            "select count(*) from enrollments e join students s on s.id = e.student_id where s.school_id = @Id and e.status = 'active'", new { school.Id }));

        var removal = "nome;nascimento;acao\nAluno 1;01/02/2015;excluir\nAluno 2;;excluir\nNinguém;;excluir\nAluno 3;;manter\n";
        Assert.Equal(HttpStatusCode.Forbidden, (await C(teacher).PostAsync("/api/students/bulk-removal",
            new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(removal)), "file", "x.csv" } })).StatusCode);
        var dry = await SendAsync(manager, "/api/students/bulk-removal", removal);
        Assert.Equal(2, Count(dry, "remove"));
        Assert.Equal(1, Count(dry, "notFound"));
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("select count(*) from students where school_id = @Id and not is_active", new { school.Id }));

        await SendAsync(manager, "/api/students/bulk-removal?apply=true", removal);
        Assert.Equal(2, await db.ExecuteScalarAsync<int>("select count(*) from students where school_id = @Id and not is_active", new { school.Id }));
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
