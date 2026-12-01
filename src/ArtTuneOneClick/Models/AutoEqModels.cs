namespace ArtTuneOneClick.Models;
public sealed record HeadphoneMeasurement(string Id, string Brand, string Model, string Variant, string Source, string File)
{
    public string Kind => Source.EndsWith("-iems", StringComparison.OrdinalIgnoreCase) ? "入耳式" : "头戴式";
    public string SourceTag => Source switch
    {
        "gadgetry-iems" or "gadgetry-headsets" => "",
        "arttunedb-local" => " · 调音库内置离线",
        "superreview-iems" => " · Super*Review 711",
        "hbb-iems" => " · HBB 711",
        "timmyv-iems" => " · TimmyV 711",
        _ => " · " + Source
    };
    public string Label => $"{Brand} {Model}{(Variant.Length > 0 ? " · " + Variant : "")}";
    public override string ToString() => $"{Label}（{Kind}{SourceTag}）";
}
public sealed record AutoEqCatalog(string UpdatedUtc, List<HeadphoneMeasurement> Items);
public sealed record AutoEqProvenance(string MeasurementId, string Source, string MeasurementHash, string Algorithm);
