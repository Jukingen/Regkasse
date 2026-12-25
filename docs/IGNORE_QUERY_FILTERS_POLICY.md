# IgnoreQueryFilters policy

> When `IgnoreQueryFilters()` is a documented exception, and when it is forbidden.  
> Isolation overview: [`MULTI_TENANT.md`](MULTI_TENANT.md).  
> This file does not change the standing rule text in `.cursor/rules/100-backend.mdc`.

## Standing rule

Tenant-scoped entities implement `ITenantEntity`. `AppDbContext` applies a global query filter from `ICurrentTenantAccessor.TenantId`. With no ambient tenant the filter is fail-closed: tenant-scoped rows are hidden.

- Do **not** use `IgnoreQueryFilters()` on a normal tenant request path.
- Cross-tenant access returns **HTTP 404**, not 403.

Current rule text in `.cursor/rules/100-backend.mdc` says: `NEVER use IgnoreQueryFilters() except for Super Admin operations.` The same wording appears in `.cursor/rules/000-core.mdc` and `AGENTS.md`. This policy documents the actual legitimate exceptions already present in production. It does not relax the standing rule for new call sites.

`AppDbContext.CreateTenantQueryFilter<TEntity>()` is fail-closed (`TenantId != null && e.TenantId == ambient`). Older notes that say the filter is “off” when ambient tenant is unset are stale.

## Inventory (Prompt 29)

Read-only scan of production `IgnoreQueryFilters()` in `backend/**/*.cs` (tests and `Migrations/**` excluded):

