using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Tenants.Queries.GetCurrentTenant;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace AzuliaWhiteLabel.Api.Tests.Storage;

/// <summary>
/// The R2 provider against a real S3-compatible server (Adobe S3Mock; MinIO no longer publishes images): R2 itself
/// needs an account and network, the S3 calls are the same.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class R2StorageTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string AccessKey = "s3-test";
    private const string SecretKey = "s3-test-secret";
    private const string Bucket = "tenant-files";

    private static readonly byte[] Png =
        Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private static readonly string[] StorageVariables =
        ["Storage__Provider", "Storage__Endpoint", "Storage__AccessKeyId", "Storage__SecretAccessKey", "Storage__Bucket"];

    private readonly IContainer _s3Server = new ContainerBuilder("adobe/s3mock:latest")
        .WithPortBinding(9090, true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPath("/").ForPort(9090)))
        .Build();

    private ApiFactory _factory = null!;
    private AmazonS3Client _s3 = null!;

    public async Task InitializeAsync()
    {
        await _s3Server.StartAsync();
        var endpoint = $"http://{_s3Server.Hostname}:{_s3Server.GetMappedPublicPort(9090)}";
        _s3 = new AmazonS3Client(new BasicAWSCredentials(AccessKey, SecretKey),
            new AmazonS3Config { ServiceURL = endpoint, ForcePathStyle = true, AuthenticationRegion = "auto" });
        await _s3.PutBucketAsync(Bucket);

        // Program reads the storage settings while building services (see ApiFactory), so they go in through the
        // environment and are cleared on dispose: every test of the collection runs serially.
        Environment.SetEnvironmentVariable("Storage__Provider", "R2");
        Environment.SetEnvironmentVariable("Storage__Endpoint", endpoint);
        Environment.SetEnvironmentVariable("Storage__AccessKeyId", AccessKey);
        Environment.SetEnvironmentVariable("Storage__SecretAccessKey", SecretKey);
        Environment.SetEnvironmentVariable("Storage__Bucket", Bucket);
        _factory = new ApiFactory(postgres);
    }

    [Fact]
    public async Task Brand_logo_is_saved_read_and_deleted_in_the_bucket()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var admin = Guid.NewGuid();
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, admin);
        var host = tenant.Hosts[0].Value;
        var client = _factory.ClientFor(host, admin);

        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Png);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", "logo.png");
        var upload = await client.PutAsync("/api/tenant/branding/assets/logo", form);
        Assert.True(upload.StatusCode == HttpStatusCode.NoContent, await upload.Content.ReadAsStringAsync());

        var stored = await ObjectsAsync(tenant.Id);
        var key = Assert.Single(stored);
        Assert.Equal("image/png", (await _s3.GetObjectMetadataAsync(Bucket, key)).Headers.ContentType);

        var current = await _factory.ClientFor(host).GetFromJsonAsync<CurrentTenantDto>("/api/tenant");
        var logo = await _factory.ClientFor(host).GetAsync(current!.Branding.Assets.Logo);
        Assert.Equal(HttpStatusCode.OK, logo.StatusCode);
        Assert.Equal("image/png", logo.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Png, await logo.Content.ReadAsByteArrayAsync());

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/tenant/branding/assets/logo")).StatusCode);
        Assert.Empty(await ObjectsAsync(tenant.Id));
    }

    private async Task<List<string>> ObjectsAsync(Guid tenantId)
    {
        var listed = await _s3.ListObjectsV2Async(new ListObjectsV2Request { BucketName = Bucket, Prefix = $"{tenantId}/" });
        return listed.S3Objects?.Select(o => o.Key).ToList() ?? [];
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        foreach (var name in StorageVariables) Environment.SetEnvironmentVariable(name, null);
        _s3.Dispose();
        await _s3Server.DisposeAsync();
    }
}
