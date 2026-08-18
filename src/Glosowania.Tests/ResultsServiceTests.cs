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

    private string UtworzOtworzIZaglosuj(string[] tokenIds, string[] optionLabelsWybrane)
    {
        var votingId = _votingService.CreateDraft(
            "Uchwała", null, VotingType.Resolution, 1, false,
            Threshold.Simple, null, ThresholdBase.ValidVotes, false, ["Za", "Przeciw", "Wstrzymuje się"]);
        _votingService.Open(votingId);

        var opcje = _votingService.Get(votingId)!.Value.Options;
        for (var i = 0; i < tokenIds.Length; i++)
        {
            var etykieta = optionLabelsWybrane[i];
            var optionId = opcje.Single(o => o.Label == etykieta).Id;
            var wynik = _ballotService.CastVote(votingId, tokenIds[i], [optionId]);
            Assert.Equal(CastVoteResult.Sukces, wynik.Result);
        }

        return votingId;
    }

    [Fact]
    public void WynikiNiedostepneDopokiGlosowanieOtwarte()
    {
        var votingId = UtworzOtworzIZaglosuj(["t1"], ["Za"]);

        Assert.Null(_resultsService.Policz(votingId));
        Assert.Null(_resultsService.KodyPotwierdzen(votingId));
    }

    [Fact]
    public void WynikiDostepnePoZamknieciu()
    {
        var votingId = UtworzOtworzIZaglosuj(["t1", "t2", "t3"], ["Za", "Za", "Przeciw"]);
        _votingService.Close(votingId);

        var wyniki = _resultsService.Policz(votingId);

        Assert.NotNull(wyniki);
        Assert.Equal(3, wyniki!.TotalBallotsCast);

        var zaOptionId = wyniki.Options.Single(o => o.Label == "Za").Id;
        var zaWynik = wyniki.Wynik.Options.Single(w => w.OptionId == zaOptionId);

        Assert.Equal(2, zaWynik.Votes);
        Assert.True(zaWynik.Passed);
    }

    [Fact]
    public void KodyPotwierdzenDostepnePoZamknieciuIMajaWlasciwaLiczbe()
    {
        var votingId = UtworzOtworzIZaglosuj(["t1", "t2"], ["Za", "Przeciw"]);
        _votingService.Close(votingId);

        var kody = _resultsService.KodyPotwierdzen(votingId);

        Assert.NotNull(kody);
        Assert.Equal(2, kody!.Count);
        Assert.All(kody, k => Assert.Equal(8, k.Length));
    }

    [Fact]
    public void PublishWymagaStatusuClosed()
    {
        var votingId = UtworzOtworzIZaglosuj(["t1"], ["Za"]);

        _votingService.Publish(votingId); // jeszcze 'open' — no-op
        Assert.Equal("open", _votingService.Get(votingId)!.Value.Voting.Status);

        _votingService.Close(votingId);
        _votingService.Publish(votingId);
        Assert.Equal("published", _votingService.Get(votingId)!.Value.Voting.Status);
    }

    [Fact]
    public void WynikiDostepneRowniezPoOpublikowaniu()
    {
        var votingId = UtworzOtworzIZaglosuj(["t1"], ["Za"]);
        _votingService.Close(votingId);
        _votingService.Publish(votingId);

        Assert.NotNull(_resultsService.Policz(votingId));
    }

    [Fact] // regresja: agregat po pustym zbiorze (JOIN od ballot_choice) mylił Dapper/SQLite
           // przy ustalaniu typu kolumny COUNT(*) i rzucał wyjątkiem zamiast zwrócić 0.
    public void WynikiDostepneGdyZamknietoBezZadnegoGlosu()
    {
        var votingId = _votingService.CreateDraft(
            "Uchwała bez głosów", null, VotingType.Resolution, 1, false,
            Threshold.Simple, null, ThresholdBase.ValidVotes, false, ["Za", "Przeciw", "Wstrzymuje się"]);
        _votingService.Open(votingId);
        _votingService.Close(votingId);

        var wyniki = _resultsService.Policz(votingId);

        Assert.NotNull(wyniki);
        Assert.Equal(0, wyniki!.TotalBallotsCast);
        Assert.Equal(0, wyniki.NonEmptyBallotsCast);
        Assert.All(wyniki.Wynik.Options, o => Assert.Equal(0, o.Votes));
        Assert.All(wyniki.Wynik.Options, o => Assert.False(o.Passed));

        Assert.NotNull(_resultsService.KodyPotwierdzen(votingId));
        Assert.Empty(_resultsService.KodyPotwierdzen(votingId)!);
    }

    [Fact]
    public void DrugaTuraKopiujeKonfiguracjeITworzyNowyDraft()
    {
        var votingId = UtworzOtworzIZaglosuj(["t1"], ["Za"]);
        _votingService.Close(votingId);

        var drugaTuraId = _votingService.CreateSecondRound(votingId);
        var (voting, options) = _votingService.Get(drugaTuraId)!.Value;

        Assert.NotEqual(votingId, drugaTuraId);
        Assert.Equal("draft", voting.Status);
        Assert.Equal("Uchwała (II tura)", voting.Title);
        Assert.Equal(3, options.Count);
        Assert.Contains(options, o => o.Label == "Za");
    }
}
