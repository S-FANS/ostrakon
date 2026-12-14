using Dapper;
using Glosowania.Domain;
using Glosowania.Services;
using Xunit;

namespace Glosowania.Tests;

public sealed class BallotServiceTests : IDisposable
{
    private readonly TestDb _testDb = new();
    private readonly VotingService _votingService;
    private readonly BallotService _ballotService;

    public BallotServiceTests()
    {
        _votingService = new VotingService(_testDb.Db, _testDb.AuditLog);
        _ballotService = new BallotService(_testDb.Db);
    }

    public void Dispose() => _testDb.Dispose();

    private string UtworzIOtworz(
        VotingType type = VotingType.SingleChoice, int maxSelections = 1, bool zWstrzymujeSie = false,
        params string[] wpisy)
    {
        var etykiety = wpisy.Length > 0 ? wpisy : ["A", "B"];
        var votingId = _votingService.CreateDraft(
            "Testowe głosowanie", null, type, maxSelections,
            Threshold.Simple, null, ThresholdBase.ValidVotes, etykiety, zWstrzymujeSie);
        _votingService.Open(votingId);
        return votingId;
    }

    private List<string> OpcjeId(string votingId) => _votingService.Get(votingId)!.Value.Options.Select(o => o.Id).ToList();

    private (int Karty, int Zaznaczenia) Policz(string votingId)
    {
        using var connection = _testDb.Db.OpenConnection();
        var karty = connection.QuerySingle<int>("SELECT COUNT(*) FROM ballot WHERE voting_id = @votingId", new { votingId });
        var zaznaczenia = connection.QuerySingle<int>(
            "SELECT COUNT(*) FROM ballot_choice bc JOIN ballot b ON b.id = bc.ballot_id WHERE b.voting_id = @votingId",
            new { votingId });
        return (karty, zaznaczenia);
    }

    [Fact]
    public void PoprawnyGlosDajeSukcesIKodPotwierdzenia()
    {
        var votingId = UtworzIOtworz();
        var opcje = OpcjeId(votingId);

        var wynik = _ballotService.CastVote(votingId, _testDb.NowyToken(), [opcje[0]]);

        Assert.Equal(CastVoteResult.Sukces, wynik.Result);
        Assert.NotNull(wynik.ConfirmationCode);
        Assert.Equal(8, wynik.ConfirmationCode!.Length);
    }

    [Fact]
    public void DrugaProbaTymSamymTokenemJestOdrzucanaIZadenDodatkowyBallotNiePowstaje()
    {
        var votingId = UtworzIOtworz();
        var opcje = OpcjeId(votingId);
        var token = _testDb.NowyToken();

        var pierwszy = _ballotService.CastVote(votingId, token, [opcje[0]]);
        var drugi = _ballotService.CastVote(votingId, token, [opcje[1]]);

        Assert.Equal(CastVoteResult.Sukces, pierwszy.Result);
        Assert.Equal(CastVoteResult.JuzZaglosowano, drugi.Result);
        Assert.Null(drugi.ConfirmationCode);

        using var connection = _testDb.Db.OpenConnection();
        var liczbaTokenUsage = connection.QuerySingle<int>(
            "SELECT COUNT(*) FROM token_usage WHERE voting_id = @votingId", new { votingId });

        Assert.Equal(1, Policz(votingId).Karty);
        Assert.Equal(1, liczbaTokenUsage);
    }

    [Fact]
    public void DwaRozneTokenyMogaZaglosowacNiezaleznie()
    {
        var votingId = UtworzIOtworz();
        var opcje = OpcjeId(votingId);

        var pierwszy = _ballotService.CastVote(votingId, _testDb.NowyToken(), [opcje[0]]);
        var drugi = _ballotService.CastVote(votingId, _testDb.NowyToken(), [opcje[1]]);

        Assert.Equal(CastVoteResult.Sukces, pierwszy.Result);
        Assert.Equal(CastVoteResult.Sukces, drugi.Result);
        Assert.NotEqual(pierwszy.ConfirmationCode, drugi.ConfirmationCode);
    }

    [Fact]
    public void GlosowanieWStanieDraftOdrzucaGlos()
    {
        var votingId = _votingService.CreateDraft(
            "Nieotwarte", null, VotingType.SingleChoice, 1,
            Threshold.Simple, null, ThresholdBase.ValidVotes, ["A", "B"]);
        var opcje = OpcjeId(votingId);

        var wynik = _ballotService.CastVote(votingId, _testDb.NowyToken(), [opcje[0]]);

        Assert.Equal(CastVoteResult.GlosowanieNieaktywne, wynik.Result);
        Assert.Equal(0, Policz(votingId).Karty);
    }

