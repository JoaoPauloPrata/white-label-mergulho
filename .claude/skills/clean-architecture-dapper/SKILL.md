---
name: clean-architecture-dapper
description: Clean Architecture do AzuliaWhiteLabel com Dapper (sem EF Core). Layout de 4 projetos, domínio rico, um caso de uso por classe, repositórios e consultas com Dapper no Infrastructure, unit of work via pipeline, multi-tenancy por tenant_id e migrations SQL aplicadas pelo MCP do Supabase. Carregue antes de criar ou alterar qualquer código .NET neste repositório — substitui a skill global `clean-architecture` aqui.
---

# Clean Architecture com Dapper

Versão da skill global `clean-architecture` adaptada para este repositório. **Aqui não se usa
EF Core.** Acesso a dados é Dapper + Npgsql; schema é versionado em SQL e aplicado pelo MCP do
Supabase. Tudo o que não está escrito aqui segue a skill global.

## Princípios

1. **Dependências apontam para dentro.** Domain não referencia nada. Application referencia só
   Domain. Infrastructure referencia Application e Domain. Api referencia todos, mas só
   consome abstrações. O compilador garante via `ProjectReference`.
2. **O domínio é dono das regras.** Entidades com comportamento, invariantes nos métodos,
   nada de setters públicos. O Domain não conhece SQL, Dapper, HTTP nem Supabase.
3. **Caso de uso é a unidade de trabalho.** Um command ou query por classe (request + handler
   + validator), em pastas por feature. Nada de "Service" com 20 métodos.
4. **Infraestrutura é plugin.** Dapper, Npgsql, e-mail, storage e IA ficam no Infrastructure e
   implementam interfaces do Application. **O Application não referencia Dapper nem Npgsql.**
5. **API fina.** O endpoint mapeia HTTP para o caso de uso e o resultado para HTTP.
6. **SQL é explícito e versionado.** Toda mudança de schema é um arquivo `.sql` em
   `db/migrations/`, aplicado pelo MCP. Nada de migration gerada por ORM.

## Por que não `IAppDbContext`

A skill global prefere `IAppDbContext` porque o `DbSet` do EF já é um repositório. Sem EF,
esse argumento cai: Dapper só executa SQL. Então:

- **Escrita (commands):** um **repositório por agregado** (não por tabela), com interface no
  Application e implementação Dapper no Infrastructure. Ele carrega e grava o agregado inteiro.
- **Leitura (queries):** **interfaces de consulta** que devolvem DTOs direto do SQL, sem passar
  pela entidade. É o caminho barato para listagens e telas.
- **Transação:** `IUnitOfWork` controlado por um pipeline behavior que envolve todo command.
  Handler não abre nem fecha transação.

## Layout

```
db/
  migrations/
    0001_create_tenants.sql
    0002_create_courses.sql

src/
  AzuliaWhiteLabel.Domain/
    Common/
      Entity.cs
      Result.cs
      Error.cs
    Tenants/
      Tenant.cs                  # agregado com comportamento
      TenantTheme.cs             # value object
      TenantErrors.cs            # códigos de erro; mensagens PT-BR no catálogo

  AzuliaWhiteLabel.Application/
    Common/
      Behaviors/
        ValidationBehavior.cs
        UnitOfWorkBehavior.cs    # abre/commita transação em todo command
      Interfaces/
        IUnitOfWork.cs
        ITenantContext.cs        # tenant da requisição atual
    Tenants/
      ITenantRepository.cs       # escrita: agregado
      ITenantQueries.cs          # leitura: DTOs
      Commands/
        CreateTenant/
          CreateTenantCommand.cs
          CreateTenantHandler.cs
          CreateTenantValidator.cs
      Queries/
        GetTenantByHost/
          GetTenantByHostQuery.cs
          GetTenantByHostHandler.cs
          TenantDto.cs
    DependencyInjection.cs

  AzuliaWhiteLabel.Infrastructure/
    Persistence/
      DbSession.cs               # conexão + transação por escopo; implementa IUnitOfWork
      DapperConfiguration.cs     # snake_case, type handlers
      TypeHandlers/
        DateTimeOffsetHandler.cs
      Tenants/
        TenantRepository.cs
        TenantQueries.cs
        TenantRow.cs             # formato da linha no banco
    DependencyInjection.cs

  AzuliaWhiteLabel.Api/
    Endpoints/
      IEndpointGroup.cs
      TenantEndpoints.cs
    Middleware/
      TenantResolutionMiddleware.cs
    Program.cs
```

