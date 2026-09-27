using Glosowania.Services;
using Xunit;

namespace Glosowania.Tests;

public sealed class SettingsServiceTests
{
    [Fact]
    public void ZapisaneUstawieniaWracajaPrzyOdczycie()
    {
        using var testDb = new TestDb();
        var serwis = new SettingsService(testDb.Db);

        serwis.Zapisz(new EventSettings(" Wrocław ", "Anna Nowak", ["Jan Kowalski", null, "Ewa Zielińska"]));
        var odczyt = serwis.Wczytaj();

        Assert.Equal("Wrocław", odczyt.Miasto);
        Assert.Equal("Anna Nowak", odczyt.Przewodniczacy);
        Assert.Equal(["Jan Kowalski", null, "Ewa Zielińska", null], odczyt.Czlonkowie);
    }

    [Fact]
    public void WyczyszczonePoleUsuwaUstawienie()
    {
        using var testDb = new TestDb();
        var serwis = new SettingsService(testDb.Db);

        serwis.Zapisz(new EventSettings("Wrocław", "Anna Nowak", []));
        serwis.Zapisz(new EventSettings("", "Anna Nowak", []));

        Assert.Null(serwis.Wczytaj().Miasto);
        Assert.Equal("Anna Nowak", serwis.Wczytaj().Przewodniczacy);
    }
}
