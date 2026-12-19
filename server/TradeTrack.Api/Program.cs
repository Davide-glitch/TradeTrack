using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using TradeTrack.Api.Analysis;
using TradeTrack.Api.Auth;
using TradeTrack.Api.Contracts;
using TradeTrack.Api.Data;

var builder = WebApplication.CreateBuilder(args);

// ── Database: SQL Server through Entity Framework Core ──────────────────────────────
builder.Services.AddDbContext<TradeTrackDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("TradeTrack")
        ?? throw new InvalidOperationException("Connection string 'TradeTrack' is missing.")));

// ── Authentication: JWT bearer tokens ───────────────────────────────────────────────
var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
if (jwt.SigningKey.Length < 32)
    throw new InvalidOperationException("Jwt:SigningKey must be at least 32 characters (set it with the environment variable Jwt__SigningKey).");
builder.Services.AddSingleton(jwt);
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.MapInboundClaims = false; // keep "sub" as the user id claim
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = jwt.Issuer,
        ValidAudience = jwt.Audience,
        IssuerSigningKey = jwt.Key(),
        ValidateIssuerSigningKey = true,
        ClockSkew = TimeSpan.FromMinutes(1),
    };
    options.Events = new JwtBearerEvents
    {
        OnChallenge = async context =>
        {
            context.HandleResponse();
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { error = "Please log in again." });
        },
    };
});
builder.Services.AddAuthorization();

// ── AI market analysis (ported from the former Cloudflare Worker) ─────────────────────
builder.Services.Configure<AnalysisOptions>(builder.Configuration.GetSection("Analysis"));
builder.Services.AddMemoryCache();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient(MarketHistoryService.ClientName, c => c.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddHttpClient(GroqClient.ClientName, c => c.Timeout = TimeSpan.FromMinutes(5)); // each AI provider sets its own limit
builder.Services.AddSingleton<MarketHistoryService>();
builder.Services.AddSingleton<GroqClient>();
builder.Services.AddSingleton<GoldHistoryService>();
builder.Services.AddScoped<AnalysisService>();
builder.Services.AddScoped<CoachAdviceService>();

// ── Web API plumbing ────────────────────────────────────────────────────────────────
builder.Services.AddControllers();
builder.Services.AddExceptionHandler<ApiErrorHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    // The app authenticates with a Bearer header (no cookies), so any origin may call the API.
    policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod().WithExposedHeaders("Retry-After")
        .SetPreflightMaxAge(TimeSpan.FromMinutes(10)))); // browsers reuse the CORS check for 10 min instead of asking before every call
builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    document.Info = new OpenApiInfo { Title = "TradeTrack API", Version = "v1", Description = "Trading journal, sessions, coach and AI analysis." };
    document.Components ??= new OpenApiComponents();
    document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
    document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
        Description = "Paste the token from POST /api/auth/login",
    };
    document.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] }];
    return Task.CompletedTask;
}));

var app = builder.Build();

// Apply pending EF Core migrations at startup (creates the database the first time).
if (app.Configuration.GetValue("Database:MigrateOnStartup", true))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<TradeTrackDbContext>().Database.MigrateAsync();
}

// Load the local AI model in the background now, so the first analysis is fast.
foreach (var provider in app.Services.GetRequiredService<IOptionsMonitor<AnalysisOptions>>().CurrentValue.Providers.Values)
    app.Services.GetRequiredService<GroqClient>().KeepWarm(provider);

app.UseExceptionHandler();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapOpenApi();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/openapi/v1.json", "TradeTrack API v1");
    options.RoutePrefix = "swagger";
});
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
app.MapGet("/health", async (TradeTrackDbContext db, IOptionsMonitor<AnalysisOptions> analysis) =>
{
    var database = await db.Database.CanConnectAsync();
    var ai = analysis.CurrentValue; // reports only WHETHER keys are set, never their values
    return Results.Json(new
    {
        status = database ? "ok" : "degraded",
        database = database ? "connected" : "unreachable",
        aiProvider = ai.Provider,
        aiKey = !ai.Active.NeedsKey ? "not needed" : string.IsNullOrWhiteSpace(ai.GroqApiKey) ? "missing" : "set",
        model = ai.Model,
        goldHistoryKey = string.IsNullOrWhiteSpace(ai.GoldApiKey) ? "missing" : "set",
        time = DateTime.UtcNow,
    }, statusCode: database ? 200 : 503);
}).AllowAnonymous();
app.MapControllers();

app.Run();

/// <summary>Visible to the integration tests (WebApplicationFactory).</summary>
public partial class Program;
