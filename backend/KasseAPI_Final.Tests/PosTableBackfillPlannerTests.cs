using KasseAPI_Final.Services.PosTables;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class PosTableBackfillPlannerTests
{
    [Fact]
    public void Plan_TableCount3_NamesWithNull_InsertsThreeRowsAndNullNameOnThird()
    {
        const string json = """
            {"posChrome":{"tableCount":3,"tableNames":["Terrasse","Bar",null]}}
            """;

        var rows = PosTableBackfillPlanner.Plan(json);

        Assert.Equal(3, rows.Count);
        Assert.Equal(new PosTableBackfillPlanner.Seed(1, "Terrasse", 0, 0, 120, 80), rows[0]);
        Assert.Equal(new PosTableBackfillPlanner.Seed(2, "Bar", 140, 0, 120, 80), rows[1]);
        Assert.Equal(new PosTableBackfillPlanner.Seed(3, null, 280, 0, 120, 80), rows[2]);
    }

    [Fact]
    public void Plan_NoPosChrome_InsertsNothing()
    {
        Assert.Empty(PosTableBackfillPlanner.Plan(null));
        Assert.Empty(PosTableBackfillPlanner.Plan(""));
        Assert.Empty(PosTableBackfillPlanner.Plan("{}"));
        Assert.Empty(PosTableBackfillPlanner.Plan("""{"storno":true}"""));
        Assert.Empty(PosTableBackfillPlanner.Plan("""{"posChrome":null}"""));
    }

    [Fact]
    public void Merge_SecondPass_DoesNotDuplicateNumbers()
    {
        const string json = """
            {"posChrome":{"tableCount":3,"tableNames":["Terrasse","Bar",null]}}
            """;
        var planned = PosTableBackfillPlanner.Plan(json);

        var once = PosTableBackfillPlanner.Merge(Array.Empty<PosTableBackfillPlanner.Seed>(), planned);
        var twice = PosTableBackfillPlanner.Merge(once, planned);

        Assert.Equal(3, once.Count);
        Assert.Equal(3, twice.Count);
        Assert.Equal(once.Select(row => row.Number), twice.Select(row => row.Number));
    }

    [Fact]
    public void InsertSql_SkipsExistingTenantNumber_AndRequiresPosChromeObject()
    {
        Assert.Contains("jsonb_typeof(o.overrides_json -> 'posChrome') = 'object'", PosTableBackfillSql.InsertMissing, StringComparison.Ordinal);
        Assert.Contains("NOT EXISTS", PosTableBackfillSql.InsertMissing, StringComparison.Ordinal);
        Assert.Contains("p.number = n.num", PosTableBackfillSql.InsertMissing, StringComparison.Ordinal);
        Assert.Contains("((n.num - 1) % 5) * 140", PosTableBackfillSql.InsertMissing, StringComparison.Ordinal);
        Assert.Contains("((n.num - 1) / 5) * 100", PosTableBackfillSql.InsertMissing, StringComparison.Ordinal);
    }
}
