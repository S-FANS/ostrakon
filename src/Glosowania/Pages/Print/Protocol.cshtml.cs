using Glosowania.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Print;

// Zabezpieczone AuthorizePage("/Print/Protocol", "Admin") w Program.cs.
public class ProtocolModel(VotingService votingService, ResultsService resultsService, AuditLog auditLog) : PageModel
{
    public List<VotingResults> Wyniki { get; } = [];
    public Dictionary<string, List<string>> KodyPerGlosowanie { get; } = [];
    public IntegrityCheckResult Integralnosc { get; private set; } = null!;

    public void OnGet()
    {
        foreach (var podsumowanie in votingService.ListAll().Where(v => v.Status is "closed" or "published"))
        {
            var wynik = resultsService.Policz(podsumowanie.Id);
            if (wynik is null)
                continue;

            Wyniki.Add(wynik);
            KodyPerGlosowanie[podsumowanie.Id] = resultsService.KodyPotwierdzen(podsumowanie.Id) ?? [];
        }

        Integralnosc = auditLog.SprawdzIntegralnosc();
    }
}
