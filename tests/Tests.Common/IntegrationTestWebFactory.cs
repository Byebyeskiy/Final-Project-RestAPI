using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;
using Testcontainers.PostgreSql;
using Xunit;

namespace Tests.Common;

public sealed class IntegrationTestWebFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminUserId = "user_test_admin";
    public const string MemberUserId = "user_test_member";
    public const string Issuer = "https://clerk-integration.example";
    public const string AuthorizedParty = "https://resale-integration.example";

    private readonly RSA _signingKey = RSA.Create(2048);
    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public Task InitializeAsync() => _database.StartAsync();

    public string CreateSessionToken(
        string subject = AdminUserId, string issuer = Issuer, string authorizedParty = AuthorizedParty,
        bool expired = false, bool useUntrustedKey = false)
    {
        using var untrustedKey = useUntrustedKey ? RSA.Create(2048) : null;
        var now = DateTime.UtcNow;
        var token = new JwtSecurityToken(issuer: issuer,
            claims: [new Claim("sub", subject), new Claim("sid", "sess_integration"), new Claim("azp", authorizedParty)],
            notBefore: now.AddMinutes(-2),
            expires: expired ? now.AddMinutes(-1) : now.AddMinutes(5),
            signingCredentials: new SigningCredentials(new RsaSecurityKey(untrustedKey ?? _signingKey),
                SecurityAlgorithms.RsaSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.UseSetting("ConnectionStrings:DefaultConnection", _database.GetConnectionString());
        builder.UseSetting("Clerk:Issuer", Issuer);
        builder.UseSetting("Clerk:JwtPublicKey", _signingKey.ExportSubjectPublicKeyInfoPem());
        builder.UseSetting("Clerk:AuthorizedParties:0", AuthorizedParty);
        builder.UseSetting("Clerk:AdminUserIds:0", AdminUserId);
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        try
        {
            await DisposeAsync();
        }
        finally
        {
            _signingKey.Dispose();
            await _database.DisposeAsync();
        }
    }
}
