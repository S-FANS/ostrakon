using Glosowania.Domain;
using Xunit;

namespace Glosowania.Tests;

// VoteCounter jest jedynym miejscem w projekcie, gdzie błąd jest cichy i katastrofalny
// (CLAUDE.md sekcja 7) — te testy istniały PRZED implementacją. Pokrywają pełną macierz:
// progi x podstawy x flaga wstrzymujących x przypadki brzegowe. VoteCounter celowo nie
// przyjmuje VotingType jako wejścia (liczenie jest identyczne dla wszystkich typów),
// więc "typy" z macierzy w CLAUDE.md nie mają tu osobnych testów — sam brak parametru
// typu jest dowodem braku rozgałęzień.
public sealed class VoteCounterTests
{
    private static VoteCounterInput Dane(
        Threshold threshold = Threshold.Simple,
        double? thresholdPercent = null,
        ThresholdBase thresholdBase = ThresholdBase.ValidVotes,
        bool abstainCountsInBase = false,
        int eligibleCount = 0,
        int totalBallotsCast = 0,
        int nonEmptyBallotsCast = 0,
        params OptionVotes[] glosy) => new(
            threshold, thresholdPercent, thresholdBase, abstainCountsInBase,
            eligibleCount, totalBallotsCast, nonEmptyBallotsCast, glosy);

    // ===== Progi =====

    [Fact]
    public void Simple_WiekszoscPonadPolowyPrzechodzi()
    {
        var wynik = VoteCounter.Policz(Dane(
            threshold: Threshold.Simple,
            totalBallotsCast: 20, nonEmptyBallotsCast: 20,
            glosy: [new OptionVotes("za", 11), new OptionVotes("przeciw", 9)]));

        Assert.True(wynik.Options.Single(o => o.OptionId == "za").Passed);
        Assert.False(wynik.Options.Single(o => o.OptionId == "przeciw").Passed);
    }

    [Fact]
    public void Simple_DokladnyRemisNiePrzechodzi()
    {
        var wynik = VoteCounter.Policz(Dane(
            threshold: Threshold.Simple,
            totalBallotsCast: 20, nonEmptyBallotsCast: 20,
            glosy: [new OptionVotes("za", 10), new OptionVotes("przeciw", 10)]));

        Assert.All(wynik.Options, o => Assert.False(o.Passed));
    }

    [Fact]
    public void Absolute_UzywaProguPolowyTakSamoJakSimple()
    {
        var wynik = VoteCounter.Policz(Dane(
            threshold: Threshold.Absolute, thresholdBase: ThresholdBase.Eligible,
            eligibleCount: 30,
            glosy: [new OptionVotes("za", 16)]));

        Assert.True(wynik.Options.Single().Passed);
        Assert.Equal(0.5, wynik.RequiredFraction);
    }

    [Fact]
    public void Absolute_DokladniePolowaEligibleNiePrzechodzi()
    {
        var wynik = VoteCounter.Policz(Dane(
            threshold: Threshold.Absolute, thresholdBase: ThresholdBase.Eligible,
            eligibleCount: 30,
            glosy: [new OptionVotes("za", 15)]));

        Assert.False(wynik.Options.Single().Passed);
    }

    [Fact]
    public void TwoThirds_DokladnieDwieTrzecieNiePrzechodzi()
    {
        var wynik = VoteCounter.Policz(Dane(
            threshold: Threshold.TwoThirds,
            totalBallotsCast: 30, nonEmptyBallotsCast: 30,
            glosy: [new OptionVotes("za", 20)])); // dokładnie 2/3 z 30

        Assert.False(wynik.Options.Single().Passed);
    }

    [Fact]
    public void TwoThirds_PowyzejDwochTrzecichPrzechodzi()
    {
        var wynik = VoteCounter.Policz(Dane(
            threshold: Threshold.TwoThirds,
            totalBallotsCast: 30, nonEmptyBallotsCast: 30,
            glosy: [new OptionVotes("za", 21)]));

        Assert.True(wynik.Options.Single().Passed);
    }

    [Fact]
    public void Custom_UzywaThresholdPercent()
    {
        var wynik75 = VoteCounter.Policz(Dane(
            threshold: Threshold.Custom, thresholdPercent: 75,
            totalBallotsCast: 100, nonEmptyBallotsCast: 100,
            glosy: [new OptionVotes("za", 75)]));
        var wynik76 = VoteCounter.Policz(Dane(
            threshold: Threshold.Custom, thresholdPercent: 75,
            totalBallotsCast: 100, nonEmptyBallotsCast: 100,
            glosy: [new OptionVotes("za", 76)]));

        Assert.False(wynik75.Options.Single().Passed); // dokładnie próg = remis = nie przechodzi
        Assert.True(wynik76.Options.Single().Passed);
    }

    [Fact]
    public void Custom_BezThresholdPercentRzucaWyjatek()
    {
        Assert.Throws<ArgumentException>(() => VoteCounter.Policz(Dane(threshold: Threshold.Custom)));
    }

    // ===== Podstawy =====

    [Fact]
    public void ValidVotes_WyklucaPusteKartyGdyAbstainNieLiczySieDoBazy()
    {
        var wynik = VoteCounter.Policz(Dane(
            thresholdBase: ThresholdBase.ValidVotes, abstainCountsInBase: false,
            totalBallotsCast: 25, nonEmptyBallotsCast: 20,
            glosy: [new OptionVotes("za", 20)]));

        Assert.Equal(20, wynik.Base);
    }

