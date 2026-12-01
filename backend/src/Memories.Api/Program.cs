using Memories.Api.Auth;
using Memories.Api.Data;
using Memories.Api.Endpoints;
using Memories.Api.Identity;
using Memories.Api.Storage;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Database: Azure SQL in Azure (Database:Provider = SqlServer), SQLite for local runs and tests.
var provider = builder.Configuration["Database:Provider"] ?? "Sqlite";
var connection = builder.Configuration.GetConnectionString("Memories") ?? "Data Source=memories.db";
builder.Services.AddDbContext<MemoriesDb>(o =>
{
    if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
    {
        o.UseSqlServer(connection, sql => sql.EnableRetryOnFailure()); // the free serverless database pauses when idle
    }
    else
    {
        o.UseSqlite(connection);
    }
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IPhotoStore, AzureBlobPhotoStore>();
builder.Services.AddSingleton<IGoogleIdentity, GoogleIdentity>();
builder.Services.AddScoped<AdminKeyFilter>();

var app = builder.Build();

// Schema: created on first start for now; EF migrations arrive with the first schema change.
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<MemoriesDb>().Database.EnsureCreated();
}

// No HTTPS redirect here: Container Apps ingress accepts HTTPS only and passes plain HTTP to the container.
app.UseMiddleware<DeviceAuthMiddleware>();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapAdmin();
app.MapPairing();
app.MapPhotos();

app.Run();

/// <summary>Visible to the integration tests (WebApplicationFactory).</summary>
public partial class Program { }
