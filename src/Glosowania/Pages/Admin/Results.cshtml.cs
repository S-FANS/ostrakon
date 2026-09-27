using Glosowania.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Admin;

// Zabezpieczone konwencją AuthorizeFolder("/Admin", "Admin") w Program.cs.
public class ResultsModel(ResultsService resultsService, VotingService votingService, AuditLog auditLog) : PageModel
{
    public string VotingId { get; private set; } = "";
    public VotingResults? Wyniki { get; private set; }
    public List<string>? KodyPotwierdzen { get; private set; }
    public IntegrityCheckResult Integralnosc { get; private set; } = null!;

    public void OnGet(string votingId)
    {
        VotingId = votingId;
        Wyniki = resultsService.Policz(votingId);
        KodyPotwierdzen = resultsService.KodyPotwierdzen(votingId);
        Integralnosc = auditLog.SprawdzIntegralnosc();
    }

    public IActionResult OnPostPublikuj(string votingId)
    {
        votingService.Publish(votingId);
        return RedirectToPage(new { votingId });
    }

    public IActionResult OnPostDrugaTura(string votingId)
    {
        // Druga tura jest tworzona i zapisywana od razu jako nowy draft — admin
        // znajdzie ją i otworzy z listy głosowań, tak jak każdy inny draft.
        votingService.CreateSecondRound(votingId);
        return RedirectToPage("Votings");
    }
}