| Bucket | Count | Meaning |
|--------|------:|---------|
| Production call sites | **1171** | Comment-only mentions excluded |
| SAFE-BY-PATH | **~1145** | Super Admin, seed, hosted, GDPR, or public slug with immediate `TenantId` re-constraint |
| RISKY | **26** | Normal or public/webhook path without an immediate `TenantId` predicate on that query |
| Real isolation gap | **1** | Fixed in [PR #495](https://github.com/Jukingen/Regkasse/pull/495) |

Most of the 26 RISKY sites are legitimate design exceptions (see below). They are not a license to add new unconstrained reads on POS, FA, payment, or cart paths.

## Allowed categories

Use `IgnoreQueryFilters()` only when the path matches one of these categories **and** the query still cannot return or mutate another tenant’s business data to the caller.

| Category | Why the filter is bypassed | Required re-constraint |
|----------|----------------------------|------------------------|
| Super Admin | Deployment-wide or explicit target-tenant ops | Validate the target tenant exists (404). Re-apply `TenantId` when the op is mandant-scoped |
| Seeders | Startup / demo seed has no request tenant | Seed writes the intended `TenantId` |
| Hosted services | No HTTP request; ambient tenant may be null | Open a scope (`IServiceScopeFactory`). Set ambient tenant per mandant when the job is tenant-scoped |
| GDPR purge / export | Retention and data-rights jobs walk tenant rows | Explicit `tenantId` on every query |
| Public slug | Anonymous storefront / intake has no JWT tenant | Resolve tenant by slug, then `TenantId == tenant.Id` on catalog, settings, products, orders |
| Webhooks | Gateway or marketplace callback has no ambient tenant | Resolve tenant from payment intent, provider token, or external location id, **then** set ambient tenant |
| Public confirm / status | Anonymous checkout or order lookup | Resolve tenant by slug, phone, or payment intent; do not return another tenant’s order |
| Global UUID uniqueness | Id or register UUID already identifies one row | Prefer adding `TenantId` when the ambient tenant is known |
| Label / display lookup | Names for rows already loaded under a filter or `CanView` | Ids must come from a prior tenant-scoped or permission-checked query |
| Global ticket numbering | Sequence is deployment-wide | Return only the next number, never another tenant’s ticket body |

## Forbidden

- POS, FA, payment, or cart request path that reads or writes tenant-scoped rows with `IgnoreQueryFilters()` and **no** `TenantId` (or equivalent ambient) re-constraint.
- Using a foreign cash register (or other foreign key) to evaluate **another tenant’s** limits, queue counts, or activity feed.
- Inserting a tenant-scoped row whose `CashRegisterId` (or similar) belongs to a different tenant than the stamped `TenantId`.
- Treating “the later payment gate will 404” as isolation. Coverage writes, limit checks, and inserts happen before that gate.

## Review checklist

Before adding or “fixing” an `IgnoreQueryFilters()` call:

1. Is ambient tenant set on this path? If yes, prefer the global filter.
2. Is `TenantId` (or an equivalent tenant key) re-applied on the same query?
3. If the row is missing or foreign, is the failure **404-equivalent** (no existence leak, no foreign limit message)?
4. Does the tenant check run **before** coverage writes, limit checks, and inserts?
5. Does the call site match an allowed category above? If not, do not add it.

## Known legitimate exceptions

One-line justifications from the Prompt 29 inventory. File names are the production owners, not a full call-site dump.

| Site | Justification |
|------|----------------|
| `PaymentGatewayService` webhook verification | No ambient tenant; lookup by gateway payment intent id, then continue on that row’s tenant |
| `OnlineOrderPaymentService.MarkPaidFromGatewayAsync` | Stripe webhook; order resolved by payment intent id |
| `OnlineOrderIntegrationWebhookService` | Marketplace webhook; tenant resolved from provider + external location id, then ambient is set |
| `WoltOrderNotificationService` | Same location-id resolution as the shared webhook path |
| `FoodoraOrderNotificationService` | Tenant resolved by matching the provider webhook token across stored credentials |
| `OnlineOrderPaymentService.FindOrderForConfirmAsync` | Public confirm; intent owner tenant is bound, then the row is loaded through the filter |
| `OnlineOrderQueryService.GetPublicStatusAsync` | Public status; tenant resolved by slug, order matched by number and phone |
| `PaymentMethodDefinitionsController` uniqueness | `CashRegisterId` is a globally unique UUID; still prefer `TenantId` when ambient is set |
| `TicketRedemptionService` list labels | Event/category names for redemptions already loaded under a tenant filter |
| `CashRegisterOpenRequestService.MapManyAsync` | Register labels for open-request rows already scoped to the caller |
| `TseOfflineQueueService` (`:130`) | Register labels for queue rows already loaded with `TenantId == tenantId` |
| `CashRegisterHealthService` | Health/queue counts after `CanViewAsync` on the register |
| `SupportTicketService.NextTicketNumberAsync` | Global `SUP-YYYY-NNNN` sequence; ticket content is not returned |

## Fixed gap (PR #495)

`OfflineTransactionService.CreateOfflineTransactionRowAsync` read `CashRegister` with `IgnoreQueryFilters()` and did not verify the register belonged to the ambient tenant. POS `POST /api/offline-transactions/replay` could send another tenant’s `CashRegisterId`, evaluate that tenant’s offline-queue limit, emit a limit activity to that tenant, and insert an `offline_transactions` row with a foreign `CashRegisterId`.

Fix: resolve the register with the ambient filter immediately after the empty-id check and **before** coverage, limit, and insert. Foreign or missing ids return `CASH_REGISTER_NOT_FOUND` / `Cash register not found.` `IgnoreQueryFilters()` was removed from that method; the limit check uses the resolved register’s `TenantId`.

## Related

- [`MULTI_TENANT.md`](MULTI_TENANT.md) — tenant resolution, filters, 404
- [`adr/0001-multi-tenant-architecture.md`](adr/0001-multi-tenant-architecture.md) — isolation decision
- [`../ai/02_DATABASE_CONTRACT.md`](../ai/02_DATABASE_CONTRACT.md) — schema and bypass notes
- [`.cursor/rules/100-backend.mdc`](../.cursor/rules/100-backend.mdc) — standing backend rule (unchanged by this doc)
