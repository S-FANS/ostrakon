using Glosowania.Domain;
using Glosowania.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Vote;

// "Jeden ekran = jedna decyzja" (CLAUDE.md sekcja 9): gdy jest dokładnie jedno aktywne
// głosowanie, od razu pokazujemy kartę do głosowania, bez pośredniej listy do klikania.
[Authorize]
public class IndexModel(VotingService votingService) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string? VotingId { get; set; }

    public List<VotingSummary> OtwarteGlosowania { get; private set; } = [];
    public Voting? WybraneGlosowanie { get; private set; }
    public List<Option> Opcje { get; private set; } = [];

    // Tylko dla VotingType.PersonList — Opcje pogrupowane po trójkach (Za/Przeciw/
    // Wstrzymuję się na osobę), patrz PersonListOptions. Puste dla pozostałych typów.
    public List<(string Kandydat, List<Option> Wybory)> Kandydaci { get; private set; } = [];

    private string TokenId => User.FindFirst("token_id")!.Value;

    public IActionResult OnGet()
    {
        OtwarteGlosowania = votingService.ListOpenForToken(TokenId);

        var votingId = VotingId ?? (OtwarteGlosowania.Count == 1 ? OtwarteGlosowania[0].Id : null);

        if (votingId is not null)
        {
            var dane = votingService.Get(votingId);
            var wciazDostepne = dane is not null && OtwarteGlosowania.Any(v => v.Id == votingId);

            if (!wciazDostepne)
                return RedirectToPage();

            WybraneGlosowanie = dane!.Value.Voting;
            Opcje = dane.Value.Options;

            if (WybraneGlosowanie.Type == VotingType.PersonList)
            {
                Kandydaci = Opcje.Chunk(3)
                    .Select(grupa => (PersonListOptions.NazwaKandydata(grupa[0].Label), grupa.ToList()))
                    .ToList();
            }
        }

        return Page();
    }

    public async Task<IActionResult> OnPostWylogujAsync()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToPage("/Index");
    }
}
