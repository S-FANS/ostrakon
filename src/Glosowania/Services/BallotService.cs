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
    TokenNieaktywny,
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
            "SELECT type AS Type, max_selections AS MaxSelections FROM voting WHERE id = @votingId",
            new { votingId });
        if (glosowanie is null)
            return new CastVoteOutcome(CastVoteResult.GlosowanieNieaktywne, null);

        var opcje = connection.Query<(string Id, string Kind)>(
                "SELECT id, kind FROM option WHERE voting_id = @votingId ORDER BY sort_order", new { votingId })
            .Select((o, i) => new Option(o.Id, votingId, "", i, EnumMapping.ParseOptionKind(o.Kind)))
            .ToList();

        var wybrane = optionIds.Distinct().ToList();

        // Pusta karta = głos NIEWAŻNY, ale przyjęty (wrzucony do urny): powstaje ballot bez
        // żadnego ballot_choice, liczony w "oddanych", nie w "ważnych" (ResultsService).
        var ocena = KartaGlosowania.Ocen(
            EnumMapping.ParseVotingType(glosowanie.Type), (int)glosowanie.MaxSelections, opcje, wybrane);
        if (ocena == OcenaKarty.Odrzucona)
            return new CastVoteOutcome(CastVoteResult.NieprawidlowyWybor, null);

        // BeginTransaction() w Microsoft.Data.Sqlite = BEGIN IMMEDIATE: blokada zapisu od
        // początku, więc zamknięcie głosowania (UPDATE voting) i ten głos są ściśle
        // uszeregowane — głos nie może "wpaść" po zamknięciu.
        using var transaction = connection.BeginTransaction();

        // (a) Status głosowania i tokenu sprawdzamy W TYM SAMYM poleceniu, które zajmuje
        // token_usage — nie osobnym SELECT-em przed transakcją (inaczej głos oddany tuż po
        // "Zamknij" albo tokenem właśnie anulowanym prześlizgnąłby się przez sprawdzenie).
        int wstawiono;
        try
        {
            wstawiono = connection.Execute(
                """
                INSERT INTO token_usage (voting_id, token_id)
                SELECT @votingId, @tokenId
                WHERE EXISTS (SELECT 1 FROM voting WHERE id = @votingId AND status = 'open')
                  AND EXISTS (SELECT 1 FROM token WHERE id = @tokenId AND status IN ('issued', 'active'))
                """,
                new { votingId, tokenId }, transaction);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19) // SQLITE_CONSTRAINT — dubel w token_usage
        {
            transaction.Rollback();
            return new CastVoteOutcome(CastVoteResult.JuzZaglosowano, null);
        }

        if (wstawiono == 0)
        {
            var otwarte = connection.QuerySingle<long>(
                "SELECT COUNT(*) FROM voting WHERE id = @votingId AND status = 'open'", new { votingId }, transaction) > 0;
            transaction.Rollback();
            return new CastVoteOutcome(otwarte ? CastVoteResult.TokenNieaktywny : CastVoteResult.GlosowanieNieaktywne, null);
        }

        // (b) Karta: losowy UUID, BEZ żadnego odniesienia do tokenu (I3, I4).
        var ballotId = IdGenerator.NewBallotId();
        connection.Execute(
            "INSERT INTO ballot (id, voting_id) VALUES (@ballotId, @votingId)",
            new { ballotId, votingId }, transaction);

        // (c) Zaznaczenia — przy pustej karcie pętla nie wstawia nic.
        foreach (var optionId in wybrane)
        {
            connection.Execute(
                "INSERT INTO ballot_choice (ballot_id, option_id) VALUES (@ballotId, @optionId)",
                new { ballotId, optionId }, transaction);
        }

        // (d) Kod potwierdzenia — unikalny w obrębie głosowania (klucz główny); przy
        // kolizji losujemy ponownie, zamiast pozwolić, by błąd klucza wyglądał jak dubel.
        string kod;
        do
        {
            kod = IdGenerator.NewConfirmationCode();
        } while (connection.QuerySingle<long>(
            "SELECT COUNT(*) FROM confirmation_code WHERE voting_id = @votingId AND code = @kod",
            new { votingId, kod }, transaction) > 0);

        connection.Execute(
            "INSERT INTO confirmation_code (voting_id, code) VALUES (@votingId, @kod)",
            new { votingId, kod }, transaction);

        transaction.Commit();
        return new CastVoteOutcome(CastVoteResult.Sukces, kod);
    }

    // MaxSelections jako long, nie int: SQLite/Microsoft.Data.Sqlite zawsze zwraca INTEGER
    // jako Int64, a Dapper przy materializacji wielokolumnowej przez konstruktor rekordu
    // wymaga DOKŁADNEGO dopasowania typu (patrz identyczny komentarz w VotingService).
    private sealed record GlosowanieDoOddania(string Type, long MaxSelections);
}
