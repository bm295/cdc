# Reliable CDC projection MVP

The customer handler uses MySQL binlog file number, position and row index, not arrival time. A transaction locks the table checkpoint and customer checkpoint, compares positions, applies the change, persists the checkpoint and commits. Kafka offset handling is unchanged. Delete checkpoints survive deletion. Truncate uses transactional DELETE and a table watermark; a late truncate behind any customer checkpoint is rejected for operator reconciliation.

## Rollout
Run the checkpoint DDL in deploy/mysql-init/02-replica.sql on existing databases before starting the consumer (initialization scripts do not rerun on existing volumes). For a reliable baseline, stop writers and consumers and rebuild the replica and checkpoints from a coordinated fresh snapshot and matching offsets. Do not combine an independently refreshed replica with old offsets. This MVP assumes one uninterrupted MySQL binlog lineage and full after images; failover, binlog reset, incremental snapshots and primary key changes need explicit validation. Missing positions are rejected through existing error handling. A DLQ event requires operator review and reconciliation.

The table lock serializes all writes; this favors correctness over throughput. Existing direct store methods are not guarded and must not be used concurrently with the projection. Checkpoints must not be purged while older events can replay.

## Verification checklist (not yet executed)
- Replay identical create/update and confirm unchanged data.
- Apply a newer update followed by an older update; confirm newer value.
- Delete then replay an older create; confirm row stays absent.
- Restart after database commit but before Kafka offset commit; confirm replay is skipped.
- Force a transaction failure and verify both data and checkpoint roll back.
- Verify binlog rotation, snapshot reads, and truncate ordering.
- Run existing build and integration tests; adapt test doubles to the new ApplyAsync contract if necessary.

Automated reconciliation, coordinated snapshot orchestration, metrics counters and integration tests are follow-up work. Structured logs report applied versus duplicate-or-stale outcomes.
