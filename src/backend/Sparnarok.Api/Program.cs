using System.Reflection;
using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Application.Validators;
using Sparnarok.Api.Infrastructure.External.Dnd5eApi;
using Sparnarok.Api.Infrastructure.Persistence;
using Sparnarok.Api.Infrastructure.Repositories;

var builder = WebApplication.CreateBuilder(args);

// Soporte para credenciales locales no versionadas (appsettings.private.json)
builder.Configuration.AddJsonFile("appsettings.private.json", optional: true, reloadOnChange: true);

// 1. Configuración de Internacionalización (i18n)
builder.Services.AddLocalization();

// 1.1 Soporte de Memoria Caché acotada para Endpoints de Referencia
builder.Services.AddMemoryCache(options =>
{
    options.SizeLimit = 2048;
});

// 1.2 Manejo global de excepciones RFC 7807 (ProblemDetails)
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = ctx =>
    {
        ctx.ProblemDetails.Extensions["correlationId"] = ctx.HttpContext.TraceIdentifier;
    };
});
builder.Services.AddExceptionHandler<Sparnarok.Api.Middleware.GlobalExceptionHandler>();

// 2. Persistencia relacional en PostgreSQL con EF Core (Soporte nativo y URI para Neon.tech y Render)
builder.Services.AddDbContext<SparnarokDbContext>(options =>
{
    var databaseUrl = builder.Configuration["DATABASE_URL"];
    var configuredConn = builder.Configuration.GetConnectionString("DefaultConnection");
    var rawConnectionString = !string.IsNullOrWhiteSpace(databaseUrl)
        ? databaseUrl
        : !string.IsNullOrWhiteSpace(configuredConn)
            ? configuredConn
            : "Host=localhost;Port=5432;Database=sparnarok_dev_db;Username=sparnarok;Password=sparnarok_secret";
    var connectionString = PostgresConnectionHelper.NormalizeConnectionString(rawConnectionString);
    options.UseNpgsql(connectionString);
});

// 3. Repositorios de Dominio
builder.Services.AddScoped<ICreatureRepository, CreatureRepository>();
builder.Services.AddScoped<IWeaponMasteryRepository, WeaponMasteryRepository>();
builder.Services.AddScoped<IPartyRepository, PartyRepository>();
builder.Services.AddScoped<IEncounterRepository, EncounterRepository>();
builder.Services.AddScoped<ISessionNoteRepository, SessionNoteRepository>();
builder.Services.AddScoped<ICampaignJournalRepository, CampaignJournalRepository>();
builder.Services.AddScoped<ICreatureCustomEffectRepository, CreatureCustomEffectRepository>();
builder.Services.AddScoped<IApiTokenRepository, ApiTokenRepository>();

// 4. Servicios de Ingestión de Datos (CSV & Streaming)
builder.Services.AddScoped<ICsvParserService, Sparnarok.Api.Infrastructure.Services.CsvParserService>();
builder.Services.AddScoped<IWeaponIngestionService, Sparnarok.Api.Infrastructure.Services.WeaponIngestionService>();
builder.Services.AddScoped<IArmorIngestionService, Sparnarok.Api.Infrastructure.Services.ArmorIngestionService>();

