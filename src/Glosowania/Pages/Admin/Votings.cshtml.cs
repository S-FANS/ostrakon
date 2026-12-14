using Glosowania.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Admin;

// Zabezpieczone konwencją AuthorizeFolder("/Admin", "Admin") w Program.cs.
public class VotingsModel(VotingService votingService) : PageModel
{
    public List<AdminVotingSummary> Votings { get; private set; } = [];

    public void OnGet()
    {
        Votings = votingService.ListAll();
    }

    public IActionResult OnPostOtworz(string id)
    {
        votingService.Open(id);
        return RedirectToPage();
    }

    public IActionResult OnPostZamknij(string id)
    {
        votingService.Close(id);
        return RedirectToPage();
    }

    // Przycisk „Zamknij i pokaż wyniki” z widoku rzutnika (Projector/Counter) — od razu
    // na ekran wyników, bez szukania głosowania na liście. Wyniki pokażą się tylko,
    // jeśli głosowanie faktycznie jest już zamknięte (ResultsService pilnuje I6).
    public IActionResult OnPostZamknijIPokaz(string id)
    {
        votingService.Close(id);
        return RedirectToPage("/Projector/Results", new { votingId = id });
    }
}
