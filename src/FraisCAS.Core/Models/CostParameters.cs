namespace FraisCAS.Core.Models;

/// <summary>
/// Paramètres de défraiement d'une section (programme annuel des courses).
/// Une copie est conservée dans chaque course, pour que modifier la section
/// ne change pas les décomptes déjà établis.
/// </summary>
public sealed class CostParameters
{
    /// <summary>Indemnité kilométrique en CHF/km (voiture).</summary>
    public decimal RatePerKm { get; set; } = 0.50m;

    /// <summary>Plafond des frais de nuitée des chefs, en CHF par nuit. 0 = pas de plafond.</summary>
    public decimal MaxOvernightPerNight { get; set; }

    /// <summary>
    /// false (défaut, art. 8.3) : la part de transport des chefs est répartie entre les participants.
    /// true : les chefs paient aussi leur part des frais de voiture.
    /// </summary>
    public bool LeadersShareCarCosts { get; set; }

    /// <summary>true : les chefs paient aussi leur part des frais de guide.</summary>
    public bool LeadersShareGuideCosts { get; set; }

    /// <summary>Arrondi des montants à verser, en CHF (0.05 = 5 centimes). 0 = pas d'arrondi.</summary>
    public decimal RoundingStep { get; set; } = 0.05m;

    public CostParameters Clone() => (CostParameters)MemberwiseClone();
}