// 4.1 Cliente Open5e Bestiary e Ingesta de Monstruos (Fase 2.2)
builder.Services.AddHttpClient<IOpen5eBestiaryClient, Sparnarok.Api.Infrastructure.Services.Open5eBestiaryClient>(client =>
{
    client.BaseAddress = new Uri("https://api.open5e.com/v1/");
    client.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddScoped<IOpen5eSyncService, Sparnarok.Api.Infrastructure.Services.Open5eSyncService>();
builder.Services.AddScoped<ICreatureSearchService, Sparnarok.Api.Infrastructure.Services.CreatureSearchService>();

// 4.2 Cliente D&D 5e API (SRD 2024 Reference) & Equipment Proxy
builder.Services.AddHttpClient<IDnd5eApiClient, Dnd5eApiClient>(client =>
{
    var baseUrl = builder.Configuration["Dnd5eApi:BaseUrl"] ?? "https://www.dnd5eapi.co/api/2024/";
    client.BaseAddress = new Uri(baseUrl);
    client.DefaultRequestHeaders.Add("Accept", "application/json");
    client.Timeout = TimeSpan.FromSeconds(15);
});

// 5. Motor de Simulación de Combate y RNG (Fase 2)
builder.Services.AddSingleton<Sparnarok.Api.Domain.Services.Rng.IRandomProvider, Sparnarok.Api.Domain.Services.Rng.DefaultRandomProvider>();
builder.Services.AddSingleton<Sparnarok.Api.Domain.Services.Dice.IDiceRoller, Sparnarok.Api.Domain.Services.Dice.DiceRoller>();
builder.Services.AddSingleton<IDprBaselineService, Sparnarok.Api.Infrastructure.Services.DprBaselineService>();
builder.Services.AddScoped<ICombatSimulatorService, Sparnarok.Api.Infrastructure.Services.CombatSimulatorService>();
builder.Services.AddScoped<IMontecarloSimulationService, Sparnarok.Api.Infrastructure.Services.MontecarloSimulationService>();

// 5.1 Identidad y Autenticación Federada (Google OAuth2 & JWT), Convencional y Personal Access Tokens (MCP)
builder.Services.AddSingleton<IJwtTokenService, Sparnarok.Api.Infrastructure.Services.JwtTokenService>();
builder.Services.AddScoped<IGoogleAuthService, Sparnarok.Api.Infrastructure.Services.GoogleAuthService>();
builder.Services.AddScoped<IApiTokenService, Sparnarok.Api.Infrastructure.Services.ApiTokenService>();
builder.Services.AddScoped<Microsoft.AspNetCore.Identity.IPasswordHasher<Sparnarok.Api.Domain.Entities.ApplicationUser>, Microsoft.AspNetCore.Identity.PasswordHasher<Sparnarok.Api.Domain.Entities.ApplicationUser>>();

var configuredJwtKey = builder.Configuration["Authentication:Jwt:Key"];
var jwtKey = string.IsNullOrWhiteSpace(configuredJwtKey)
    ? Sparnarok.Api.Infrastructure.Services.JwtTokenService.DefaultDevKey
    : configuredJwtKey;

if (builder.Environment.IsProduction() &&
    (string.IsNullOrWhiteSpace(configuredJwtKey) ||
     configuredJwtKey == Sparnarok.Api.Infrastructure.Services.JwtTokenService.DefaultDevKey ||
     System.Text.Encoding.UTF8.GetByteCount(configuredJwtKey) < Sparnarok.Api.Infrastructure.Services.JwtTokenService.MinimumKeyLengthBytes))
{
    throw new InvalidOperationException(
        "Configuración de seguridad inválida: Authentication:Jwt:Key debe establecerse en Producción con una clave segura de al menos 32 bytes distinta a la clave de desarrollo.");
}

if (System.Text.Encoding.UTF8.GetByteCount(jwtKey) < Sparnarok.Api.Infrastructure.Services.JwtTokenService.MinimumKeyLengthBytes)
{
    throw new InvalidOperationException(
        $"Authentication:Jwt:Key debe tener al menos {Sparnarok.Api.Infrastructure.Services.JwtTokenService.MinimumKeyLengthBytes} bytes (256 bits).");
}

var jwtIssuer = builder.Configuration["Authentication:Jwt:Issuer"]
    ?? Sparnarok.Api.Infrastructure.Services.JwtTokenService.DefaultIssuer;
var jwtAudience = builder.Configuration["Authentication:Jwt:Audience"]
    ?? Sparnarok.Api.Infrastructure.Services.JwtTokenService.DefaultAudience;

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = Sparnarok.Api.Infrastructure.Auth.ApiTokenAuthenticationHandler.DualPolicyScheme;
    options.DefaultChallengeScheme = Sparnarok.Api.Infrastructure.Auth.ApiTokenAuthenticationHandler.DualPolicyScheme;
})
.AddPolicyScheme(
    Sparnarok.Api.Infrastructure.Auth.ApiTokenAuthenticationHandler.DualPolicyScheme,
    "JWT Bearer or Sparnarok Personal Access Token",
    options =>
    {
        options.ForwardDefaultSelector = context =>
        {
            var authHeader = context.Request.Headers.Authorization.ToString();
            if (authHeader.StartsWith("Bearer " + Sparnarok.Api.Domain.Constants.McpScopes.TokenPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return Sparnarok.Api.Infrastructure.Auth.ApiTokenAuthenticationHandler.SchemeName;
            }

            return Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme;
        };
    })
.AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, Sparnarok.Api.Infrastructure.Auth.ApiTokenAuthenticationHandler>(
    Sparnarok.Api.Infrastructure.Auth.ApiTokenAuthenticationHandler.SchemeName,
    _ => { })
.AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = false;
    options.SaveToken = true;
    options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(jwtKey)),
        ValidateIssuer = true,
        ValidIssuer = jwtIssuer,
        ValidateAudience = true,
        ValidAudience = jwtAudience,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromMinutes(5)
    };
    options.Events = new Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            var path = context.HttpContext.Request.Path;
            if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
            {
                context.Token = accessToken;
            }
            return Task.CompletedTask;
        }
    };
});

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin"));
});

