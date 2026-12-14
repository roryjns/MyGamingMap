
using MyGamingMap.API.Services;
using MyGamingMap.API.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using OpenAI;
using MyGamingMap.API.Services.EraSummaries;
using MyGamingMap.API.Services.PSN;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Console;
using MyGamingMap.API.Logging;

var builder = WebApplication.CreateBuilder(args);

// Keep low-level HTTP diagnostics out of normal PSN logs.
// Higher-level PSN services provide their own retrieval and processing logs.
builder.Logging.AddFilter(
    "System.Net.Http.HttpClient.PsnApi",
    LogLevel.Warning);

builder.Logging.AddFilter(
    "System.Net.Http.HttpClient.PsnAuthentication",
    LogLevel.Warning);

builder.Logging.AddFilter(
    "System.Net.Http.HttpClient.PsnLegacyProfile",
    LogLevel.Warning);

builder.Logging.AddFilter(
    "System.Net.Http.HttpClient.PsnPlayerDataService",
    LogLevel.Warning);

builder.Logging
    .AddConsole(options => options.FormatterName = "message-only")
    .AddConsoleFormatter<MessageOnlyConsoleFormatter, ConsoleFormatterOptions>();

builder.Services.AddControllers();
//builder.Services.AddOpenApi();

// For testing API endpoints in Swagger
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddScoped<PlayerService>();
builder.Services.AddScoped<PSNService>();
builder.Services.AddScoped<IGDBService>();
builder.Services.AddSingleton<IGDBRequestGate>();
builder.Services.AddScoped<DatabaseService>();
builder.Services.AddScoped<MapService>();
builder.Services.AddSingleton<RateLimiter>();

builder.Services.AddDbContext<MyGamingMapContext>(options =>
    options
        .UseNpgsql(
            builder.Configuration.GetConnectionString("DefaultConnection"),
            npgsqlOptions =>
                npgsqlOptions.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
        .UseSnakeCaseNamingConvention());

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        policy
            .WithOrigins("http://localhost:5173")
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

builder.Services.AddMemoryCache();

builder.Services.AddSingleton<IChatClient>(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    var model = config["OpenAI:Model"] ?? "gpt-6-luna";

    return new OpenAIClient(config["OpenAI:ApiKey"]
            ?? throw new InvalidOperationException("OpenAI:ApiKey is not configured."))
        .GetChatClient(model)
        .AsIChatClient();
});

builder.Services.AddSingleton<IEraSummaryService, LlmEraSummaryService>();
builder.Services.AddScoped<EraSummaryCacheService>();
builder.Services.AddSingleton<EraSummaryWorkQueue>();
builder.Services.AddHostedService<EraSummaryBackgroundService>();

// PSN configuration
builder.Services.Configure<PsnOptions>(
    builder.Configuration.GetSection(PsnOptions.SectionName));

builder.Services.AddDataProtection()
    .SetApplicationName("MyGamingMap");

// PSN authentication HTTP client
builder.Services.AddHttpClient(PsnHttpClientNames.Authentication, client =>
{
    client.BaseAddress = new Uri("https://ca.account.sony.com/");
    client.Timeout = TimeSpan.FromSeconds(30);
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
{
    // Sony returns the authorisation code in a redirect Location header.
    // We need to inspect that response before following the redirect.
    AllowAutoRedirect = false,
    UseCookies = false,
    PooledConnectionLifetime = TimeSpan.FromMinutes(10)
});

// PSN API HTTP client
builder.Services.AddHttpClient(PsnHttpClientNames.Api, client =>
{
    client.BaseAddress = new Uri("https://m.np.playstation.com/api/");
    client.Timeout = TimeSpan.FromSeconds(30);
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
{
    UseCookies = false,
    PooledConnectionLifetime = TimeSpan.FromMinutes(10)
});

builder.Services.AddHttpClient(PsnHttpClientNames.LegacyProfile, client =>
{
    client.BaseAddress = new Uri(
        "https://us-prof.np.community.playstation.net/userProfile/v1/users/");
    client.Timeout = TimeSpan.FromSeconds(30);
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
{
    UseCookies = false,
    PooledConnectionLifetime = TimeSpan.FromMinutes(10)
});

// PSN services
builder.Services.AddScoped<PsnPlayerDataService>();
builder.Services.AddScoped<PsnPlayerDataCacheService>();
builder.Services.AddScoped<PsnGameProcessor>();

builder.Services.AddTransient<PsnApiClient>();

builder.Services.AddSingleton<IPsnTokenStore, ProtectedFilePsnTokenStore>();
builder.Services.AddSingleton<PsnAuthenticationService>();

var app = builder.Build();

app.UseCors("Frontend");

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

//app.UseHttpsRedirection();
app.MapControllers();
app.Run();