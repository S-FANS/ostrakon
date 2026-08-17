using Glosowania.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Projector;

// Publiczny (bez [Authorize]) — to sam widok rzutnika, każdy w sali i tak go widzi.
// Pokazuje wyłącznie frekwencję (COUNT), nigdy wyniki w trakcie głosowania (I6).
public class CounterModel(VotingService votingService) : PageModel
{
    public string? VotingId { get; private set; }
    public string? Tytul { get; private set; }
    public int Uprawnieni { get; private set; }

    public void OnGet(string? votingId)
    {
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
