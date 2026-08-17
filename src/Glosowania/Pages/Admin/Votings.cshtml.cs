using Glosowania.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Admin;

// Zabezpieczone konwencją AuthorizeFolder("/Admin", "Admin") w Program.cs.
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
