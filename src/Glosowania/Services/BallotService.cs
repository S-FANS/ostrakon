using Dapper;
using Glosowania.Data;
using Glosowania.Domain;
using Microsoft.Data.Sqlite;

namespace Glosowania.Services;

public enum CastVoteResult
{
    Sukces,
    JuzZaglosowano,
    GlosowanieNieaktywne,
    NieprawidlowyWybor
}

public sealed record CastVoteOutcome(CastVoteResult Result, string? ConfirmationCode);

// Serce systemu (CLAUDE.md sekcja 6) — transakcja musi zostać dokładnie w tej kolejności:
// (a) token_usage jako PIERWSZY insert. Jeśli rzuci naruszeniem klucza głównego
// (voting_id, token_id) — czyli token już głosował w tym głosowaniu — cała transakcja
// wycofuje się i ŻADEN ballot/ballot_choice nie powstaje. To jedyna ochrona przed
// podwójnym głosem w całym systemie; nie dodawaj przed nią żadnego innego insertu.
public sealed class BallotService(Db db)
{
    public CastVoteOutcome CastVote(string votingId, string tokenId, IReadOnlyList<string> optionIds)
    {
        using var connection = db.OpenConnection();

        var glosowanie = connection.QuerySingleOrDefault<GlosowanieDoOddania>(
            """
            SELECT status AS Status, type AS Type, max_selections AS MaxSelections, allow_empty AS AllowEmpty
            FROM voting WHERE id = @votingId
            """, new { votingId });

        if (glosowanie is null || glosowanie.Status != "open")
            return new CastVoteOutcome(CastVoteResult.GlosowanieNieaktywne, null);

        var wybrane = optionIds.Distinct().ToList();

        // Lista opcji z formularza NIGDY nie jest ufana samodzielnie — muszą realnie
        // należeć do tego głosowania, inaczej ktoś mógłby wstrzyknąć option_id z innego voting_id.
        var opcjeGlosowania = connection.Query<string>(
            "SELECT id FROM option WHERE voting_id = @votingId ORDER BY sort_order", new { votingId }).ToList();
        var poprawneOpcje = opcjeGlosowania.ToHashSet();
        if (wybrane.Any(o => !poprawneOpcje.Contains(o)))
            return new CastVoteOutcome(CastVoteResult.NieprawidlowyWybor, null);

        if (glosowanie.Type == "person_list")
        {
            // Każda osoba z listy to TRZY kolejne wiersze w 'option' (Za/Przeciw/Wstrzymuję
            // się — patrz PersonListOptions), w tej właśnie kolejności wygenerowane przez
            // VotingService. Grupowanie po trójkach jest tu bezpieczne dokładnie dlatego —
            // nie jest to założenie "z powietrza". Karta musi mieć dokładnie jedno zaznaczenie
            // na osobę: bez tego wymogu "pominięcie" kandydata byłoby trzecim, ukrytym
            // sposobem na wstrzymanie się, obok jawnej opcji "Wstrzymuję się" — dwa różne
            // zapisy tego samego w bazie utrudniałyby audyt i protokół.
            var grupy = opcjeGlosowania.Chunk(3);
            if (grupy.Any(grupa => grupa.Count(o => wybrane.Contains(o)) != 1))
                return new CastVoteOutcome(CastVoteResult.NieprawidlowyWybor, null);
        }
        else
        {
            if (wybrane.Count == 0 && !glosowanie.JestPustyDozwolony)
                return new CastVoteOutcome(CastVoteResult.NieprawidlowyWybor, null);
            if (wybrane.Count > glosowanie.MaxSelectionsInt)
                return new CastVoteOutcome(CastVoteResult.NieprawidlowyWybor, null);
        }

        using var transaction = connection.BeginTransaction();
        try
        {
            connection.Execute(
                "INSERT INTO token_usage (voting_id, token_id) VALUES (@votingId, @tokenId)",
                new { votingId, tokenId }, transaction);

            var ballotId = IdGenerator.NewBallotId();
            connection.Execute(
                "INSERT INTO ballot (id, voting_id) VALUES (@ballotId, @votingId)",
                new { ballotId, votingId }, transaction);

            foreach (var optionId in wybrane)
            {
                connection.Execute(
                    "INSERT INTO ballot_choice (ballot_id, option_id) VALUES (@ballotId, @optionId)",
                    new { ballotId, optionId }, transaction);
            }

            var kod = IdGenerator.NewConfirmationCode();
            connection.Execute(
                "INSERT INTO confirmation_code (voting_id, code) VALUES (@votingId, @kod)",
                new { votingId, kod }, transaction);

            transaction.Commit();
            return new CastVoteOutcome(CastVoteResult.Sukces, kod);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19) // SQLITE_CONSTRAINT — dubel w token_usage
        {
            transaction.Rollback();
            return new CastVoteOutcome(CastVoteResult.JuzZaglosowano, null);
        }
    }

    // MaxSelections/AllowEmpty jako long, nie int/bool: SQLite/Microsoft.Data.Sqlite zawsze
    // zwraca INTEGER jako Int64, a Dapper przy materializacji wielokolumnowej przez
    // konstruktor rekordu wymaga DOKŁADNEGO dopasowania typu (patrz identyczny komentarz w VotingService).
    private sealed record GlosowanieDoOddania(string Status, string Type, long MaxSelections, long AllowEmpty)
    {
        public int MaxSelectionsInt => (int)MaxSelections;
        public bool JestPustyDozwolony => AllowEmpty != 0;
    }
}
