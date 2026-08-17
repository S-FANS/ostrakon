namespace Glosowania.Domain;

public sealed record OptionVotes(string OptionId, int Votes);

public sealed record VoteCounterInput(
    Threshold Threshold,
    double? ThresholdPercent,
    ThresholdBase ThresholdBase,
    bool AbstainCountsInBase,
    int EligibleCount,
    int TotalBallotsCast,
    int NonEmptyBallotsCast,
    IReadOnlyList<OptionVotes> VotesPerOption);

public sealed record OptionResult(string OptionId, int Votes, bool Passed);

public sealed record VoteCounterResult(int Base, double RequiredFraction, IReadOnlyList<OptionResult> Options);

// Czysta funkcja, bez I/O (CLAUDE.md sekcja 7). Jedyne miejsce w projekcie, gdzie
// błąd jest cichy i katastrofalny — zły wynik wyborów, którego nikt nie zauważy.
// Dlatego: bez wyjątków od reguły, bez specjalnych przypadków na typ głosowania,
// testy pokrywają całą macierz w VoteCounterTests.
public static class VoteCounter
{
    public static VoteCounterResult Policz(VoteCounterInput dane)
    {
        var podstawa = ObliczPodstawe(dane);
        var wymaganyUlamek = WymaganyUlamek(dane.Threshold, dane.ThresholdPercent);

        var wyniki = dane.VotesPerOption
            .Select(opcja => new OptionResult(opcja.OptionId, opcja.Votes, Przeszlo(opcja.Votes, podstawa, wymaganyUlamek)))
            .ToList();

        return new VoteCounterResult(podstawa, wymaganyUlamek, wyniki);
    }

    // "Wstrzymujący" = karta bez żadnego zaznaczenia (możliwa tylko gdy allow_empty=1;
    // TotalBallotsCast - NonEmptyBallotsCast). Schemat (sekcja 6) nie ma znacznika
    // "ta opcja to wstrzymanie się" na poziomie option — jedyny sygnał wstrzymania,
    // jaki silnik może obserwować, to pusta karta. Stąd AbstainCountsInBase wpływa
    // tylko na ValidVotes: włącza lub wyklucza puste karty z "głosów ważnych".
    // AllCast i Eligible z definicji już obejmują wstrzymujących, więc flaga tam nic nie zmienia.
    private static int ObliczPodstawe(VoteCounterInput dane) => dane.ThresholdBase switch
    {
        ThresholdBase.AllCast => dane.TotalBallotsCast,
        ThresholdBase.Eligible => dane.EligibleCount,
        ThresholdBase.ValidVotes => dane.AbstainCountsInBase ? dane.TotalBallotsCast : dane.NonEmptyBallotsCast,
        _ => throw new ArgumentOutOfRangeException(nameof(dane))
    };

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
    // o remisach w całym systemie: dokładny remis (np. 10 za / 10 przeciw przy progu 50%,
    // albo dokładnie 2/3 przy progu kwalifikowanym) NIE przechodzi. Ustalone świadomie
    // z operatorem systemu (nie błąd zaokrąglenia) — uchwała wymaga przewagi, nie remisu.
    private static bool Przeszlo(int glosy, int podstawa, double wymaganyUlamek) =>
        podstawa > 0 && glosy > wymaganyUlamek * podstawa;
}