// 5.2 Tiempo Real (SignalR) para Alijo Colaborativo y Sesiones en Vivo
builder.Services.AddSignalR()
    .AddJsonProtocol(options =>
    {
        options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });
builder.Services.AddScoped<IStashNotificationService, Sparnarok.Api.Infrastructure.Hubs.StashNotificationService>();
builder.Services.AddSingleton<ILiveCombatManager, Sparnarok.Api.Infrastructure.Services.LiveCombatManager>();
builder.Services.AddHostedService<Sparnarok.Api.Infrastructure.Services.LiveCombatEvictionHostedService>();

// 5.3 Servidor MCP (Model Context Protocol - Streamable HTTP en /mcp, ADR-0022)
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<IMcpAccessWhitelistService, Sparnarok.Api.Infrastructure.Services.McpAccessWhitelistService>();
builder.Services.AddScoped<Sparnarok.Api.Mcp.IMcpToolExecutionHelper, Sparnarok.Api.Mcp.McpToolExecutionHelper>();
builder.Services.AddRateLimiter(options =>
{
    var permitLimit = Math.Max(1, builder.Configuration.GetValue<int>("Mcp:RateLimitPermitLimit", 60));
    var windowSeconds = Math.Max(1, builder.Configuration.GetValue<int>("Mcp:RateLimitWindowSeconds", 60));

    options.AddPolicy("McpPerToken", httpContext =>
    {
        var partitionKey =
            Sparnarok.Api.Application.Extensions.ClaimsPrincipalExtensions.GetApiTokenId(httpContext.User)?.ToString()
            ?? Sparnarok.Api.Application.Extensions.ClaimsPrincipalExtensions.GetUserId(httpContext.User)?.ToString()
            ?? httpContext.Connection.RemoteIpAddress?.ToString()
            ?? "anonymous";

        return System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromSeconds(windowSeconds),
                QueueProcessingOrder = System.Threading.RateLimiting.QueueProcessingOrder.OldestFirst,
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });

    var importPermitLimit = Math.Max(1, builder.Configuration.GetValue<int>("Import:RateLimitPermitLimit", 10));
    var importWindowSeconds = Math.Max(1, builder.Configuration.GetValue<int>("Import:RateLimitWindowSeconds", 60));

    options.AddPolicy("BulkImportPerUser", httpContext =>
    {
        var partitionKey =
            Sparnarok.Api.Application.Extensions.ClaimsPrincipalExtensions.GetUserId(httpContext.User)?.ToString()
            ?? httpContext.Connection.RemoteIpAddress?.ToString()
            ?? "anonymous";

        return System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
            $"import:{partitionKey}",
            _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
            {
                PermitLimit = importPermitLimit,
                Window = TimeSpan.FromSeconds(importWindowSeconds),
                QueueProcessingOrder = System.Threading.RateLimiting.QueueProcessingOrder.OldestFirst,
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });

    var authPermitLimit = Math.Max(1, builder.Configuration.GetValue<int>("Authentication:RateLimitPermitLimit", 20));
    var authWindowSeconds = Math.Max(1, builder.Configuration.GetValue<int>("Authentication:RateLimitWindowSeconds", 60));

    options.AddPolicy("AuthPerIp", httpContext =>
    {
        var ipKey = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown-ip";
        return System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
            $"auth:{ipKey}",
            _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
            {
                PermitLimit = authPermitLimit,
                Window = TimeSpan.FromSeconds(authWindowSeconds),
                QueueProcessingOrder = System.Threading.RateLimiting.QueueProcessingOrder.OldestFirst,
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });

    var restPatPermitLimit = Math.Max(1, builder.Configuration.GetValue<int>("RestApi:PatRateLimitPermitLimit", 120));
    var restPatWindowSeconds = Math.Max(1, builder.Configuration.GetValue<int>("RestApi:PatRateLimitWindowSeconds", 60));

    options.GlobalLimiter = System.Threading.RateLimiting.PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
    {
        if (Sparnarok.Api.Application.Extensions.ClaimsPrincipalExtensions.IsApiTokenAuth(httpContext.User)
            && httpContext.Request.Path.StartsWithSegments("/api"))
        {
            var tokenKey =
                Sparnarok.Api.Application.Extensions.ClaimsPrincipalExtensions.GetApiTokenId(httpContext.User)?.ToString()
                ?? Sparnarok.Api.Application.Extensions.ClaimsPrincipalExtensions.GetUserId(httpContext.User)?.ToString()
                ?? httpContext.Connection.RemoteIpAddress?.ToString()
                ?? "anonymous";

            return System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
                $"rest-pat:{tokenKey}",
                _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
                {
                    PermitLimit = restPatPermitLimit,
                    Window = TimeSpan.FromSeconds(restPatWindowSeconds),
                    QueueProcessingOrder = System.Threading.RateLimiting.QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
        }

        return System.Threading.RateLimiting.RateLimitPartition.GetNoLimiter("non-pat");
    });

    options.OnRejected = async (context, ct) =>
    {
        var httpContext = context.HttpContext;
        httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        httpContext.Response.ContentType = "application/problem+json";

        var retryAfterSeconds = windowSeconds;
        if (context.Lease.TryGetMetadata(System.Threading.RateLimiting.MetadataName.RetryAfter, out var retryAfter))
        {
            retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
        }
        httpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);

        var localizer = httpContext.RequestServices.GetService<Microsoft.Extensions.Localization.IStringLocalizer<Sparnarok.Api.SharedResource>>();
        var title = localizer?["Mcp.RateLimitTitle"];
        var detail = localizer?["Mcp.RateLimitDetail", retryAfterSeconds];

        var problem = new Microsoft.AspNetCore.Mvc.ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = title is { ResourceNotFound: false } ? title.Value : "Límite de solicitudes MCP excedido",
            Detail = detail is { ResourceNotFound: false } ? detail.Value : $"Excediste el límite de solicitudes al servidor MCP. Intenta nuevamente en {retryAfterSeconds} segundos.",
            Instance = httpContext.Request.Path
        };
        problem.Extensions["errorCode"] = "RATE_LIMIT_EXCEEDED";
        problem.Extensions["correlationId"] = httpContext.TraceIdentifier;

        await httpContext.Response.WriteAsJsonAsync(
            problem,
            options: null,
            contentType: "application/problem+json",
            cancellationToken: ct);
    };
});
builder.Services.AddMcpServer(options =>
{
    options.ServerInfo = new ModelContextProtocol.Protocol.Implementation
    {
        Name = "sparnarok-mcp",
        Version = "1.0.0"
    };
})
.WithHttpTransport(options =>
{
    options.Stateless = true;
})
.WithToolsFromAssembly()
.WithResourcesFromAssembly()
.WithPromptsFromAssembly();

