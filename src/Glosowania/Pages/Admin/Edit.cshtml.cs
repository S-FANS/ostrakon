using Glosowania.Domain;
using Glosowania.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Admin;

// Zabezpieczone konwencją AuthorizeFolder("/Admin", "Admin") w Program.cs.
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
        var linie = OptionLabels
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .ToList();

        if (string.IsNullOrWhiteSpace(Title))
        {
            Blad = "Podaj tytuł głosowania.";
            return Page();
        }

        var typ = EnumMapping.ParseVotingType(Type);
        var jestListaOsob = typ == VotingType.PersonList;

        if (jestListaOsob && linie.Count < 1)
        {
            Blad = "Podaj co najmniej jedną osobę (po jednej na linię).";
            return Page();
        }
        if (!jestListaOsob && linie.Count < 2)
        {
            Blad = "Podaj co najmniej dwie opcje (po jednej na linię).";
            return Page();
        }

        // Lista osób: każda linia to nazwisko, z którego generujemy TRZY opcje
        // (Za/Przeciw/Wstrzymuję się) — patrz komentarz przy VotingType.PersonList.
        // "Wstrzymuję się" jest zawsze jawnym wyborem, więc pusta karta tu nie ma
        // sensu (AllowEmpty wymuszone na false), a MaxSelections = liczba osób,
        // bo dokładnie tyle zaznaczeń ma docelowo mieć kompletna karta.
        var etykiety = jestListaOsob
            ? linie.SelectMany(kandydat => Enumerable.Range(0, PersonListOptions.Captions.Length)
                .Select(i => PersonListOptions.BudujEtykiete(kandydat, i))).ToList()
            : linie;
        var maxSelections = jestListaOsob ? linie.Count : MaxSelections;
        var allowEmpty = jestListaOsob ? false : AllowEmpty;

        try
        {
            votingService.CreateDraft(
                Title.Trim(),
                string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
                typ,
                maxSelections,
                allowEmpty,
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
