using System.Collections.ObjectModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FraisCAS.Core.Models;
using FraisCAS.Core.Services;
using FraisCAS.Services;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.ViewModels;

public sealed record LineItem(string Label, string Detail, string AmountText);

public sealed record BalanceItem(string Name, bool IsLeader, string PaidText, string ShareText, string NetText, bool Receives, bool Pays);

public sealed class TransferItem(Transfer transfer)
{
    public Transfer Transfer { get; } = transfer;
    public string FromName => Transfer.From.Name;
    public string ToName => Transfer.To.Name;
    public string AmountText => Money.Format(Transfer.Amount);
    public string Text => T("Settlement_TransferLine", FromName, ToName, AmountText);
}

/// <summary>Décompte d'une course : détail des frais, parts, virements et envoi.</summary>
public partial class SettlementViewModel(CourseStore courses, ShareService share, TwintService twint)
    : ObservableObject, IQueryAttributable
{
    private Course _course = new();
    private Settlement? _settlement;

    /// <summary>Vue « reçu » à transformer en image (fournie par la page).</summary>
    public VisualElement? ReceiptView { get; set; }

    public ObservableCollection<LineItem> Lines { get; } = [];
    public ObservableCollection<BalanceItem> Balances { get; } = [];
    public ObservableCollection<TransferItem> Transfers { get; } = [];

    [ObservableProperty] private string courseTitle = "";
    [ObservableProperty] private string dateText = "";
    [ObservableProperty] private string sectionText = "";
    [ObservableProperty] private string parametersText = "";
    [ObservableProperty] private string totalText = "";
    [ObservableProperty] private string countsText = "";
    [ObservableProperty] private string perParticipantText = "";
    [ObservableProperty] private string warningText = "";
    [ObservableProperty] private bool hasWarning;
    [ObservableProperty] private bool hasTransfers;
    [ObservableProperty] private bool isBusy;

    public string GeneratedText => T("Settlement_Generated", DateTime.Now.ToString("d.M.yyyy", Instance.Culture));

    public async void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("id", out var raw) && Guid.TryParse(raw?.ToString(), out var id)
            && await courses.GetAsync(id) is { } course)
        {
            _course = course;
            Build();
        }
    }

    private void Build()
    {
        var c = _course;
        var p = c.Parameters;
        var s = _settlement = SettlementCalculator.Compute(c);

        CourseTitle = string.IsNullOrWhiteSpace(c.Title) ? T("Course_Untitled") : c.Title;
        DateText = c.Date.ToString("D", Instance.Culture);
        SectionText = T("Settlement_Section", c.SectionName);
        ParametersText = T("Course_ParametersSummary", Money.FormatNumber(p.RatePerKm),
            p.MaxOvernightPerNight > 0 ? Money.FormatNumber(p.MaxOvernightPerNight) : T("Common_NoLimit"));
        TotalText = Money.Format(s.Total);
        CountsText = T("Settlement_Counts", s.ParticipantCount, s.LeaderCount);

        var participantShare = s.Balances.Where(b => !b.Person.IsLeader).Select(b => b.Share).DefaultIfEmpty(0).Max();
        PerParticipantText = s.ParticipantCount > 0
            ? T("Course_PerParticipant", Money.Format(Money.Round(participantShare, p.RoundingStep)))
            : "";

        Lines.Clear();
        foreach (var line in s.Lines)
            Lines.Add(new LineItem(LineLabel(line), LineDetail(line, p), Money.Format(line.Amount)));

        Balances.Clear();
        foreach (var b in s.Balances.OrderByDescending(b => b.Person.IsLeader).ThenBy(b => b.Person.Name))
        {
            var net = Money.Round(b.Net, p.RoundingStep);
            Balances.Add(new BalanceItem(
                b.Person.Name, b.Person.IsLeader,
                Money.FormatNumber(b.Paid),
                Money.FormatNumber(Money.Round(b.Share, p.RoundingStep)),
                (net > 0 ? "+" : "") + Money.FormatNumber(net),
                net > 0, net < 0));
        }

        Transfers.Clear();
        foreach (var t in s.Transfers) Transfers.Add(new TransferItem(t));
        HasTransfers = Transfers.Count > 0;

        var warnings = s.Warnings.Select(w => T("Warning_" + w)).ToList();
        WarningText = string.Join("\n", warnings);
        HasWarning = warnings.Count > 0;
        OnPropertyChanged(nameof(GeneratedText));
    }

    private static string LineLabel(SettlementLine line) => line.Expense switch
    {
        CarExpense => T("Expense_CarOf", line.Payer?.Name ?? "?"),
        LeaderOvernightExpense o when !string.IsNullOrWhiteSpace(o.Place) => $"{T("Kind_LeaderOvernight")} – {o.Place}",
        LeaderPublicTransportExpense t when !string.IsNullOrWhiteSpace(t.Route) => $"{T("Kind_LeaderPublicTransport")} – {t.Route}",
        GuideExpense g when !string.IsNullOrWhiteSpace(g.GuideName) => $"{T("Kind_Guide")} – {g.GuideName}",
        OtherExpense x when !string.IsNullOrWhiteSpace(x.Label) => x.Label,
        _ => ExpenseItemViewModel.KindName(line.Expense.Kind),
    };

    private static string LineDetail(SettlementLine line, CostParameters p)
    {
        var calc = line.Expense switch
        {
            CarExpense c => T("Expense_CarDetail", c.Kilometers.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), Money.FormatNumber(p.RatePerKm))
                            + (c.Extras > 0 ? " + " + Money.FormatNumber(c.Extras) : ""),
            LeaderOvernightExpense o => T("Expense_OvernightDetail", o.Nights, Money.FormatNumber(o.EffectivePricePerNight(p)))
                                        + (o.IsCapped(p) ? " " + T("Expense_Capped", Money.FormatNumber(p.MaxOvernightPerNight)) : ""),
            _ => null,
        };
        var payer = line.Payer is null ? T("Settlement_NoPayer") : T("Settlement_PaidBy", line.Payer.Name);
        var split = T(line.Group == SplitGroup.Everyone ? "Settlement_SplitEveryone" : "Settlement_SplitParticipants", line.GroupSize);
        return string.Join(" · ", new[] { calc, payer, split }.Where(x => x is not null));
    }

    /// <summary>Version texte du décompte (WhatsApp, SMS, corps de l'e-mail).</summary>
    public string BuildText()
    {
        var colon = Instance.Culture.TwoLetterISOLanguageName == "fr" ? " : " : ": ";
        var sb = new StringBuilder();
        sb.AppendLine($"*{CourseTitle}* – {DateText}");
        sb.AppendLine(SectionText);
        sb.AppendLine();
        foreach (var l in Lines) sb.AppendLine($"• {l.Label}{colon}{l.AmountText}");
        sb.AppendLine($"{T("Settlement_Total")}{colon}{TotalText}");
        if (!string.IsNullOrEmpty(PerParticipantText)) sb.AppendLine(PerParticipantText);
        if (Transfers.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(T("Settlement_Transfers") + colon.TrimEnd());
            foreach (var t in Transfers) sb.AppendLine("→ " + t.Text);
        }
        sb.AppendLine();
        sb.AppendLine(T("Settlement_Footer"));
        return sb.ToString();
    }

    private string FileName => $"{T("Settlement_FilePrefix")} {CourseTitle} {_course.Date:yyyy-MM-dd}";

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

    [RelayCommand]
    private async Task WhatsAppAsync()
    {
        if (!await share.WhatsAppTextAsync(BuildText()))
            await share.ShareTextAsync(BuildText(), CourseTitle);
    }

    [RelayCommand]
    private async Task SmsAsync()
    {
        var phones = _course.People.Select(p => p.Phone ?? "");
        if (!await share.SmsAsync(BuildText(), phones))
            await share.ShareTextAsync(BuildText(), CourseTitle);
    }

    /// <summary>Envoyer (ou demander) le montant d'un virement avec TWINT.</summary>
    [RelayCommand]
    private async Task TwintAsync(TransferItem item)
    {
        var t = item.Transfer;
        var message = T("Twint_Instructions", item.AmountText, item.FromName, item.ToName)
                      + (string.IsNullOrWhiteSpace(t.To.Phone) ? "" : "\n" + T("Twint_Phone", item.ToName, t.To.Phone))
                      + (string.IsNullOrWhiteSpace(t.From.Phone) ? "" : "\n" + T("Twint_Phone", item.FromName, t.From.Phone));

        if (!await Dialogs.ConfirmAsync("TWINT", message, T("Twint_Open")))
            return;

        if (!await twint.PrepareAndOpenAsync(t.Amount))
            await Dialogs.AlertAsync("TWINT", T("Twint_NotInstalled"));
    }

    [RelayCommand]
    private Task EditAsync() => Shell.Current.GoToAsync("..");
}
