using Glosowania.Domain;
using Glosowania.Services;
using Xunit;

namespace Glosowania.Tests;

// Konfiguracja głosowania jest sprawdzana przy tworzeniu — błąd ma wyjść w panelu
// administratora, a nie jako wyjątek na ekranie wyników po zamknięciu głosowania.
public sealed class VotingServiceTests : IDisposable
{
    private readonly TestDb _testDb = new();
    private readonly VotingService _votingService;

    public VotingServiceTests() => _votingService = new VotingService(_testDb.Db, _testDb.AuditLog);

    public void Dispose() => _testDb.Dispose();

    private string Utworz(
        VotingType typ = VotingType.SingleChoice, int max = 1, Threshold prog = Threshold.Absolute,
        double? procent = null, ThresholdBase podstawa = ThresholdBase.ValidVotes, string[]? wpisy = null,
        bool zWstrzymujeSie = false) =>
        _votingService.CreateDraft("Test", null, typ, max, prog, procent, podstawa, wpisy ?? ["A", "B", "C"], zWstrzymujeSie);

    // Na zjeździe przy ~20 głosowaniach bieżące musi być na górze listy w panelu —
    // otwarte, potem ostatnio zamknięte, potem szkice, na końcu starsze zakończone.
    [Fact]
    public void ListaAdminaPokazujeNajpierwOtwartePotemOstatnioZamkniete()
    {
        var stare = Utworz();
        var ostatnie = Utworz();
        var szkic = Utworz();
        var otwarte = Utworz();

        _votingService.Open(stare);
        _votingService.Close(stare);
        _votingService.Open(ostatnie);
        _votingService.Close(ostatnie);
        _votingService.Open(otwarte);

        var lista = _votingService.ListAll();

        Assert.Equal([otwarte, ostatnie, szkic, stare], lista.Select(v => v.Id));
        Assert.Equal([0L, 1L, 2L, 3L], lista.Select(v => v.Grupa));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(50.0)]
    [InlineData(100.0)]
    [InlineData(0.0)]
    public void ProgWlasnyWymagaProcentuPowyzej50IPonizej100(double? procent)
    {
        Assert.Throws<ArgumentException>(() => Utworz(prog: Threshold.Custom, procent: procent));
    }

    [Fact]
    public void ProgWlasnyZPoprawnymProcentemJestZapisywany()
    {
        var id = Utworz(prog: Threshold.Custom, procent: 60);

        Assert.Equal(60, _votingService.Get(id)!.Value.Voting.ThresholdPercent);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)] // tylko 3 opcje
    public void WielokrotnyWyborWymagaSensownejLiczbyZaznaczen(int max)
    {
        Assert.Throws<ArgumentException>(() => Utworz(VotingType.MultiChoice, max));
    }

    [Theory]
    [InlineData(ThresholdBase.Eligible)]
    [InlineData(ThresholdBase.AllCast)]
    public void ZwyklaWiekszoscTylkoOdGlosowWaznych(ThresholdBase podstawa)
    {
        Assert.Throws<ArgumentException>(() => Utworz(prog: Threshold.Simple, podstawa: podstawa));
    }

    [Fact]
    public void UchwalaDostajeTrzyOpcjeZRolamiNiezaleznieOdWpisow()
    {
        var id = Utworz(VotingType.Resolution, wpisy: ["cokolwiek"]);
        var opcje = _votingService.Get(id)!.Value.Options;

        Assert.Equal(["Za", "Przeciw", "Wstrzymuję się"], opcje.Select(o => o.Label));
        Assert.Equal([OptionKind.For, OptionKind.Against, OptionKind.Abstain], opcje.Select(o => o.Kind));
    }

    [Fact]
    public void JednokrotnyWyborZawszeMaJedenWybor()
    {
        var id = Utworz(VotingType.SingleChoice, max: 3);

        Assert.Equal(1, _votingService.Get(id)!.Value.Voting.MaxSelections);
    }

    [Fact]
    public void OpcjaWstrzymujeSieDopisywanaNaKoncu()
    {
        var id = Utworz(zWstrzymujeSie: true);
        var opcje = _votingService.Get(id)!.Value.Options;

        Assert.Equal(4, opcje.Count);
        Assert.Equal(OptionKind.Abstain, opcje[^1].Kind);
        Assert.All(opcje.SkipLast(1), o => Assert.Equal(OptionKind.Choice, o.Kind));
    }

    [Fact]
    public void DrugaTuraListyOsobOdtwarzaTeSameOsoby()
    {
        var id = Utworz(VotingType.PersonList, prog: Threshold.Simple, wpisy: ["Jan Kowalski", "Anna Nowak"]);

        var drugaTura = _votingService.CreateSecondRound(id);
        var opcje = _votingService.Get(drugaTura)!.Value.Options;

        Assert.Equal(_votingService.Get(id)!.Value.Options.Select(o => (o.Label, o.Kind)), opcje.Select(o => (o.Label, o.Kind)));
    }

    // ===== Wybory do organu =====

    [Theory]
    [InlineData(4)] // Prezydium
    [InlineData(3)] // Komisja Rewizyjna
    public void OrganZapisujeLiczbeMandatowZFormularza(int mandaty)
    {
        var id = Utworz(VotingType.SeatElection, max: mandaty, prog: Threshold.Simple, wpisy: ["A", "B", "C", "D", "E"]);

        var voting = _votingService.Get(id)!.Value.Voting;
        Assert.Equal(mandaty, voting.MaxSelections);
        Assert.Equal(mandaty, SeatElection.SeatsFor(voting));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void OrganWymagaCoNajmniejJednegoMandatu(int mandaty)
    {
        Assert.Throws<ArgumentException>(() => Utworz(VotingType.SeatElection, max: mandaty, prog: Threshold.Simple));
    }

    [Fact]
    public void OrganPomijaProg()
    {
        // Próg z formularza jest nadpisywany zwykłą większością (Ordynacja) — nawet
        // konfiguracja niedozwolona dla innych typów nie jest tu błędem.
        var id = Utworz(VotingType.SeatElection, max: 2, prog: Threshold.Custom, procent: 60, podstawa: ThresholdBase.Eligible);

        var (voting, opcje) = _votingService.Get(id)!.Value;
        Assert.Equal(Threshold.Simple, voting.Threshold);
        Assert.Null(voting.ThresholdPercent);
        Assert.Equal(ThresholdBase.ValidVotes, voting.ThresholdBase);
        Assert.Equal(9, opcje.Count); // 3 osoby × Za/Przeciw/Wstrzymuję się
    }

    // Podstawa automatycznego odświeżania telefonów (/sse/glosowania): napis zmienia się
    // przy otwarciu i zamknięciu, a szkice nie są w nim widoczne.
    [Fact]
    public void StanOtwartychZmieniaSiePrzyOtwarciuIZamknieciu()
    {
        var a = Utworz();
        var b = Utworz();
        Assert.Equal("", _votingService.OtwarteGlosowaniaStan());

        _votingService.Open(a);
        Assert.Equal(a, _votingService.OtwarteGlosowaniaStan());

        _votingService.Open(b);
        Assert.Equal(string.Join(",", new[] { a, b }.Order(StringComparer.Ordinal)), _votingService.OtwarteGlosowaniaStan());

        _votingService.Close(a);
        Assert.Equal(b, _votingService.OtwarteGlosowaniaStan());
    }
}