// 6. Validadores de Aplicación (FluentValidation)
builder.Services.AddValidatorsFromAssemblyContaining<CreateCreatureRequestValidator>();

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

// 2. Configuración de Swagger / OpenAPI con Comentarios XML
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Sparnarok: The Architect's Codex API",
        Version = "v1",
        Description = "Motor de simulación matemática, orquestación de campañas D&D 5e (2024) y API programática. Soporta autenticación Bearer mediante JWT de sesión o Personal Access Tokens (`spk_live_...`) con scopes granulares (`codex:read`, `bestiary:write`, `catalog:admin`, `notes:read`, `notes:write`, `parties:read`, `parties:write`, `simulation:run`)."
    });

    // Inclusión de comentarios XML para documentación exhaustiva en Swagger
    var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath))
    {
        options.IncludeXmlComments(xmlPath);
    }

    // Configuración de Seguridad Dual (JWT Bearer o Personal Access Token spk_live_...) para Swagger UI
    var securityScheme = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "Bearer",
        BearerFormat = "JWT / spk_live_...",
        In = ParameterLocation.Header,
        Description = "Ingresa tu token JWT o tu Personal Access Token de Sparnarok (`spk_live_...`). Swagger agregará el prefijo `Bearer ` automáticamente."
    };
    options.AddSecurityDefinition("Bearer", securityScheme);
    options.AddSecurityRequirement(_ => new OpenApiSecurityRequirement
    {
        { new OpenApiSecuritySchemeReference("Bearer"), new List<string>() }
    });
});

