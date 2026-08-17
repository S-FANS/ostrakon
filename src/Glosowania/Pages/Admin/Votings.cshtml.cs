using Glosowania.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Admin;

// UWAGA: brak logowania administratora — jak Pages/Print/Tokens, to dopiero Etap 4
// (CLAUDE.md sekcja 11). Otwieranie/zamykanie tutaj jest celowo minimalne — pełny
// panel z SSE, wynikami i drugą turą powstaje w Etapie 4.
public class VotingsModel(VotingService votingService) : PageModel
{
    public List<VotingSummary> Votings { get; private set; } = [];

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
}
