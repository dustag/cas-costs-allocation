using System.Collections.ObjectModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FraisCAS.Core.Models;
using FraisCAS.Core.Services;
using FraisCAS.Services;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.ViewModels;

/// <summary>An expense line of the settlement, ready for display.</summary>
/// <param name="Label">The expense label.</param>
/// <param name="Detail">The computation, payer and split details.</param>
/// <param name="AmountText">The formatted amount.</param>
public sealed record LineItem(string Label, string Detail, string AmountText);

/// <summary>A person's balance, ready for display.</summary>
/// <param name="Name">The person's name.</param>
/// <param name="IsLeader">Whether the person is a leader.</param>
/// <param name="PaidText">The formatted amount advanced.</param>
/// <param name="ShareText">The formatted share, rounded to the section step.</param>
/// <param name="NetText">The formatted net balance, with a "+" sign when positive.</param>
/// <param name="Receives">Whether the person receives money.</param>
/// <param name="Pays">Whether the person must pay.</param>
public sealed record BalanceItem(string Name, bool IsLeader, string PaidText, string ShareText, string NetText, bool Receives, bool Pays);

/// <summary>A transfer, ready for display.</summary>
/// <param name="transfer">The computed transfer.</param>
public sealed class TransferItem(Transfer transfer)
{
    /// <summary>Gets the computed transfer.</summary>
    public Transfer Transfer { get; } = transfer;

    /// <summary>Gets the name of the person who pays.</summary>
    public string FromName => Transfer.From.Name;

    /// <summary>Gets the name of the person who receives.</summary>
    public string ToName => Transfer.To.Name;

    /// <summary>Gets the formatted amount.</summary>
    public string AmountText => Money.Format(Transfer.Amount);

    /// <summary>Gets the full sentence "X pays CHF n to Y" in the current language.</summary>
    public string Text => T("Settlement_TransferLine", FromName, ToName, AmountText);
}

