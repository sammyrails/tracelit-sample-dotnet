using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using ProductsApi.Data;
using Tracelit.Extensions;

// ─── Load .env file before anything else ─────────────────────────────────────
var envFile = Path.Combine(Directory.GetCurrentDirectory(), ".env");
if (File.Exists(envFile))
{
    foreach (var line in File.ReadAllLines(envFile))
    {
        var trimmed = line.Trim();
        if (trimmed.Length == 0 || trimmed.StartsWith('#')) continue;
        var eq = trimmed.IndexOf('=');
        if (eq < 0) continue;
        var key = trimmed[..eq].Trim();
        var val = trimmed[(eq + 1)..].Trim().Trim('"').Trim('\'');
        Environment.SetEnvironmentVariable(key, val);
    }
}

var builder = WebApplication.CreateBuilder(args);

// ─── Database ────────────────────────────────────────────────────────────────
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

// ─── Tracelit observability ──────────────────────────────────────────────────
// TracelitConfiguration reads TRACELIT_API_KEY, TRACELIT_SERVICE_NAME,
// TRACELIT_ENDPOINT, TRACELIT_ENVIRONMENT automatically from env vars.
// Override here only if you need code-level defaults.
builder.Services.AddTracelit(config =>
{
    config.ServiceName ??= "products-api";
    config.Environment  = config.Environment is "production" ? "development" : config.Environment;
    config.SampleRate   = 1.0;
});

// Register an ActivitySource matching the service name so manual spans
// created in controllers are captured by the Tracelit tracer.
var serviceName = Environment.GetEnvironmentVariable("TRACELIT_SERVICE_NAME") ?? "products-api";
builder.Services.AddSingleton(_ => new ActivitySource(serviceName));

// ─── MVC ─────────────────────────────────────────────────────────────────────
builder.Services.AddControllers();

var app = builder.Build();

// ─── Auto-migrate on startup ──────────────────────────────────────────────────
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
}

app.MapControllers();

app.Run();