    [Fact]
    public void ValidVotes_WliczaPusteKartyGdyAbstainLiczySieDoBazy()
    {
        var wynik = VoteCounter.Policz(Dane(
            thresholdBase: ThresholdBase.ValidVotes, abstainCountsInBase: true,
            totalBallotsCast: 25, nonEmptyBallotsCast: 20,
            glosy: [new OptionVotes("za", 20)]));

        Assert.Equal(25, wynik.Base);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AllCast_ZawszeCalyKorpusNiezaleznieOdFlagiAbstain(bool abstainCountsInBase)
    {
        var wynik = VoteCounter.Policz(Dane(
            thresholdBase: ThresholdBase.AllCast, abstainCountsInBase: abstainCountsInBase,
            totalBallotsCast: 25, nonEmptyBallotsCast: 20,
            glosy: [new OptionVotes("za", 20)]));

        Assert.Equal(25, wynik.Base);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Eligible_ZawszeSnapshotNiezaleznieOdFlagiAbstain(bool abstainCountsInBase)
    {
        var wynik = VoteCounter.Policz(Dane(
            thresholdBase: ThresholdBase.Eligible, abstainCountsInBase: abstainCountsInBase,
            eligibleCount: 30, totalBallotsCast: 20, nonEmptyBallotsCast: 20,
            glosy: [new OptionVotes("za", 20)]));

        Assert.Equal(30, wynik.Base);
    }

    // ===== Przypadki brzegowe =====

    [Fact]
    public void ZeroGlosow_NiktNiePrzechodziIBazaWynosiZero()
    {
        var wynik = VoteCounter.Policz(Dane(
            thresholdBase: ThresholdBase.ValidVotes,
            totalBallotsCast: 0, nonEmptyBallotsCast: 0,
            glosy: [new OptionVotes("za", 0), new OptionVotes("przeciw", 0)]));

        Assert.Equal(0, wynik.Base);
        Assert.All(wynik.Options, o => Assert.False(o.Passed));
    }

    [Fact]
    public void WszystkieWstrzymujace_NiktNiePrzechodziGdyAbstainWyklucza()
    {
        var wynik = VoteCounter.Policz(Dane(
            thresholdBase: ThresholdBase.ValidVotes, abstainCountsInBase: false,
            totalBallotsCast: 10, nonEmptyBallotsCast: 0,
            glosy: [new OptionVotes("za", 0), new OptionVotes("przeciw", 0)]));

        Assert.Equal(0, wynik.Base);
        Assert.All(wynik.Options, o => Assert.False(o.Passed));
    }

    [Fact]
    public void WszystkieWstrzymujace_NiktNiePrzechodziNawetGdyAbstainWlicza()
    {
        // Baza > 0 (10 pustych kart), ale żadna opcja nie ma głosów, więc nadal nikt nie przechodzi.
        var wynik = VoteCounter.Policz(Dane(
            thresholdBase: ThresholdBase.ValidVotes, abstainCountsInBase: true,
            totalBallotsCast: 10, nonEmptyBallotsCast: 0,
            glosy: [new OptionVotes("za", 0), new OptionVotes("przeciw", 0)]));

        Assert.Equal(10, wynik.Base);
        Assert.All(wynik.Options, o => Assert.False(o.Passed));
    }

    [Fact]
    public void GlosPusty_JedenPustySrodInnychNieZaburzaLiczenia()
    {
        var wynik = VoteCounter.Policz(Dane(
            thresholdBase: ThresholdBase.ValidVotes, abstainCountsInBase: false,
            totalBallotsCast: 21, nonEmptyBallotsCast: 20,
            glosy: [new OptionVotes("za", 11), new OptionVotes("przeciw", 9)]));

        Assert.Equal(20, wynik.Base); // 1 pusta karta wykluczona z bazy
        Assert.True(wynik.Options.Single(o => o.OptionId == "za").Passed);
    }

    // ===== "Jeden silnik dla wszystkich typów" =====

    [Fact]
    public void KazdaOpcjaOcenianaNiezaleznieJakPrzyWieluWyborach()
    {
        // multi_choice: kilka opcji może przejść jednocześnie, każda liczona osobno tym samym wzorem.
        var wynik = VoteCounter.Policz(Dane(
            threshold: Threshold.Simple, thresholdBase: ThresholdBase.ValidVotes,
            totalBallotsCast: 20, nonEmptyBallotsCast: 20,
            glosy:
            [
                new OptionVotes("kandydat-a", 15),
                new OptionVotes("kandydat-b", 5),
                new OptionVotes("kandydat-c", 11)
            ]));

        Assert.True(wynik.Options.Single(o => o.OptionId == "kandydat-a").Passed);
        Assert.False(wynik.Options.Single(o => o.OptionId == "kandydat-b").Passed);
        Assert.True(wynik.Options.Single(o => o.OptionId == "kandydat-c").Passed);
    }

    [Fact]
    public void UchwalaZaPrzeciwWstrzymujeSieToZwyklyJednokrotnyWyborZTrzemaOpcjami()
    {
        // "resolution" = single_choice z trzema opcjami; silnik ich nie rozróżnia od zwykłych opcji.
        var wynik = VoteCounter.Policz(Dane(
            threshold: Threshold.Simple, thresholdBase: ThresholdBase.ValidVotes,
            totalBallotsCast: 30, nonEmptyBallotsCast: 30,
            glosy:
            [
                new OptionVotes("za", 16),
                new OptionVotes("przeciw", 10),
                new OptionVotes("wstrzymuje-sie", 4)
            ]));

        Assert.True(wynik.Options.Single(o => o.OptionId == "za").Passed);
        Assert.False(wynik.Options.Single(o => o.OptionId == "przeciw").Passed);
        Assert.False(wynik.Options.Single(o => o.OptionId == "wstrzymuje-sie").Passed);
    }
}