Pacotes:

| Projeto | Pacotes |
|---|---|
| Domain | nenhum |
| Application | `Mediator.Abstractions`, `Mediator.SourceGenerator`, `FluentValidation.DependencyInjectionExtensions` |
| Infrastructure | `Dapper`, `Npgsql` |
| Api | `Microsoft.AspNetCore.OpenApi` |

O SDK instalado é o .NET 10: **fixe os pacotes Microsoft/Npgsql na linha 10.x** (a 11.x exige
`net11.0`).

## Padrões

### Entidade de domínio (com reidratação)

A entidade tem duas portas de entrada: `Create`, que valida invariantes e é usada pelos casos de
uso, e `Restore`, usada **só pelo Infrastructure** para remontar o agregado a partir do banco,
sem revalidar.

```csharp
// Domain/Tenants/Tenant.cs
public sealed class Tenant : Entity
{
    private readonly List<string> _hosts = [];

    private Tenant() { }

    public string Name { get; private set; } = null!;
    public string Slug { get; private set; } = null!;
    public TenantTheme Theme { get; private set; } = null!;
    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public IReadOnlyList<string> Hosts => _hosts.AsReadOnly();

    public static Result<Tenant> Create(string name, string slug, string host, TenantTheme theme, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(name))
            return Result.Failure<Tenant>(TenantErrors.NameRequired);

        var tenant = new Tenant
        {
            Id = Guid.CreateVersion7(),
            Name = name.Trim(),
            Slug = slug.ToLowerInvariant(),
            Theme = theme,
            IsActive = true,
            CreatedAt = now
        };
        tenant._hosts.Add(host.ToLowerInvariant());

        return Result.Success(tenant);
    }

    // Persistence only: rebuilds the aggregate from stored state without re-running invariants.
    public static Tenant Restore(Guid id, string name, string slug, TenantTheme theme,
        bool isActive, DateTimeOffset createdAt, IEnumerable<string> hosts)
    {
        var tenant = new Tenant
        {
            Id = id, Name = name, Slug = slug, Theme = theme,
            IsActive = isActive, CreatedAt = createdAt
        };
        tenant._hosts.AddRange(hosts);
        return tenant;
    }

    public Result AddHost(string host)
    {
        var normalized = host.ToLowerInvariant();
        if (_hosts.Contains(normalized))
            return Result.Failure(TenantErrors.HostAlreadyRegistered);

        _hosts.Add(normalized);
        return Result.Success();
    }

    public void Deactivate() => IsActive = false;
}
```

Não deixe o Dapper preencher a entidade direto (setter privado, construtor vazio): funciona para
casos triviais, mas quebra com value objects e coleções e acopla o domínio ao formato da tabela.
Mapeie para um `Row` no Infrastructure e chame `Restore`.

### Abstrações no Application

```csharp
// Application/Common/Interfaces/IUnitOfWork.cs
public interface IUnitOfWork
{
    Task BeginAsync(CancellationToken ct);
    Task CommitAsync(CancellationToken ct);
    Task RollbackAsync(CancellationToken ct);
}

// Application/Tenants/ITenantRepository.cs — write side, whole aggregate
public interface ITenantRepository
{
    Task<Tenant?> GetByIdAsync(Guid id, CancellationToken ct);
    Task<bool> HostExistsAsync(string host, CancellationToken ct);
    Task AddAsync(Tenant tenant, CancellationToken ct);
    Task UpdateAsync(Tenant tenant, CancellationToken ct);
}

// Application/Tenants/ITenantQueries.cs — read side, DTOs straight from SQL
public interface ITenantQueries
{
    Task<TenantDto?> GetByHostAsync(string host, CancellationToken ct);
}
```

Métodos do repositório são do **agregado** (`AddAsync(Tenant)`), não de tabela
(`InsertTenantHost`). Filhos do agregado são gravados dentro do mesmo método.

### DbSession: conexão e transação por escopo

Uma conexão por requisição, compartilhada por todos os repositórios do escopo. Registrado como
`Scoped`, e é ao mesmo tempo o `IUnitOfWork`.

