using Glosowania.Domain;
using Glosowania.Services;
using Xunit;

namespace Glosowania.Tests;

public sealed class ResultsServiceTests : IDisposable
{
    private readonly TestDb _testDb = new();
    private readonly VotingService _votingService;
    private readonly BallotService _ballotService;
    private readonly ResultsService _resultsService;

    public ResultsServiceTests()
    {
        _votingService = new VotingService(_testDb.Db, _testDb.AuditLog);
        _ballotService = new BallotService(_testDb.Db);
        _resultsService = new ResultsService(_testDb.Db, _votingService);
    }

    public void Dispose() => _testDb.Dispose();

    private string UtworzUchwale(Threshold prog = Threshold.Simple, ThresholdBase podstawa = ThresholdBase.ValidVotes)
    {
        var votingId = _votingService.CreateDraft(
            "Uchwała", null, VotingType.Resolution, 1, prog, null, podstawa, []);
        _votingService.Open(votingId);
        return votingId;
    }

    // Każda etykieta = jeden głos nowym tokenem; null = karta pusta (głos nieważny).
    private void Zaglosuj(string votingId, params string?[] etykiety)
    {
        var opcje = _votingService.Get(votingId)!.Value.Options;
        foreach (var etykieta in etykiety)
        {
            string[] wybor = etykieta is null ? [] : [opcje.Single(o => o.Label == etykieta).Id];
            var wynik = _ballotService.CastVote(votingId, _testDb.NowyToken(), wybor);
            Assert.Equal(CastVoteResult.Sukces, wynik.Result);
        }
    }

    private string UtworzOtworzIZaglosuj(params string?[] etykiety)
    {
        var votingId = UtworzUchwale();
        Zaglosuj(votingId, etykiety);
        return votingId;
    }

    private static OptionResult WynikOpcji(VotingResults wyniki, string etykieta) =>
        wyniki.Wynik.Options.Single(w => w.OptionId == wyniki.Options.Single(o => o.Label == etykieta).Id);

    [Fact]
    public void WynikiNiedostepneDopokiGlosowanieOtwarte()
    {
        var votingId = UtworzOtworzIZaglosuj("Za");

        Assert.Null(_resultsService.Policz(votingId));
        Assert.Null(_resultsService.KodyPotwierdzen(votingId));
    }

    [Fact]
    public void WynikiDostepnePoZamknieciu()
    {
        var votingId = UtworzOtworzIZaglosuj("Za", "Za", "Przeciw");
        _votingService.Close(votingId);

        var wyniki = _resultsService.Policz(votingId);

        Assert.NotNull(wyniki);
        Assert.Equal(3, wyniki!.TotalBallotsCast);

        var zaWynik = WynikOpcji(wyniki, "Za");

        Assert.Equal(2, zaWynik.Votes);
        Assert.True(zaWynik.Passed);
    }

    [Fact]
    public void KodyPotwierdzenDostepnePoZamknieciuIMajaWlasciwaLiczbe()
    {
        var votingId = UtworzOtworzIZaglosuj("Za", "Przeciw");
        _votingService.Close(votingId);

        var kody = _resultsService.KodyPotwierdzen(votingId);

        Assert.NotNull(kody);
        Assert.Equal(2, kody!.Count);
        Assert.All(kody, k => Assert.Equal(8, k.Length));
    }

    [Fact]
    public void PublishWymagaStatusuClosed()
    {
        var votingId = UtworzOtworzIZaglosuj("Za");

        _votingService.Publish(votingId); // jeszcze 'open' — no-op
        Assert.Equal("open", _votingService.Get(votingId)!.Value.Voting.Status);

        _votingService.Close(votingId);
        _votingService.Publish(votingId);
        Assert.Equal("published", _votingService.Get(votingId)!.Value.Voting.Status);
    }

    [Fact]
    public void WynikiDostepneRowniezPoOpublikowaniu()
    {
        var votingId = UtworzOtworzIZaglosuj("Za");
        _votingService.Close(votingId);
        _votingService.Publish(votingId);

        Assert.NotNull(_resultsService.Policz(votingId));
    }

    [Fact] // regresja: agregat po pustym zbiorze (JOIN od ballot_choice) mylił Dapper/SQLite
           // przy ustalaniu typu kolumny COUNT(*) i rzucał wyjątkiem zamiast zwrócić 0.
    public void WynikiDostepneGdyZamknietoBezZadnegoGlosu()
    {
        var votingId = UtworzUchwale();
        _votingService.Close(votingId);

        var wyniki = _resultsService.Policz(votingId);

        Assert.NotNull(wyniki);
        Assert.Equal(0, wyniki!.TotalBallotsCast);
        Assert.Equal(0, wyniki.ValidBallotsCast);
        Assert.All(wyniki.Wynik.Options, o => Assert.Equal(0, o.Votes));
        Assert.All(wyniki.Wynik.Options, o => Assert.False(o.Passed));

        Assert.NotNull(_resultsService.KodyPotwierdzen(votingId));
        Assert.Empty(_resultsService.KodyPotwierdzen(votingId)!);
    }

    [Fact]
    public void DrugaTuraKopiujeKonfiguracjeITworzyNowyDraft()
    {
        var votingId = UtworzOtworzIZaglosuj("Za");
        _votingService.Close(votingId);

        var drugaTuraId = _votingService.CreateSecondRound(votingId);
        var (voting, options) = _votingService.Get(drugaTuraId)!.Value;

        Assert.NotEqual(votingId, drugaTuraId);
        Assert.Equal("draft", voting.Status);
        Assert.Equal("Uchwała (II tura)", voting.Title);
        Assert.Equal(3, options.Count);
        Assert.Contains(options, o => o.Label == "Za");
    }

