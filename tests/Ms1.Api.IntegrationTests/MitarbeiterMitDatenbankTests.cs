using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Ms1.Api.IntegrationTests;

/// <summary>
/// Integrationstests US1 und US2 gegen die echte MariaDB (team#24): Was <c>POST /api/mitarbeiter</c> speichert,
/// liefert <c>GET /api/mitarbeiter</c> wieder aus der DB. Ausführen: <c>./integrationstest.sh</c>.
/// </summary>
[Collection(DatenbankCollection.Name)]
[Trait("Category", "Integration")]
public class MitarbeiterMitDatenbankTests(DatenbankUmgebung umgebung)
{
    private const string Route = "/api/mitarbeiter";

    /// <summary>
    /// Happy Path US1 und US2: Ein erfasster Mitarbeiter steht in der DB und kommt mit allen Feldern
    /// in der Übersicht zurück.
    /// </summary>
    [Fact]
    public async Task Erfasster_Mitarbeiter_wird_gespeichert_und_ausgelesen()
    {
        using var client = umgebung.Ms1.CreateClient();

        var post = await client.PostAsJsonAsync(Route, new
        {
            vorname = "Erika",
            nachname = "Datenbank",
            beitrittsdatum = "15.05.2021",
            skilllevel = 3,
        });

        Assert.Equal(HttpStatusCode.Created, post.StatusCode);
        var id = (await post.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        var liste = await client.GetFromJsonAsync<JsonElement>(Route);
        var gespeichert = liste.GetProperty("mitarbeiter").EnumerateArray()
            .Single(m => m.GetProperty("id").GetInt32() == id);
        Assert.Equal("Erika", gespeichert.GetProperty("vorname").GetString());
        Assert.Equal("Datenbank", gespeichert.GetProperty("nachname").GetString());
        Assert.Equal("15.05.2021", gespeichert.GetProperty("beitrittsdatum").GetString());
        Assert.Equal(3, gespeichert.GetProperty("skilllevel").GetInt32());
    }

    /// <summary>Sad Path US1: Ein ungültiger Mitarbeiter wird mit <c>400</c> abgelehnt und nicht gespeichert.</summary>
    [Fact]
    public async Task Ungueltiger_Mitarbeiter_wird_nicht_gespeichert()
    {
        using var client = umgebung.Ms1.CreateClient();
        var vorher = await AnzahlAsync(client);

        var post = await client.PostAsJsonAsync(Route, new
        {
            vorname = "Erika",
            nachname = "Datenbank",
            beitrittsdatum = "15.05.2021",
            skilllevel = 9,
        });

        Assert.Equal(HttpStatusCode.BadRequest, post.StatusCode);
        Assert.Equal(vorher, await AnzahlAsync(client));
    }

    private static async Task<int> AnzahlAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>(Route)).GetProperty("mitarbeiter").GetArrayLength();
}
