namespace BitsFlash.Core;

public sealed record IsoCatalog(
    string SchemaVersion,
    IReadOnlyList<OperatingSystemEntry> OperatingSystems);

public sealed record OperatingSystemEntry(
    string Id,
    string Name,
    string Homepage,
    IReadOnlyList<IsoImageEntry> Images);

public sealed record IsoImageEntry(
    string Id,
    string Name,
    string Version,
    string Architecture,
    string Url,
    string Sha256,
    long SizeBytes,
    bool IsHybridIso,
    string Notes);
