namespace Glosowania.Domain;

// Group: numer "pytania" na karcie. Uchwała i zwykły wybór to jedno pytanie (grupa 0);
// lista osób to jedno pytanie na osobę (patrz KartaGlosowania.Grupa).
public sealed record OptionVotes(string OptionId, int Votes, OptionKind Kind = OptionKind.Choice, int Group = 0);

public sealed record VoteCounterInput(
    Threshold Threshold,
    double? ThresholdPercent,
    ThresholdBase ThresholdBase,
    int EligibleCount,
    int TotalBallotsCast,
    int ValidBallotsCast, // karty z co najmniej jednym zaznaczeniem; pusta karta = głos nieważny
    IReadOnlyList<OptionVotes> VotesPerOption,
    // Liczba mandatów do obsadzenia rankingiem (wybory do organu — patrz
    // Domain/SeatElection.cs). null = zwykłe głosowanie progowe.
    int? Seats = null);

// Evaluated = false dla "Przeciw" i "Wstrzymuję się": o nich nie mówi się, że "przeszły" —
// widoki pokazują przy nich kreskę, a nie "nie przeszło".
// Qualified = spełnił próg (przy głosowaniu progowym to samo co Passed).
// Przy rankingu mandatów (Seats != null): Passed = uzyskał mandat, Tie = remis na granicy
// mandatów — o tym miejscu rozstrzyga dodatkowe głosowanie (poza systemem).
public sealed record OptionResult(
    string OptionId, int Votes, bool Evaluated, bool Passed, int Base, bool Qualified = false, bool Tie = false);

public sealed record VoteCounterResult(double RequiredFraction, IReadOnlyList<OptionResult> Options, int? Seats = null);

// Czysta funkcja, bez I/O (CLAUDE.md sekcja 7). Jedyne miejsce w projekcie, gdzie
// błąd jest cichy i katastrofalny — zły wynik wyborów, którego nikt nie zauważy.
// Dlatego: bez rozgałęzień na TYP głosowania (silnik nie dostaje VotingType), testy
// pokrywają całą macierz w VoteCounterTests. Silnik rozróżnia wyłącznie ROLĘ opcji
// (OptionKind) i pytanie, do którego należy (Group) — bo tego wymagają definicje statutu.
public static class VoteCounter
{
    public static VoteCounterResult Policz(VoteCounterInput dane)
    {
        var wymaganyUlamek = WymaganyUlamek(dane.Threshold, dane.ThresholdPercent);

        var wstrzymujacePerGrupa = dane.VotesPerOption
            .Where(o => o.Kind == OptionKind.Abstain)
            .GroupBy(o => o.Group)
            .ToDictionary(g => g.Key, g => g.Sum(o => o.Votes));

        var wyniki = dane.VotesPerOption.Select(opcja =>
        {
            var podstawa = ObliczPodstawe(dane, wstrzymujacePerGrupa.GetValueOrDefault(opcja.Group, 0));
            var oceniana = opcja.Kind is OptionKind.Choice or OptionKind.For;
            var przeszla = oceniana && Przeszlo(opcja.Votes, podstawa, wymaganyUlamek);
            return new OptionResult(opcja.OptionId, opcja.Votes, oceniana, przeszla, podstawa, Qualified: przeszla);
        }).ToList();

        if (dane.Seats is { } mandaty)
            wyniki = Ranking(wyniki, mandaty);

        return new VoteCounterResult(wymaganyUlamek, wyniki, dane.Seats);
    }

