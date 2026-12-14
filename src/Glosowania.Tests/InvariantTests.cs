using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Dapper;
using Glosowania.Data;
using Glosowania.Domain;
using Glosowania.Services;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Glosowania.Tests;

// Czyta RZECZYWISTY schemat bazy (PRAGMA table_info / foreign_key_list / sqlite_master),
// nie zakłada niczego na podstawie tego, co "powinno" być w DDL. Weryfikuje niezmienniki
// z CLAUDE.md sekcja 1.
//
// JEŚLI KTÓRYŚ Z TYCH TESTÓW PADNIE PO TWOJEJ ZMIANIE — ZATRZYMAJ SIĘ I ZGŁOŚ.
// Nie "napraw" testu, żeby przeszedł. Te asercje wyglądają jak nadgorliwość, ale każda
// z nich chroni przed odtworzeniem powiązania "kto na kogo głosował" przy 30 osobach
// uprawnionych — patrz uzasadnienie w CLAUDE.md sekcja 1.
public sealed class InvariantTests : IDisposable
{
    private static readonly string[] SlowaCzasu = ["time", "date", "stamp", "created", "utc"];
    private static readonly string[] SlowaTozsamosci = ["token", "user", "voter", "ip", "device", "session"];

    private readonly SqliteConnection _connection;

    public InvariantTests()
    {
        // :memory: — świeży schemat na test, bez plików tymczasowych do sprzątania.
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        MigrationRunner.Run(_connection);
    }

    public void Dispose() => _connection.Dispose();

    private IEnumerable<string> KolumnyTabeli(string tabela) =>
        _connection.Query<string>("SELECT name FROM pragma_table_info(@tabela)", new { tabela });

