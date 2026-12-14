using Glosowania.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Projector;

// Publiczny (bez [Authorize]) — to sam widok rzutnika, każdy w sali i tak go widzi.
// Pokazuje wyłącznie frekwencję (COUNT), nigdy wyniki w trakcie głosowania (I6).
public class CounterModel(VotingService votingService) : PageModel
{
    public string? VotingId { get; private set; }
    public string? Tytul { get; private set; }
    public int Uprawnieni { get; private set; }

    // Przycisk „Zamknij i pokaż wyniki” renderujemy tylko dla zalogowanego administratora
    // (ten sam laptop, który wyświetla rzutnik). Sam POST idzie do /Admin/Votings, więc
    // i tak jest chroniony polityką "Admin" i ograniczeniem do tego komputera.
    public bool JestAdminem { get; private set; }

    public async Task OnGetAsync(string? votingId)
    {
        JestAdminem = (await HttpContext.AuthenticateAsync(AdminAuthService.SchemeName)).Succeeded;

        VotingId = votingId;
        if (votingId is null)
            return;

        var dane = votingService.Get(votingId);
        if (dane is null)
            return;

        Tytul = dane.Value.Voting.Title;
        Uprawnieni = dane.Value.Voting.EligibleCount ?? 0;
    }
}
