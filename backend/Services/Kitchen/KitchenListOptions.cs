namespace KasseAPI_Final.Services.Kitchen;

/// <summary>
/// POS kitchen list window. Bound from configuration section <see cref="SectionName"/>.
/// </summary>
public sealed class KitchenListOptions
{
    public const string SectionName = "Kitchen";
    public const int DefaultListWindowDays = 7;
    public const int MinListWindowDays = 1;
    public const int MaxListWindowDays = 90;

    /// <summary>Only POS kitchen list rows created within this many days are returned. Default 7.</summary>
    public int ListWindowDays { get; set; } = DefaultListWindowDays;
}
