namespace PulseCheck;

public enum LicenseState { Allowed, Trial, Subscribed, Locked }

/// <summary>
/// Trial and subscription: 30 days free, then a monthly subscription. The Store package asks the Microsoft Store (which also runs the
/// free trial and the payment); a regular exe counts 30 days from its first launch and then points to the Store.
/// Everything is OFF until <see cref="AddOnToken"/> names a subscription that really exists in Partner Center: turning it on earlier
/// would lock every user out with no way to subscribe.
/// </summary>
public static class Licensing
{
    /// <summary>"Product ID" of the monthly subscription add-on in Partner Center. Empty = no paywall.</summary>
    public const string AddOnToken = "";
    public const int TrialDays = 30;
    public const string StoreProductId = "9NK2C1L1C6BQ";

    /// <summary>Tests and the paywall preview switch the paywall on without a real add-on.</summary>
    public static bool? EnabledOverride { get; set; }
    public static bool Enabled => EnabledOverride ?? AddOnToken.Length > 0;
    public static Func<DateTime> Now { get; set; } = () => DateTime.UtcNow;

    public static int TrialDaysLeft(AppSettings s) =>
        s.TrialStartUtc is DateTime start ? Math.Max(0, (int)Math.Ceiling(TrialDays - (Now() - start).TotalDays)) : TrialDays;

    /// <summary>The state of a regular exe: free for 30 days from its first launch, then locked.</summary>
    public static LicenseState LocalState(AppSettings s)
    {
        if (!Enabled) return LicenseState.Allowed;
        if (s.TrialStartUtc == null) { s.TrialStartUtc = Now(); s.Save(); }
        return TrialDaysLeft(s) > 0 ? LicenseState.Trial : LicenseState.Locked;
    }

    /// <summary>What to do with the answer of the Store: unknown (offline, error) never locks a user out.</summary>
    public static LicenseState FromStore(bool? hasSubscription) => hasSubscription switch
    {
        true => LicenseState.Subscribed,
        false => LicenseState.Locked,
        null => LicenseState.Allowed,
    };

    public static async Task<LicenseState> StateAsync()
    {
        if (!Enabled) return LicenseState.Allowed;
        if (!PackageInfo.IsPackaged) return LocalState(AppSettings.Current);
        return FromStore(await StoreLicense.HasSubscriptionAsync(AddOnToken));
    }
}