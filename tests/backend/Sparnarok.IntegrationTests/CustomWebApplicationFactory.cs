using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sparnarok.Api.Application.Interfaces;
using Sparnarok.Api.Domain.Entities;
using Sparnarok.Api.Infrastructure.Persistence;
using Xunit;

namespace Sparnarok.IntegrationTests;

/// <summary>
/// WebApplicationFactory personalizada para pruebas de integración de controladores.
/// Reemplaza la configuración de base de datos por el fixture aislado (PostgreSQL o SQLite fallback).
/// </summary>
public class CustomWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public PostgreSqlContainerFixture DbFixture { get; } = new();

    public async Task InitializeAsync()
    {
        await DbFixture.InitializeAsync();
    }

    public new async Task DisposeAsync()
    {
        await DbFixture.DisposeAsync();
        await base.DisposeAsync();
    }

    /// <summary>
    /// Correo de administrador preconfigurado en el entorno de pruebas de integración.
    /// </summary>
    public const string DefaultAdminEmail = "admin@sparnarok.dnd";

    /// <summary>
    /// Crea un HttpClient pre-autenticado con rol Admin para pruebas de catálogo global e ingesta.
    /// </summary>
    public HttpClient CreateAdminClient(
        string email = DefaultAdminEmail,
        string displayName = "Integration Admin")
    {
        return CreateAuthenticatedClient(email, displayName);
    }

    /// <summary>
    /// Crea un HttpClient pre-autenticado con un JWT válido para pruebas de integración.
    /// </summary>
    public HttpClient CreateAuthenticatedClient(
        string email = "integration-tester@sparnarok.dnd",
        string displayName = "Integration Tester",
        Guid? userId = null)
    {
        var client = CreateClient();
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparnarokDbContext>();
        TestDatabaseInitializer.EnsureCreated(db);

        var normalizedEmail = email.Trim().ToLowerInvariant();
        var existingUser = db.Users.FirstOrDefault(u => u.Email == normalizedEmail);
        ApplicationUser user;
        if (existingUser != null)
        {
            user = existingUser;
        }
        else
        {
            user = ApplicationUser.CreateConventional(normalizedEmail, "integration-hash", displayName);
            if (userId.HasValue)
            {
                typeof(ApplicationUser).GetProperty(nameof(ApplicationUser.Id))?.SetValue(user, userId.Value);
            }
            db.Users.Add(user);
            db.SaveChanges();
        }

        var jwtService = scope.ServiceProvider.GetRequiredService<IJwtTokenService>();
        var token = jwtService.GenerateToken(user);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, configBuilder) =>
        {
            configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:AdminEmails:0"] = DefaultAdminEmail,
                ["Authentication:RateLimitPermitLimit"] = "1000"
            });
        });

        builder.ConfigureServices(services =>
        {
            // Remover todas las configuraciones previas de SparnarokDbContext y Npgsql
            var descriptorsToRemove = services.Where(d =>
                d.ServiceType == typeof(SparnarokDbContext) ||
                d.ServiceType == typeof(DbContextOptions<SparnarokDbContext>) ||
                d.ServiceType == typeof(DbContextOptions) ||
                (d.ServiceType.FullName != null && d.ServiceType.FullName.Contains("SparnarokDbContext")) ||
                (d.ImplementationType != null && d.ImplementationType.FullName != null && d.ImplementationType.FullName.Contains("SparnarokDbContext")) ||
                (d.ServiceType.FullName != null && d.ServiceType.FullName.Contains("Npgsql")) ||
                (d.ImplementationType != null && d.ImplementationType.FullName != null && d.ImplementationType.FullName.Contains("Npgsql"))
            ).ToList();

            foreach (var descriptor in descriptorsToRemove)
            {
                services.Remove(descriptor);
            }

            // Registrar el contexto usando el fixture de pruebas
            services.AddDbContext<SparnarokDbContext>(options =>
            {
                if (DbFixture.IsPostgreSql)
                {
                    options.UseNpgsql(DbFixture.ConnectionString);
                }
                else
                {
                    options.UseSqlite(DbFixture.SqliteConnection!);
                }
            });
        });
    }
}
