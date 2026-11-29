using System.Runtime.CompilerServices;
using Windows.Services.Store;

namespace PulseCheck;

/// <summary>The Microsoft Store side of the subscription. Only used inside the Store package.</summary>
static class StoreLicense
{
    /// <summary>True/false from the Store, or null when it cannot be reached.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static async Task<bool?> HasSubscriptionAsync(string token)
    {
        try
        {
            var license = await StoreContext.GetDefault().GetAppLicenseAsync();
            foreach (var kv in license.AddOnLicenses)
                if (kv.Value.InAppOfferToken == token) return kv.Value.IsActive;
            return false;
        }
        catch { return null; }
    }

    /// <summary>Opens the Store purchase window (the free trial starts there). Null when it succeeded, otherwise a short reason.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static async Task<string?> PurchaseAsync(string token, IntPtr window)
    {
        try
        {
            var ctx = StoreContext.GetDefault();
            WinRT.Interop.InitializeWithWindow.Initialize(ctx, window);
            var found = await ctx.GetAssociatedStoreProductsAsync(new[] { "Durable" });
            if (found.ExtendedError != null) return found.ExtendedError.Message;
            foreach (var p in found.Products.Values)
            {
                if (p.InAppOfferToken != token) continue;
                var r = await ctx.RequestPurchaseAsync(p.StoreId);
                return r.Status is StorePurchaseStatus.Succeeded or StorePurchaseStatus.AlreadyPurchased ? null : r.Status.ToString();
            }
            return "subscription not found";
        }
        catch (Exception e) { return e.Message; }
    }
}