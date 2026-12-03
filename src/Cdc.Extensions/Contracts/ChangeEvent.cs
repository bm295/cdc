namespace Cdc.Extensions;

public sealed record ChangeEvent<T>(
    ChangeMetadata Metadata,
    ChangeOperation Operation,
    T? Before,
    T? After,
    DebeziumSource? Source,
    DateTimeOffset? OccurredAt)
{
    public CdcSourcePosition? SourcePosition { get; init; }
}

public sealed record ChangeMetadata(
    string Topic,
    int Partition,
    long Offset,
    string? Key);