```csharp
// Infrastructure/Persistence/DbSession.cs
internal sealed class DbSession(NpgsqlDataSource dataSource) : IUnitOfWork, IAsyncDisposable
{
    private NpgsqlConnection? _connection;

    public NpgsqlTransaction? Transaction { get; private set; }

    public async ValueTask<NpgsqlConnection> GetConnectionAsync(CancellationToken ct)
        => _connection ??= await dataSource.OpenConnectionAsync(ct);

    public async Task BeginAsync(CancellationToken ct)
    {
        var connection = await GetConnectionAsync(ct);
        Transaction = await connection.BeginTransactionAsync(ct);
    }

    public async Task CommitAsync(CancellationToken ct)
    {
        if (Transaction is null) return;
        await Transaction.CommitAsync(ct);
        await Transaction.DisposeAsync();
        Transaction = null;
    }

    public async Task RollbackAsync(CancellationToken ct)
    {
        if (Transaction is null) return;
        await Transaction.RollbackAsync(ct);
        await Transaction.DisposeAsync();
        Transaction = null;
    }

    public async ValueTask DisposeAsync()
    {
        if (Transaction is not null) await Transaction.DisposeAsync();
        if (_connection is not null) await _connection.DisposeAsync();
    }
}
```

### Repositório com Dapper

Sempre `CommandDefinition` com `transaction` e `cancellationToken`. SQL parametrizado, nunca
interpolado. Colunas em `snake_case`; o mapeamento é ligado em `DapperConfiguration`.

```csharp
// Infrastructure/Persistence/Tenants/TenantRepository.cs
internal sealed class TenantRepository(DbSession session) : ITenantRepository
{
    public async Task<Tenant?> GetByIdAsync(Guid id, CancellationToken ct)
    {
        const string sql = """
            select id, name, slug, primary_color, secondary_color, logo_url, is_active, created_at
            from tenants where id = @Id;

            select host from tenant_hosts where tenant_id = @Id;
            """;

        var connection = await session.GetConnectionAsync(ct);
        using var grid = await connection.QueryMultipleAsync(
            new CommandDefinition(sql, new { Id = id }, session.Transaction, cancellationToken: ct));

        var row = await grid.ReadSingleOrDefaultAsync<TenantRow>();
        if (row is null) return null;

        var hosts = await grid.ReadAsync<string>();
        return row.ToDomain(hosts);
    }

    public async Task AddAsync(Tenant tenant, CancellationToken ct)
    {
        const string insertTenant = """
            insert into tenants (id, name, slug, primary_color, secondary_color, logo_url, is_active, created_at)
            values (@Id, @Name, @Slug, @PrimaryColor, @SecondaryColor, @LogoUrl, @IsActive, @CreatedAt);
            """;
        const string insertHost = "insert into tenant_hosts (tenant_id, host) values (@TenantId, @Host);";

        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            insertTenant, TenantRow.FromDomain(tenant), session.Transaction, cancellationToken: ct));
        await connection.ExecuteAsync(new CommandDefinition(
            insertHost, tenant.Hosts.Select(h => new { TenantId = tenant.Id, Host = h }),
            session.Transaction, cancellationToken: ct));
    }

    // HostExistsAsync, UpdateAsync: same pattern
}
```

```csharp
// Infrastructure/Persistence/Tenants/TenantRow.cs
internal sealed record TenantRow(
    Guid Id, string Name, string Slug, string PrimaryColor, string SecondaryColor,
    string? LogoUrl, bool IsActive, DateTimeOffset CreatedAt)
{
    public Tenant ToDomain(IEnumerable<string> hosts) => Tenant.Restore(
        Id, Name, Slug, new TenantTheme(PrimaryColor, SecondaryColor, LogoUrl),
        IsActive, CreatedAt, hosts);

    public static TenantRow FromDomain(Tenant t) => new(
        t.Id, t.Name, t.Slug, t.Theme.PrimaryColor, t.Theme.SecondaryColor,
        t.Theme.LogoUrl, t.IsActive, t.CreatedAt);
}
```

### Consulta (lado de leitura)

Projeta direto para o DTO e não passa pela entidade.

```csharp
// Infrastructure/Persistence/Tenants/TenantQueries.cs
internal sealed class TenantQueries(DbSession session) : ITenantQueries
{
    public async Task<TenantDto?> GetByHostAsync(string host, CancellationToken ct)
    {
        const string sql = """
            select t.id, t.name, t.slug, t.primary_color, t.secondary_color, t.logo_url
            from tenants t
            join tenant_hosts h on h.tenant_id = t.id
            where h.host = @Host and t.is_active;
            """;

        var connection = await session.GetConnectionAsync(ct);
        return await connection.QuerySingleOrDefaultAsync<TenantDto>(
            new CommandDefinition(sql, new { Host = host.ToLowerInvariant() }, session.Transaction, cancellationToken: ct));
    }
}
```

