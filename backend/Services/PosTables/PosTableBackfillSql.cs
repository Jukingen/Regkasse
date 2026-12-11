namespace KasseAPI_Final.Services.PosTables;

/// <summary>
/// One-shot SQL applied by <c>BackfillPosTablesFromPosChrome</c>.
/// Rules match <see cref="PosTableBackfillPlanner"/>: no <c>posChrome</c> object means no rows;
/// missing or non-integer <c>tableCount</c> inside <c>posChrome</c> defaults to 10, clamped to 1..50.
/// </summary>
public static class PosTableBackfillSql
{
    public const string InsertMissing = """
        INSERT INTO pos_tables (
            id, tenant_id, number, name, x, y, width, height, is_active, created_at, updated_at)
        SELECT
            gen_random_uuid(),
            o.tenant_id,
            n.num,
            CASE
                WHEN length(btrim(coalesce(
                    o.overrides_json #>> ARRAY['posChrome', 'tableNames', (n.num - 1)::text],
                    ''))) = 0 THEN NULL
                ELSE left(btrim(o.overrides_json #>> ARRAY['posChrome', 'tableNames', (n.num - 1)::text]), 64)
            END,
            ((n.num - 1) % 5) * 140,
            ((n.num - 1) / 5) * 100,
            120,
            80,
            true,
            now(),
            now()
        FROM tenant_vertical_overrides o
        CROSS JOIN LATERAL (
            SELECT LEAST(GREATEST(
                COALESCE(
                    CASE
                        WHEN (o.overrides_json #>> '{posChrome,tableCount}') ~ '^[0-9]+$'
                            THEN (o.overrides_json #>> '{posChrome,tableCount}')::int
                        ELSE NULL
                    END,
                    10),
                1), 50) AS cnt
        ) c
        CROSS JOIN LATERAL generate_series(1, c.cnt) AS n(num)
        WHERE jsonb_typeof(o.overrides_json -> 'posChrome') = 'object'
          AND NOT EXISTS (
              SELECT 1
              FROM pos_tables p
              WHERE p.tenant_id = o.tenant_id
                AND p.number = n.num
          );
        """;

    public const string DeleteAll = """
        DELETE FROM pos_tables;
        """;
}
