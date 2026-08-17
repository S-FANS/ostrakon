using Glosowania.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Vote;

// Krok potwierdzenia jest obowiązkowy (CLAUDE.md sekcja 9) — głosu nie da się cofnąć,
// więc między wyborem a jego zapisaniem w BallotService MUSI być ten ekran.
[Authorize]
public class ConfirmModel(VotingService votingService, BallotService ballotService) : PageModel
{
    [BindProperty]
    public string VotingId { get; set; } = "";

    [BindProperty]
    public List<string> Wybor { get; set; } = [];

    public string? TytulGlosowania { get; private set; }
    public List<string> WybraneEtykiety { get; private set; } = [];
    public string? Blad { get; private set; }

    private string TokenId => User.FindFirst("token_id")!.Value;

    public IActionResult OnPost()
    {
        var dane = votingService.Get(VotingId);
        if (dane is null || dane.Value.Voting.Status != "open")
        {
            Blad = "To głosowanie nie jest już aktywne.";
            return Page();
        }

        TytulGlosowania = dane.Value.Voting.Title;
        var opcjeById = dane.Value.Options.ToDictionary(o => o.Id);
        WybraneEtykiety = Wybor.Where(opcjeById.ContainsKey).Select(id => opcjeById[id].Label).ToList();

        if (WybraneEtykiety.Count == 0 && !dane.Value.Voting.AllowEmpty)
            Blad = "Nie wybrano żadnej opcji.";

        return Page();
    }

    public IActionResult OnPostPotwierdz()
    {
        var wynik = ballotService.CastVote(VotingId, TokenId, Wybor);

        return wynik.Result switch
        {
            CastVoteResult.Sukces => RedirectToPage("Done", new { kod = wynik.ConfirmationCode }),
            _ => RedirectToPage("Index")
        };
    }
}
