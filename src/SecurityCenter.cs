namespace PulseCheck;

/// <summary>
/// What Windows Security Center knows about the protection products installed (Defender, Norton, McAfee...). When another
/// antivirus or firewall is the active one, Windows Defender and its firewall step aside, and that is not a problem.
/// </summary>
public static class SecurityCenter
{
    /// <summary>The "on" nibble of the product state (0x1000 = on, 0x2000 = snoozed, 0 = off).</summary>
    public static bool IsOn(uint productState) => ((productState >> 12) & 0xF) == 1;

    /// <summary>The "signatures" nibble: 0 = up to date, 1 = out of date.</summary>
    public static bool IsUpToDate(uint productState) => ((productState >> 4) & 0xF) == 0;

    public static bool IsMicrosoft(string name) => name.Contains("Defender", StringComparison.OrdinalIgnoreCase) || name.Equals("Windows Firewall", StringComparison.OrdinalIgnoreCase);

    public static List<(string name, uint state)> Products(string wmiClass)
    {
        var list = new List<(string, uint)>();
        foreach (var o in Wmi.Q($"SELECT displayName,productState FROM {wmiClass}", @"root\SecurityCenter2"))
        {
            var name = Wmi.G<string>(o, "displayName");
            if (!string.IsNullOrWhiteSpace(name)) list.Add((name.Trim(), Wmi.G<uint>(o, "productState")));
        }
        return list;
    }

    /// <summary>Third-party products that are switched on.</summary>
    public static List<(string name, uint state)> ActiveOthers(IEnumerable<(string name, uint state)> all) =>
        all.Where(p => !IsMicrosoft(p.name) && IsOn(p.state)).ToList();
}
