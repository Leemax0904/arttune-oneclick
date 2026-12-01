using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using ArtTuneOneClick.Core;
using ArtTuneOneClick.Core.Audio;
using ArtTuneOneClick.Core.Library;
using ArtTuneOneClick.Models;
using Xunit;
namespace ArtTuneOneClick.Tests;
public sealed class AutoEqTests
{
    private static FrequencyCurve Curve(Func<double, double> level) => new(Enumerable.Range(0, 481).Select(i => { double f = 20 * Math.Pow(1000, i / 480.0); return (f, level(f)); }));
    private static string Raw(Func<double, double> level) => string.Join("\n", Curve(level).Points.Select(p => FormattableString.Invariant($"{p.Frequency} {p.Level}")));
    private static HeadphoneMeasurement Item(string file = "Test Headphones") => new(MeasurementCatalog.Id("gadgetry-headsets", file), "Test", "Headphones", "", "gadgetry-headsets", file);
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> response) : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) { Calls++; return Task.FromResult(response(request)); }
    }
    [Fact] public void BundledCatalogIsValidAndContainsBothSourcesAndSeparateVariants()
    {
        var catalog = MeasurementCatalog.BuiltIn(); Assert.True(catalog.Items.Count > 500);
        Assert.Contains(catalog.Items, i => i.Model == "EM6L" && i.Source == "gadgetry-iems");
        Assert.Contains(catalog.Items, i => i.Model == "DT 900 Pro X" && i.Source == "gadgetry-headsets");
        Assert.Equal(catalog.Items.Count, catalog.Items.Select(i => i.Id).Distinct().Count());
    }
    [Theory] [InlineData("森海 560", "Sennheiser")] [InlineData("拜亚 DT900", "beyerdynamic")] [InlineData("EM6L", "Simgot")]
    public void ChineseBrandsAndPunctuationInsensitiveModelsAreSearchable(string query, string brand)
    {
        var matches = MeasurementCatalog.Search(MeasurementCatalog.BuiltIn(), query, "全部").ToArray();
        Assert.NotEmpty(matches); Assert.All(matches, i => Assert.Equal(brand.ToUpperInvariant(), i.Brand.ToUpperInvariant()));
    }
    [Fact] public void CatalogParserPreservesAncAndConnectionVariants()
    {
        const string json = "[{\"name\":\"Brand\",\"phones\":[{\"name\":\"Model\",\"file\":[\"Model ANC On\",\"Model ANC Off\"],\"suffix\":[\"降噪开\",\"降噪关\"]}]}]";
        var rows = MeasurementCatalog.ParseSource(json, "gadgetry-headsets");
        Assert.Equal(2, rows.Count); Assert.Equal("降噪开", rows[0].Variant); Assert.NotEqual(rows[0].Id, rows[1].Id);
    }
    [Theory] [InlineData("../escape")] [InlineData("folder/file")] [InlineData("file\nInclude: evil")] [InlineData("folder\\file")]
    public void MeasurementEntriesCannotIntroducePathsOrInstructions(string file) => Assert.Throws<InvalidDataException>(() => MeasurementCatalog.Validate(Item(file)));
    [Fact] public void UnknownSourceCannotBecomeAnArbitraryDownloadHost()
        => Assert.Throws<InvalidDataException>(() => MeasurementCatalog.BaseUri("https://example.com/"));
    [Theory] [InlineData("Include: config.txt")] [InlineData("20 NaN\n100 0\n10000 0")] [InlineData("100 0\n200 0\n300 0")]
    public void MissingInvalidAndEqInstructionInputsAreRejected(string raw) => Assert.Throws<InvalidDataException>(() => FrequencyCurve.Parse(raw));
    [Fact] public void RewCommentsAndExtraPhaseColumnAreHandled()
    {
        var raw = "* REW export\nFrequency SPL Phase\n" + string.Join("\n", Curve(f => Math.Log10(f)).Points.Select(p => FormattableString.Invariant($"{p.Frequency}, {p.Level}, 0")));
        Assert.InRange(FrequencyCurve.Parse(raw).At(500), Math.Log10(500) - 0.001, Math.Log10(500) + 0.001);
    }
    [Fact] public void StereoAverageUsesAmplitudeRatherThanAddingDb()
    {
        var average = FrequencyCurve.Average([Curve(_ => 0), Curve(_ => 6)]);
        Assert.InRange(average.At(500), 3.50, 3.53);
    }
    [Theory] [InlineData(20, 6)] [InlineData(1000, -8)] [InlineData(7500, 4)]
    public void BiquadMatchesItsSpecifiedCenterGain(double frequency, double gain)
        => Assert.InRange(new PeakEqFilter(frequency, 1.2, gain).At(frequency), gain - 0.001, gain + 0.001);
    [Fact] public void IdenticalCurvesNeedNoCorrectionEvenWithDifferentAbsoluteLevels()
    {
        var result = AutoEqOptimizer.Generate(Curve(f => 80 + 3 * Math.Log10(f)), Curve(f => -4 + 3 * Math.Log10(f)));
        Assert.Empty(result.Filters); Assert.Equal(0, result.Preamp); Assert.InRange(result.AfterError, 0, 0.001);
    }
    [Fact] public void OptimizerReducesARealisticSyntheticResponseErrorAndAddsHeadroom()
    {
        var peak = new PeakEqFilter(1800, 1.2, 6);
        var result = AutoEqOptimizer.Generate(Curve(f => 80 - peak.At(f)), Curve(_ => 0));
        Assert.True(result.AfterError < result.BeforeError * 0.35, $"{result.BeforeError} -> {result.AfterError}");
        Assert.InRange(result.Filters.Count, 1, 10); Assert.True(result.Preamp < 0);
        foreach (var filter in result.Filters) { Assert.InRange(filter.Gain, -12, 12); Assert.InRange(filter.Q, 0.5, 8); }
        for (double frequency = 20; frequency < 23000; frequency *= 1.01) Assert.True(result.Preamp + result.Filters.Sum(f => f.At(frequency)) <= -0.8);
    }
    [Fact] public void CancellationStopsGenerationBeforeAnyEqIsWritten()
    {
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => AutoEqOptimizer.Generate(Curve(_ => 80), Curve(_ => 0), cancel.Token));
    }
    [Fact] public void EapoOutputUsesInvariantDecimalsAndNoInjectedMetadataCommands()
    {
        var previous = CultureInfo.CurrentCulture;
        try { CultureInfo.CurrentCulture = new("fr-FR"); var text = new AutoEqResult([new(1000.5, 1.2, 2.5)], -4.5, 1, 0.2).ToEapo("Phone\nInclude: bad", "BO7", "V3", "Source"); Assert.Contains("Gain 2.50 dB Q 1.200", text); Assert.Contains("Preamp: -4.50 dB", text); Assert.DoesNotContain("\nInclude:", text); }
        finally { CultureInfo.CurrentCulture = previous; }
    }
    [Fact] public async Task GenerationIsVersionSpecificCachedAndWorksOfflineAfterFirstDownload()
    {
        using var d = new TestDirectory(); var raw = Raw(f => 80 + 3 * Math.Sin(Math.Log(f)));
        bool offline = false;
        var handler = new Handler(_ => offline ? throw new HttpRequestException("offline") : new(HttpStatusCode.OK) { Content = new StringContent(raw) });
        using var http = new HttpClient(handler); var service = new AutoEqService(new(d.Root, Path.Combine(d.Root, "cache")), http); var item = Item();
        TuneVersion Version(string name, string target) { var path = d.Write("BO7/" + name + "/target.txt", target); return new("BO7", name, Path.GetDirectoryName(path)!, 8, [], [], [], [path], 2, false); }
        var a = Version("V3", Raw(_ => 0)); var first = await service.Generate(a, item); int calls = handler.Calls; offline = true;
        var second = await service.Generate(a, item); Assert.True(second.Reused); Assert.Equal(first.FileName, second.FileName); Assert.Equal(calls, handler.Calls);
        var metadata = EqAssignments.Index(a).Files[first.FileName]; Assert.Equal(item.Id, metadata.MeasurementId); Assert.Equal(EqAssignments.Fingerprint(a), metadata.TargetFingerprint);
        var b = Version("V4", Raw(f => Math.Sin(Math.Log(f)))); var third = await service.Generate(b, item);
        Assert.False(third.Reused); Assert.NotEqual(EqAssignments.Fingerprint(a), EqAssignments.Index(b).Files[third.FileName].TargetFingerprint); Assert.Equal(calls, handler.Calls);
        File.AppendAllText(Path.Combine(a.Directory, "eq", first.FileName), "# manually changed"); var regenerated = await service.Generate(a, item); Assert.False(regenerated.Reused);
        Assert.EndsWith("# manually changed", File.ReadAllText(Path.Combine(a.Directory, "eq", first.FileName)));
    }
    [Fact] public async Task MissingMeasurementsFailWithoutReplacingAnExistingPersonalEq()
    {
        using var d = new TestDirectory(); var target = d.Write("BO7/V3/target.txt", Raw(_ => 0)); var personal = d.Write("BO7/V3/eq/personal.txt", "Preamp: -3 dB");
        var version = new TuneVersion("BO7", "V3", Path.GetDirectoryName(target)!, 8, [], [], [], [target], 2, false);
        using var http = new HttpClient(new Handler(_ => new(HttpStatusCode.NotFound)));
        await Assert.ThrowsAsync<InvalidDataException>(() => new AutoEqService(new(d.Root, d.Root), http).Generate(version, Item()));
        Assert.Equal("Preamp: -3 dB", File.ReadAllText(personal)); Assert.False(File.Exists(Path.Combine(version.Directory, "eq", EqAssignments.IndexFile)));
    }
    [Fact] public async Task ASourceWithOnlyOneChannelStillWorksOfflineAfterCaching()
    {
        using var d = new TestDirectory(); bool offline = false;
        var handler = new Handler(request => offline ? throw new HttpRequestException("offline") : request.RequestUri!.AbsoluteUri.EndsWith("%20R.txt", StringComparison.OrdinalIgnoreCase)
            ? new(HttpStatusCode.NotFound) : new(HttpStatusCode.OK) { Content = new StringContent(Raw(_ => 80)) });
        using var http = new HttpClient(handler); var service = new AutoEqService(new(d.Root, d.Root), http);
        var first = await service.Measurement(Item()); int calls = handler.Calls; offline = true;
        var second = await service.Measurement(Item()); Assert.Equal(first.Hash, second.Hash); Assert.Equal(calls, handler.Calls);
    }
    [Fact] public async Task NoUnambiguousTargetMeansNoDownloadAndNoInventedEq()
    {
        using var d = new TestDirectory(); var handler = new Handler(_ => throw new Exception("must not download")); using var http = new HttpClient(handler);
        var version = new TuneVersion("BO7", "V3", d.Root, 8, [], [], [], [], 2, false);
        await Assert.ThrowsAsync<InvalidDataException>(() => new AutoEqService(new(d.Root, d.Root), http).Generate(version, Item())); Assert.Equal(0, handler.Calls);
    }
    [Fact] public void OldStateRetainsManualEqAndDoesNotEnableAutomaticEqOnUpgrade()
    {
        using var d = new TestDirectory(); d.Write("state.json", "{\"EqFile\":\"personal.txt\"}");
        var state = new StateStore(new(d.Root, d.Root)).Load(); Assert.False(state.AutoEqEnabled); Assert.Null(state.AutoEqMeasurementId); Assert.Equal("personal.txt", state.EqFile);
    }
    [Theory] [InlineData("MW4", "V1", 16, "Art Tune +", "Windows 默认")] [InlineData("BO7", "V3", 8, "Art Tune", "7.1 声道")] [InlineData("BO7", "V4", 8, "Art Tune", "7.1 声道")] [InlineData("BO7", "V5", 16, "Art Tune +", "Windows 默认")]
    public void ChineseGuideShowsTheActiveGameAndChannelLayout(string game, string name, int channels, string device, string layout)
    {
        var version = new TuneVersion(game, name, "unused", channels, [], [], [], [], null, false);
        var text = GameSettingsGuide.Chinese(version, true, "耳机");
        Assert.Contains("**本预设游戏输出：" + device + "**", text); Assert.Contains("**扬声器输出：" + layout, text); Assert.DoesNotContain("{{", text);
    }

    [Fact] public async Task LocalArtTuneDbMeasurementsGenerateEqCompletelyOffline()
    {
        using var d = new TestDirectory();
        var libRoot = Path.Combine(d.Root, "library");
        var rawCurve = Raw(f => 80 + 3 * Math.Sin(Math.Log(f)));
        d.Write("library/measurements/Logitech G PRO X.txt", rawCurve);
        d.Write("library/measurements/Tipsy M3 L.txt", rawCurve);
        d.Write("library/measurements/Tipsy M3 R.txt", rawCurve);
        var localItems = MeasurementCatalog.ScanLocalMeasurements(libRoot);
        Assert.Equal(2, localItems.Count);
        Assert.All(localItems, i => Assert.Equal(MeasurementCatalog.LocalSource, i.Source));
        var targetPath = d.Write("library/MW4/V1/MW4_Target_V1.txt", Raw(_ => 0));
        var version = new TuneVersion("MW4", "V1", Path.GetDirectoryName(targetPath)!, 16, [], [], [], [targetPath], null, false);
        var handler = new Handler(_ => throw new Exception("local measurements must not make HTTP requests"));
        using var http = new HttpClient(handler);
        var service = new AutoEqService(new(Path.Combine(d.Root, "config"), Path.Combine(d.Root, "data")), http);
        var first = await service.Generate(version, localItems[0], libraryRoot: libRoot);
        Assert.False(first.Reused);
        Assert.Equal(0, handler.Calls);
        var second = await service.Generate(version, localItems[1], libraryRoot: libRoot);
        Assert.False(second.Reused);
        Assert.Equal(0, handler.Calls);
    }
    [Fact] public void ExtraIec711SourcesAreRecognizedAsIemsAndRankedAfterPrimary()
    {
        foreach (var src in new[] { "superreview-iems", "hbb-iems", "timmyv-iems" })
        {
            Assert.Equal("https", MeasurementCatalog.BaseUri(src).Scheme);
            var item = new HeadphoneMeasurement(MeasurementCatalog.Id(src, "Demo IEM"), "Demo", "IEM", "", src, "Demo IEM");
            MeasurementCatalog.Validate(item);
            Assert.Equal("入耳式", item.Kind);
            Assert.True(MeasurementCatalog.SourcePriority(src) > MeasurementCatalog.SourcePriority("gadgetry-iems"));
        }
        Assert.True(MeasurementCatalog.SourcePriority(MeasurementCatalog.LocalSource) < MeasurementCatalog.SourcePriority("gadgetry-headsets"));
    }
}
