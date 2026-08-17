using Dapper;
using Glosowania.Services;
using Xunit;

namespace Glosowania.Tests;

public sealed class AuditLogTests : IDisposable
{
    private readonly TestDb _testDb = new();
    private AuditLog Log => _testDb.AuditLog;

    public void Dispose() => _testDb.Dispose();

    [Fact]
    public void PustyDziennikJestNienaruszony()
    {
        var wynik = Log.SprawdzIntegralnosc();

        Assert.True(wynik.Nienaruszony);
        Assert.Equal(0, wynik.LiczbaWpisow);
    }

    [Fact]
    public void LancuchKilkuWpisowJestNienaruszony()
    {
        Log.Zapisz("voting_created", new { votingId = "v1", title = "Test" });
        Log.Zapisz("opened", new { votingId = "v1" });
        Log.Zapisz("closed", new { votingId = "v1" });

        var wynik = Log.SprawdzIntegralnosc();

        Assert.True(wynik.Nienaruszony);
        Assert.Equal(3, wynik.LiczbaWpisow);
    }

    [Theory]
    [InlineData("vote_cast")]
    [InlineData("ballot_cast")]
    [InlineData("cokolwiek_innego")]
    public void OdrzucaNiedozwoloneTypyZdarzen(string eventType)
    {
        Assert.Throws<ArgumentException>(() => Log.Zapisz(eventType, new { }));
    }

    [Fact] // Etap 5, kryterium ukończenia: "ręczna zmiana wpisu w audit_log jest wykrywana"
    public void RecznaZmianaPayloaduWykrytaJakoNaruszenie()
    {
        Log.Zapisz("voting_created", new { votingId = "v1", title = "Oryginalny tytuł" });
        Log.Zapisz("opened", new { votingId = "v1" });

        using (var connection = _testDb.Db.OpenConnection())
        {
            connection.Execute(
                "UPDATE audit_log SET payload = @payload WHERE event_type = 'voting_created'",
                new { payload = """{"votingId":"v1","title":"Podmieniony tytuł"}""" });
        }

        var wynik = Log.SprawdzIntegralnosc();

        Assert.False(wynik.Nienaruszony);
        Assert.NotNull(wynik.PierwszyNaruszonyWpisId);
        Assert.NotNull(wynik.Powod);
    }

    [Fact]
    public void RecznaZmianaHashuWWpisieWykrytaJakoNaruszenie()
    {
        Log.Zapisz("voting_created", new { votingId = "v1", title = "Test" });

        using (var connection = _testDb.Db.OpenConnection())
        {
            connection.Execute("UPDATE audit_log SET hash = 'podrobiony-hash'");
        }

        var wynik = Log.SprawdzIntegralnosc();

        Assert.False(wynik.Nienaruszony);
    }

    [Fact]
    public void WstawienieObcegoWpisuBezPoprawnegoLancuchaWykryte()
    {
        Log.Zapisz("voting_created", new { votingId = "v1", title = "Test" });
        Log.Zapisz("opened", new { votingId = "v1" });

        // Ktoś wstawia wpis bezpośrednio do bazy, z pominięciem AuditLog.Zapisz —
        // nie zna prawdziwego prev_hash więc łańcuch pęka.
        using (var connection = _testDb.Db.OpenConnection())
        {
            connection.Execute(
                """
                INSERT INTO audit_log (event_type, payload, occurred_at, prev_hash, hash)
                VALUES ('closed', '{}', '2026-01-01T00:00:00Z', 'zmyslony-prev-hash', 'zmyslony-hash')
                """);
        }

        var wynik = Log.SprawdzIntegralnosc();

        Assert.False(wynik.Nienaruszony);
    }
}