    // Przykład ze statutu przeliczony przez CAŁY tor: baza -> ResultsService -> VoteCounter.
    // 10 za / 8 przeciw / 5 wstrzymujących: zwykła większość (za > przeciw) PRZECHODZI,
    // bezwzględna (za > przeciw + wstrzymujący = 13) NIE.
    [Theory]
    [InlineData(Threshold.Simple, true)]
    [InlineData(Threshold.Absolute, false)]
    public void WstrzymujacySieLiczaSieWgDefinicjiZeStatutu(Threshold prog, bool przeszla)
    {
        var votingId = UtworzUchwale(prog);
        Zaglosuj(votingId, [.. Enumerable.Repeat("Za", 10), .. Enumerable.Repeat("Przeciw", 8), .. Enumerable.Repeat("Wstrzymuję się", 5)]);
        _votingService.Close(votingId);

        var wyniki = _resultsService.Policz(votingId)!;

        Assert.Equal(przeszla, WynikOpcji(wyniki, "Za").Passed);
        Assert.False(WynikOpcji(wyniki, "Przeciw").Evaluated);
        Assert.False(WynikOpcji(wyniki, "Wstrzymuję się").Evaluated);
    }

    [Fact]
    public void PustaKartaToGlosNiewaznyPozaPodstawa()
    {
        // 3 za, 2 przeciw, 4 puste: bezwzględna od ważnych -> 3 > 2,5 przechodzi, mimo że
        // wszystkich kart jest 9. Puste karty są w "oddanych", nie w "ważnych".
        var votingId = UtworzUchwale(Threshold.Absolute);
        Zaglosuj(votingId, "Za", "Za", "Za", "Przeciw", "Przeciw", null, null, null, null);
        _votingService.Close(votingId);

        var wyniki = _resultsService.Policz(votingId)!;

        Assert.Equal(9, wyniki.TotalBallotsCast);
        Assert.Equal(5, wyniki.ValidBallotsCast);
        Assert.Equal(4, wyniki.InvalidBallotsCast);
        Assert.Equal(5, WynikOpcji(wyniki, "Za").Base);
        Assert.True(WynikOpcji(wyniki, "Za").Passed);
    }

    [Fact]
    public void ListaOsobKazdaOsobaMaWlasnaPodstaweBezSwoichWstrzymujacych()
    {
        var votingId = _votingService.CreateDraft(
            "Lista", null, VotingType.PersonList, 0, Threshold.Simple, null, ThresholdBase.ValidVotes, ["Jan", "Anna"]);
        _votingService.Open(votingId);
        var o = _votingService.Get(votingId)!.Value.Options.Select(x => x.Id).ToList();
        // Jan: 2 za, 1 przeciw, 2 wstrzym. Anna: 1 za, 4 przeciw.
        string[][] karty =
        [
            [o[0], o[3]], [o[0], o[4]], [o[1], o[4]], [o[2], o[4]], [o[2], o[4]]
        ];
        foreach (var karta in karty)
            Assert.Equal(CastVoteResult.Sukces, _ballotService.CastVote(votingId, _testDb.NowyToken(), karta).Result);
        _votingService.Close(votingId);

        var wyniki = _resultsService.Policz(votingId)!.Wynik.Options.ToDictionary(w => w.OptionId);

        Assert.Equal(3, wyniki[o[0]].Base);   // Jan: 5 ważnych − 2 wstrzymujących
        Assert.True(wyniki[o[0]].Passed);     // 2 > 1,5
        Assert.Equal(5, wyniki[o[3]].Base);   // Anna: nikt się nie wstrzymał
        Assert.False(wyniki[o[3]].Passed);    // 1 > 2,5? nie
    }

    [Fact]
    public void OrganRankingCzterechMandatowOdKoncaDoKonca()
    {
        string[] osoby = ["Jan", "Anna", "Piotr", "Ewa", "Ola"];
        var votingId = _votingService.CreateDraft(
            "Prezydium", null, VotingType.SeatElection, 4, Threshold.Simple, null, ThresholdBase.ValidVotes, osoby);
        _votingService.Open(votingId);
        var o = _votingService.Get(votingId)!.Value.Options.Select(x => x.Id).ToList();
        string Za(int osoba) => o[osoba * 3];
        string Przeciw(int osoba) => o[osoba * 3 + 1];
        string Wstrz(int osoba) => o[osoba * 3 + 2];

        // Jan 3 za/0 przeciw, Anna 2/1, Piotr 2/0, Ola 3/1 — wszyscy z większością.
        // Ewa 1 za/3 przeciw — bez zwykłej większości, więc bez mandatu.
        string[][] karty =
        [
            [Za(0), Za(1), Za(2), Przeciw(3), Za(4)],
            [Za(0), Za(1), Za(2), Za(3), Przeciw(4)],
            [Za(0), Przeciw(1), Wstrz(2), Przeciw(3), Za(4)],
            [Wstrz(0), Wstrz(1), Wstrz(2), Przeciw(3), Za(4)],
        ];
        foreach (var karta in karty)
            Assert.Equal(CastVoteResult.Sukces, _ballotService.CastVote(votingId, _testDb.NowyToken(), karta).Result);
        _votingService.Close(votingId);

        var wynik = _resultsService.Policz(votingId)!.Wynik;
        var mandaty = wynik.Options.Where(w => w.Passed).Select(w => w.OptionId).ToHashSet();

        Assert.Equal(4, wynik.Seats);
        Assert.Equal(new HashSet<string> { Za(0), Za(1), Za(2), Za(4) }, mandaty);
        Assert.DoesNotContain(wynik.Options, w => w.Tie);
        Assert.False(wynik.Options.Single(w => w.OptionId == Za(3)).Qualified);
    }
}
