using Dapper;
using Glosowania.Data;
using Glosowania.Domain;

namespace Glosowania.Services;

// ValidBallotsCast — karty z co najmniej jednym zaznaczeniem. Pusta karta to głos
// NIEWAŻNY: jest w TotalBallotsCast, nie ma jej w ValidBallotsCast.
public sealed record VotingResults(
    Voting Voting, List<Option> Options, VoteCounterResult Wynik, int TotalBallotsCast, int ValidBallotsCast)
{
    public int InvalidBallotsCast => TotalBallotsCast - ValidBallotsCast;
}

// Wyniki są dostępne dopiero po zamknięciu głosowania (I6) — ta usługa sama tego pilnuje
// (nie tylko strony, które ją wywołują), więc nie da się przypadkiem policzyć i pokazać
// wyników głosowania, które jeszcze trwa.
public sealed class ResultsService(Db db, VotingService votingService)
{
    public VotingResults? Policz(string votingId)
    {
        var dane = votingService.Get(votingId);
        if (dane is null)
            return null;

        var (voting, options) = dane.Value;
        if (voting.Status is not ("closed" or "published"))
            return null;

        using var connection = db.OpenConnection();

        // ORDER BY RANDOM(), NIGDY sortowanie po kluczu głównym (I7) — nawet tu, gdzie
        // wynik jest samą sumą i matematycznie kolejność odczytu nic nie zmienia.
        // To świadomy niezmiennik (CLAUDE.md sekcja 1), nie zapomniana optymalizacja.
        var idKart = connection.Query<string>(
            "SELECT id FROM ballot WHERE voting_id = @votingId ORDER BY RANDOM()", new { votingId }).ToList();

        // LEWY JOIN od 'option' (zawsze ma >=2 wiersze dla tego głosowania — CreateDraft
        // tego pilnuje), NIE od ballot_choice: agregat po pustym zbiorze źródłowym (głosowanie
        // zamknięte z zerem oddanych głosów — rzadkie, ale realne) dawał pusty zestaw wierszy,
        // na którym Microsoft.Data.Sqlite/Dapper nie potrafiły ustalić typu kolumny COUNT(*)
        // (rzucało wyjątkiem materializacji zamiast zwrócić 0). Licząc od 'option' każda
        // opcja zawsze dostaje wiersz, z COUNT 0 dla braku dopasowania.
        var glosyPerOpcja = connection.Query<GlosNaOpcje>(
            """
            SELECT o.id AS OptionId, COUNT(losowe.ballot_id) AS Ile
            FROM option o
            LEFT JOIN (
                SELECT bc.option_id, bc.ballot_id
                FROM (SELECT id FROM ballot WHERE voting_id = @votingId ORDER BY RANDOM()) b
                JOIN ballot_choice bc ON bc.ballot_id = b.id
            ) losowe ON losowe.option_id = o.id
            WHERE o.voting_id = @votingId
            GROUP BY o.id
            """, new { votingId })
            .ToDictionary(g => g.OptionId, g => (int)g.Ile);

        // Karta ważna = ma co najmniej jedno zaznaczenie (pusta = nieważna, KartaGlosowania).
        var wazneKarty = connection.Query<string>(
            """
            SELECT DISTINCT bc.ballot_id
            FROM ballot_choice bc
            JOIN ballot b ON b.id = bc.ballot_id
            WHERE b.voting_id = @votingId
            ORDER BY RANDOM()
            """, new { votingId }).ToHashSet();

        var wejscie = new VoteCounterInput(
            voting.Threshold, voting.ThresholdPercent, voting.ThresholdBase,
            voting.EligibleCount ?? 0, idKart.Count, wazneKarty.Count,
            options.Select((o, i) => new OptionVotes(
                o.Id, glosyPerOpcja.GetValueOrDefault(o.Id, 0), o.Kind, KartaGlosowania.Grupa(voting.Type, i))).ToList(),
            SeatElection.SeatsFor(voting));

        var wynik = VoteCounter.Policz(wejscie);

        return new VotingResults(voting, options, wynik, idKart.Count, wazneKarty.Count);
    }

    public List<string>? KodyPotwierdzen(string votingId)
    {
        var dane = votingService.Get(votingId);
        if (dane is null || dane.Value.Voting.Status is not ("closed" or "published"))
            return null;

        using var connection = db.OpenConnection();
        // ORDER BY RANDOM() (I7) — to lista widoczna dla ludzi, więc kolejność wyświetlania
        // NIE MOŻE zdradzać kolejności oddawania głosów.
        return connection.Query<string>(
            "SELECT code FROM confirmation_code WHERE voting_id = @votingId ORDER BY RANDOM()",
            new { votingId }).ToList();
    }

    private sealed record GlosNaOpcje(string OptionId, long Ile);
}
