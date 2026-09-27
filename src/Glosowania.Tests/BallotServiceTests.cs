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
        VotingType type = VotingType.SingleChoice, int maxSelections = 1, bool allowEmpty = false,
        params string[] etykietyOpcji)
    {
        var etykiety = etykietyOpcji.Length > 0 ? etykietyOpcji : ["Za", "Przeciw"];
        var votingId = _votingService.CreateDraft(
            "Testowe głosowanie", null, type, maxSelections, allowEmpty,
            Threshold.Simple, null, ThresholdBase.ValidVotes, false, etykiety);
        _votingService.Open(votingId);
        return votingId;
    }

    private List<string> OpcjeId(string votingId) => _votingService.Get(votingId)!.Value.Options.Select(o => o.Id).ToList();

    private string UtworzListeOsobIOtworz(params string[] kandydaci)
    {
        var etykiety = kandydaci
            .SelectMany(kandydat => Enumerable.Range(0, PersonListOptions.Captions.Length)
                .Select(i => PersonListOptions.BudujEtykiete(kandydat, i)))
            .ToList();
        var votingId = _votingService.CreateDraft(
            "Poparcie dla kandydatów", null, VotingType.PersonList, kandydaci.Length, false,
            Threshold.Simple, null, ThresholdBase.ValidVotes, false, etykiety);
        _votingService.Open(votingId);
        return votingId;
    }

    [Fact]
    public void PoprawnyGlosDajeSukcesIKodPotwierdzenia()
    {
        var votingId = UtworzIOtworz();
        var opcje = OpcjeId(votingId);

        var wynik = _ballotService.CastVote(votingId, "token-1", [opcje[0]]);

        Assert.Equal(CastVoteResult.Sukces, wynik.Result);
        Assert.NotNull(wynik.ConfirmationCode);
        Assert.Equal(8, wynik.ConfirmationCode!.Length);
    }

    [Fact]
    public void DrugaProbaTymSamymTokenemJestOdrzucanaIZadenDodatkowyBallotNiePowstaje()
    {
        var votingId = UtworzIOtworz();
        var opcje = OpcjeId(votingId);

        var pierwszy = _ballotService.CastVote(votingId, "token-1", [opcje[0]]);
        var drugi = _ballotService.CastVote(votingId, "token-1", [opcje[1]]);

        Assert.Equal(CastVoteResult.Sukces, pierwszy.Result);
        Assert.Equal(CastVoteResult.JuzZaglosowano, drugi.Result);
        Assert.Null(drugi.ConfirmationCode);

        using var connection = _testDb.Db.OpenConnection();
        var liczbaBallotow = connection.QuerySingle<int>(
            "SELECT COUNT(*) FROM ballot WHERE voting_id = @votingId", new { votingId });
        var liczbaTokenUsage = connection.QuerySingle<int>(
            "SELECT COUNT(*) FROM token_usage WHERE voting_id = @votingId", new { votingId });

        Assert.Equal(1, liczbaBallotow);
        Assert.Equal(1, liczbaTokenUsage);
    }

    [Fact]
    public void DwaRozneTokenyMogaZaglosowacNiezaleznie()
    {
        var votingId = UtworzIOtworz();
        var opcje = OpcjeId(votingId);

        var pierwszy = _ballotService.CastVote(votingId, "token-1", [opcje[0]]);
        var drugi = _ballotService.CastVote(votingId, "token-2", [opcje[1]]);

        Assert.Equal(CastVoteResult.Sukces, pierwszy.Result);
        Assert.Equal(CastVoteResult.Sukces, drugi.Result);
        Assert.NotEqual(pierwszy.ConfirmationCode, drugi.ConfirmationCode);
    }

    [Fact]
    public void GlosowanieWStanieDraftOdrzucaGlos()
    {
        var votingId = _votingService.CreateDraft(
            "Nieotwarte", null, VotingType.SingleChoice, 1, false,
            Threshold.Simple, null, ThresholdBase.ValidVotes, false, ["Za", "Przeciw"]);
        var opcje = OpcjeId(votingId);

        var wynik = _ballotService.CastVote(votingId, "token-1", [opcje[0]]);

        Assert.Equal(CastVoteResult.GlosowanieNieaktywne, wynik.Result);
    }

    [Fact]
    public void GlosowanieZamknieteOdrzucaGlos()
    {
        var votingId = UtworzIOtworz();
        var opcje = OpcjeId(votingId);
        _votingService.Close(votingId);

        var wynik = _ballotService.CastVote(votingId, "token-1", [opcje[0]]);

        Assert.Equal(CastVoteResult.GlosowanieNieaktywne, wynik.Result);
    }

    [Fact]
    public void OpcjaZInnegoGlosowaniaJestOdrzucana()
    {
        var votingId = UtworzIOtworz();
        var innyVotingId = UtworzIOtworz();
        var opcjeZInnego = OpcjeId(innyVotingId);

        var wynik = _ballotService.CastVote(votingId, "token-1", [opcjeZInnego[0]]);

        Assert.Equal(CastVoteResult.NieprawidlowyWybor, wynik.Result);
    }

    [Fact]
    public void PustyGlosOdrzucanyGdyAllowEmptyWylaczone()
    {
        var votingId = UtworzIOtworz(allowEmpty: false);

        var wynik = _ballotService.CastVote(votingId, "token-1", []);

        Assert.Equal(CastVoteResult.NieprawidlowyWybor, wynik.Result);
    }

    [Fact]
    public void PustyGlosAkceptowanyGdyAllowEmptyWlaczone()
    {
        var votingId = UtworzIOtworz(allowEmpty: true);

        var wynik = _ballotService.CastVote(votingId, "token-1", []);

        Assert.Equal(CastVoteResult.Sukces, wynik.Result);

        using var connection = _testDb.Db.OpenConnection();
        var liczbaWyborow = connection.QuerySingle<int>(
            """
            SELECT COUNT(*) FROM ballot_choice bc
            JOIN ballot b ON b.id = bc.ballot_id
            WHERE b.voting_id = @votingId
            """, new { votingId });
        Assert.Equal(0, liczbaWyborow);
    }

    [Fact]
    public void PrzekroczenieMaxSelectionsJestOdrzucane()
    {
        var votingId = UtworzIOtworz(VotingType.MultiChoice, maxSelections: 1, etykietyOpcji: ["A", "B", "C"]);
        var opcje = OpcjeId(votingId);

        var wynik = _ballotService.CastVote(votingId, "token-1", [opcje[0], opcje[1]]);

        Assert.Equal(CastVoteResult.NieprawidlowyWybor, wynik.Result);
    }

    [Fact]
    public void WieluWyborowWGraniciachMaxSelectionsJestAkceptowane()
    {
        var votingId = UtworzIOtworz(VotingType.MultiChoice, maxSelections: 2, etykietyOpcji: ["A", "B", "C"]);
        var opcje = OpcjeId(votingId);

        var wynik = _ballotService.CastVote(votingId, "token-1", [opcje[0], opcje[1]]);

        Assert.Equal(CastVoteResult.Sukces, wynik.Result);
    }

    [Fact]
    public void ListaOsobPoJednymZaznaczeniuNaOsobeJestAkceptowana()
    {
        var votingId = UtworzListeOsobIOtworz("Jan Kowalski", "Anna Nowak");
        var opcje = OpcjeId(votingId); // [Jan-Za, Jan-Przeciw, Jan-Wstrzymuje, Anna-Za, Anna-Przeciw, Anna-Wstrzymuje]

        var wynik = _ballotService.CastVote(votingId, "token-1", [opcje[0], opcje[4]]); // Jan: Za, Anna: Przeciw

        Assert.Equal(CastVoteResult.Sukces, wynik.Result);
    }

    [Fact]
    public void ListaOsobPominiecieOsobyJestOdrzucane()
    {
        var votingId = UtworzListeOsobIOtworz("Jan Kowalski", "Anna Nowak");
        var opcje = OpcjeId(votingId);

        // Zaznaczenie tylko dla Jana, Anna pominięta — niedopuszczalne (I8/I9, sekcja 10:
        // "pominięcie" nie może być cichym trzecim sposobem na wstrzymanie się).
        var wynik = _ballotService.CastVote(votingId, "token-1", [opcje[0]]);

        Assert.Equal(CastVoteResult.NieprawidlowyWybor, wynik.Result);
    }

    [Fact]
    public void ListaOsobDwaZaznaczeniaDlaJednejOsobyJestOdrzucane()
    {
        var votingId = UtworzListeOsobIOtworz("Jan Kowalski", "Anna Nowak");
        var opcje = OpcjeId(votingId);

        // Za I Przeciw jednocześnie dla Jana.
        var wynik = _ballotService.CastVote(votingId, "token-1", [opcje[0], opcje[1], opcje[4]]);

        Assert.Equal(CastVoteResult.NieprawidlowyWybor, wynik.Result);
    }

    [Fact]
    public void ListaOsobPustaKartaJestOdrzucana()
    {
        var votingId = UtworzListeOsobIOtworz("Jan Kowalski", "Anna Nowak");

        var wynik = _ballotService.CastVote(votingId, "token-1", []);

        Assert.Equal(CastVoteResult.NieprawidlowyWybor, wynik.Result);
    }
}
