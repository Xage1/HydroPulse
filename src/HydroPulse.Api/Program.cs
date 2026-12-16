using HydroPulse.Infrastructure.Persistence;
using HydroPulse.Application.Interfaces;
using HydroPulse.Api.Workers;
using HydroPulse.Api.Hubs;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSignalR();

builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "HydroPulse API",
        Version = "v1"
    });
});

// SignalR browser clients need explicit origins + credentials. Configure "Cors:Origins" in appsettings.
var corsOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>()
                  ?? new[] { "http://localhost:3000", "http://localhost:5173" };
builder.Services.AddCors(options =>
    options.AddPolicy("Dashboard", policy => policy
        .WithOrigins(corsOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials()));

// ---------- Authentication ----------
// Secure by default: sign-in is required everywhere (API and SignalR hub) unless Auth:Required is false, which is only
// accepted in Development. Tokens are standard JWT bearer tokens. Validation settings come from configuration under
// "Authentication:Schemes:Bearer" (Authority for an identity provider such as Entra ID or Keycloak, or SigningKeys,
// ValidIssuer and ValidAudiences for a shared key). `dotnet user-jwts` writes exactly these settings for local testing.
var authRequired = builder.Configuration.GetValue<bool?>("Auth:Required") ?? !builder.Environment.IsDevelopment();
if (!authRequired && !builder.Environment.IsDevelopment())
    throw new InvalidOperationException("Auth:Required=false is only allowed in the Development environment.");

if (authRequired)
{
    var bearer = builder.Configuration.GetSection("Authentication:Schemes:Bearer");
    bool hasValidation = !string.IsNullOrWhiteSpace(bearer["Authority"]) || bearer.GetSection("SigningKeys").GetChildren().Any();
    if (!hasValidation)
        throw new InvalidOperationException(
            "Authentication is required but no token validation is configured. Set Authentication:Schemes:Bearer:Authority " +
            "(identity provider) or Authentication:Schemes:Bearer:SigningKeys with ValidIssuer and ValidAudiences. See README, Security.");
}

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // Browsers cannot set headers on WebSocket and server-sent-event connections, so SignalR sends the token in the
        // query string. Accept it only for the hub path.
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var token = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                    context.Token = token;
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    if (authRequired)
        options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});

// ---------- Rate limiting: per client address, fixed window ----------
int permitsPerMinute = builder.Configuration.GetValue<int?>("RateLimit:PermitsPerMinute") ?? 600;
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = Math.Max(1, permitsPerMinute),
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

builder.Services.AddDbContext<HydroPulseDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<ITelemetryRepository, TelemetryRepository>();
// Weather replay settings live under "Telemetry:Replay" (see ReplayOptions for the defaults).
builder.Services.Configure<ReplayOptions>(builder.Configuration.GetSection("Telemetry:Replay"));
builder.Services.AddSingleton<ReplayState>();
builder.Services.AddHostedService<H2TelemetrySimulationWorker>();

var app = builder.Build();

// Apply pending EF Core migrations before the simulation worker starts writing.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<HydroPulseDbContext>();
    db.Database.Migrate();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "HydroPulse API v1");
    });
}
else
{
    // The container only exposes HTTP (8080); redirecting would just log warnings in Development.
    app.UseHttpsRedirection();
}

// The dashboard page (generated by the scenario runner into wwwroot/index.html) is served from the
// same origin as the API and the SignalR hub, so the browser needs no CORS setup to use the live feed.
app.UseDefaultFiles();
app.UseStaticFiles();

app.Use(async (context, next) =>
{
    var h = context.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["X-Frame-Options"] = "DENY";
    h["Referrer-Policy"] = "no-referrer";
    await next();
});

app.UseCors("Dashboard");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// Liveness probe for containers and load balancers. Returns no data.
app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapControllers();
app.MapHub<TelemetryHub>("/hubs/telemetry");

app.Run();
