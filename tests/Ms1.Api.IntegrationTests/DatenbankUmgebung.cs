using System.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using MySqlConnector;

namespace Ms1.Api.IntegrationTests;

/// <summary>
/// MS1 im Speicher mit der echten MariaDB aus <c>docker-compose.integration.yml</c> (team#24).
/// Der Connection-String kommt aus der Umgebungsvariable <c>MS1_DB</c>, sonst gilt der Port aus der Compose-Datei.
/// Beim Start wird gewartet, bis die DB antwortet. Läuft sie nicht, schlagen alle Tests mit einem Hinweis fehl.
/// </summary>
public sealed class DatenbankUmgebung : IAsyncLifetime
{
    private static readonly TimeSpan Wartezeit = TimeSpan.FromSeconds(90);

    /// <summary>Connection-String der echten DB.</summary>
    public string Datenbank { get; } =
        Environment.GetEnvironmentVariable("MS1_DB") ?? "Server=localhost;Port=13306;Database=ms1;User=ms1;Password=ms1-integration";

    /// <summary>MS1 im Speicher, verbunden mit der echten DB.</summary>
    public Ms1Factory Ms1 { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var uhr = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                await using var verbindung = new MySqlConnection(Datenbank);
                await verbindung.OpenAsync();
                break;
            }
            catch (MySqlException ex) when (uhr.Elapsed < Wartezeit)
            {
                if (uhr.Elapsed + TimeSpan.FromSeconds(1) >= Wartezeit)
                {
                    throw new InvalidOperationException(
                        "Die DB von MS1 antwortet nicht. Integrationstests mit ./integrationstest.sh starten (siehe README).", ex);
                }

                await Task.Delay(TimeSpan.FromSeconds(1));
            }
        }

        Ms1 = new Ms1Factory(Datenbank);
        // Startet MS1 einmal, damit die Migrationen vor dem ersten Test angewendet sind
        Ms1.CreateClient().Dispose();
    }

    public async Task DisposeAsync()
    {
        if (Ms1 is not null)
        {
            await Ms1.DisposeAsync();
        }
    }
}

/// <summary>MS1 im Speicher mit der echten DB statt des Fake-Repositorys.</summary>
public sealed class Ms1Factory(string datenbank) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Ms1Db", datenbank);
        builder.UseSetting("Datenbank:MigrationBeimStart", "true");
    }
}

[CollectionDefinition(Name)]
public sealed class DatenbankCollection : ICollectionFixture<DatenbankUmgebung>
{
    /// <summary>Alle Integrationstests teilen eine DB und laufen nacheinander.</summary>
    public const string Name = "MS1 mit MariaDB";
}
