using Api.Modules;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.OpenApi;
using Application;
using Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.SetupServices();
builder.Services.AddClerkAuthentication(builder.Configuration);
builder.Services.AddApplicationServices();
builder.Services.AddInfrastructureServices(builder.Configuration);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new() { Title = "Resale Marketplace API", Version = "v1" });
    options.AddSecurityDefinition(JwtBearerDefaults.AuthenticationScheme, new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Clerk session token. Paste the token without the Bearer prefix."
    });
    options.OperationFilter<AdminSwaggerOperationFilter>();
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

await app.InitialiseDatabaseAsync();

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/ui/config", (IConfiguration configuration) => new
{
    PublishableKey = configuration["Clerk:PublishableKey"],
    Issuer = configuration["Clerk:Issuer"]?.TrimEnd('/')
}).ExcludeFromDescription();
app.MapGet("/ui/moderation-access", () => Results.NoContent())
    .RequireAuthorization(ClerkAuthentication.AdminPolicy)
    .ExcludeFromDescription();
app.MapControllers();

app.Run();

public partial class Program;
