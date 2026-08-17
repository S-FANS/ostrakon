using Glosowania.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Projector;

// Publiczny (bez [Authorize]) — ResultsService sam pilnuje I6 (zwraca null, dopóki
// głosowanie nie jest closed/published), więc ta strona nie może pokazać wyników przedwcześnie.
public class ResultsModel(ResultsService resultsService) : PageModel
{
    public VotingResults? Wyniki { get; private set; }

    public void OnGet(string? votingId)
    {
        if (votingId is not null)
            Wyniki = resultsService.Policz(votingId);
    }
}
