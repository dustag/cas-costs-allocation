namespace FraisCAS.Controls;

/// <summary>The text size chosen in the system accessibility settings.</summary>
/// <remarks>
/// MAUI scales the text of labels and buttons by this factor, but not the fixed sizes of the layout: a column sized
/// for an amount at the default text size becomes too narrow with a larger text, and the amount is cut. Such sizes are
/// multiplied by <see cref="Factor"/>.
/// </remarks>
public static class FontScale
{
    /// <summary>Gets the system text scale (1 = default size, 1.3 = 130 %), never below 1.</summary>
    public static double Factor
    {
        get
        {
#if ANDROID
            var scale = (double)(Android.App.Application.Context.Resources?.Configuration?.FontScale ?? 1f);
#elif IOS || MACCATALYST
            // Dynamic Type: how much the body text grows compared with its default size.
            var scale = (double)UIKit.UIFontMetrics.DefaultMetrics.GetScaledValue(1);
#elif WINDOWS
            var scale = new Windows.UI.ViewManagement.UISettings().TextScaleFactor;
#else
            var scale = 1.0;
#endif
            // A smaller system text would make the columns narrower than the design: keep the design sizes.
            return Math.Max(1, scale);
        }
    }
}
