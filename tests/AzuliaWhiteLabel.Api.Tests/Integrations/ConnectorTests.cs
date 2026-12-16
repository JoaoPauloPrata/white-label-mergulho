using System.Diagnostics;
using System.Net;
using System.Text;
using AzuliaWhiteLabel.Application.Integrations;
using AzuliaWhiteLabel.Domain.Integrations;
using AzuliaWhiteLabel.Infrastructure.Integrations.Evo;
using AzuliaWhiteLabel.Infrastructure.Integrations.NextFit;
using AzuliaWhiteLabel.Infrastructure.Integrations.Pacto;
using AzuliaWhiteLabel.Infrastructure.Integrations.Tecnofit;
using Microsoft.Extensions.Logging.Abstractions;
using static AzuliaWhiteLabel.Api.Tests.Integrations.FakeVendorServer;

namespace AzuliaWhiteLabel.Api.Tests.Integrations;

/// <summary>The four vendor connectors (tasks 122–125) against a fake vendor: no real call is ever made.</summary>
public sealed class ConnectorTests
{
    private static readonly TimeSpan NoWait = TimeSpan.FromMilliseconds(1);

    private static VendorCredential Credential(params (string Key, string Value)[] fields)
        => new(fields.ToDictionary(f => f.Key, f => f.Value));

    private static VendorListRequest Request(params string[] categories) => new(categories, new HashSet<string>());

    // ── EVO ──────────────────────────────────────────────────────────────────

    private static object EvoMember(long id, string status, long plan = 10, string? cancel = null, object[]? guardians = null) => new
    {
        idMember = id, firstName = "Ana", lastName = $"Silva {id}", birthDate = "2018-05-10T23:30:00-03:00", gender = "F",
        email = "aluno@exemplo.com", contacts = new[] { new { phone = "11911112222" } }, responsibles = guardians ?? [],
        memberships = new[] { new { idMembership = plan, idMemberMembership = id * 10, membershipStatus = status, startDate = "2026-02-01T00:00:00", cancelDate = cancel } }
    };

    private static FakeVendorServer Evo() => new FakeVendorServer()
        .Get("/api/v3/membership", new[]
        {
            new { idMembership = 10L, activitiesGroups = new[] { new { idGroupActivity = 7L } } },
            new { idMembership = 20L, activitiesGroups = new[] { new { idGroupActivity = 8L } } }
        });

