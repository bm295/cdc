using System.Globalization;
using System.Text.Json;

namespace Cdc.Extensions;

// Positions are comparable only within one uninterrupted MySQL binlog lineage.
public sealed record CdcSourcePosition(string Prefix, long FileNumber, long Offset, long Row) : IComparable<CdcSourcePosition>
{
    public int CompareTo(CdcSourcePosition? other)
    {
        if (other is null) return 1;
        if (!StringComparer.Ordinal.Equals(Prefix, other.Prefix))
            throw new InvalidDataException("Incompatible binlog lineage.");
        var c = FileNumber.CompareTo(other.FileNumber);
        if (c != 0) return c;
        c = Offset.CompareTo(other.Offset);
        return c != 0 ? c : Row.CompareTo(other.Row);
    }

    public static CdcSourcePosition? FromEnvelope(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("payload", out var payload)) root = payload;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("source", out var source) || source.ValueKind != JsonValueKind.Object ||
            !source.TryGetProperty("file", out var file) || file.ValueKind != JsonValueKind.String ||
            !source.TryGetProperty("pos", out var pos) || !pos.TryGetInt64(out var offset))
            return null;
        var name = file.GetString()!;
        var dot = name.LastIndexOf('.');
        if (dot <= 0 || !long.TryParse(name[(dot + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            return null;
        long row = 0;
        if (source.TryGetProperty("row", out var r) && !r.TryGetInt64(out row)) return null;
        return offset < 0 || row < 0 ? null : new(name[..dot], number, offset, row);
    }
}
