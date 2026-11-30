namespace ArtTuneOneClick.Models;
public sealed record HeadphoneMeasurement(string Id, string Brand, string Model, string Variant, string Source, string File)
{
    public string Kind => Source == "gadgetry-iems" ? "入耳式" : "头戴式";
    public string Label => $"{Brand} {Model}{(Variant.Length > 0 ? " · " + Variant : "")}";
    public override string ToString() => Label + "（" + Kind + "）";
}
public sealed record AutoEqCatalog(string UpdatedUtc, List<HeadphoneMeasurement> Items);
public sealed record AutoEqProvenance(string MeasurementId, string Source, string MeasurementHash, string Algorithm);