    [Fact]
    public async Task Evo_reads_the_swimming_contract_with_basic_auth_and_wall_dates()
    {
        var server = Evo().Get("/api/v2/members", new[]
        {
            EvoMember(1, "Ativo", guardians: [new { name = "Mãe", cellphone = "11988887777", email = "mae@exemplo.com" }]),
            EvoMember(2, "Férias"),
            EvoMember(3, "Bloqueado"),
            EvoMember(4, "Ativo", cancel: "2026-03-01"),
            EvoMember(5, "Ativo", plan: 20) // gym only
        });
        var connector = new EvoConnector(server, NullLogger<EvoConnector>.Instance, TimeProvider.System) { RetryWait = NoWait };

        var result = await connector.ListStudentsAsync(Credential(("dns", "academia"), ("secretKey", "s3cr3t"), ("branchId", "2")), Request("7"), default);

        Assert.True(result.IsSuccess);
        var students = result.Value.ToDictionary(s => s.ExternalPersonId);
        Assert.Equal(["1", "2", "3", "4"], students.Keys.Order());
        Assert.Equal((true, true, false, false), (students["1"].Active, students["2"].Active, students["3"].Active, students["4"].Active));
        Assert.Equal(new DateOnly(2018, 5, 10), students["1"].BirthDate); // never the 11th
        Assert.Equal(("Mãe", "11988887777", "mae@exemplo.com", "female"),
            (students["1"].GuardianName, students["1"].Phone, students["1"].Email, students["1"].Gender));
        Assert.Equal("11911112222", students["2"].Phone);

        var members = server.To("/api/v2/members").Single();
        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("academia:s3cr3t")), members.Headers.Authorization!.ToString());
        Assert.Equal(("1", "2"), (Query(members, "status"), Query(members, "idBranch")));
    }

    [Fact]
    public async Task Evo_fails_the_whole_listing_when_one_page_fails()
    {
        var page = 0;
        var server = Evo().On("GET", "/api/v2/members", _ => page++ == 0
            ? Json(Enumerable.Range(1, EvoConnector.PageSize).Select(i => EvoMember(i, "Ativo")).ToArray())
            : Status(HttpStatusCode.InternalServerError));
        var connector = new EvoConnector(server, NullLogger<EvoConnector>.Instance, TimeProvider.System) { RetryWait = NoWait };

        var result = await connector.ListStudentsAsync(Credential(("dns", "a"), ("secretKey", "b")), Request("7"), default);

        Assert.Equal(IntegrationErrors.VendorUnavailable, result.Error);
        Assert.Equal(["0", "500"], server.To("/api/v2/members").Select(r => Query(r, "skip")));
    }

    [Fact]
    public async Task Evo_maps_refusals_and_retries_429_before_giving_up()
    {
        var server = Evo().On("GET", "/api/v2/members", _ => Status(HttpStatusCode.TooManyRequests));
        var connector = new EvoConnector(server, NullLogger<EvoConnector>.Instance, TimeProvider.System) { RetryWait = NoWait };
        var result = await connector.ListStudentsAsync(Credential(("dns", "a"), ("secretKey", "b")), Request("7"), default);
        Assert.Equal(IntegrationErrors.VendorRateLimited, result.Error);
        Assert.Equal(4, server.To("/api/v2/members").Count());

        server.On("GET", "/api/v2/members", _ => Status(HttpStatusCode.Unauthorized));
        Assert.Equal(IntegrationErrors.VendorRejected, (await connector.TestAsync(Credential(("dns", "a"), ("secretKey", "b")), default)).Error);
        // A group no plan releases is a misconfiguration, not an empty school.
        Assert.Equal(IntegrationErrors.CategoryNotFound,
            (await connector.ListStudentsAsync(Credential(("dns", "a"), ("secretKey", "b")), Request("99"), default)).Error);
    }

    [Fact]
    public async Task Evo_catalog_groups_activities_and_test_reports_usage()
    {
        var server = Evo()
            .Get("/api/v1/activities", new[]
            {
                new { idActivity = 1L, name = "Natação Infantil", activityGroup = "Natação", idActivityGroup = 7L, inactive = false },
                new { idActivity = 2L, name = "Natação Adulto", activityGroup = "Natação", idActivityGroup = 7L, inactive = false },
                new { idActivity = 3L, name = "Musculação", activityGroup = "Academia", idActivityGroup = 8L, inactive = false }
            })
            .Get("/api/v2/members", new[] { EvoMember(1, "Ativo") })
            .Get("/api/v1/configuration/api-usage", new { totalHits = 42 });
        var connector = new EvoConnector(server, NullLogger<EvoConnector>.Instance, TimeProvider.System);
        var credential = Credential(("dns", "a"), ("secretKey", "b"));

        var groups = (await connector.ListCategoriesAsync(credential, default)).Value;
        Assert.Equal([("8", "Academia"), ("7", "Natação")], groups.Select(g => (g.Code, g.Name)));
        Assert.Equal(new VendorAccountInfo(1, false, 42), (await connector.TestAsync(credential, default)).Value);
    }

    // ── Tecnofit ─────────────────────────────────────────────────────────────

    private static object Page(object[] data, int pages = 1) => new { data, meta = new { total = data.Length, page = 1, pages } };

    private static FakeVendorServer Tecnofit(Func<HttpRequestMessage, HttpResponseMessage>? login = null) => new FakeVendorServer()
        .On("POST", "/v1/auth/login", login ?? (_ => Json(new { token = "tok-1", expiration_at = DateTimeOffset.UtcNow.AddHours(2).ToString("O") })))
        .Get("/v1/contracts", Page([new { id = 100L, modality = new { id = 5L } }, new { id = 200L, modality = new { id = 6L } }]))
        .Get("/v1/customers", Page(
        [
            new { id = 1L, name = "Bia", birthday = "2017-03-04", gender = "F", status = "active", company = new { id = 9L } },
            new { id = 2L, name = "Caio", birthday = "2016-01-02", gender = "M", status = "active", company = new { id = 9L } },
            new { id = 3L, name = "Duda", birthday = "2015-01-02", gender = "F", status = "noContract", company = new { id = 9L } },
            new { id = 4L, name = "Enzo", birthday = "2015-01-02", gender = "M", status = "prospect", company = new { id = 9L } },
            new { id = 5L, name = "Outra unidade", birthday = "2015-01-02", gender = "M", status = "active", company = new { id = 8L } }
        ]))
        .Get("/v1/customers/1/contracts", Page([new { id = 11L, contractId = 100L, startDate = "2026-02-01", status = "pendingPayment" }]))
        .Get("/v1/customers/2/contracts", Page([new { id = 21L, contractId = 200L, startDate = "2026-02-01", status = "active" }]))
        .Get("/v1/customers/1/contacts", Page([new { contact = "bia@exemplo.com", type = "email" }, new { contact = "(11) 97777-6666", type = "Celular" }]));

    private static TecnofitConnector TecnofitConnector(FakeVendorServer server, TecnofitTokenCache? tokens = null) => new(
        server, new TecnofitRateLimiter(TimeProvider.System), tokens ?? new TecnofitTokenCache(), NullLogger<TecnofitConnector>.Instance,
        TimeProvider.System) { RetryWait = NoWait };

    [Fact]
    public async Task Tecnofit_logs_in_once_reads_contracts_per_person_and_reports_progress()
    {
        var server = Tecnofit();
        var progress = new List<VendorProgress>();
        var credential = Credential(("apiKey", "key"), ("apiSecret", "secret"), ("companyId", "9"));
        var request = new VendorListRequest(["5"], new HashSet<string> { "3" }, new SyncProgress(progress.Add));

        var result = await TecnofitConnector(server).ListStudentsAsync(credential, request, default);

        Assert.True(result.IsSuccess);
        var students = result.Value.ToDictionary(s => s.ExternalPersonId);
        // Bia: swimming, current (pendingPayment counts); Caio: only gym; Duda: linked and with no contract, inactive
        // without a call; Enzo: prospect, never asked; the other unit is filtered out.
        Assert.Equal(["1", "3"], students.Keys.Order());
        Assert.Equal((true, false), (students["1"].Active, students["3"].Active));
        Assert.Equal(("(11) 97777-6666", null), (students["1"].Phone, students["1"].GuardianName));
        Assert.Empty(server.To("/v1/customers/3/contracts").Concat(server.To("/v1/customers/4/contracts")));
        Assert.Empty(server.To("/v1/customers/2/contacts"));
        Assert.Single(server.To("/v1/auth/login"));
        Assert.All(server.Requests.Where(r => r.Method == HttpMethod.Get), r =>
            Assert.Equal(("Bearer tok-1", "9"), (r.Headers.Authorization!.ToString(), r.Headers.GetValues("X-Company-Id").Single())));
        // The 2026-12-07 fix: no order/sort on customers (the real API answers 422).
        Assert.All(server.To("/v1/customers"), r => Assert.DoesNotContain("order", r.RequestUri!.Query));
        Assert.Equal(new VendorProgress(2, 2), progress[^1]);
    }

    [Fact]
    public async Task Tecnofit_keeps_the_token_relogs_once_on_401_and_rejects_a_bad_key()
    {
        var tokens = new TecnofitTokenCache();
        var server = Tecnofit();
        var connector = TecnofitConnector(server, tokens);
        var credential = Credential(("apiKey", "key"), ("apiSecret", "secret"));
        Assert.True((await connector.TestAsync(credential, default)).IsSuccess);
        Assert.True((await connector.TestAsync(credential, default)).IsSuccess);
        Assert.Single(server.To("/v1/auth/login"));

        var expired = true;
        server.On("GET", "/v1/customers", _ => expired ? Status(HttpStatusCode.Unauthorized) : Json(Page([])));
        server.On("POST", "/v1/auth/login", _ =>
        {
            expired = false;
            return Json(new { token = "tok-2" });
        });
        Assert.True((await connector.TestAsync(credential, default)).IsSuccess);
        Assert.Equal(2, server.To("/v1/auth/login").Count());

        var refused = TecnofitConnector(Tecnofit(_ => Status(HttpStatusCode.UnprocessableEntity)));
        Assert.Equal(IntegrationErrors.VendorRejected, (await refused.TestAsync(Credential(("apiKey", "x"), ("apiSecret", "y")), default)).Error);
    }

    [Fact]
    public async Task Tecnofit_limiter_never_exceeds_the_limits_under_load()
    {
        // The real limits (90 per endpoint, 180 overall, per minute) scaled down to a 300 ms window.
        var window = TimeSpan.FromMilliseconds(300);
        var limiter = new TecnofitRateLimiter(TimeProvider.System, perEndpoint: 4, global: 6, window: window);
        var clock = Stopwatch.StartNew();
        var sent = new List<(TimeSpan At, string Path)>();

        await Task.WhenAll(Enumerable.Range(0, 24).Select(async i =>
        {
            var path = i % 2 == 0 ? $"/v1/customers/{i}/contracts" : $"/v1/customers/{i}/contacts";
            await limiter.WaitAsync(path, default);
            lock (sent) sent.Add((clock.Elapsed, TecnofitRateLimiter.Template(path)));
        }));

        foreach (var (at, _) in sent)
        {
            var inWindow = sent.Where(s => s.At >= at && s.At < at + window - TimeSpan.FromMilliseconds(20)).ToList();
            Assert.True(inWindow.Count <= 6, $"{inWindow.Count} requests in one window");
            Assert.All(inWindow.GroupBy(s => s.Path), g => Assert.True(g.Count() <= 4));
        }
        Assert.Equal("/v1/customers/{id}/contracts", TecnofitRateLimiter.Template("v1/customers/12/contracts?page=2"));
    }

    // ── Next Fit ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task NextFit_sends_the_key_only_to_nextfit_and_reads_plans()
    {
        var server = new FakeVendorServer()
            .Get("/api/v1/ContratoCliente", new
            {
                items = new object[]
                {
                    new { id = 1L, codigoCliente = 10L, codigoContratoBase = 3L, dataInicio = "2026-01-10T00:00:00-03:00", status = "Encerrado" },
                    new { id = 2L, codigoCliente = 10L, codigoContratoBase = 3L, dataInicio = "2026-02-10T00:00:00-03:00", status = "Suspenso" },
                    new { id = 3L, codigoCliente = 11L, codigoContratoBase = 3L, dataInicio = "2026-02-10", status = "Bloqueado" },
                    new { id = 4L, codigoCliente = 12L, codigoContratoBase = 4L, dataInicio = "2026-02-10", status = "Ativo" }
                },
                temProximaPagina = false
            })
            .Get("/api/v1/Pessoa/GetClientes", new
            {
                items = new object[]
                {
                    new { id = 10L, nome = "Lia", dataNascimento = "2018-05-10T23:30:00-03:00", sexo = "Feminino", dddFone = "11", fone = "98765-4321" },
                    new { id = 11L, nome = "Rui", dataNascimento = "2017-01-01", sexo = "Masculino", fone = "123" },
                    new { id = 12L, nome = "Academia", dataNascimento = "1990-01-01" }
                },
                temProximaPagina = false
            });
        var connector = new NextFitConnector(server, NullLogger<NextFitConnector>.Instance, TimeProvider.System) { RetryWait = NoWait };

        var students = (await connector.ListStudentsAsync(Credential(("apiKey", "nf-key")), Request("3"), default)).Value
            .ToDictionary(s => s.ExternalPersonId);
        Assert.Equal(["10", "11"], students.Keys.Order());
        Assert.Equal((true, false), (students["10"].Active, students["11"].Active));
        Assert.Equal(("11987654321", null, new DateOnly(2018, 5, 10), new DateOnly(2026, 2, 10)),
            (students["10"].Phone, students["11"].Phone, students["10"].BirthDate, students["10"].ContractStart));
        Assert.All(server.Requests, r =>
        {
            Assert.Equal("api.nextfit.com.br", r.RequestUri!.Host);
            Assert.Equal("nf-key", r.Headers.GetValues("X-Api-Key").Single());
        });

        foreach (var url in new[] { "https://nextfit.com.br.evil.com", "http://api.nextfit.com.br", "https://api.nextfit.com.br/x", "https://x@api.nextfit.com.br" })
            Assert.Equal(IntegrationErrors.HostNotAllowed,
                (await connector.TestAsync(Credential(("apiKey", "nf-key"), ("baseUrl", url)), default)).Error);
        Assert.Equal(2, server.Requests.Count); // the refused addresses never got the key
    }

    // ── Pacto ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Pacto_scopes_by_modality_classes_and_matches_by_client_code()
    {
        var server = new FakeVendorServer()
            .Get("/gestao-turma/turmas/5", new { content = new[] { new { codigo = 50L }, new { codigo = 51L } } })
            .On("GET", "/gestao-turmas/alunos", r => Query(r, "filters") == "{\"turma\":50}"
                ? Json(new
                {
                    content = new object[]
                    {
                        new { codigo = 1001, matricula = "A1", reposicao = "Não", fimMatri = "31/12/2099" },
                        new { codigo = 1002, matricula = "A2", reposicao = "Sim", fimMatri = (string?)null },
                        new { codigo = 1003, matricula = "A3", reposicao = "Não", fimMatri = "01/01/2020" }
                    }
                })
                : Json(new { content = new object[] { new { codigo = (int?)null, matricula = "A4", reposicao = "Não", fimMatri = (string?)null } } }))
            .Get("/psec/alunos", new
            {
                content = new object[]
                {
                    new { codigoCliente = 1001, matriculaZW = 1, nome = "Gabi", dataNascimento = "10/05/2018", sexo = "F", situacaoAluno = "AT", emails = new[] { "g@exemplo.com" }, fones = new[] { new { numero = "11955554444" } } },
                    new { codigoCliente = 1002, matriculaZW = 2, nome = "Só reposição", situacaoAluno = "AT" },
                    new { codigoCliente = 1003, matriculaZW = 3, nome = "Saiu da turma", situacaoAluno = "AT" },
                    new { codigoCliente = 1004, matriculaZW = "A4", nome = "Hugo", dataNascimento = "2017-02-03", situacaoAluno = "IN" },
                    new { codigoCliente = 1005, matriculaZW = 5, nome = "Musculação", situacaoAluno = "AT" }
                }
            });
        var connector = new PactoConnector(server, NullLogger<PactoConnector>.Instance, TimeProvider.System) { RetryWait = NoWait };

        var result = await connector.ListStudentsAsync(Credential(("companyId", "1"), ("secretKey", "pk")), Request("5"), default);

        var students = result.Value.ToDictionary(s => s.ExternalPersonId);
        Assert.Equal(["1001", "1004"], students.Keys.Order());
        Assert.Equal((true, false), (students["1001"].Active, students["1004"].Active));
        Assert.Equal((new DateOnly(2018, 5, 10), "11955554444", "g@exemplo.com"),
            (students["1001"].BirthDate!.Value, students["1001"].Phone, students["1001"].Email)); // 10 May, never 5 October
        Assert.All(server.Requests, r =>
            Assert.Equal(("Bearer pk", "1"), (r.Headers.Authorization!.ToString(), r.Headers.GetValues("empresaId").Single())));
    }
}

/// <summary><see cref="Progress{T}"/> posts to a synchronization context; this one reports in place.</summary>
internal sealed class SyncProgress(Action<VendorProgress> report) : IProgress<VendorProgress>
{
    public void Report(VendorProgress value) => report(value);
}
