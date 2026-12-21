# Known gaps — backup and disaster recovery

Current hub: [`BACKUP_AND_DISASTER_RECOVERY.md`](BACKUP_AND_DISASTER_RECOVERY.md). Phase 1 orchestration is historical context in [`backup-phase1-runbook.md`](backup-phase1-runbook.md). Production System Backup uses `pg_dump` when `Backup:ExecutionAdapterKind=PgDump`.

| Gap | Risk | Next step |
|-----|------|-----------|
| `ProductionStub` / `Fake` adapters do not run `pg_dump` | No production-grade dump from the API | Use `PgDump` outside Development. ProductionStub requires `Backup:AcknowledgePhase1NoRealBackup=true`. |
| Production WAL replay | Point-in-time recovery is a DBA procedure | Follow [`PITR_RESTORE.md`](PITR_RESTORE.md). The API exposes WAL inventory and isolated dry-run only. |
| Tenant Validation Restore | Manager cannot self-restore a tenant ZIP | Still P2. System dump restore stays validation-only on an isolated database. |
| Per-tenant physical `pg_dump` files | Tenant ZIP is a logical JSON export; System dump is instance-wide | Access scoping is documented in [`BACKUP_PERMISSIONS.md`](BACKUP_PERMISSIONS.md). |
| TSE vendor crypto backup | RKSV key material is not fully covered by the DB dump | Vendor runbook + optional export. |
| External archive / object lock | Missing archive root is a known-gap id (`external-archive-not-set`) | Configure archive + optional Cold/WORM. Super Admin can record acceptance on `/backup/compliance`. |
| Scheduled restore drill overdue | Recoverability proof goes stale | Weekly drill; PDF report on Passed/Failed rows. See the backup hub. |

## RPO / RTO targets

- Application metadata and scheduled System Backup support observability.
- Sub-minute RPO still depends on host WAL archive and infrastructure, not on the API alone.

Orchestrator locking: [`backup-orchestrator-distributed-lock.md`](backup-orchestrator-distributed-lock.md).
