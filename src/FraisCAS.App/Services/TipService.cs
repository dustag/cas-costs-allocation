#if ANDROID || IOS
using Plugin.InAppBilling;
#endif

namespace FraisCAS.Services;

/// <summary>Outcome of a tip purchase.</summary>
public enum TipResult
{
    /// <summary>The tip was paid.</summary>
    Thanks,

    /// <summary>The user closed the store sheet without paying.</summary>
    Cancelled,

    /// <summary>The payment is waiting for an action outside the app (e.g. a parent's approval, a bank transfer).</summary>
    Pending,

    /// <summary>The store cannot sell the tip on this device (no store account, product not configured, offline).</summary>
    Unavailable,
}

/// <summary>A tip offered in the store, with its price in the user's currency.</summary>
/// <param name="ProductId">The product id, the same in Google Play and App Store Connect.</param>
/// <param name="Price">The price formatted by the store (e.g. "CHF 2.00"), or null while it is not known.</param>
public sealed record TipProduct(string ProductId, string? Price);

/// <summary>
/// Tips to the developer, to help pay the store fees, through the stores' in-app purchase. Google Play and the App
/// Store only accept money for a developer inside an app through their own billing (Play payments policy, App
/// Review Guidelines 3.1.1), so the GitHub Sponsors link is kept for Windows only.
/// </summary>
/// <remarks>
/// The tips are consumable products that unlock nothing: each one can be bought again. They must be created with
/// these ids, as consumables, in the Play Console and in App Store Connect.
/// </remarks>
public sealed class TipService
{
    /// <summary>Product id of the small tip (a coffee).</summary>
    public const string Small = "tip_small";

    /// <summary>Product id of the medium tip (a meal).</summary>
    public const string Medium = "tip_medium";

    /// <summary>Product id of the large tip (a night in a hut).</summary>
    public const string Large = "tip_large";

    /// <summary>The tips, from the smallest to the largest.</summary>
    public static readonly string[] ProductIds = [Small, Medium, Large];

    /// <summary>Whether tips go through the store on this platform (Android and iOS); elsewhere, GitHub Sponsors.</summary>
    public static bool IsSupported =>
        DeviceInfo.Current.Platform == DevicePlatform.Android || DeviceInfo.Current.Platform == DevicePlatform.iOS;

    /// <summary>Gets the tips the store sells, with their prices.</summary>
    /// <returns>
    /// The tips in <see cref="ProductIds"/> order, only those the store knows: none while the products are not
    /// created in the store yet, when the device has no store account, or offline.
    /// </returns>
    public async Task<IReadOnlyList<TipProduct>> GetProductsAsync()
    {
        var prices = new Dictionary<string, string>();
#if ANDROID || IOS
        var billing = CrossInAppBilling.Current;
        try
        {
            if (await billing.ConnectAsync())
            {
                foreach (var product in await billing.GetProductInfoAsync(ItemType.InAppPurchaseConsumable, ProductIds))
                    prices[product.ProductId] = product.LocalizedPrice;
            }
        }
        catch (Exception)
        {
            // No store answer: no tip is offered (the store would refuse to sell it anyway).
        }
        finally
        {
            await DisconnectAsync(billing);
        }
#else
        await Task.CompletedTask;
#endif
        return ProductIds.Where(prices.ContainsKey).Select(id => new TipProduct(id, prices[id])).ToList();
    }

    /// <summary>Opens the store sheet to pay a tip, then hands the tip back to the store so it can be bought again.</summary>
    /// <param name="productId">One of <see cref="ProductIds"/>.</param>
    /// <returns>What happened.</returns>
    public async Task<TipResult> BuyAsync(string productId)
    {
#if ANDROID || IOS
        var billing = CrossInAppBilling.Current;
        try
        {
            if (!await billing.ConnectAsync()) return TipResult.Unavailable;

            // A tip paid earlier but not consumed (app closed during the payment) blocks buying it again on
            // Google Play, and Google refunds it after 3 days: consume it first.
            await FinishLeftoversAsync(billing);

            var purchase = await billing.PurchaseAsync(productId, ItemType.InAppPurchaseConsumable);
            if (purchase is null) return TipResult.Cancelled;
            if (purchase.State is PurchaseState.PaymentPending or PurchaseState.Deferred or PurchaseState.Purchasing)
                return TipResult.Pending;
            if (purchase.State is not (PurchaseState.Purchased or PurchaseState.Restored)) return TipResult.Cancelled;

            try
            {
                await FinishAsync(billing, purchase);
            }
            catch (Exception ex)
            {
                // The tip is paid: a failure to hand it back is retried by FinishLeftoversAsync at the next tip.
                MauiProgram.LogCrash(ex);
            }
            return TipResult.Thanks;
        }
        catch (InAppBillingPurchaseException ex) when (ex.PurchaseError == PurchaseError.UserCancelled)
        {
            return TipResult.Cancelled;
        }
        catch (Exception ex)
        {
            // Any other failure (product not created in the store: ArgumentException "… does not exist", store
            // error): tell the user instead of letting the exception close the app.
            MauiProgram.LogCrash(ex);
            return TipResult.Unavailable;
        }
        finally
        {
            await DisconnectAsync(billing);
        }
#else
        await Task.CompletedTask;
        return TipResult.Unavailable;
#endif
    }

#if ANDROID || IOS
    /// <summary>Hands a paid tip back to the store, so that the payment is kept and the tip can be bought again.</summary>
    /// <param name="billing">The connected billing service.</param>
    /// <param name="purchase">The paid tip.</param>
    /// <returns>A task that completes when the store has recorded it.</returns>
    private static async Task FinishAsync(IInAppBilling billing, InAppBillingPurchase purchase)
    {
        if (DeviceInfo.Current.Platform == DevicePlatform.Android)
        {
            // Google Play: consuming also acknowledges the purchase (otherwise refunded after 3 days).
            if (purchase.ConsumptionState != ConsumptionState.Consumed)
                await billing.ConsumePurchaseAsync(purchase.ProductId, purchase.PurchaseToken);
        }
        else
        {
            // App Store: a consumable stays in the payment queue until its transaction is finished.
            await billing.FinalizePurchaseAsync([purchase.TransactionIdentifier]);
        }
    }

    /// <summary>Finishes the tips paid earlier whose purchase was not completed (Google Play only).</summary>
    /// <param name="billing">The connected billing service.</param>
    /// <returns>A task that completes when the leftovers are consumed.</returns>
    private static async Task FinishLeftoversAsync(IInAppBilling billing)
    {
        // The App Store does not list unfinished consumables here; StoreKit hands them over again at the next purchase.
        if (DeviceInfo.Current.Platform != DevicePlatform.Android) return;
        try
        {
            foreach (var purchase in await billing.GetPurchasesAsync(ItemType.InAppPurchaseConsumable))
            {
                if (purchase.State == PurchaseState.Purchased && ProductIds.Contains(purchase.ProductId))
                    await FinishAsync(billing, purchase);
            }
        }
        catch (InAppBillingPurchaseException)
        {
            // Best effort: the purchase below reports a blocking leftover itself.
        }
    }

    /// <summary>Disconnects from the billing service, ignoring a failure (nothing is left to do with it).</summary>
    /// <param name="billing">The billing service.</param>
    /// <returns>A task that completes when disconnected.</returns>
    private static async Task DisconnectAsync(IInAppBilling billing)
    {
        try
        {
            await billing.DisconnectAsync();
        }
        catch (Exception)
        {
            // Disconnecting a service that never connected may throw.
        }
    }
#endif
}