    private static bool ZawieraZakazaneSlowo(string kolumna, IEnumerable<string> zakazane) =>
        zakazane.Any(slowo => kolumna.Contains(slowo, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void Migracje_TworzaWszystkieOczekiwaneTabele()
    {
        var tabele = _connection.Query<string>(
            "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'").ToList();

        Assert.Contains("token", tabele);
        Assert.Contains("token_usage", tabele);
        Assert.Contains("ballot", tabele);
        Assert.Contains("ballot_choice", tabele);
        Assert.Contains("voting", tabele);
        Assert.Contains("option", tabele);
        Assert.Contains("confirmation_code", tabele);
        Assert.Contains("audit_log", tabele);
    }

    [Fact] // I1
    public void Ballot_NieMaZnacznikaCzasu()
    {
        var kolumny = KolumnyTabeli("ballot");
        Assert.DoesNotContain(kolumny, k => ZawieraZakazaneSlowo(k, SlowaCzasu));
    }

    [Fact] // I2
    public void TokenUsage_NieMaZnacznikaCzasu()
    {
        var kolumny = KolumnyTabeli("token_usage");
        Assert.DoesNotContain(kolumny, k => ZawieraZakazaneSlowo(k, SlowaCzasu));
    }

    [Fact] // spójne z uzasadnieniem I1/I4 — 'token' też celowo nie ma created_at (patrz DDL)
    public void Token_NieMaZnacznikaCzasu()
    {
        var kolumny = KolumnyTabeli("token");
        Assert.DoesNotContain(kolumny, k => ZawieraZakazaneSlowo(k, SlowaCzasu));
    }

    [Fact] // I4
    public void Ballot_NieMaOdniesieniaDoTokenu()
    {
        var kolumny = KolumnyTabeli("ballot").Concat(KolumnyTabeli("ballot_choice"));
        Assert.DoesNotContain(kolumny, k => ZawieraZakazaneSlowo(k, SlowaTozsamosci));
    }

    [Fact] // I3
    public void Ballot_MaKluczTekstowyNieAutoinkrement()
    {
        AssertTekstowyKluczBezAutoinkrementu("ballot");
    }

    [Fact] // I3
    public void Token_MaKluczTekstowyNieAutoinkrement()
    {
        AssertTekstowyKluczBezAutoinkrementu("token");
    }

    private void AssertTekstowyKluczBezAutoinkrementu(string tabela)
    {
        var typ = _connection.QuerySingle<string>(
            "SELECT type FROM pragma_table_info(@tabela) WHERE name = 'id'", new { tabela });
        Assert.Equal("TEXT", typ, ignoreCase: true);

        var sql = _connection.QuerySingle<string>(
            "SELECT sql FROM sqlite_master WHERE type = 'table' AND name = @tabela", new { tabela });
        // Komentarze SQL (-- ...) w migracji celowo tłumaczą, dlaczego AUTOINCREMENT
        // NIE jest użyty — pomijamy je, żeby sam tekst wyjaśnienia nie fałszował testu.
        var sqlBezKomentarzy = string.Join('\n',
            sql.Split('\n').Select(linia => linia.Split("--")[0]));
        Assert.DoesNotContain("AUTOINCREMENT", sqlBezKomentarzy, StringComparison.OrdinalIgnoreCase);
    }

    [Fact] // I4 — brak jakiegokolwiek klucza obcego z wyspy treści do wyspy uprawnień
    public void BrakKluczaObcegoMiedzyWyspami()
    {
        Assert.Empty(_connection.Query("PRAGMA foreign_key_list('ballot')"));
        Assert.Empty(_connection.Query("PRAGMA foreign_key_list('ballot_choice')"));
    }

    [Fact] // I9
    public void WszystkieOpcjeMajaTeSamaDlugoscId()
    {
        var typ = _connection.QuerySingle<string>(
            "SELECT type FROM pragma_table_info('option') WHERE name = 'id'");
        Assert.Equal("TEXT", typ, ignoreCase: true);

        var wygenerowane = Enumerable.Range(0, 50).Select(_ => IdGenerator.NewOptionId()).ToList();
        Assert.All(wygenerowane, id => Assert.Equal(IdGenerator.DlugoscOptionId, id.Length));
    }

    // I8 — test integracyjny przez HTTP (WebApplicationFactory), nie tu: patrz
    // VoteResponseLengthTests.OdpowiedziPoGlosowaniuNaRozneOpcjeMajaTeSamaDlugosc.
    // InvariantTests czyta tylko schemat/kod źródłowy, nie stawia serwera.

    // I7 — test strukturalny (czyta źródło ResultsService.cs), nie statystyczny: sprawdzanie
    // "prawdziwej losowości" przez wielokrotne uruchomienia zapytania byłoby niemiarodajne
    // i płynące (flaky). Ta metoda pilnuje, żeby nikt nie "poprawił" zapytań czytających
    // karty na ORDER BY id — patrz uzasadnienie w CLAUDE.md sekcja 1.
    [Fact]
    public void OdczytKartDoZliczeniaUzywaOrderByRandom()
    {
        var kod = File.ReadAllText(ZnajdzPlikZrodlowy("ResultsService.cs"));

        var wystapieniaOrderByRandom = Regex.Matches(kod, @"ORDER BY RANDOM\(\)", RegexOptions.IgnoreCase).Count;
        Assert.True(wystapieniaOrderByRandom >= 3,
            $"Oczekiwano co najmniej 3 zapytań z ORDER BY RANDOM() (karty, głosy per opcja, kody potwierdzeń), znaleziono {wystapieniaOrderByRandom}.");

        Assert.False(Regex.IsMatch(kod, @"ORDER BY\s+(b\.|ballot\.)?id\b", RegexOptions.IgnoreCase),
            "Znaleziono ORDER BY po kluczu przy odczycie kart — to narusza I7.");
    }

    private static string ZnajdzPlikZrodlowy(string nazwaPliku, [CallerFilePath] string tenPlik = "")
    {
        var katalog = Path.GetDirectoryName(tenPlik)!;
        return Path.GetFullPath(Path.Combine(katalog, "..", "Glosowania", "Services", nazwaPliku));
    }

    // I11 — tabele, do których CastVote pisze w jednej transakcji, nie mają ukrytego,
    // rosnącego 'rowid'. Z nim "N-ty wpis token_usage" + "N-ta karta" + "N-ty kod"
    // odtwarzało powiązanie token -> treść głosu, mimo braku kolumny łączącej (I4).
    [Theory]
    [InlineData("token_usage")]
    [InlineData("ballot")]
    [InlineData("ballot_choice")]
    [InlineData("confirmation_code")]
    public void TabeleGlosuNieMajaUkrytegoRowid(string tabela)
    {
        var blad = Assert.Throws<SqliteException>(() => _connection.Query($"SELECT rowid FROM {tabela}"));
        Assert.Contains("rowid", blad.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact] // I11 — dziennik WAL trzymałby kolejne transakcje (token + karta) w kolejności zapisu
    public void BazaNieUzywaWalIZerujeUsunieteDane()
    {
        using var testDb = new TestDb();
        using var connection = testDb.Db.OpenConnection();

        Assert.Equal("delete", connection.QuerySingle<string>("PRAGMA journal_mode"), ignoreCase: true);
        Assert.Equal(1, connection.QuerySingle<int>("PRAGMA secure_delete"));
    }

    // I11 — po zamknięciu głosowania surowy plik bazy nie zdradza kolejności głosowania.
    // SQLite zapisuje rekordy na stronie w kolejności wstawiania; po VACUUM (Close) — w
    // kolejności klucza. Sprawdzamy to na bajtach pliku: pozycje kodów potwierdzeń
    // i token_id muszą być uporządkowane wg WARTOŚCI (klucza), nie wg kolejności głosów.
    // Przypadkowa zgodność kolejności głosów z porządkiem 12 losowych kluczy: 2/12! ≈ 4e-9.
    [Fact]
    public void PoZamknieciuFizycznyUkladPlikuNieZdradzaKolejnosciGlosow()
    {
        using var testDb = new TestDb();
        var votingService = new VotingService(testDb.Db, testDb.AuditLog);
        var ballotService = new BallotService(testDb.Db);
        var votingId = votingService.CreateDraft(
            "Kolejność", null, VotingType.Resolution, 1, Threshold.Simple, null, ThresholdBase.ValidVotes, []);
        votingService.Open(votingId);
        var za = votingService.Get(votingId)!.Value.Options[0].Id;

        var tokenyWKolejnosci = new List<string>();
        var kodyWKolejnosci = new List<string>();
        for (var i = 0; i < 12; i++)
        {
            var token = testDb.NowyToken();
            tokenyWKolejnosci.Add(token);
            kodyWKolejnosci.Add(ballotService.CastVote(votingId, token, [za]).ConfirmationCode!);
        }
        votingService.Close(votingId);
        SqliteConnection.ClearAllPools();

        var plik = File.ReadAllBytes(Path.Combine(testDb.KeysDir, "test.db"));

        AssertUlozoneWgKlucza(plik, votingId, kodyWKolejnosci, "confirmation_code");
        AssertUlozoneWgKlucza(plik, votingId, tokenyWKolejnosci, "token_usage");
    }

    // Rekord (voting_id, wartość) jest zapisany w pliku jako dwa teksty jeden za drugim,
    // więc wzorzec "voting_id + wartość" trafia wyłącznie w wiersz sprawdzanej tabeli
    // (token_id występuje też w tabeli 'token', ale bez voting_id przed nim).
    // Dokładnie jedno wystąpienie = brak starych kopii rekordu w wolnych stronach.
    private static void AssertUlozoneWgKlucza(byte[] plik, string votingId, List<string> wartosciWKolejnosciGlosow, string tabela)
    {
        var pozycje = wartosciWKolejnosciGlosow.ToDictionary(w => w, w =>
        {
            var znalezione = Wystapienia(plik, System.Text.Encoding.ASCII.GetBytes(votingId + w)).ToList();
            Assert.Single(znalezione);
            return znalezione[0];
        });

        var wgPozycji = pozycje.OrderBy(p => p.Value).Select(p => p.Key).ToList();
        var wgKlucza = wartosciWKolejnosciGlosow.Order(StringComparer.Ordinal).ToList();

        Assert.True(wgPozycji.SequenceEqual(wgKlucza) || wgPozycji.SequenceEqual(Enumerable.Reverse(wgKlucza)),
            $"Rekordy {tabela} w pliku bazy nie są ułożone wg klucza — plik może zdradzać kolejność głosowania.");
    }

    private static IEnumerable<int> Wystapienia(byte[] plik, byte[] wzorzec)
    {
        for (var i = 0; i <= plik.Length - wzorzec.Length; i++)
        {
            if (plik.AsSpan(i, wzorzec.Length).SequenceEqual(wzorzec))
                yield return i;
        }
    }

    [Fact] // I10
    public void AuditLog_NigdyNieRejestrujeFaktuOddaniaGlosu()
    {
        var auditLog = new AuditLog(new Db(BudujKonfiguracjeDlaTejBazy()));

        // Lista dozwolonych zdarzeń jest zamknięta (sekcja 6 DDL) — jakakolwiek próba
        // zalogowania czegoś przypominającego oddanie głosu musi się nie udać.
        Assert.Throws<ArgumentException>(() => auditLog.Zapisz("vote_cast", new { }));
        Assert.Throws<ArgumentException>(() => auditLog.Zapisz("ballot_cast", new { }));
    }

    private IConfiguration BudujKonfiguracjeDlaTejBazy() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Glosowania"] = ":memory:" })
            .Build();
}