    [Fact]
    public void GlosowanieZamknieteOdrzucaGlosINieZostawiaSladuWTokenUsage()
    {
        var votingId = UtworzIOtworz();
        var opcje = OpcjeId(votingId);
        _votingService.Close(votingId);

        var wynik = _ballotService.CastVote(votingId, _testDb.NowyToken(), [opcje[0]]);

        Assert.Equal(CastVoteResult.GlosowanieNieaktywne, wynik.Result);
        using var connection = _testDb.Db.OpenConnection();
        Assert.Equal(0, connection.QuerySingle<int>("SELECT COUNT(*) FROM token_usage WHERE voting_id = @votingId", new { votingId }));
    }

    [Theory]
    [InlineData("revoked")]
    [InlineData("reserve")]
    public void TokenAnulowanyLubNieaktywowanyNieMozeGlosowac(string status)
    {
        var votingId = UtworzIOtworz();
        var opcje = OpcjeId(votingId);

        var wynik = _ballotService.CastVote(votingId, _testDb.NowyToken(status), [opcje[0]]);

        Assert.Equal(CastVoteResult.TokenNieaktywny, wynik.Result);
        Assert.Equal(0, Policz(votingId).Karty);
    }

    [Fact]
    public void NieistniejacyTokenNieMozeGlosowac()
    {
        var votingId = UtworzIOtworz();
        var opcje = OpcjeId(votingId);

        var wynik = _ballotService.CastVote(votingId, "nie-ma-takiego-tokenu", [opcje[0]]);

        Assert.Equal(CastVoteResult.TokenNieaktywny, wynik.Result);
    }

    [Fact]
    public void OpcjaZInnegoGlosowaniaJestOdrzucana()
    {
        var votingId = UtworzIOtworz();
        var innyVotingId = UtworzIOtworz();
        var opcjeZInnego = OpcjeId(innyVotingId);

        var wynik = _ballotService.CastVote(votingId, _testDb.NowyToken(), [opcjeZInnego[0]]);

        Assert.Equal(CastVoteResult.NieprawidlowyWybor, wynik.Result);
    }

    [Theory]
    [InlineData(VotingType.SingleChoice)]
    [InlineData(VotingType.MultiChoice)]
    [InlineData(VotingType.Resolution)]
    [InlineData(VotingType.PersonList)]
    [InlineData(VotingType.SeatElection)]
    public void PustaKartaJestPrzyjmowanaJakoGlosNiewazny(VotingType typ)
    {
        var votingId = UtworzIOtworz(typ, wpisy: ["A", "B"]);

        var wynik = _ballotService.CastVote(votingId, _testDb.NowyToken(), []);

        Assert.Equal(CastVoteResult.Sukces, wynik.Result);
        Assert.NotNull(wynik.ConfirmationCode);
        Assert.Equal((1, 0), Policz(votingId)); // karta w urnie, bez żadnego zaznaczenia
    }

    [Fact]
    public void PrzekroczenieMaxSelectionsJestOdrzucane()
    {
        var votingId = UtworzIOtworz(VotingType.MultiChoice, maxSelections: 1, wpisy: ["A", "B", "C"]);
        var opcje = OpcjeId(votingId);

        var wynik = _ballotService.CastVote(votingId, _testDb.NowyToken(), [opcje[0], opcje[1]]);

        Assert.Equal(CastVoteResult.NieprawidlowyWybor, wynik.Result);
    }

    [Fact]
    public void WieluWyborowWGraniciachMaxSelectionsJestAkceptowane()
    {
        var votingId = UtworzIOtworz(VotingType.MultiChoice, maxSelections: 2, wpisy: ["A", "B", "C"]);
        var opcje = OpcjeId(votingId);

        var wynik = _ballotService.CastVote(votingId, _testDb.NowyToken(), [opcje[0], opcje[1]]);

        Assert.Equal(CastVoteResult.Sukces, wynik.Result);
    }

    [Fact]
    public void WstrzymujeSieRazemZInnaOpcjaJestOdrzucane()
    {
        var votingId = UtworzIOtworz(VotingType.MultiChoice, maxSelections: 3, zWstrzymujeSie: true, wpisy: ["A", "B", "C"]);
        var opcje = _votingService.Get(votingId)!.Value.Options;
        var wstrzymuje = opcje.Single(o => o.Kind == OptionKind.Abstain);

        var wynik = _ballotService.CastVote(votingId, _testDb.NowyToken(), [opcje[0].Id, wstrzymuje.Id]);
        var samoWstrzymanie = _ballotService.CastVote(votingId, _testDb.NowyToken(), [wstrzymuje.Id]);

        Assert.Equal(CastVoteResult.NieprawidlowyWybor, wynik.Result);
        Assert.Equal(CastVoteResult.Sukces, samoWstrzymanie.Result);
    }