/// <summary>Settlement of a course: expense details, shares, transfers and sending.</summary>
/// <param name="courses">The course store.</param>
/// <param name="share">The service used to capture and send the settlement.</param>
/// <param name="twint">The service used to open TWINT.</param>
public partial class SettlementViewModel(CourseStore courses, ShareService share, TwintService twint)
    : ObservableObject, IQueryAttributable
{
    /// <summary>The course whose settlement is shown.</summary>
    private Course _course = new();

    /// <summary>The last computed settlement.</summary>
    private Settlement? _settlement;

    /// <summary>Gets or sets the "receipt" view to render as an image (provided by the page).</summary>
    public VisualElement? ReceiptView { get; set; }

    /// <summary>Gets the expense lines.</summary>
    public ObservableCollection<LineItem> Lines { get; } = [];

    /// <summary>Gets the balances, leaders first, then by name.</summary>
    public ObservableCollection<BalanceItem> Balances { get; } = [];

    /// <summary>Gets the transfers to make.</summary>
    public ObservableCollection<TransferItem> Transfers { get; } = [];

    /// <summary>Gets the shared expenses (meals, café…), outside the course costs.</summary>
    public ObservableCollection<LineItem> SharedLines { get; } = [];

    /// <summary>
    /// Gets the transfers of the shared expenses made directly between people, when the course costs go through the
    /// main leader; empty otherwise (they are then part of <see cref="Transfers"/>).
    /// </summary>
    public ObservableCollection<TransferItem> SharedTransfers { get; } = [];

    /// <summary>Gets every transfer to make, for the TWINT buttons: <see cref="Transfers"/> then <see cref="SharedTransfers"/>.</summary>
    public ObservableCollection<TransferItem> AllTransfers { get; } = [];

    /// <summary>Whether the course has shared expenses.</summary>
    [ObservableProperty] private bool hasShared;

    /// <summary>Formatted total of the shared expenses.</summary>
    [ObservableProperty] private string sharedTotalText = "";

    /// <summary>Whether the shared expenses have their own transfers, directly between people.</summary>
    [ObservableProperty] private bool hasSharedTransfers;

    /// <summary>Gets the lines of the claim to the section (DropTour headings), when the section reimburses the leaders.</summary>
    public ObservableCollection<LineItem> ClaimLines { get; } = [];

    /// <summary>Gets what remains to do after the claim: who pays whom (section, main leader, deputies).</summary>
    public ObservableCollection<string> ClaimActions { get; } = [];

    /// <summary>
    /// Whether the rows of the balance table put the name on its own line, above the amounts: set by the page when the
    /// screen is too narrow (or the system text too large) to show the name beside the amounts.
    /// </summary>
    [ObservableProperty] private bool compactBalances;

    /// <summary>Whether a claim to the section is shown.</summary>
    [ObservableProperty] private bool hasClaim;

    /// <summary>Formatted total of the claim (negative: the main leader pays the section).</summary>
    [ObservableProperty] private string claimTotalText = "";

    /// <summary>Sentence telling who pays the Casco to the section, when there is no claim; empty otherwise.</summary>
    [ObservableProperty] private string cascoText = "";

    /// <summary>Sentence telling that all payments go through the main leader; empty when transfers are direct.</summary>
    [ObservableProperty] private string throughLeaderText = "";

    /// <summary>Course title (or placeholder).</summary>
    [ObservableProperty] private string courseTitle = "";

    /// <summary>Long date of the course.</summary>
    [ObservableProperty] private string dateText = "";

    /// <summary>Section line.</summary>
    [ObservableProperty] private string sectionText = "";

    /// <summary>Summary of the applied parameters.</summary>
    [ObservableProperty] private string parametersText = "";

    /// <summary>Formatted total.</summary>
    [ObservableProperty] private string totalText = "";

    /// <summary>Number of participants and leaders.</summary>
    [ObservableProperty] private string countsText = "";

    /// <summary>Formatted share of one participant (empty when there is no participant).</summary>
    [ObservableProperty] private string perParticipantText = "";

    /// <summary>Warnings, one per line.</summary>
    [ObservableProperty] private string warningText = "";

    /// <summary>Whether there is at least one warning.</summary>
    [ObservableProperty] private bool hasWarning;

    /// <summary>Whether there is at least one transfer.</summary>
    [ObservableProperty] private bool hasTransfers;

    /// <summary>Whether a capture/sharing operation is running (prevents double taps).</summary>
    [ObservableProperty] private bool isBusy;

    /// <summary>Gets the "generated on" footer with today's date.</summary>
    public string GeneratedText => T("Settlement_Generated", DateTime.Now.ToString("d.M.yyyy", Instance.Culture));

    /// <summary>Receives the Shell navigation parameters and builds the settlement of the course given by "id".</summary>
    /// <param name="query">The navigation query parameters.</param>
    /// <remarks>async void is required by the <see cref="IQueryAttributable"/> signature.</remarks>
    public async void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        try
        {
            if (query.TryGetValue("id", out var raw) && Guid.TryParse(raw?.ToString(), out var id)
                && await courses.GetAsync(id) is { } course)
            {
                _course = course;
                Build();
            }
        }
        catch (Exception ex)
        {
            MauiProgram.LogCrash(ex); // async void: a storage error must not close the app
        }
    }

    /// <summary>Computes the settlement and fills all display properties and collections.</summary>
    private void Build()
    {
        var c = _course;
        var p = c.Parameters;
        var s = _settlement = SettlementCalculator.Compute(c);

        CourseTitle = string.IsNullOrWhiteSpace(c.Title) ? T("Course_Untitled") : c.Title;
        DateText = CourseTimeline.FormatDates(c, Instance.Culture, oneDayFormat: "D");
        SectionText = T("Settlement_Section", c.SectionName);
        ParametersText = ParameterTexts.Summary(p);
        TotalText = Money.Format(s.Total);
        CountsText = T("Settlement_Counts", s.ParticipantCount, s.LeaderCount);

        PerParticipantText = ParameterTexts.PerParticipant(s, p.RoundingStep);

        Lines.Clear();
        foreach (var line in s.Lines)
            Lines.Add(new LineItem(LineLabel(line), LineDetail(line, p), Money.Format(line.Amount)));

        SharedLines.Clear();
        foreach (var line in s.SharedLines)
        {
            var payer = line.Payer is null ? T("Settlement_NoPayer") : T("Settlement_PaidBy", line.Payer.Name);
            SharedLines.Add(new LineItem(string.IsNullOrWhiteSpace(line.Expense.Label) ? "?" : line.Expense.Label,
                $"{payer} · {T("Settlement_SplitEveryone", line.Members.Count)}", Money.Format(line.Amount)));
        }
        HasShared = SharedLines.Count > 0;
        SharedTotalText = Money.Format(s.SharedTotal);

        Balances.Clear();
        foreach (var b in s.Balances.OrderByDescending(b => b.Person.IsLeader).ThenBy(b => b.Person.Name))
        {
            // Displayed shares and balances are rounded to the section step, like the transfers. The shared expenses
            // are included, so that each row still adds up (advanced − share = balance).
            var net = Money.Round(b.Net, p.RoundingStep);
            Balances.Add(new BalanceItem(
                b.Person.Name, b.Person.IsLeader,
                Money.FormatNumber(b.Paid + b.SharedPaid),
                Money.FormatNumber(Money.Round(b.Share + b.SharedShare, p.RoundingStep)),
                (net > 0 ? "+" : "") + Money.FormatNumber(net),
                net > 0, net < 0));
        }

        Transfers.Clear();
        foreach (var t in s.Transfers) Transfers.Add(new TransferItem(t));
        SharedTransfers.Clear();
        foreach (var t in s.SharedTransfers) SharedTransfers.Add(new TransferItem(t));
        AllTransfers.Clear();
        foreach (var t in Transfers.Concat(SharedTransfers)) AllTransfers.Add(t);
        HasSharedTransfers = SharedTransfers.Count > 0;
        HasTransfers = AllTransfers.Count > 0;
        ThroughLeaderText = s.PaymentsThroughLeader && Transfers.Count > 0 && s.MainLeader is not null
            ? T("Settlement_ThroughLeader", s.MainLeader.Name)
            : "";

        BuildClaim(s.Claim, p);
        // Without a claim to the section, the Casco collected by the main leader is paid to the section separately.
        CascoText = s.Claim is null && s.Casco > 0 && s.MainLeader is not null
            ? T("Settlement_CascoToSection", s.MainLeader.Name, Money.Format(s.Casco))
            : "";

        var warnings = s.Warnings.Select(w => T("Warning_" + w)).ToList();
        WarningText = string.Join("\n", warnings);
        HasWarning = warnings.Count > 0;
        OnPropertyChanged(nameof(GeneratedText));
    }

    /// <summary>
    /// Fills the claim to the section, laid out like the "Coûts" form of the DropTour course report
    /// (Neuchâtel art. 8): leaders' costs per heading, minus the Casco and contributions collected.
    /// </summary>
    /// <param name="claim">The claim, or null when the section does not reimburse the leaders.</param>
    /// <param name="p">The cost parameters of the course.</param>
    private void BuildClaim(SectionClaim? claim, CostParameters p)
    {
        ClaimLines.Clear();
        ClaimActions.Clear();
        HasClaim = claim is not null;
        if (claim is null) return;

        // One line per DropTour heading, with the amount of each leader in the detail; empty headings are left out.
        void AddHeading(string label, Func<LeaderClaim, decimal> amount, string? note = null)
        {
            var total = claim.Leaders.Sum(amount);
            if (total == 0) return;
            var perLeader = string.Join(" · ", claim.Leaders.Where(l => amount(l) != 0)
                .Select(l => $"{l.Leader.Name} {Money.FormatNumber(Math.Round(amount(l), 2))}"));
            ClaimLines.Add(new LineItem(label, note is null ? perLeader : $"{perLeader} · {note}", Money.Format(Math.Round(total, 2))));
        }
        AddHeading(T("Claim_Train"), l => l.PublicTransport);
        AddHeading(T("Claim_Lifts"), l => l.Lifts);
        AddHeading(T("Claim_Car"), l => l.Car);
        AddHeading(T("Claim_Overnight"), l => l.Overnight,
            claim.Leaders.Any(l => l.OvernightCapped) ? T("Claim_OvernightCapped", Money.Format(p.MaxOvernightPerPerson)) : null);
        if (claim.Casco > 0)
            ClaimLines.Add(new LineItem(T("Claim_Casco"), "", Money.Format(-claim.Casco)));
        if (claim.Contributions > 0)
            ClaimLines.Add(new LineItem(T("Claim_Contributions"), "", Money.Format(-claim.Contributions)));

        // The balance and the payments are rounded to the section step, like the transfers.
        var balance = Money.Round(claim.Balance, p.RoundingStep);
        ClaimTotalText = Money.Format(balance);
        var main = claim.MainLeader.Name;
        if (balance > 0) ClaimActions.Add(T("Claim_SectionPays", main, Money.Format(balance)));
        else if (balance < 0) ClaimActions.Add(T("Claim_LeaderPays", main, Money.Format(-balance), CourseTitle));
        // Art. 8d: only the main leader is reimbursed by the section; they pay the deputies their share.
        foreach (var deputy in claim.Leaders.Where(l => l.Leader != claim.MainLeader))
        {
            var amount = Money.Round(deputy.Total, p.RoundingStep);
            if (amount > 0) ClaimActions.Add(T("Claim_Payout", main, deputy.Leader.Name, Money.Format(amount)));
        }
    }

    /// <summary>Builds the label of an expense line: kind and place/route/guide, or the free label.</summary>
    /// <param name="line">The settlement line.</param>
    /// <returns>The label to display.</returns>
    private static string LineLabel(SettlementLine line) => line.Expense switch
    {
        CarExpense => T("Expense_CarOf", line.Payer?.Name ?? "?"),
        LeaderOvernightExpense o when !string.IsNullOrWhiteSpace(o.Place) => $"{T("Kind_LeaderOvernight")} – {o.Place}",
        LeaderPublicTransportExpense t when !string.IsNullOrWhiteSpace(t.Route) => $"{T("Kind_LeaderPublicTransport")} – {t.Route}",
        LeaderLiftExpense l when !string.IsNullOrWhiteSpace(l.Place) => $"{T("Kind_LeaderLift")} – {l.Place}",
        GuideExpense g when !string.IsNullOrWhiteSpace(g.GuideName) => $"{T("Kind_Guide")} – {g.GuideName}",
        OtherExpense x when !string.IsNullOrWhiteSpace(x.Label) => x.Label,
        _ => ExpenseItemViewModel.KindName(line.Expense.Kind),
    };

    /// <summary>Builds the detail of an expense line: computation (cars and overnight stays), payer and split.</summary>
    /// <param name="line">The settlement line.</param>
    /// <param name="p">The cost parameters of the course.</param>
    /// <returns>The parts joined with " · ".</returns>
    private static string LineDetail(SettlementLine line, CostParameters p)
    {
        var calc = line.Expense switch
        {
            CarExpense c => T("Expense_CarDetail", c.Kilometers.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), Money.FormatNumber(p.RatePerKm))
                            + (c.Extras > 0 ? " + " + Money.FormatNumber(c.Extras) : ""),
            LeaderOvernightExpense o => T("Expense_OvernightDetail", o.Nights, Money.FormatNumber(o.EffectivePricePerNight(p)))
                                        + (o.IsCapped(p) ? " " + T("Expense_Capped", Money.FormatNumber(p.MaxOvernightPerNight)) : ""),
            ContributionExpense c => T("Settlement_ContributionDetail", Money.FormatNumber(c.PerDay), c.Days, c.Participants),
            CascoExpense c => T("Settlement_CascoDetail", Money.FormatNumber(c.PerPerson), c.People),
            _ => null,
        };
        var payer = line.Payer is null ? T("Settlement_NoPayer") : T("Settlement_PaidBy", line.Payer.Name);
        var split = line.IndependentCount > 0
            // Car split per head among the people travelling together; those who came by their own means only
            // pay part of the leaders' share (or nothing when leaders pay their own share).
            ? T(line.Group == SplitGroup.Everyone || !p.AutonomousShareLeadersCarCosts
                    ? "Settlement_SplitTravellersEveryone" : "Settlement_SplitTravellers",
                line.GroupSize, line.IndependentCount)
            : T(line.Group == SplitGroup.Everyone ? "Settlement_SplitEveryone" : "Settlement_SplitParticipants", line.GroupSize);
        return string.Join(" · ", new[] { calc, payer, split }.Where(x => x is not null));
    }

    /// <summary>Builds the text version of the settlement (WhatsApp, SMS, e-mail body).</summary>
    /// <returns>The settlement as plain text; "*…*" makes the title bold in WhatsApp.</returns>
    public string BuildText()
    {
        // French typography puts a space before a colon.
        var colon = Instance.Culture.TwoLetterISOLanguageName == "fr" ? " : " : ": ";
        var sb = new StringBuilder();
        sb.AppendLine($"*{CourseTitle}* – {DateText}");
        sb.AppendLine(SectionText);
        sb.AppendLine();
        foreach (var l in Lines) sb.AppendLine($"• {l.Label}{colon}{l.AmountText}");
        sb.AppendLine($"{T("Settlement_Total")}{colon}{TotalText}");
        if (!string.IsNullOrEmpty(PerParticipantText)) sb.AppendLine(PerParticipantText);
        if (SharedLines.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(T("Settlement_Shared") + colon.TrimEnd());
            foreach (var l in SharedLines) sb.AppendLine($"• {l.Label}{colon}{l.AmountText}");
            sb.AppendLine($"{T("Settlement_SharedTotal")}{colon}{SharedTotalText}");
        }
        if (AllTransfers.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(T("Settlement_Transfers") + colon.TrimEnd());
            if (!string.IsNullOrEmpty(ThroughLeaderText)) sb.AppendLine(ThroughLeaderText);
            foreach (var t in Transfers) sb.AppendLine("→ " + t.Text);
            if (SharedTransfers.Count > 0)
            {
                sb.AppendLine(T("Settlement_SharedTransfers"));
                foreach (var t in SharedTransfers) sb.AppendLine("→ " + t.Text);
            }
        }
        if (!string.IsNullOrEmpty(CascoText))
        {
            sb.AppendLine();
            sb.AppendLine(CascoText);
        }
        if (HasClaim)
        {
            sb.AppendLine();
            sb.AppendLine(T("Claim_Heading") + colon.TrimEnd());
            foreach (var l in ClaimLines) sb.AppendLine($"• {l.Label}{colon}{l.AmountText}");
            sb.AppendLine($"{T("Claim_Total")}{colon}{ClaimTotalText}");
            foreach (var a in ClaimActions) sb.AppendLine("→ " + a);
        }
        sb.AppendLine();
        sb.AppendLine(T("Settlement_Footer"));
        return sb.ToString();
    }

    /// <summary>Gets the image file name: prefix, course title and ISO date.</summary>
    private string FileName => $"{T("Settlement_FilePrefix")} {CourseTitle} {_course.Date:yyyy-MM-dd}";

    /// <summary>Renders the receipt view as a PNG; shows an alert if the capture fails.</summary>
    /// <returns>The path of the image, or null if there is no receipt view or the capture failed.</returns>
    private async Task<string?> CaptureAsync()
    {
        if (ReceiptView is null) return null;
        try
        {
            return await share.CaptureAsync(ReceiptView, FileName);
        }
        catch (Exception)
        {
            await Dialogs.AlertAsync(T("Settlement_Share"), T("Settlement_CaptureFailed"));
            return null;
        }
    }

    /// <summary>Shares the settlement as an image through the system share sheet.</summary>
    /// <returns>A task that completes when the share sheet is closed.</returns>
    [RelayCommand]
    private async Task ShareImageAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            if (await CaptureAsync() is { } path) await share.ShareFileAsync(path, CourseTitle);
        }
        finally { IsBusy = false; }
    }

    /// <summary>Opens an e-mail to all people with an e-mail address, with the text and the image attached.</summary>
    /// <returns>A task that completes when the composer is opened or an alert has been shown.</returns>
    [RelayCommand]
    private async Task EmailAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var path = await CaptureAsync();
            var to = _course.People.Select(p => p.Email ?? "");
            if (!await share.EmailAsync($"{T("Settlement_Title")} – {CourseTitle}", BuildText(), to, path))
                await Dialogs.AlertAsync(T("Settlement_Email"), T("Settlement_EmailUnavailable"));
        }
        finally { IsBusy = false; }
    }

    /// <summary>Sends the text through WhatsApp, falling back to the share sheet if WhatsApp cannot be opened.</summary>
    /// <returns>A task that completes when WhatsApp or the share sheet is opened.</returns>
    [RelayCommand]
    private async Task WhatsAppAsync()
    {
        if (!await share.WhatsAppTextAsync(BuildText()))
            await share.ShareTextAsync(BuildText(), CourseTitle);
    }

    /// <summary>Sends the text by SMS to all people with a phone number, falling back to the share sheet.</summary>
    /// <returns>A task that completes when the composer or the share sheet is opened.</returns>
    [RelayCommand]
    private async Task SmsAsync()
    {
        var phones = _course.People.Select(p => p.Phone ?? "");
        if (!await share.SmsAsync(BuildText(), phones))
            await share.ShareTextAsync(BuildText(), CourseTitle);
    }

    /// <summary>Sends (or requests) the amount of a transfer with TWINT, after explaining the steps.</summary>
    /// <param name="item">The transfer concerned.</param>
    /// <returns>A task that completes when TWINT is opened or the user cancelled.</returns>
    [RelayCommand]
    private async Task TwintAsync(TransferItem item)
    {
        var t = item.Transfer;
        // TWINT cannot be prefilled (no P2P API): show the amount and the phone numbers to use.
        var message = T("Twint_Instructions", item.AmountText, item.FromName, item.ToName)
                      + (string.IsNullOrWhiteSpace(t.To.Phone) ? "" : "\n" + T("Twint_Phone", item.ToName, t.To.Phone))
                      + (string.IsNullOrWhiteSpace(t.From.Phone) ? "" : "\n" + T("Twint_Phone", item.FromName, t.From.Phone));

        if (!await Dialogs.ConfirmAsync("TWINT", message, T("Twint_Open")))
            return;

        // Several TWINT apps may be installed (generic app + banks' apps): let the user pick one.
        var apps = twint.FindApps();
        var app = apps.FirstOrDefault();
        if (apps.Count > 1)
        {
            // Names are made unique so that the chosen button maps back to a single app.
            var names = apps.Select(a => apps.Count(b => b.Name == a.Name) > 1 ? $"{a.Name} ({a.Id})" : a.Name).ToArray();
            var choice = await Dialogs.ChooseAsync(T("Twint_ChooseApp"), null, names);
            if (choice is null) return;
            app = apps[Array.IndexOf(names, choice)];
        }

        if (!await twint.PrepareAndOpenAsync(t.Amount, app))
            await Dialogs.AlertAsync("TWINT", T("Twint_NotInstalled"));
    }

    /// <summary>Goes back to the course edit page.</summary>
    /// <returns>A task that completes when the navigation is done.</returns>
    [RelayCommand]
    private Task EditAsync() => Shell.Current.GoToAsync("..");
}