var configuredOriginsRaw = builder.Configuration["CORS_ALLOWED_ORIGINS"];
var configuredOriginsArray = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();
var allowedOrigins = !string.IsNullOrWhiteSpace(configuredOriginsRaw)
    ? configuredOriginsRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    : (configuredOriginsArray is { Length: > 0 }
        ? configuredOriginsArray
        : new[] { "https://sparnarokdnd.onrender.com", "http://localhost:5173", "http://localhost:4173" });

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontendOrigins", policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials()
              .WithExposedHeaders("X-Total-Count", "X-Correlation-Id");
    });
});

var app = builder.Build();

app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

app.UseMiddleware<Sparnarok.Api.Middleware.CorrelationAndSecurityHeadersMiddleware>();

// 3. Pipeline de Localización (antes de ExceptionHandler para localizar ProblemDetails según Accept-Language)
var supportedCultures = new[] { "es", "en" };
var localizationOptions = new RequestLocalizationOptions()
    .SetDefaultCulture("es")
    .AddSupportedCultures(supportedCultures)
    .AddSupportedUICultures(supportedCultures);

app.UseRequestLocalization(localizationOptions);
app.UseCors("AllowFrontendOrigins");
if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing"))
{
    app.UseHsts();
}
app.UseExceptionHandler();

// 4. Migración de Base de Datos y Sembrado Inicial (Desarrollo y Producción / Render)
using (var scope = app.Services.CreateScope())
{
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
        db.Database.Migrate();
        Sparnarok.Api.Infrastructure.Persistence.DataSeeder.SeedInitialData(db);
    }
    catch (Exception ex)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        if (app.Environment.IsProduction())
        {
            logger.LogCritical(ex, "Fallo crítico al aplicar migraciones o sembrar la base de datos en Producción. Abortando inicio.");
            throw;
        }
        logger.LogWarning(ex, "No se pudo migrar o sembrar la base de datos automáticamente en el inicio de la aplicación.");
    }
}

// 5. Configuración de Swagger UI (Habilitado en Desarrollo; en Producción requiere ENABLE_SWAGGER=true)
var enableSwagger = app.Environment.IsDevelopment() || builder.Configuration.GetValue<bool>("ENABLE_SWAGGER", false);
if (enableSwagger)
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Sparnarok API v1");
        c.RoutePrefix = "swagger";
        c.EnablePersistAuthorization();
    });
}

app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<Sparnarok.Api.Middleware.PatRestScopeEnforcementMiddleware>();
app.UseRateLimiter();

app.MapGet("/health", () => Results.Ok(new { status = "healthy" })).AllowAnonymous();
app.MapControllers();
app.MapHub<Sparnarok.Api.Infrastructure.Hubs.StashHub>("/hubs/stash");
app.MapHub<Sparnarok.Api.Infrastructure.Hubs.LiveCombatHub>("/hubs/live-combat");
app.MapMcp("/mcp").RequireAuthorization().RequireRateLimiting("McpPerToken");

app.Run();

public partial class Program { }
