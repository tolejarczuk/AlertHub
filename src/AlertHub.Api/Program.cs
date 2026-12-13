using System.Text.Json;
using System.Text.Json.Serialization;
using AlertHub.Infrastructure;
using AlertHub.Infrastructure.Configuration;
using AlertHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder
    .Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
        options.JsonSerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower;
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower));
    });

builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddAlertHubInfrastructure(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<AlertHubDbContext>("postgres");
builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy => policy.WithOrigins("http://localhost:4200").AllowAnyHeader().AllowAnyMethod())
);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 1_048_576);

var app = builder.Build();

if (args.Contains("--migrate"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AlertHubDbContext>();
    await db.Database.MigrateAsync();
    return;
}

app.UseExceptionHandler();
app.UseSwagger();
app.UseSwaggerUI();
app.UseCors();
app.MapControllers();
app.MapHealthChecks("/health");

app.MapGet("/version", (LoadedConfiguration config) =>
    Results.Ok(
        new
        {
            version = "0.1.0",
            config = config.PolicyVersion,
            schema = "1",
        }
    )
);

app.MapGet("/ready", async (AlertHubDbContext db, CancellationToken cancellationToken) =>
{
    if (!await db.Database.CanConnectAsync(cancellationToken))
    {
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }

    var pending = await db.Database.GetPendingMigrationsAsync(cancellationToken);
    return pending.Any()
        ? Results.StatusCode(StatusCodes.Status503ServiceUnavailable)
        : Results.Ok(new { status = "ready" });
});

await app.RunAsync();
