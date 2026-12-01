using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace Api.Modules;

public static class ClerkAuthentication
{
    public const string AdminPolicy = "ClerkAdmin";

    public static void AddClerkAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            var clerk = configuration.GetSection("Clerk");
            var issuer = clerk["Issuer"]?.TrimEnd('/');
            var publicKey = clerk["JwtPublicKey"];
            var authorizedParties = clerk.GetSection("AuthorizedParties").Get<string[]>() ?? [];

            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = issuer,
                ValidateIssuer = true,
                ValidateAudience = false, // Default Clerk session tokens have no aud claim.
                ValidateIssuerSigningKey = true,
                ValidateLifetime = true,
                RequireExpirationTime = true,
                RequireSignedTokens = true,
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                ClockSkew = TimeSpan.FromSeconds(5)
            };

            if (Uri.TryCreate(issuer, UriKind.Absolute, out var authority) &&
                authority.Scheme == Uri.UriSchemeHttps && !string.IsNullOrWhiteSpace(publicKey))
            {
                using var rsa = RSA.Create();
                rsa.ImportFromPem(publicKey.Replace("\\n", "\n", StringComparison.Ordinal));
                options.TokenValidationParameters.IssuerSigningKey = new RsaSecurityKey(rsa.ExportParameters(false));
            }

            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = context =>
                {
                    var user = context.Principal!;
                    var authorizedParty = user.FindFirst("azp")?.Value;
                    if (string.IsNullOrWhiteSpace(user.FindFirst("sub")?.Value) ||
                        string.IsNullOrWhiteSpace(user.FindFirst("sid")?.Value) ||
                        user.HasClaim("sts", "pending") ||
                        !authorizedParties.Contains(authorizedParty, StringComparer.Ordinal))
                    {
                        context.Fail("The token is not an authorized Clerk session.");
                    }

                    return Task.CompletedTask;
                }
            };
        });

        var adminUserIds = configuration.GetSection("Clerk:AdminUserIds");
        services.AddAuthorizationBuilder().AddPolicy(AdminPolicy, policy => policy
            .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .RequireAssertion(context => context.User.FindFirst("sub") is { } subject &&
                (adminUserIds.Get<string[]>() ?? []).Contains(subject.Value, StringComparer.Ordinal)));
    }
}
