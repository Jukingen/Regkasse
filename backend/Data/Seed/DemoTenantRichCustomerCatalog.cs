namespace KasseAPI_Final.Data.Seed;

/// <summary>
/// Realistic German/Austrian customer fixtures for gastronomy demo tenants.
/// Numbers use the <c>DEMO-CUST-</c> prefix so they never collide with vertical-profile
/// numbers from <see cref="DevTenantSeeder.CustomerNumber"/>.
/// </summary>
public static class DemoTenantRichCustomerCatalog
{
    public const string NumberPrefix = "DEMO-CUST-";
    public const string CreatedBy = DevTenantSeeder.CreatedBy;

    public static IReadOnlyList<DemoTenantRichCustomer> Customers { get; } =
    [
        C(1, "Anna Berger", "anna.berger@example.at", "+43 664 1110001", "Mariahilfer Straße 12, 1060 Wien"),
        C(2, "Lukas Hofer", "lukas.hofer@example.at", "+43 664 1110002", "Landstraße 8, 4020 Linz"),
        C(3, "Maria Tisch", "maria.tisch@example.at", "+43 676 2220003", "Getreidegasse 5, 5020 Salzburg"),
        C(4, "Paul Gast", "paul.gast@example.at", "+43 699 3330004", "Anichstraße 14, 6020 Innsbruck"),
        C(5, "Sophie Müller", "sophie.mueller@example.at", "+43 650 4440005", "Herrengasse 3, 8010 Graz"),
        C(6, "Thomas Weber", "thomas.weber@example.at", "+43 664 5550006", "Kärntner Straße 22, 1010 Wien"),
        C(7, "Julia Fischer", "julia.fischer@example.at", "+43 676 6660007", "Am Hof 7, 1010 Wien"),
        C(8, "Michael Wagner", "michael.wagner@example.at", "+43 699 7770008", "Wiener Straße 45, 3100 St. Pölten"),
        C(9, "Laura Schmid", "laura.schmid@example.at", "+43 650 8880009", "Bahnhofstraße 9, 9020 Klagenfurt"),
        C(10, "David Bauer", "david.bauer@example.at", "+43 664 9990010", "Hauptplatz 1, 4400 Steyr"),
        C(11, "Elena Richter", "elena.richter@example.at", "+43 676 1010011", "Schillerstraße 16, 4020 Linz"),
        C(12, "Felix Neumann", "felix.neumann@example.at", "+43 699 1210012", "Neubaugasse 28, 1070 Wien"),
        C(13, "Clara Hoffmann", "clara.hoffmann@example.at", "+43 650 1310013", "Linzer Straße 4, 4600 Wels"),
        C(14, "Jonas Klein", "jonas.klein@example.at", "+43 664 1410014", "Europaplatz 2, 8020 Graz"),
        C(15, "Nina Braun", "nina.braun@example.at", "+43 676 1510015", "Franziskanerplatz 6, 8010 Graz"),
        C(16, "Jonas Wolf", "jonas.wolf@example.at", "+43 699 1610016", "Maximilianstraße 11, 5020 Salzburg"),
        C(17, "Hannah Zimmermann", "hannah.zimmermann@example.at", "+43 650 1710017", "Museumstraße 5, 6020 Innsbruck"),
        C(18, "Leon Krüger", "leon.krueger@example.at", "+43 664 1810018", "Praterstraße 33, 1020 Wien"),
        C(19, "Mia Hartmann", "mia.hartmann@example.at", "+43 676 1910019", "Fleischmarkt 9, 1010 Wien"),
        C(20, "Noah Schäfer", "noah.schaefer@example.at", "+43 699 2020020", "Donau-City-Straße 1, 1220 Wien"),
        C(21, "Emma König", "emma.koenig@example.at", "+43 650 2120021", "Gumpendorfer Straße 55, 1060 Wien"),
        C(22, "Ben Lehmann", "ben.lehmann@example.at", "+43 664 2220022", "Favoritenstraße 100, 1100 Wien"),
        C(23, "Lea Huber", "lea.huber@example.at", "+43 676 2320023", "Meidlinger Hauptstraße 18, 1120 Wien"),
        C(24, "Tim Mayer", "tim.mayer@example.at", "+43 699 2420024", "Hietzinger Hauptstraße 7, 1130 Wien"),
        C(25, "Sara Fuchs", "sara.fuchs@example.at", "+43 650 2520025", "Döblinger Hauptstraße 21, 1190 Wien"),
    ];

    public static string CustomerNumber(int index) =>
        $"{NumberPrefix}{index.ToString().PadLeft(2, '0')}";

    private static DemoTenantRichCustomer C(
        int index,
        string name,
        string email,
        string phone,
        string address) =>
        new(CustomerNumber(index), name, email, phone, address);
}

public sealed record DemoTenantRichCustomer(
    string CustomerNumber,
    string Name,
    string Email,
    string Phone,
    string Address);