    [Fact]
    public void ListaOsobPoJednymZaznaczeniuNaOsobeJestAkceptowana()
    {
        var votingId = UtworzIOtworz(VotingType.PersonList, wpisy: ["Jan Kowalski", "Anna Nowak"]);
        var opcje = OpcjeId(votingId); // [Jan-Za, Jan-Przeciw, Jan-Wstrzymuje, Anna-Za, Anna-Przeciw, Anna-Wstrzymuje]

        var wynik = _ballotService.CastVote(votingId, _testDb.NowyToken(), [opcje[0], opcje[4]]); // Jan: Za, Anna: Przeciw

        Assert.Equal(CastVoteResult.Sukces, wynik.Result);
    }

    [Fact]
    public void ListaOsobPominiecieOsobyJestOdrzucane()
    {
        var votingId = UtworzIOtworz(VotingType.PersonList, wpisy: ["Jan Kowalski", "Anna Nowak"]);
        var opcje = OpcjeId(votingId);

        // Zaznaczenie tylko dla Jana, Anna pominięta — "pominięcie" nie może być cichym
        // trzecim sposobem na wstrzymanie się. (Karta CAŁKIEM pusta to co innego — głos nieważny.)
        var wynik = _ballotService.CastVote(votingId, _testDb.NowyToken(), [opcje[0]]);

        Assert.Equal(CastVoteResult.NieprawidlowyWybor, wynik.Result);
    }

    [Fact]
    public void ListaOsobDwaZaznaczeniaDlaJednejOsobyJestOdrzucane()
    {
        var votingId = UtworzIOtworz(VotingType.PersonList, wpisy: ["Jan Kowalski", "Anna Nowak"]);
        var opcje = OpcjeId(votingId);

        // Za I Przeciw jednocześnie dla Jana.
        var wynik = _ballotService.CastVote(votingId, _testDb.NowyToken(), [opcje[0], opcje[1], opcje[4]]);

        Assert.Equal(CastVoteResult.NieprawidlowyWybor, wynik.Result);
    }

    // ===== Wybory do organu: karta jak lista osób + "Za" najwyżej przy N (= mandaty) osobach =====
    // Tu N = 4 (Prezydium).
    // Opcje osoby k: [3k] Za, [3k+1] Przeciw, [3k+2] Wstrzymuję się.

    private static readonly string[] PiecioroKandydatow = ["Jan", "Anna", "Piotr", "Ewa", "Ola"];

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void OrganOdZeraDoNZaJestAkceptowane(int liczbaZa)
    {
        var votingId = UtworzIOtworz(VotingType.SeatElection, maxSelections: 4, wpisy: PiecioroKandydatow);
        var o = OpcjeId(votingId);
        var karta = Enumerable.Range(0, 5).Select(k => o[k < liczbaZa ? 3 * k : 3 * k + 2]).ToArray();

        var wynik = _ballotService.CastVote(votingId, _testDb.NowyToken(), karta);

        Assert.Equal(CastVoteResult.Sukces, wynik.Result);
    }

    [Fact]
    public void OrganWiecejZaNizMandatowJestOdrzucane()
    {
        var votingId = UtworzIOtworz(VotingType.SeatElection, maxSelections: 4, wpisy: PiecioroKandydatow);
        var o = OpcjeId(votingId);

        var wynik = _ballotService.CastVote(votingId, _testDb.NowyToken(), [o[0], o[3], o[6], o[9], o[12]]);

        Assert.Equal(CastVoteResult.NieprawidlowyWybor, wynik.Result);
        Assert.Equal((0, 0), Policz(votingId));
    }

    [Fact]
    public void OrganPominiecieOsobyJestOdrzucane()
    {
        var votingId = UtworzIOtworz(VotingType.SeatElection, maxSelections: 4, wpisy: PiecioroKandydatow);
        var o = OpcjeId(votingId);

        var wynik = _ballotService.CastVote(votingId, _testDb.NowyToken(), [o[0], o[3], o[6], o[9]]); // Ola pominięta

        Assert.Equal(CastVoteResult.NieprawidlowyWybor, wynik.Result);
    }

    [Fact]
    public void OrganTrzyMandatyCzteryZaJestOdrzucane()
    {
        // Komisja Rewizyjna: 3 mandaty, więc "za" najwyżej przy 3 osobach.
        var votingId = UtworzIOtworz(VotingType.SeatElection, maxSelections: 3, wpisy: PiecioroKandydatow);
        var o = OpcjeId(votingId);

        var trzyZa = _ballotService.CastVote(votingId, _testDb.NowyToken(), [o[0], o[3], o[6], o[11], o[14]]);
        var czteryZa = _ballotService.CastVote(votingId, _testDb.NowyToken(), [o[0], o[3], o[6], o[9], o[14]]);

        Assert.Equal(CastVoteResult.Sukces, trzyZa.Result);
        Assert.Equal(CastVoteResult.NieprawidlowyWybor, czteryZa.Result);
    }
}
