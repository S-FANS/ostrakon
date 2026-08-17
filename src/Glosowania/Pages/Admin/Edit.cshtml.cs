using Glosowania.Domain;
using Glosowania.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Admin;

// UWAGA: brak logowania administratora — jak Pages/Print/Tokens, to dopiero Etap 4.
public class EditModel(VotingService votingService) : PageModel
{
    [BindProperty]
    public string Title { get; set; } = "";

    [BindProperty]
    public string? Description { get; set; }

    [BindProperty]
    public string Type { get; set; } = "single_choice";

    [BindProperty]
    public int MaxSelections { get; set; } = 1;

    [BindProperty]
    public bool AllowEmpty { get; set; }

    [BindProperty]
    public string Threshold { get; set; } = "simple";

    [BindProperty]
    public double? ThresholdPercent { get; set; }

    [BindProperty]
    public string ThresholdBase { get; set; } = "valid_votes";

    [BindProperty]
    public bool AbstainCountsInBase { get; set; }

    [BindProperty]
    public string OptionLabels { get; set; } = "Za\nPrzeciw\nWstrzymuję się";

    public string? Blad { get; private set; }

    public void OnGet()
    {
    }

    public IActionResult OnPost()
    {
        var etykiety = OptionLabels
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .ToList();

        if (string.IsNullOrWhiteSpace(Title))
        {
            Blad = "Podaj tytuł głosowania.";
            return Page();
        }

        if (etykiety.Count < 2)
        {
            Blad = "Podaj co najmniej dwie opcje (po jednej na linię).";
            return Page();
        }

        try
        {
            votingService.CreateDraft(
                Title.Trim(),
                string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
                EnumMapping.ParseVotingType(Type),
                MaxSelections,
                AllowEmpty,
                EnumMapping.ParseThreshold(Threshold),
                ThresholdPercent,
                EnumMapping.ParseThresholdBase(ThresholdBase),
                AbstainCountsInBase,
                etykiety);
        }
        catch (ArgumentException ex)
        {
            Blad = ex.Message;
            return Page();
        }

        return RedirectToPage("Votings");
    }
}
