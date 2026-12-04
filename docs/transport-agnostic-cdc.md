# Transport-agnostic CDC MVP

AddCdcCore registers parser, dispatcher and typed subscriptions without Kafka hosted services. AddCdc remains the backward-compatible Kafka adapter registration. Both modes use the same customer handler and atomic projection store.

## HTTP mode
Set CDC_TRANSPORT=http, CDC_HTTP_TOKEN to a random secret of at least 32 characters, ASPNETCORE_URLS=http://127.0.0.1:8080 for local testing, and the existing replica database configuration. TOPIC selects the single configured route. Apply the checkpoint migration first. POST /cdc/events with Authorization: Bearer <secret> and one Debezium JSON envelope including source.file, source.pos and source.row. Maximum body size is 1 MiB. HTTP metadata uses synthetic partition/offset -1; ordering relies on source position.

204 means dispatch completed (including duplicate/stale skip); 400 means invalid input; 401 means unauthorized; 503 means processing failed and sender should retry with backoff. Sender must persist source offsets only after 204 and own retry/DLQ policy. Use TLS and a trusted sender in production; do not expose plaintext bearer tokens. Kafka remains the default and its offset/DLQ semantics are unchanged.

This is an ingress adapter, not a Debezium Server connector implementation. No automatic transport failover, batching, source offset persistence, or cross-lineage ordering is provided. Do not switch transports without coordinating source offsets and snapshot baseline. Tests cover registration and HTTP acknowledgement using a fake dispatcher; end-to-end database and sender tests remain necessary.