    // Wybory do organu. Reguła wg Ordynacji Wyborczej FANS dla Prezydium; dla innych
    // organów (np. Komisji Rewizyjnej) ta sama, z inną liczbą mandatów — ustalone z operatorem:
    //   "1. Członkowie Prezydium FANS są wybierani zwykłą większością głosów przez Radę
    //       Delegatów FANS.
    //    2. Czterech kandydatów z najwyższymi wynikami w głosowaniu uzyskuje mandaty
    //       członków Prezydium FANS.
    //    3. W przypadku uzyskania przez co najmniej dwóch kandydatów identycznej liczby
    //       głosów, czego skutkiem jest brak możliwości wyłonienia pełnego składu
    //       Prezydium FANS, rozstrzygnięcie następuje w drodze dodatkowego głosowania.
    //       Obejmuje ono wyłącznie kandydatów z równą liczbą głosów."
    //
    // Wynik = liczba głosów "za" (pkt 3 mówi o "liczbie głosów"). Ustalone z operatorem:
    //   - pkt 1 jest FILTREM: do rankingu wchodzą wyłącznie kandydaci, którzy spełnili próg
    //     (Qualified; dla wyborów do organu VotingService zawsze ustawia zwykłą większość, czyli
    //     za > przeciw). Kandydat z największą liczbą "za", ale bez większości, NIE dostaje
    //     mandatu i nie tworzy remisu,
    //   - wśród zakwalifikowanych kolejność wyznacza wyłącznie liczba "za" — "przeciw"
    //     i "wstrzymuję się" decydują tylko o tym, czy kandydat się zakwalifikował,
    //   - remis WEWNĄTRZ puli mandatów nie jest remisem (skład i tak jest pełny); remis
    //     NA GRANICY (więcej osób z wynikiem progowym niż wolnych miejsc) oznacza te osoby
    //     jako Tie i NIKOGO z nich nie wybiera — system nie losuje i nie rozstrzyga sam,
    //     dodatkowe głosowanie komisja tworzy jako nowe głosowanie,
    //   - mniej zakwalifikowanych niż mandatów: wszyscy oni wybrani, reszta nieobsadzona.
    private static List<OptionResult> Ranking(List<OptionResult> wyniki, int mandaty)
    {
        var kandydaci = wyniki.Where(w => w.Evaluated && w.Qualified).ToList();
        if (kandydaci.Count <= mandaty)
            return wyniki.Select(w => w with { Passed = w.Evaluated && w.Qualified, Tie = false }).ToList();

        // Wynik osoby na ostatnim miejscu dającym mandat.
        var wynikGraniczny = kandydaci.Select(k => k.Votes).OrderDescending().ElementAt(mandaty - 1);
        var powyzej = kandydaci.Count(k => k.Votes > wynikGraniczny);
        var naGranicy = kandydaci.Count(k => k.Votes == wynikGraniczny);
        var remis = powyzej + naGranicy > mandaty;

        return wyniki.Select(w => w with
        {
            Passed = w.Evaluated && w.Qualified && (w.Votes > wynikGraniczny || (!remis && w.Votes == wynikGraniczny)),
            Tie = w.Evaluated && w.Qualified && remis && w.Votes == wynikGraniczny
        }).ToList();
    }

    // Zwykła większość (statut): "za > przeciw, bez uwzględnienia wstrzymujących się".
    // Na jednym pytaniu każda ważna karta ma dokładnie jedno z: za / przeciw / wstrzymuję
    // się, więc za + przeciw = ważne − wstrzymujące, a "za > przeciw" ⇔
    // "za > 1/2 · (ważne − wstrzymujące)". Dlatego zwykła większość ZAWSZE liczy się od
    // głosów ważnych pomniejszonych o wstrzymujących się w TYM pytaniu, niezależnie od
    // ThresholdBase (VotingService nie pozwala zresztą ustawić innej podstawy).
    //
    // Bezwzględna i kwalifikowana: wstrzymujący się są w podstawie (statut: "za > przeciw
    // + wstrzymujące"). Karty nieważne (puste) są w podstawie tylko przy AllCast.
    private static int ObliczPodstawe(VoteCounterInput dane, int wstrzymujaceWGrupie)
    {
        if (dane.Threshold == Threshold.Simple)
            return dane.ValidBallotsCast - wstrzymujaceWGrupie;

        return dane.ThresholdBase switch
        {
            ThresholdBase.ValidVotes => dane.ValidBallotsCast,
            ThresholdBase.AllCast => dane.TotalBallotsCast,
            ThresholdBase.Eligible => dane.EligibleCount,
            _ => throw new ArgumentOutOfRangeException(nameof(dane))
        };
    }

    private static double WymaganyUlamek(Threshold threshold, double? thresholdPercent) => threshold switch
    {
        Threshold.Simple => 0.5,
        Threshold.Absolute => 0.5,
        Threshold.TwoThirds => 2.0 / 3.0,
        Threshold.Custom => (thresholdPercent
            ?? throw new ArgumentException("threshold_percent jest wymagany dla progu 'custom'")) / 100.0,
        _ => throw new ArgumentOutOfRangeException(nameof(threshold))
    };

    // Ścisła nierówność (>, NIE >=) jest CELOWA i to jest jedyne miejsce, które decyduje
    // o remisach w całym systemie. Dla zwykłej i bezwzględnej większości wynika wprost
    // ze statutu ("jest większa od"). Dla progu kwalifikowanego (2/3, własny) ustalona
    // świadomie z operatorem systemu: dokładnie 2/3 NIE przechodzi.
    private static bool Przeszlo(int glosy, int podstawa, double wymaganyUlamek) =>
        podstawa > 0 && glosy > wymaganyUlamek * podstawa;
}