### Handlers

```csharp
// Application/Tenants/Commands/CreateTenant/CreateTenantHandler.cs
internal sealed class CreateTenantHandler(ITenantRepository tenants, TimeProvider clock)
    : ICommandHandler<CreateTenantCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(CreateTenantCommand command, CancellationToken ct)
    {
        if (await tenants.HostExistsAsync(command.Host, ct))
            return Result.Failure<Guid>(TenantErrors.HostAlreadyRegistered);

        var theme = new TenantTheme(command.PrimaryColor, command.SecondaryColor, command.LogoUrl);
        var created = Tenant.Create(command.Name, command.Slug, command.Host, theme, clock.GetUtcNow());
        if (created.IsFailure)
            return Result.Failure<Guid>(created.Error);

        await tenants.AddAsync(created.Value, ct);
        return Result.Success(created.Value.Id);
    }
}

// Application/Tenants/Queries/GetTenantByHost/GetTenantByHostHandler.cs
internal sealed class GetTenantByHostHandler(ITenantQueries queries)
    : IQueryHandler<GetTenantByHostQuery, Result<TenantDto>>
{
    public async ValueTask<Result<TenantDto>> Handle(GetTenantByHostQuery query, CancellationToken ct)
    {
        var tenant = await queries.GetByHostAsync(query.Host, ct);
        return tenant is not null
            ? Result.Success(tenant)
            : Result.Failure<TenantDto>(TenantErrors.NotFound);
    }
}
```

Commands implementam `ICommand<T>` e queries `IQuery<T>` (Mediator). Essa distinção não é
cosmética: é ela que define quem ganha transação.

### Unit of work via pipeline

```csharp
// Application/Common/Behaviors/UnitOfWorkBehavior.cs
internal sealed class UnitOfWorkBehavior<TMessage, TResponse>(IUnitOfWork unitOfWork)
    : IPipelineBehavior<TMessage, TResponse>
    where TMessage : IBaseCommand
{
    public async ValueTask<TResponse> Handle(
        TMessage message, MessageHandlerDelegate<TMessage, TResponse> next, CancellationToken ct)
    {
        await unitOfWork.BeginAsync(ct);
        try
        {
            var response = await next(message, ct);

            if (response is Result { IsFailure: true })
                await unitOfWork.RollbackAsync(ct);
            else
                await unitOfWork.CommitAsync(ct);

            return response;
        }
        catch
        {
            await unitOfWork.RollbackAsync(ct);
            throw;
        }
    }
}
```

Ordem dos behaviors: `ValidationBehavior` → `UnitOfWorkBehavior` → handler. Assim, request
inválido não abre transação.

### Configuração do Dapper e DI

```csharp
// Infrastructure/Persistence/DapperConfiguration.cs
internal static class DapperConfiguration
{
    public static void Apply()
    {
        DefaultTypeMap.MatchNamesWithUnderscores = true;           // primary_color -> PrimaryColor
        SqlMapper.AddTypeHandler(new DateTimeOffsetHandler());
    }
}

// Infrastructure/Persistence/TypeHandlers/DateTimeOffsetHandler.cs
// Npgsql reads timestamptz as DateTime (UTC) and rejects DateTimeOffset with a non-zero offset.
internal sealed class DateTimeOffsetHandler : SqlMapper.TypeHandler<DateTimeOffset>
{
    public override void SetValue(IDbDataParameter parameter, DateTimeOffset value)
        => parameter.Value = value.UtcDateTime;

    public override DateTimeOffset Parse(object value) => value switch
    {
        DateTime dt => new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Utc)),
        DateTimeOffset dto => dto,
        _ => throw new InvalidCastException($"Cannot convert {value.GetType()} to DateTimeOffset")
    };
}

// Infrastructure/DependencyInjection.cs
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        DapperConfiguration.Apply();

        services.AddSingleton(NpgsqlDataSource.Create(
            config.GetConnectionString("Database")
            ?? throw new InvalidOperationException("Connection string 'Database' is not configured.")));

        services.AddScoped<DbSession>();
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<DbSession>());

        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<ITenantQueries, TenantQueries>();

        return services;
    }
}
```

Para o Postgres do Supabase, use a connection string do **pooler em modo session** (porta 5432)
ou a conexão direta. O modo transaction (porta 6543) não suporta prepared statements: se for
usá-lo, adicione `No Reset On Close=true;Max Auto Prepare=0` à string.

### Endpoints

Iguais aos da skill global: `IEndpointGroup` descoberto por `app.MapEndpoints()`, endpoint só
faz `sender.Send` e converte o `Result`. O `Program.cs` não muda quando entra endpoint novo.

## Multi-tenancy

Não existe filtro global como no EF. A regra é manual e **obrigatória**:

- Toda tabela de dados de cliente tem `tenant_id uuid not null references tenants(id)`.
- Todo SQL sobre essas tabelas tem `where tenant_id = @TenantId`, com o valor vindo do
  `ITenantContext` (preenchido pelo middleware da Api). **Nunca** aceite `tenantId` do corpo da
  requisição para filtrar.
- O `TenantId` entra no repositório ou consulta pelo construtor (`ITenantContext`), não como
  parâmetro de cada método. Assim, esquecer o filtro vira um erro visível no SQL do próprio
  arquivo.
- Índices de tabelas de cliente começam por `tenant_id`.
- Em revisão de código, SQL de tabela de cliente sem `tenant_id` é bug.

## Migrations (SQL + MCP do Supabase)

- Um arquivo por mudança em `db/migrations/`, nomeado `NNNN_snake_case_description.sql`
  (`0001_create_tenants.sql`). Numeração sequencial com 4 dígitos.
- **Arquivo já aplicado não se edita.** Correção vira uma nova migration.
- Aplicar com a ferramenta `apply_migration` do MCP `supabase`, usando como `name` o nome do
  arquivo sem extensão e como `query` o conteúdo do arquivo.
- Antes de aplicar: rodar `list_migrations`, comparar com `db/migrations/` e aplicar **só as
  pendentes, em ordem**. Depois, conferir com `list_tables`.
- Não usar `execute_sql` para mudar schema (DDL), só para consultas e verificações. Senão a
  mudança não fica registrada no histórico de migrations.
- SQL idiomático de Postgres: `uuid`, `timestamptz`, `text` com `check` em vez de
  `varchar(n)`, nomes em `snake_case` e no plural nas tabelas.
- Quando aplicar: segue a skill `git-flow` (durante o desenvolvimento, só com confirmação do
  usuário; migration destrutiva sempre com aviso antes; aditiva antes do deploy do backend,
  destrutiva depois). Depois de aplicar, rodar `get_advisors` (security) e reportar alertas,
  como tabela sem RLS.
- RLS: a API acessa o banco com um usuário próprio, não pelas APIs do Supabase. Mesmo assim,
  habilite RLS em toda tabela (`alter table ... enable row level security`), sem policies para
  `anon`/`authenticated`, para que nada fique exposto pela API pública do Supabase.

```sql
-- db/migrations/0001_create_tenants.sql
create table tenants (
    id              uuid primary key,
    name            text not null check (length(name) between 1 and 200),
    slug            text not null unique,
    primary_color   text not null,
    secondary_color text not null,
    logo_url        text,
    is_active       boolean not null default true,
    created_at      timestamptz not null
);

create table tenant_hosts (
    tenant_id uuid not null references tenants(id) on delete cascade,
    host      text not null unique,
    primary key (tenant_id, host)
);

alter table tenants enable row level security;
alter table tenant_hosts enable row level security;
```

## Testes

- **Domain.Tests:** regras das entidades, sem banco.
- **Application.Tests:** handlers com fakes das interfaces (`ITenantRepository` em memória).
- **Api.Tests:** integração com `WebApplicationFactory` + Postgres em container
  (Testcontainers), aplicando os arquivos de `db/migrations/` em ordem no setup. É o único
  lugar que testa o SQL de verdade, então repositórios e consultas precisam de cobertura aqui.

## Anti-padrões

| Não faça | Faça |
|---|---|
| `using Dapper;` no Application | Interface no Application, Dapper no Infrastructure |
| Handler escrevendo SQL | Handler chama repositório ou consulta |
| `$"... where id = {id}"` | Parâmetro `@Id` |
| Repositório por tabela (`ITenantHostRepository`) | Repositório por agregado |
| Abrir `NpgsqlConnection` no repositório | Usar a conexão do `DbSession` |
| `BeginTransaction` dentro do handler | `UnitOfWorkBehavior` |
| Carregar a entidade para montar uma listagem | `I...Queries` devolvendo DTO |
| Editar migration já aplicada | Nova migration |
| DDL via `execute_sql` | `apply_migration` |
| SQL de tabela de cliente sem `tenant_id` | Sempre filtrar pelo `ITenantContext` |
